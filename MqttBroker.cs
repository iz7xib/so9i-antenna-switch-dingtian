// Broker MQTT 3.1.1 minimale (QoS 0/1/2 in ingresso, consegna QoS 0, messaggi retained,
// wildcard + e #). Sufficiente per AetherSDR e strumenti come mosquitto_pub/sub.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

public class MqttBroker
{
    private readonly List<TcpListener> listeners = new List<TcpListener>();
    private readonly List<MqttConnection> clients = new List<MqttConnection>();
    private readonly Dictionary<string, byte[]> retained = new Dictionary<string, byte[]>();
    private readonly object sync = new object();

    public string User = "";
    public string Pass = "";
    /// <summary>Se impostato, registra nel log solo le pubblicazioni dei topic per cui ritorna true.</summary>
    public Func<string, bool> LogPublishFilter;

    /// <summary>Messaggio pubblicato da un client (topic, payload, mittente). Chiamato sul thread del client.</summary>
    public event Action<string, byte[], object> MessageReceived;
    /// <summary>Un client connesso si è disconnesso (stesso oggetto passato come mittente).</summary>
    public event Action<object> ClientDisconnected;
    /// <summary>Numero di client connessi cambiato.</summary>
    public event Action<int> ClientsChanged;
    /// <summary>Evento diagnostico (connessioni, rifiuti). Chiamato su thread di rete.</summary>
    public event Action<string> Log;

    internal void Write(string text)
    {
        Action<string> h = Log;
        if (h != null) { try { h(text); } catch { } }
    }

    /// <summary>
    /// Avvia l'ascolto. Con 127.0.0.1 ascolta anche su ::1 e con 0.0.0.0 anche su ::,
    /// così "localhost" funziona sia che venga risolto in IPv4 sia in IPv6.
    /// </summary>
    public string Start(IPAddress address, int port)
    {
        AddListener(address, port, true);
        IPAddress v6 = null;
        if (address.Equals(IPAddress.Loopback)) v6 = IPAddress.IPv6Loopback;
        else if (address.Equals(IPAddress.Any)) v6 = IPAddress.IPv6Any;
        string endpoints = address + ":" + port;
        if (v6 != null && AddListener(v6, port, false)) endpoints += " e [" + v6 + "]:" + port;
        Write("in ascolto su " + endpoints);
        return endpoints;
    }

    private bool AddListener(IPAddress address, int port, bool required)
    {
        TcpListener l = new TcpListener(address, port);
        try { l.Start(); }
        catch (SocketException)
        {
            if (required) throw;
            return false;
        }
        lock (sync) listeners.Add(l);
        Thread t = new Thread(delegate() { AcceptLoop(l); });
        t.IsBackground = true;
        t.Start();
        return true;
    }

    public void Stop()
    {
        TcpListener[] ls;
        MqttConnection[] snapshot;
        lock (sync) { ls = listeners.ToArray(); snapshot = clients.ToArray(); }
        foreach (TcpListener l in ls) { try { l.Stop(); } catch { } }
        foreach (MqttConnection c in snapshot) c.Close();
    }

    private void AcceptLoop(TcpListener listener)
    {
        while (true)
        {
            TcpClient tc;
            try { tc = listener.AcceptTcpClient(); }
            catch { return; }
            try { Write("connessione TCP da " + tc.Client.RemoteEndPoint); } catch { }
            MqttConnection c = new MqttConnection(this, tc);
            Thread t = new Thread(c.Run);
            t.IsBackground = true;
            t.Start();
        }
    }

    internal void Added(MqttConnection c)
    {
        int n;
        lock (sync) { clients.Add(c); n = clients.Count; }
        Action<int> h = ClientsChanged;
        if (h != null) h(n);
    }

    internal void Removed(MqttConnection c)
    {
        int n;
        bool removed;
        lock (sync) { removed = clients.Remove(c); n = clients.Count; }
        if (!removed) return;
        Action<int> h = ClientsChanged;
        if (h != null) h(n);
        Action<object> d = ClientDisconnected;
        if (d != null) { try { d(c); } catch { } }
    }

    /// <summary>Pubblica un messaggio dall'applicazione verso i client sottoscritti.</summary>
    public void Publish(string topic, byte[] payload, bool retain)
    {
        if (retain) StoreRetained(topic, payload);
        Route(topic, payload);
    }

    internal void OnClientPublish(string topic, byte[] payload, bool retain, MqttConnection sender)
    {
        if (retain) StoreRetained(topic, payload);
        Route(topic, payload);
        Action<string, byte[], object> h = MessageReceived;
        if (h != null)
        {
            try { h(topic, payload, sender); } catch (Exception ex) { Write("errore gestione " + topic + ": " + ex.Message); }
        }
    }

    private void StoreRetained(string topic, byte[] payload)
    {
        lock (sync)
        {
            if (payload.Length == 0) retained.Remove(topic);
            else retained[topic] = payload;
        }
    }

    private void Route(string topic, byte[] payload)
    {
        MqttConnection[] snapshot;
        lock (sync) snapshot = clients.ToArray();
        byte[] packet = null;
        foreach (MqttConnection c in snapshot)
        {
            if (!c.IsSubscribed(topic)) continue;
            if (packet == null) packet = BuildPublish(topic, payload, false);
            c.Send(packet);
        }
    }

