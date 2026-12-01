// Finestra principale (Windows) del commutatore antenne.
// La logica (blocco in TX, cambio automatico per banda, MQTT) è in AntennaController.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public class MainForm : Form
{
    private const int AntennaCount = AntennaController.AntennaCount;
    private readonly Settings settings;
    private readonly AntennaController controller;
    private readonly Button[] buttons = new Button[AntennaCount];
    private readonly Button groundButton = new Button();
    private readonly Label status = new Label();
    private readonly Label radioStatus = new Label();
    private readonly CheckBox autoBand = new CheckBox();
    private readonly Label mqttStatus = new Label();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private int polling;          // 1 = lettura in corso
    private int clicking;         // 1 = comando dalla finestra in corso
    private bool updatingUi;

    private MqttBroker broker;
    private bool mqttRunning;
    private string mqttEndpoint = "";
    private int mqttClients;
    private string mqttLast = "";

    public MainForm(Settings settings)
    {
        this.settings = settings;
        controller = new AntennaController(settings, new DingtianBoard(settings.Host, settings.User, settings.Pass), WriteLog);
        controller.Changed += delegate { UiInvoke(RefreshUi); };

        Text = "Commutatore antenne - " + settings.Host;
        Font = new Font("Segoe UI", 11f);
        ClientSize = new Size(400, 580);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        TableLayoutPanel grid = new TableLayoutPanel();
        grid.Dock = DockStyle.Fill;
        grid.ColumnCount = 1;
        grid.RowCount = AntennaCount;
        grid.Padding = new Padding(10);
        for (int i = 0; i < AntennaCount; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / AntennaCount));
            Button b = new Button();
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(4);
            b.Text = (i + 1) + "  -  " + settings.Names[i] + BandsLabel(i + 1);
            b.Tag = i;
            b.UseVisualStyleBackColor = false;
            b.BackColor = SystemColors.Control;
            b.Click += OnAntennaClick;
            buttons[i] = b;
            grid.Controls.Add(b, 0, i);
        }

        groundButton.Dock = DockStyle.Bottom;
        groundButton.Height = 36;
        groundButton.Text = "Tutte a massa (nessuna antenna)";
        groundButton.Font = new Font("Segoe UI", 9.5f);
        groundButton.UseVisualStyleBackColor = false;
        groundButton.BackColor = SystemColors.Control;
        groundButton.Click += OnGroundClick;

        status.Dock = DockStyle.Bottom;
        status.Height = 40;
        status.TextAlign = ContentAlignment.MiddleCenter;
        status.Font = new Font("Segoe UI", 9.5f);
        status.Text = "Connessione...";

        radioStatus.Dock = DockStyle.Bottom;
        radioStatus.Height = 26;
        radioStatus.TextAlign = ContentAlignment.MiddleCenter;
        radioStatus.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        radioStatus.AutoEllipsis = true;

        autoBand.Dock = DockStyle.Bottom;
        autoBand.Height = 28;
        autoBand.Padding = new Padding(14, 0, 0, 0);
        autoBand.Font = new Font("Segoe UI", 9.5f);
        autoBand.Text = "Cambio automatico per banda";
        autoBand.CheckedChanged += delegate
        {
            if (updatingUi) return;
            bool on = autoBand.Checked;
            ThreadPool.QueueUserWorkItem(delegate { controller.SetAuto(on, "finestra"); });
        };

        mqttStatus.Dock = DockStyle.Bottom;
        mqttStatus.Height = 30;
        mqttStatus.TextAlign = ContentAlignment.MiddleCenter;
        mqttStatus.Font = new Font("Segoe UI", 8.5f);
        mqttStatus.ForeColor = Color.DimGray;
        mqttStatus.AutoEllipsis = true;

        Controls.Add(grid);
        Controls.Add(groundButton);
        Controls.Add(status);
        Controls.Add(radioStatus);
        Controls.Add(autoBand);
        Controls.Add(mqttStatus);

        timer.Interval = settings.PollMs;
        timer.Tick += delegate { PollStatus(); };
        Shown += delegate { StartMqtt(); RefreshUi(); PollStatus(); timer.Start(); };
        FormClosed += delegate
        {
            if (broker == null) return;
            controller.PublishOffline();
            Thread.Sleep(200);
            broker.Stop();
        };
    }

    // Bande associate all'antenna (es. " [20m 15m]") per ricordarle sul pulsante.
    private string BandsLabel(int antenna)
    {
        StringBuilder sb = new StringBuilder();
        foreach (Band b in Bands.All)
        {
            int a;
            if (settings.BandMap.TryGetValue(b.Name, out a) && a == antenna)
                sb.Append(sb.Length == 0 ? "" : " ").Append(b.Name);
        }
        return sb.Length == 0 ? "" : "   [" + sb + "]";
    }

    // ---------- MQTT ----------

    private void StartMqtt()
    {
        if (!settings.MqttEnabled)
        {
            mqttStatus.Text = "MQTT disattivato (stato radio e comandi MQTT non disponibili)";
            return;
        }
        IPAddress ip;
        if (!IPAddress.TryParse(settings.MqttListen, out ip)) ip = IPAddress.Loopback;
        broker = new MqttBroker();
        broker.User = settings.MqttUser;
        broker.Pass = settings.MqttPass;
        broker.ClientsChanged += delegate(int n) { UiInvoke(delegate { mqttClients = n; UpdateMqttLabel(); }); };
        broker.Log += delegate(string line)
        {
            WriteLog(line);
            UiInvoke(delegate { mqttLast = line; UpdateMqttLabel(); });
        };
        controller.AttachBroker(broker);
        try
        {
            mqttEndpoint = broker.Start(ip, settings.MqttPort);
            mqttRunning = true;
            UpdateMqttLabel();
        }
        catch (SocketException ex)
        {
            broker = null;
            string msg = "MQTT non avviato su " + ip + ":" + settings.MqttPort +
                         " (porta occupata? es. Mosquitto attivo) - " + ex.Message;
            WriteLog(msg);
            mqttStatus.ForeColor = Color.DarkRed;
            mqttStatus.Text = msg;
        }
    }

    private void UpdateMqttLabel()
    {
        if (!mqttRunning) return;
        string t = "MQTT " + mqttEndpoint + "  |  client: " + mqttClients;
        if (mqttLast.Length > 0) t += "  |  " + mqttLast;
        mqttStatus.Text = t;
    }

    private static readonly object logSync = new object();
    private static readonly string logPath =
        Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "AntennaSwitch.log");

    /// <summary>Aggiunge una riga a AntennaSwitch.log (accanto all'exe). Thread-safe.</summary>
    public static void WriteLog(string line)
    {
        lock (logSync)
        {
            try
            {
                FileInfo fi = new FileInfo(logPath);
                if (fi.Exists && fi.Length > 1024 * 1024) File.Delete(logPath); // max ~1 MB
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    private void UiInvoke(MethodInvoker action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); }
        catch (InvalidOperationException) { } // finestra in chiusura
    }

    // ---------- Comandi ----------

    private void OnAntennaClick(object sender, EventArgs e)
    {
        int index = (int)((Button)sender).Tag;
        if (Interlocked.CompareExchange(ref clicking, 1, 0) != 0) return;
        foreach (Button b in buttons) b.Enabled = false;
        ShowStatus("Commutazione su " + settings.Names[index] + "...", SystemColors.ControlText);
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = controller.Select(index, "finestra");
            UiInvoke(delegate
            {
                clicking = 0;
                RefreshUi();
                if (error != null) ShowStatus("Errore: " + error, Color.DarkRed);
            });
        });
    }

    private void OnGroundClick(object sender, EventArgs e)
    {
        if (Interlocked.CompareExchange(ref clicking, 1, 0) != 0) return;
        foreach (Button b in buttons) b.Enabled = false;
        groundButton.Enabled = false;
        ShowStatus("Tutte le antenne a massa...", SystemColors.ControlText);
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = controller.GroundAll("finestra");
            UiInvoke(delegate
            {
                clicking = 0;
                RefreshUi();
                if (error != null) ShowStatus("Errore: " + error, Color.DarkRed);
            });
        });
    }

    private void PollStatus()
    {
        if (Interlocked.CompareExchange(ref polling, 1, 0) != 0) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { controller.Poll(); }
            finally { polling = 0; }
        });
    }

    // ---------- Visualizzazione ----------

    private void RefreshUi()
    {
        ControllerSnapshot snap = controller.Snapshot();
        bool blocked = settings.TxInterlock && snap.RadioKnown && snap.Tx;

        int active = controller.ActiveIndex();
        for (int i = 0; i < AntennaCount; i++)
        {
            bool on = snap.BoardError == null && snap.Relays != null && i < snap.Relays.Length && snap.Relays[i] == 1;
            Color pending = snap.PendingAuto == i ? Color.Khaki : SystemColors.Control;
            buttons[i].BackColor = on ? Color.LimeGreen : pending;
            buttons[i].Font = new Font(Font, on ? FontStyle.Bold : FontStyle.Regular);
            buttons[i].Enabled = clicking == 0 && !blocked;
        }
        groundButton.Enabled = clicking == 0 && !blocked;
        groundButton.BackColor = (active == -1) ? Color.LightSkyBlue : SystemColors.Control;

        if (snap.BoardError != null)
            ShowStatus("Scheda non raggiungibile: " + snap.BoardError, Color.DarkRed);
        else if (snap.Relays == null)
            ShowStatus("Connessione...", SystemColors.ControlText);
        else if (active == -2)
            ShowStatus("ATTENZIONE: " + controller.DescribeSelected(), Color.Red);
        else if (active == -1)
            ShowStatus("Nessuna antenna: tutte a massa", Color.DarkOrange);
        else
            ShowStatus("Antenna attiva: " + settings.Names[active] +
                       (snap.PendingAuto >= 0 ? "   (dopo il TX: " + settings.Names[snap.PendingAuto] + ")" : ""),
                       Color.DarkGreen);

        if (!settings.MqttEnabled)
        {
            radioStatus.Text = "Radio: non disponibile (MQTT disattivato)";
            radioStatus.ForeColor = Color.DimGray;
        }
        else if (!snap.RadioKnown)
        {
            radioStatus.Text = "Radio: stato non ricevuto (attiva aethersdr/radio/state in AetherSDR)";
            radioStatus.ForeColor = Color.DimGray;
        }
        else
        {
            string f = snap.FreqMHz < 0 ? "frequenza ?" : snap.FreqMHz.ToString("0.000", CultureInfo.InvariantCulture) + " MHz";
            string b = snap.Band ?? "fuori banda";
            radioStatus.Text = "Radio: " + f + "  |  " + b + "  |  " + (snap.Tx ? "TX" + (blocked ? " - cambio bloccato" : "") : "RX");
            radioStatus.ForeColor = snap.Tx ? Color.Red : Color.DarkGreen;
        }

        updatingUi = true;
        autoBand.Checked = snap.AutoEnabled;
        autoBand.Enabled = settings.MqttEnabled;
        updatingUi = false;
    }

    private void ShowStatus(string text, Color color)
    {
        status.Text = text;
        status.ForeColor = color;
    }

    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        string ini = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "AntennaSwitch.ini");
        Settings s;
        try { s = Settings.Load(ini); }
        catch (Exception ex)
        {
            MessageBox.Show("Errore nel file " + ini + ":\n" + ex.Message, "Commutatore antenne");
            return;
        }
        Application.Run(new MainForm(s));
    }
}
