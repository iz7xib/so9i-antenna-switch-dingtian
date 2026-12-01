// Logica condivisa da AntennaSwitch (finestra) e AntennaServer (Raspberry):
// selezione antenna con blocco in TX, stato radio da AetherSDR, cambio automatico per banda,
// pubblicazione MQTT dello stato.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public class ControllerSnapshot
{
    public int[] Relays;          // null se la scheda non ha mai risposto
    public string BoardError;     // null se l'ultima lettura è riuscita
    public bool RadioKnown;       // stato radio ricevuto da AetherSDR (e AetherSDR ancora connesso)
    public bool Tx;
    public double FreqMHz;        // -1 se sconosciuta
    public string Band;           // null se fuori banda o sconosciuta
    public bool AutoEnabled;
    public int PendingAuto;       // antenna (0-based) in attesa della fine del TX, -1 nessuna
    public string LastEvent;      // ultimo evento significativo (per la finestra)
}

public class AntennaController
{
    public const int AntennaCount = 6;

    private readonly Settings s;
    private readonly DingtianBoard board;
    private readonly Action<string> log;
    private MqttBroker broker;

    private readonly object stateSync = new object();   // protegge i campi di stato
    private readonly object selectSync = new object();  // serializza i comandi alla scheda
    private readonly object publishSync = new object();

    private int[] relays;
    private string boardError;
    private bool radioKnown;
    private bool tx;
    private double freqMHz = -1;
    private string band;
    private object radioSender;
    private bool autoEnabled;
    private int pendingAuto = -1;
    private string lastEvent = "";
    private string lastPublished;

    /// <summary>Lo stato è cambiato (chiamato su thread di lavoro/rete).</summary>
    public event Action Changed;

    public AntennaController(Settings settings, DingtianBoard board, Action<string> log)
    {
        s = settings;
        this.board = board;
        this.log = log ?? (Action<string>)delegate(string x) { };
        autoEnabled = s.AutoBand;
    }

    public void AttachBroker(MqttBroker b)
    {
        broker = b;
        // Nel log solo i comandi del commutatore; lo stato radio è registrato a parte (TX/RX, banda),
        // il resto (es. aethersdr/cw/decode, molti messaggi al secondo) viene solo inoltrato.
        b.LogPublishFilter = delegate(string topic)
        {
            return topic == s.TopicSelect || topic == s.TopicAuto;
        };
        b.MessageReceived += OnMqttMessage;
        b.ClientDisconnected += OnClientDisconnected;
        PublishAutoState();
    }

    public ControllerSnapshot Snapshot()
    {
        lock (stateSync)
        {
            ControllerSnapshot c = new ControllerSnapshot();
            c.Relays = relays == null ? null : (int[])relays.Clone();
            c.BoardError = boardError;
            c.RadioKnown = radioKnown;
            c.Tx = tx;
            c.FreqMHz = freqMHz;
            c.Band = band;
            c.AutoEnabled = autoEnabled;
            c.PendingAuto = pendingAuto;
            c.LastEvent = lastEvent;
            return c;
        }
    }

    /// <summary>True se un cambio antenna verrebbe rifiutato adesso (radio in TX).</summary>
    public bool IsBlocked
    {
        get { lock (stateSync) return s.TxInterlock && radioKnown && tx; }
    }

    // ---------- Selezione ----------

    /// <summary>Seleziona l'antenna (0-based). Ritorna null se riuscita, altrimenti il motivo.</summary>
    public string Select(int index, string source)
    {
        if (index < 0 || index >= AntennaCount) return "antenna non valida";
        lock (selectSync)
        {
            // Controllo fatto con il lock dei comandi preso: nessun altro cambio in corso.
            if (IsBlocked)
            {
                string msg = "cambio a " + s.Names[index] + " rifiutato: radio in TX (" + source + ")";
                Event(msg);
                PublishNotice("bloccato in TX");
                return "radio in TX: cambio antenna bloccato";
            }
            try
            {
                board.SelectAntenna(index);
                Thread.Sleep(300);
                int[] r = board.GetRelays();
                Event(s.Names[index] + " selezionata (" + source + "), relè: " + Join(r));
                SetRelays(r, null);
                return null;
            }
            catch (Exception ex)
            {
                Event("cambio a " + s.Names[index] + " FALLITO (" + source + "): " + ex.Message);
                return ex.Message;
            }
        }
    }