    internal List<byte[]> RetainedFor(string filter)
    {
        List<byte[]> list = new List<byte[]>();
        lock (sync)
        {
            foreach (KeyValuePair<string, byte[]> kv in retained)
                if (TopicMatches(filter, kv.Key)) list.Add(BuildPublish(kv.Key, kv.Value, true));
        }
        return list;
    }

    internal bool CheckAuth(string user, string pass)
    {
        if (string.IsNullOrEmpty(User)) return true;
        return user == User && pass == Pass;
    }

    public static bool TopicMatches(string filter, string topic)
    {
        string[] f = filter.Split('/');
        string[] t = topic.Split('/');
        if (topic.StartsWith("$") && (f[0] == "+" || f[0] == "#")) return false;
        for (int i = 0; i < f.Length; i++)
        {
            if (f[i] == "#") return true;
            if (i >= t.Length) return false;
            if (f[i] != "+" && f[i] != t[i]) return false;
        }
        return f.Length == t.Length;
    }

    internal static byte[] BuildPacket(byte header, byte[] body)
    {
        MemoryStream ms = new MemoryStream();
        ms.WriteByte(header);
        int len = body.Length;
        do
        {
            byte d = (byte)(len % 128);
            len /= 128;
            if (len > 0) d |= 0x80;
            ms.WriteByte(d);
        } while (len > 0);
        ms.Write(body, 0, body.Length);
        return ms.ToArray();
    }

    internal static byte[] BuildPublish(string topic, byte[] payload, bool retain)
    {
        byte[] t = Encoding.UTF8.GetBytes(topic);
        byte[] body = new byte[2 + t.Length + payload.Length];
        body[0] = (byte)(t.Length >> 8);
        body[1] = (byte)(t.Length & 0xFF);
        Buffer.BlockCopy(t, 0, body, 2, t.Length);
        Buffer.BlockCopy(payload, 0, body, 2 + t.Length, payload.Length);
        return BuildPacket((byte)(0x30 | (retain ? 1 : 0)), body);
    }
}

internal class MqttConnection
{
    private const int MaxPacket = 1024 * 1024;
    private readonly MqttBroker broker;
    private readonly TcpClient tcp;
    private NetworkStream stream;
    private readonly List<string> subscriptions = new List<string>();
    private readonly object writeLock = new object();
    private bool closed;
    private string clientId = "?";

    public MqttConnection(MqttBroker broker, TcpClient tcp)
    {
        this.broker = broker;
        this.tcp = tcp;
    }

    public bool IsSubscribed(string topic)
    {
        lock (subscriptions)
        {
            foreach (string f in subscriptions)
                if (MqttBroker.TopicMatches(f, topic)) return true;
        }
        return false;
    }

    public void Send(byte[] packet)
    {
        lock (writeLock)
        {
            if (closed) return;
            try { stream.Write(packet, 0, packet.Length); }
            catch { Close(); }
        }
    }

    public void Close()
    {
        if (closed) return;
        closed = true;
        try { tcp.Close(); } catch { }
        broker.Removed(this);
    }

    private static void ReadExactly(Stream s, byte[] buf, int count)
    {
        int off = 0;
        while (off < count)
        {
            int n = s.Read(buf, off, count - off);
            if (n <= 0) throw new EndOfStreamException();
            off += n;
        }
    }

    public void Run()
    {
        bool connected = false;
        try
        {
            tcp.NoDelay = true;
            tcp.ReceiveTimeout = 10000; // tempo massimo per il CONNECT
            stream = tcp.GetStream();
            while (!closed)
            {
                int header = stream.ReadByte();
                if (header < 0) break;
                int len = 0, mult = 1, digits = 0, b;
                do
                {
                    b = stream.ReadByte();
                    if (b < 0) throw new EndOfStreamException();
                    len += (b & 0x7F) * mult;
                    mult *= 128;
                    if (++digits > 4) throw new IOException("lunghezza non valida");
                } while ((b & 0x80) != 0);
                if (len > MaxPacket) throw new IOException("pacchetto troppo grande");
                byte[] body = new byte[len];
                ReadExactly(stream, body, len);
                PacketReader r = new PacketReader(body);
                int type = header >> 4;

                if (!connected)
                {
                    if (type != 1) { broker.Write("rifiutato: primo pacchetto non è CONNECT (tipo " + type + ")"); break; }
                    if (!HandleConnect(r)) break;
                    connected = true;
                    broker.Added(this);
                    continue;
                }

                switch (type)
                {
                    case 3: HandlePublish(header, r); break;
                    case 6: // PUBREL -> PUBCOMP
                        Send(new byte[] { 0x70, 0x02, body[0], body[1] });
                        break;
                    case 8: HandleSubscribe(r); break;
                    case 10: HandleUnsubscribe(r); break;
                    case 12: Send(new byte[] { 0xD0, 0x00 }); break; // PINGRESP
                    case 14: return; // DISCONNECT
                    default: break; // PUBACK/PUBREC/PUBCOMP dai client: ignorati (consegniamo a QoS 0)
                }
            }
        }
        catch (Exception ex)
        {
            if (!closed) broker.Write("connessione '" + clientId + "' chiusa: " + ex.GetType().Name + " " + ex.Message);
        }
        finally
        {
            if (!connected) { closed = true; try { tcp.Close(); } catch { } }
            else { if (!closed) broker.Write("client disconnesso: '" + clientId + "'"); Close(); }
        }
    }

