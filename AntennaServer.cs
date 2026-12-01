// Server senza interfaccia (es. Raspberry Pi con Mono): broker MQTT + comando scheda Dingtian.
// Uso:  mono AntennaServer.exe [percorso/antenna-server.ini]
// MQTT: <topic_select> = 1..6 seleziona l'antenna, 0 = tutte a massa; <topic_selected> (retained) riporta l'antenna attiva;
//       <topic_online> (retained) = online / scheda non raggiungibile / offline;
//       <topic_auto> = on/off/toggle attiva il cambio automatico per banda; <topic_auto_state> ne riporta lo stato;
//       <topic_radio_state> (AetherSDR) fornisce TX e frequenza per il blocco in TX e l'automatismo.
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

public static class AntennaServer
{
    private static readonly ManualResetEvent stop = new ManualResetEvent(false);
    private static readonly object logSync = new object();

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); } catch { }
        string ini = args.Length > 0
            ? args[0]
            : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "antenna-server.ini");

        Settings settings;
        try
        {
            if (!File.Exists(ini))
            {
                // Sul server il broker deve essere raggiungibile dalla rete.
                Settings defaults = new Settings();
                defaults.MqttListen = "0.0.0.0";
                defaults.Save(ini);
                Log("creato file di configurazione " + ini + ": controllalo e riavvia");
            }
            settings = Settings.Load(ini);
        }
        catch (Exception ex)
        {
            Log("errore nel file " + ini + ": " + ex.Message);
            return 2;
        }

        if (settings.MqttListen == "0.0.0.0" && string.IsNullOrEmpty(settings.MqttUser))
            Log("ATTENZIONE: broker aperto alla rete senza utente/password (mqtt_user/mqtt_pass)");

        DingtianBoard board = new DingtianBoard(settings.Host, settings.User, settings.Pass);
        AntennaController controller = new AntennaController(settings, board, Log);

        IPAddress ip;
        if (!IPAddress.TryParse(settings.MqttListen, out ip)) ip = IPAddress.Any;
        MqttBroker broker = new MqttBroker();
        broker.User = settings.MqttUser;
        broker.Pass = settings.MqttPass;
        broker.Log += Log;
        controller.AttachBroker(broker);
        try
        {
            broker.Start(ip, settings.MqttPort);
        }
        catch (SocketException ex)
        {
            Log("impossibile avviare il broker su " + ip + ":" + settings.MqttPort +
                " (porta occupata? es. mosquitto attivo) - " + ex.Message);
            return 1;
        }

        Log("scheda Dingtian: " + settings.Host + " | comando: " + settings.TopicSelect +
            " | stato: " + settings.TopicSelected + " | radio: " + settings.TopicRadioState);
        Log("blocco in TX: " + (settings.TxInterlock ? "attivo" : "disattivato") +
            " | cambio automatico per banda: " + (settings.AutoBand ? "attivo" : "disattivato") + " (" + settings.TopicAuto + ")");

        Console.CancelKeyPress += delegate(object s, ConsoleCancelEventArgs e) { e.Cancel = true; stop.Set(); };
        AppDomain.CurrentDomain.ProcessExit += delegate { stop.Set(); };

        while (!stop.WaitOne(0))
        {
            controller.Poll();
            stop.WaitOne(settings.PollMs);
        }
        controller.PublishOffline();
        Thread.Sleep(200);
        broker.Stop();
        Log("arresto");
        return 0;
    }

    // Scrive su stdout: con systemd finisce nel journal (journalctl -u antenna-server).
    private static void Log(string line)
    {
        lock (logSync)
        {
            Console.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line);
        }
    }
}