    /// <summary>
    /// Spegne tutti i relè delle antenne: lo switch mette a massa tutte le porte (es. protezione fulmini).
    /// Anche questo è un cambio con RF presente se fatto in TX, quindi rispetta il blocco in TX.
    /// </summary>
    public string GroundAll(string source)
    {
        lock (selectSync)
        {
            if (IsBlocked)
            {
                Event("tutte a massa rifiutato: radio in TX (" + source + ")");
                PublishNotice("bloccato in TX");
                return "radio in TX: cambio antenna bloccato";
            }
            lock (stateSync) pendingAuto = -1;
            try
            {
                board.AllOff(AntennaCount);
                Thread.Sleep(300);
                int[] r = board.GetRelays();
                Event("tutte le antenne a massa (" + source + "), relè: " + Join(r));
                SetRelays(r, null);
                return null;
            }
            catch (Exception ex)
            {
                Event("tutte a massa FALLITO (" + source + "): " + ex.Message);
                return ex.Message;
            }
        }
    }

    /// <summary>Legge lo stato dei relè dalla scheda (da chiamare periodicamente).</summary>
    public void Poll()
    {
        try { SetRelays(board.GetRelays(), null); }
        catch (Exception ex) { SetRelays(null, ex.Message); }
    }

    private void SetRelays(int[] r, string error)
    {
        bool logRecovered = false, logError = false;
        lock (stateSync)
        {
            if (error == null)
            {
                logRecovered = boardError != null;
                relays = r;
            }
            else
            {
                logError = boardError != error;
            }
            boardError = error;
        }
        if (logRecovered) log("scheda di nuovo raggiungibile");
        if (logError) log("scheda non raggiungibile: " + error);
        PublishOnline(error == null ? "online" : "scheda non raggiungibile");
        PublishSelected(DescribeSelected());
        RaiseChanged();
    }

    private string lastOnline;

    private void PublishOnline(string text)
    {
        if (broker == null) return;
        lock (publishSync)
        {
            if (text == lastOnline) return;
            lastOnline = text;
            broker.Publish(s.TopicOnline, Encoding.UTF8.GetBytes(text), true);
        }
    }

    /// <summary>Da chiamare alla chiusura: i client connessi ricevono "offline" prima della disconnessione.</summary>
    public void PublishOffline()
    {
        PublishOnline("offline");
    }

    /// <summary>Indice dell'antenna attiva (0-based), -1 nessuna, -2 più di una, -3 sconosciuto.</summary>
    public int ActiveIndex()
    {
        lock (stateSync) return ActiveIndexUnlocked();
    }

    private int ActiveIndexUnlocked()
    {
        if (relays == null || boardError != null) return -3;
        int found = -1;
        for (int i = 0; i < AntennaCount && i < relays.Length; i++)
        {
            if (relays[i] != 1) continue;
            if (found >= 0) return -2;
            found = i;
        }
        return found;
    }

    public string DescribeSelected()
    {
        lock (stateSync)
        {
            if (boardError != null) return "scheda non raggiungibile";
            int a = ActiveIndexUnlocked();
            if (a >= 0) return s.Names[a];
            if (a == -1) return "tutte a massa";
            if (a == -2)
            {
                List<string> on = new List<string>();
                for (int i = 0; i < AntennaCount && i < relays.Length; i++)
                    if (relays[i] == 1) on.Add(s.Names[i]);
                return "ERRORE: più antenne (" + string.Join(", ", on.ToArray()) + ")";
            }
            return "sconosciuto";
        }
    }

    // ---------- Automatismo per banda ----------

    public void SetAuto(bool on, string source)
    {
        string currentBand;
        lock (stateSync)
        {
            autoEnabled = on;
            if (!on) pendingAuto = -1;
            currentBand = band;
        }
        Event("cambio automatico per banda " + (on ? "ATTIVATO" : "disattivato") + " (" + source + ")");
        PublishAutoState();
        RaiseChanged();
        // All'attivazione si allinea subito l'antenna alla banda corrente.
        if (on && currentBand != null) ApplyBand(currentBand);
    }

    private void ApplyBand(string b)
    {
        int ant;
        if (!s.BandMap.TryGetValue(b, out ant) || ant < 1 || ant > AntennaCount)
        {
            Event("banda " + b + ": nessuna antenna associata, nessun cambio");
            return;
        }
        int index = ant - 1;
        bool deferred = false;
        lock (stateSync)
        {
            if (!autoEnabled) return;
            pendingAuto = -1;
            if (ActiveIndexUnlocked() == index) return;
            if (s.TxInterlock && radioKnown && tx)
            {
                pendingAuto = index;
                deferred = true;
            }
        }
        if (deferred)
        {
            Event("banda " + b + ": " + s.Names[index] + " in attesa della fine del TX");
            return;
        }
        Select(index, "auto " + b);
    }

    // ---------- MQTT ----------