    private bool HandleConnect(PacketReader r)
    {
        string proto = r.ReadString();
        byte level = r.ReadByte();
        byte flags = r.ReadByte();
        int keepAlive = r.ReadU16();
        if (!((proto == "MQTT" && level == 4) || (proto == "MQIsdp" && level == 3)))
        {
            broker.Write("rifiutato client: protocollo non supportato '" + proto + "' livello " + level +
                         (level == 5 ? " (MQTT 5)" : ""));
            Send(new byte[] { 0x20, 0x02, 0x00, 0x01 }); // versione non supportata
            return false;
        }
        clientId = r.ReadString();
        if ((flags & 0x04) != 0) { r.ReadString(); r.ReadBinary(); } // will (ignorato)
        string user = (flags & 0x80) != 0 ? r.ReadString() : null;
        string pass = (flags & 0x40) != 0 ? Encoding.UTF8.GetString(r.ReadBinary()) : null;
        if (!broker.CheckAuth(user, pass))
        {
            broker.Write("rifiutato client '" + clientId + "': utente/password errati");
            Send(new byte[] { 0x20, 0x02, 0x00, 0x04 }); // credenziali errate
            return false;
        }
        broker.Write("client connesso: '" + clientId + "' (MQTT " + (level == 4 ? "3.1.1" : "3.1") + ")");
        Send(new byte[] { 0x20, 0x02, 0x00, 0x00 });
        tcp.ReceiveTimeout = keepAlive > 0 ? keepAlive * 1500 : 0;
        return true;
    }

    private void HandlePublish(int header, PacketReader r)
    {
        int qos = (header >> 1) & 0x03;
        bool retain = (header & 0x01) != 0;
        string topic = r.ReadString();
        int id = 0;
        if (qos > 0) id = r.ReadU16();
        byte[] payload = r.Rest();
        Func<string, bool> filter = broker.LogPublishFilter;
        if (filter == null || filter(topic))
        {
            string preview = Encoding.UTF8.GetString(payload);
            if (preview.Length > 80) preview = preview.Substring(0, 80) + "...";
            broker.Write("'" + clientId + "' pubblica " + topic + " = '" + preview + "'");
        }
        if (qos == 1) Send(new byte[] { 0x40, 0x02, (byte)(id >> 8), (byte)id });
        else if (qos == 2) Send(new byte[] { 0x50, 0x02, (byte)(id >> 8), (byte)id });
        broker.OnClientPublish(topic, payload, retain, this);
    }

    private void HandleSubscribe(PacketReader r)
    {
        int id = r.ReadU16();
        List<string> filters = new List<string>();
        while (!r.AtEnd)
        {
            filters.Add(r.ReadString());
            r.ReadByte(); // QoS richiesta: concediamo sempre 0
        }
        broker.Write("'" + clientId + "' sottoscrive: " + string.Join(", ", filters.ToArray()));
        lock (subscriptions)
        {
            foreach (string f in filters) if (!subscriptions.Contains(f)) subscriptions.Add(f);
        }
        byte[] ack = new byte[2 + filters.Count];
        ack[0] = (byte)(id >> 8);
        ack[1] = (byte)id;
        Send(MqttBroker.BuildPacket(0x90, ack));
        foreach (string f in filters)
            foreach (byte[] p in broker.RetainedFor(f)) Send(p);
    }

    private void HandleUnsubscribe(PacketReader r)
    {
        int id = r.ReadU16();
        lock (subscriptions)
        {
            while (!r.AtEnd) subscriptions.Remove(r.ReadString());
        }
        Send(new byte[] { 0xB0, 0x02, (byte)(id >> 8), (byte)id });
    }
}

internal class PacketReader
{
    private readonly byte[] data;
    private int pos;

    public PacketReader(byte[] data) { this.data = data; }

    public bool AtEnd { get { return pos >= data.Length; } }

    public byte ReadByte()
    {
        if (pos >= data.Length) throw new IOException("pacchetto troncato");
        return data[pos++];
    }

    public int ReadU16() { return (ReadByte() << 8) | ReadByte(); }

    public byte[] ReadBinary()
    {
        int len = ReadU16();
        if (pos + len > data.Length) throw new IOException("pacchetto troncato");
        byte[] b = new byte[len];
        Buffer.BlockCopy(data, pos, b, 0, len);
        pos += len;
        return b;
    }

    public string ReadString() { return Encoding.UTF8.GetString(ReadBinary()); }

    public byte[] Rest()
    {
        byte[] b = new byte[data.Length - pos];
        Buffer.BlockCopy(data, pos, b, 0, b.Length);
        pos = data.Length;
        return b;
    }
}
