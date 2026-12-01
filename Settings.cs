// Impostazioni condivise da AntennaSwitch (finestra) e AntennaServer (Raspberry).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public class Settings
{
    // Scheda Dingtian
    public string Host = "192.168.88.100";
    public string User = "admin";
    public string Pass = "admin";
    public int PollMs = 2000;
    public string[] Names = { "Antenna 1", "Antenna 2", "Antenna 3", "Antenna 4", "Antenna 5", "Antenna 6" };

    // Broker MQTT
    public bool MqttEnabled = true;
    public string MqttListen = "127.0.0.1";
    public int MqttPort = 1883;
    public string MqttUser = "";
    public string MqttPass = "";
    public string TopicSelect = "ant/select";
    public string TopicSelected = "ant/selected";
    public string TopicOnline = "ant/online";

    // Stato radio (AetherSDR: aethersdr/radio/state) e automatismi
    public string TopicRadioState = "aethersdr/radio/state";
    public bool TxInterlock = true;
    public bool AutoBand = false;
    public string TopicAuto = "ant/auto";
    public string TopicAutoState = "ant/auto/state";
    /// <summary>banda -> antenna (1-6), 0 = nessun cambio automatico per quella banda.</summary>
    public Dictionary<string, int> BandMap = new Dictionary<string, int>();

    public Settings()
    {
        foreach (Band b in Bands.All) BandMap[b.Name] = 0;
    }

    private static List<string> ExpectedKeys()
    {
        List<string> k = new List<string> {
            "host", "user", "pass", "poll_ms", "ant1", "ant2", "ant3", "ant4", "ant5", "ant6",
            "mqtt_enabled", "mqtt_listen", "mqtt_port", "mqtt_user", "mqtt_pass", "topic_select", "topic_selected", "topic_online",
            "topic_radio_state", "tx_interlock", "auto_band", "topic_auto", "topic_auto_state" };
        foreach (Band b in Bands.All) k.Add("band_" + b.Name.ToLowerInvariant());
        return k;
    }

    private static bool ParseBool(string v)
    {
        v = v.ToLowerInvariant();
        return v == "1" || v == "true" || v == "on" || v == "si" || v == "sì";
    }

    public static Settings Load(string path)
    {
        Settings s = new Settings();
        if (!File.Exists(path))
        {
            s.Save(path);
            return s;
        }
        HashSet<string> seen = new HashSet<string>();
        foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string k = line.Substring(0, eq).Trim().ToLowerInvariant();
            string v = line.Substring(eq + 1).Trim();
            seen.Add(k);
            int n;
            if (k == "host") s.Host = v;
            else if (k == "user") s.User = v;
            else if (k == "pass") s.Pass = v;
            else if (k == "poll_ms") { if (int.TryParse(v, out n) && n >= 500) s.PollMs = n; }
            else if (k == "mqtt_enabled") s.MqttEnabled = ParseBool(v);
            else if (k == "mqtt_listen") s.MqttListen = v;
            else if (k == "mqtt_port") { if (int.TryParse(v, out n) && n > 0 && n < 65536) s.MqttPort = n; }
            else if (k == "mqtt_user") s.MqttUser = v;
            else if (k == "mqtt_pass") s.MqttPass = v;
            else if (k == "topic_select") { if (v.Length > 0) s.TopicSelect = v; }
            else if (k == "topic_selected") { if (v.Length > 0) s.TopicSelected = v; }
            else if (k == "topic_online") { if (v.Length > 0) s.TopicOnline = v; }
            else if (k == "topic_radio_state") { if (v.Length > 0) s.TopicRadioState = v; }
            else if (k == "tx_interlock") s.TxInterlock = ParseBool(v);
            else if (k == "auto_band") s.AutoBand = ParseBool(v);
            else if (k == "topic_auto") { if (v.Length > 0) s.TopicAuto = v; }
            else if (k == "topic_auto_state") { if (v.Length > 0) s.TopicAutoState = v; }
            else if (k.StartsWith("band_"))
            {
                foreach (Band b in Bands.All)
                {
                    if (k == "band_" + b.Name.ToLowerInvariant())
                        s.BandMap[b.Name] = (int.TryParse(v, out n) && n >= 1 && n <= 6) ? n : 0;
                }
            }
            else if (k.StartsWith("ant"))
            {
                if (int.TryParse(k.Substring(3), out n) && n >= 1 && n <= 6 && v.Length > 0) s.Names[n - 1] = v;
            }
        }
        // Aggiunge al file le chiavi nuove mancanti, mantenendo i valori esistenti.
        foreach (string k in ExpectedKeys())
        {
            if (!seen.Contains(k)) { s.Save(path); break; }
        }
        return s;
    }

    public void Save(string path)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("# Configurazione commutatore antenne");
        sb.AppendLine("# Scheda Dingtian");
        sb.AppendLine("host=" + Host);
        sb.AppendLine("user=" + User);
        sb.AppendLine("pass=" + Pass);
        sb.AppendLine("poll_ms=" + PollMs);
        sb.AppendLine("# Nomi delle antenne");
        for (int i = 0; i < 6; i++) sb.AppendLine("ant" + (i + 1) + "=" + Names[i]);
        sb.AppendLine("# Broker MQTT interno (per AetherSDR). mqtt_listen=0.0.0.0 per accettare altri PC della rete");
        sb.AppendLine("mqtt_enabled=" + (MqttEnabled ? "1" : "0"));
        sb.AppendLine("mqtt_listen=" + MqttListen);
        sb.AppendLine("mqtt_port=" + MqttPort);
        sb.AppendLine("mqtt_user=" + MqttUser);
        sb.AppendLine("mqtt_pass=" + MqttPass);
        sb.AppendLine("topic_select=" + TopicSelect);
        sb.AppendLine("topic_selected=" + TopicSelected);
        sb.AppendLine("# Disponibilita' (retained): online / scheda non raggiungibile / offline");
        sb.AppendLine("topic_online=" + TopicOnline);
        sb.AppendLine("# Stato radio pubblicato da AetherSDR (abilitarlo in Settings > MQTT > Internal AetherSDR Topics)");
        sb.AppendLine("topic_radio_state=" + TopicRadioState);
        sb.AppendLine("# 1 = rifiuta il cambio antenna mentre la radio e' in TX");
        sb.AppendLine("tx_interlock=" + (TxInterlock ? "1" : "0"));
        sb.AppendLine("# Cambio automatico per banda: 1 = attivo all'avvio (si attiva/disattiva anche da MQTT o dalla finestra)");
        sb.AppendLine("auto_band=" + (AutoBand ? "1" : "0"));
        sb.AppendLine("topic_auto=" + TopicAuto);
        sb.AppendLine("topic_auto_state=" + TopicAutoState);
        sb.AppendLine("# Antenna (1-6) per ogni banda; 0 = nessun cambio automatico su quella banda");
        foreach (Band b in Bands.All)
            sb.AppendLine("band_" + b.Name.ToLowerInvariant() + "=" + BandMap[b.Name]);
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }
}