    // Chiamato sul thread del client MQTT.
    private void OnMqttMessage(string topic, byte[] payload, object sender)
    {
        string text = Encoding.UTF8.GetString(payload).Trim();
        if (topic == s.TopicSelect)
        {
            int n;
            if (!int.TryParse(text, out n) || n < 0 || n > AntennaCount)
            {
                Event("comando ignorato: " + topic + " = '" + text + "' (atteso 0 = tutte a massa, 1-" + AntennaCount + ")");
                return;
            }
            if (n == 0) GroundAll("MQTT");
            else Select(n - 1, "MQTT");
        }
        else if (topic == s.TopicAuto)
        {
            string v = text.ToLowerInvariant();
            if (v == "toggle") SetAuto(!Snapshot().AutoEnabled, "MQTT");
            else if (v == "1" || v == "on" || v == "true") SetAuto(true, "MQTT");
            else if (v == "0" || v == "off" || v == "false") SetAuto(false, "MQTT");
            else Event("comando ignorato: " + topic + " = '" + text + "' (atteso on/off/toggle)");
        }
        else if (topic == s.TopicRadioState)
        {
            OnRadioState(text, sender);
        }
    }

    private static readonly Regex TxRe = new Regex("\"tx\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
    private static readonly Regex ConnRe = new Regex("\"connected\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
    private static readonly Regex FreqRe = new Regex("\"freq\"\\s*:\\s*\"?([0-9]+(?:\\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)");

    private void OnRadioState(string json, object sender)
    {
        Match mTx = TxRe.Match(json), mConn = ConnRe.Match(json), mFreq = FreqRe.Match(json);
        bool bandChanged = false, txEnded = false, txChanged = false, disconnected = false;
        string newBand = null;
        int pending = -1;
        lock (stateSync)
        {
            radioSender = sender;
            if (mConn.Success && mConn.Groups[1].Value.ToLowerInvariant() == "false")
            {
                disconnected = radioKnown;
                radioKnown = false;
                tx = false;
                freqMHz = -1;
                band = null;
            }
            else
            {
                if (mTx.Success)
                {
                    bool newTx = mTx.Groups[1].Value.ToLowerInvariant() == "true";
                    txChanged = !radioKnown || newTx != tx;
                    txEnded = tx && !newTx;
                    tx = newTx;
                    radioKnown = true;
                }
                double f;
                if (mFreq.Success && double.TryParse(mFreq.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                {
                    freqMHz = Bands.ToMHz(f);
                    newBand = Bands.Find(freqMHz);
                    if (newBand != band)
                    {
                        band = newBand;
                        bandChanged = true;
                    }
                }
            }
            if (txEnded && pendingAuto >= 0) { pending = pendingAuto; pendingAuto = -1; }
        }
        if (disconnected) Event("radio disconnessa da AetherSDR: stato radio sconosciuto");
        if (txChanged) log("radio in " + (IsTxNow() ? "TX" : "RX"));
        if (bandChanged) log("banda: " + (newBand ?? "fuori banda") + " (" + FormatFreq() + ")");
        RaiseChanged();

        if (pending >= 0) Select(pending, "auto, fine TX");
        else if (bandChanged && newBand != null && Snapshot().AutoEnabled) ApplyBand(newBand);
    }

    private bool IsTxNow()
    {
        lock (stateSync) return tx;
    }

    private string FormatFreq()
    {
        lock (stateSync)
            return freqMHz < 0 ? "?" : freqMHz.ToString("0.000", CultureInfo.InvariantCulture) + " MHz";
    }

    private void OnClientDisconnected(object sender)
    {
        bool lost;
        lock (stateSync)
        {
            lost = sender == radioSender && radioKnown;
            if (sender == radioSender)
            {
                radioSender = null;
                radioKnown = false;
                tx = false;
                pendingAuto = -1;
            }
        }
        if (lost)
        {
            Event("AetherSDR disconnesso dal broker: stato radio sconosciuto");
            RaiseChanged();
        }
    }

    private void PublishSelected(string text)
    {
        if (broker == null) return;
        lock (publishSync)
        {
            if (text == lastPublished) return;
            lastPublished = text;
            broker.Publish(s.TopicSelected, Encoding.UTF8.GetBytes(text), true);
        }
    }

    // Messaggio temporaneo su ant/selected (es. "Hexbeam - bloccato in TX"); alla lettura
    // successiva dei relè torna il nome dell'antenna.
    private void PublishNotice(string notice)
    {
        PublishSelected(DescribeSelected() + " - " + notice);
        lock (publishSync) lastPublished = null;
    }

    private void PublishAutoState()
    {
        if (broker == null) return;
        bool on;
        lock (stateSync) on = autoEnabled;
        broker.Publish(s.TopicAutoState, Encoding.UTF8.GetBytes(on ? "on" : "off"), true);
    }

    // ---------- Utilità ----------

    private void Event(string text)
    {
        lock (stateSync) lastEvent = text;
        log(text);
        RaiseChanged();
    }

    private void RaiseChanged()
    {
        Action h = Changed;
        if (h != null) { try { h(); } catch { } }
    }

    private static string Join(int[] values)
    {
        string[] t = new string[values.Length];
        for (int i = 0; i < values.Length; i++) t[i] = values[i].ToString();
        return string.Join(",", t);
    }
}
