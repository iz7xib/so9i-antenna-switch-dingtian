// Finestra principale (Windows) del commutatore antenne.
// La logica (blocco in TX, cambio automatico per banda, MQTT) è in AntennaController.
using System;
using System.Diagnostics;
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
    private readonly string iniPath;
    private readonly Settings settings;
    private readonly AntennaController controller;

    private readonly AntennaTile[] tiles = new AntennaTile[AntennaCount];
    private readonly AntennaTile groundTile = new AntennaTile();
    private readonly StatusChip chipBoard = new StatusChip();
    private readonly StatusChip chipMqtt = new StatusChip();
    private readonly StatusChip chipRadio = new StatusChip();
    private readonly ToggleSwitch autoSwitch = new ToggleSwitch();
    private readonly Label autoLabel = new Label();
    private readonly Label status = new Label();
    private readonly Label eventLine = new Label();
    private readonly ToolTip tips = new ToolTip();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private int polling;          // 1 = lettura in corso
    private int clicking;         // 1 = comando dalla finestra in corso
    private bool updatingUi;
    private bool restarting;

    private MqttBroker broker;
    private bool mqttRunning;
    private string mqttError;
    private string mqttEndpoint = "";
    private int mqttClients;
    private string mqttLast = "";

    public MainForm(string iniPath, Settings settings)
    {
        this.iniPath = iniPath;
        this.settings = settings;
        controller = new AntennaController(settings, new DingtianBoard(settings.Host, settings.User, settings.Pass), WriteLog);
        controller.Changed += delegate { UiInvoke(RefreshUi); };

        Text = "Commutatore antenne SO9I 6×1";
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = Theme.Normal;
        ClientSize = new Size(460, 700);
        MinimumSize = new Size(420, 640);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;

        // ---- intestazione ----
        Panel header = new Panel();
        header.Dock = DockStyle.Top;
        header.Size = new Size(ClientSize.Width, 66); // larghezza reale: i controlli ancorati a destra restano visibili
        header.Padding = new Padding(16, 12, 12, 0);
        Label title = new Label();
        title.Text = "Commutatore antenne";
        title.Font = Theme.Title;
        title.ForeColor = Theme.Text;
        title.AutoSize = true;
        title.Location = new Point(16, 10);
        Label sub = new Label();
        sub.Text = "SO9I 6×1  ·  Dingtian " + settings.Host;
        sub.Font = Theme.Subtitle;
        sub.ForeColor = Theme.TextDim;
        sub.AutoSize = true;
        sub.Location = new Point(18, 40);
        Button gear = Theme.FlatButton("⚙  Impostazioni", Theme.Panel);
        gear.Font = new Font("Segoe UI Semibold", 9.5f);
        gear.Size = new Size(128, 34);
        gear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        gear.Location = new Point(ClientSize.Width - 144, 16);
        gear.Click += delegate { OpenSettings(); };
        tips.SetToolTip(gear, "Impostazioni (F2)");

        // Altri modi per aprire le impostazioni: F2 e menu del tasto destro.
        KeyPreview = true;
        KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.F2) { e.Handled = true; OpenSettings(); } };
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("Impostazioni...   (F2)", null, delegate { OpenSettings(); });
        menu.Items.Add("Apri il file di log", null, delegate { try { Process.Start(logPath); } catch { } });
        ContextMenuStrip = menu;
        header.ContextMenuStrip = menu;
        header.Controls.Add(title);
        header.Controls.Add(sub);
        header.Controls.Add(gear);

        // ---- indicatori ----
        FlowLayoutPanel chips = new FlowLayoutPanel();
        chips.Dock = DockStyle.Top;
        chips.Height = 40;
        chips.Padding = new Padding(16, 4, 12, 0);
        chips.WrapContents = false;
        chipBoard.Text = "Scheda: ...";
        chipMqtt.Text = "MQTT: ...";
        chipRadio.Text = "Radio: —";
        chips.Controls.Add(chipBoard);
        chips.Controls.Add(chipMqtt);
        chips.Controls.Add(chipRadio);

        // ---- antenne ----
        TableLayoutPanel grid = new TableLayoutPanel();
        grid.Dock = DockStyle.Fill;
        grid.ColumnCount = 1;
        grid.RowCount = AntennaCount + 1;
        grid.Padding = new Padding(16, 6, 16, 4);
        for (int i = 0; i < AntennaCount; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / AntennaCount));
            AntennaTile t = new AntennaTile();
            t.Dock = DockStyle.Fill;
            t.Badge = (i + 1).ToString();
            t.Text = settings.Names[i];
            t.Subtitle = BandsLabel(i + 1);
            t.Tag = i;
            t.Click += OnAntennaClick;
            tiles[i] = t;
            grid.Controls.Add(t, 0, i);
        }
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        groundTile.Dock = DockStyle.Fill;
        groundTile.Badge = "0";
        groundTile.Text = "Tutte a massa";
        groundTile.Subtitle = "nessuna antenna collegata";
        groundTile.ActiveColor = Theme.BlueDark;
        groundTile.ActiveAccent = Theme.Blue;
        groundTile.ActiveLabel = "ATTIVO";
        groundTile.Click += OnGroundClick;
        grid.Controls.Add(groundTile, 0, AntennaCount);

        // ---- parte bassa ----
        Panel bottom = new Panel();
        bottom.Dock = DockStyle.Bottom;
        bottom.Size = new Size(ClientSize.Width, 108);
        bottom.Padding = new Padding(16, 0, 16, 8);
        autoSwitch.Location = new Point(16, 10);
        autoSwitch.CheckedChanged += delegate
        {
            if (updatingUi) return;
            bool on = autoSwitch.Checked;
            ThreadPool.QueueUserWorkItem(delegate { controller.SetAuto(on, "finestra"); });
        };
        autoLabel.Text = "Cambio automatico per banda";
        autoLabel.ForeColor = Theme.Text;
        autoLabel.AutoSize = true;
        autoLabel.Location = new Point(68, 12);
        status.Font = Theme.Bold;
        status.Location = new Point(16, 44);
        status.Size = new Size(ClientSize.Width - 32, 24);
        status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        status.AutoEllipsis = true;
        status.Text = "Connessione...";
        eventLine.Font = Theme.Small;
        eventLine.ForeColor = Theme.TextDim;
        eventLine.Location = new Point(16, 70);
        eventLine.Size = new Size(ClientSize.Width - 32, 32);
        eventLine.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        eventLine.AutoEllipsis = true;
        bottom.Controls.Add(autoSwitch);
        bottom.Controls.Add(autoLabel);
        bottom.Controls.Add(status);
        bottom.Controls.Add(eventLine);

        // ordine di aggiunta: l'ultimo aggiunto si aggancia per primo al bordo
        Controls.Add(grid);
        Controls.Add(bottom);
        Controls.Add(chips);
        Controls.Add(header);

        timer.Interval = settings.PollMs;
        timer.Tick += delegate { PollStatus(); };
        Shown += delegate { StartMqtt(); RefreshUi(); PollStatus(); timer.Start(); };
        FormClosed += delegate { StopMqtt(); };
    }

    // Bande associate all'antenna (es. "20m · 15m") per il sottotitolo del riquadro.
    private string BandsLabel(int antenna)
    {
        StringBuilder sb = new StringBuilder();
        foreach (Band b in Bands.All)
        {
            int a;
            if (settings.BandMap.TryGetValue(b.Name, out a) && a == antenna)
                sb.Append(sb.Length == 0 ? "" : " · ").Append(b.Name);
        }
        return sb.Length == 0 ? "relè " + antenna : "relè " + antenna + "  ·  " + sb;
    }

    // ---------- impostazioni ----------

    private void OpenSettings()
    {
        using (SettingsForm f = new SettingsForm(iniPath, settings))
        {
            if (f.ShowDialog(this) != DialogResult.OK) return;
        }
        RestartApp();
    }

    // Riavvio con i nuovi valori: prima si libera la porta MQTT, poi si avvia la nuova istanza.
    private void RestartApp()
    {
        restarting = true;
        timer.Stop();
        StopMqtt();
        try { Process.Start(Application.ExecutablePath); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Riavvio non riuscito: " + ex.Message + "\nRiapri il programma a mano.", "Impostazioni");
        }
        Close();
    }

    // ---------- MQTT ----------

    private void StartMqtt()
    {
        if (!settings.MqttEnabled) { RefreshUi(); return; }
        IPAddress ip;
        if (!IPAddress.TryParse(settings.MqttListen, out ip)) ip = IPAddress.Loopback;
        broker = new MqttBroker();
        broker.User = settings.MqttUser;
        broker.Pass = settings.MqttPass;
        broker.ClientsChanged += delegate(int n) { UiInvoke(delegate { mqttClients = n; RefreshUi(); }); };
        broker.Log += delegate(string line)
        {
            WriteLog(line);
            UiInvoke(delegate { mqttLast = line; });
        };
        controller.AttachBroker(broker);
        // Dopo un riavvio la porta può restare occupata per un attimo: qualche tentativo.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                mqttEndpoint = broker.Start(ip, settings.MqttPort);
                mqttRunning = true;
                mqttError = null;
                break;
            }
            catch (SocketException ex)
            {
                if (attempt < 10) { Thread.Sleep(300); continue; }
                mqttError = "porta " + settings.MqttPort + " occupata? (es. Mosquitto) - " + ex.Message;
                WriteLog("MQTT non avviato su " + ip + ":" + settings.MqttPort + ": " + mqttError);
                broker = null;
                break;
            }
        }
        RefreshUi();
    }

    private void StopMqtt()
    {
        if (broker == null) return;
        controller.PublishOffline();
        Thread.Sleep(200);
        broker.Stop();
        broker = null;
        mqttRunning = false;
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
        if (IsDisposed || !IsHandleCreated || restarting) return;
        try { BeginInvoke(action); }
        catch (InvalidOperationException) { } // finestra in chiusura
    }

    // ---------- Comandi ----------

    private void BeginCommand(string text)
    {
        foreach (AntennaTile t in tiles) t.Enabled = false;
        groundTile.Enabled = false;
        ShowStatus(text, Theme.Text);
    }

    private void OnAntennaClick(object sender, EventArgs e)
    {
        int index = (int)((Control)sender).Tag;
        if (Interlocked.CompareExchange(ref clicking, 1, 0) != 0) return;
        BeginCommand("Commutazione su " + settings.Names[index] + "...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = controller.Select(index, "finestra");
            UiInvoke(delegate
            {
                clicking = 0;
                RefreshUi();
                if (error != null) ShowStatus("Errore: " + error, Theme.Red);
            });
        });
    }

    private void OnGroundClick(object sender, EventArgs e)
    {
        if (Interlocked.CompareExchange(ref clicking, 1, 0) != 0) return;
        BeginCommand("Tutte le antenne a massa...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = controller.GroundAll("finestra");
            UiInvoke(delegate
            {
                clicking = 0;
                RefreshUi();
                if (error != null) ShowStatus("Errore: " + error, Theme.Red);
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
        bool boardOk = snap.BoardError == null && snap.Relays != null;
        int active = controller.ActiveIndex();
        bool canClick = clicking == 0 && !blocked && boardOk;

        for (int i = 0; i < AntennaCount; i++)
        {
            bool on = boardOk && i < snap.Relays.Length && snap.Relays[i] == 1;
            tiles[i].State = on ? TileState.Active : (snap.PendingAuto == i ? TileState.Pending : TileState.Normal);
            tiles[i].Enabled = canClick;
        }
        groundTile.State = boardOk && active == -1 ? TileState.Active : TileState.Normal;
        groundTile.Enabled = canClick;

        // indicatori
        if (snap.BoardError != null) { chipBoard.Text = "Scheda: non raggiungibile"; chipBoard.Dot = Theme.Red; }
        else if (snap.Relays == null) { chipBoard.Text = "Scheda: connessione..."; chipBoard.Dot = Theme.Amber; }
        else { chipBoard.Text = "Scheda: online"; chipBoard.Dot = Theme.Green; }
        tips.SetToolTip(chipBoard, settings.Host + (snap.BoardError != null ? "\n" + snap.BoardError : ""));

        if (!settings.MqttEnabled) { chipMqtt.Text = "MQTT: spento"; chipMqtt.Dot = Theme.Gray; }
        else if (mqttError != null) { chipMqtt.Text = "MQTT: errore"; chipMqtt.Dot = Theme.Red; }
        else if (!mqttRunning) { chipMqtt.Text = "MQTT: avvio..."; chipMqtt.Dot = Theme.Amber; }
        else { chipMqtt.Text = "MQTT: " + mqttClients + (mqttClients == 1 ? " client" : " client"); chipMqtt.Dot = mqttClients > 0 ? Theme.Green : Theme.Amber; }
        tips.SetToolTip(chipMqtt, mqttError ?? (mqttRunning ? "In ascolto su " + mqttEndpoint : ""));

        if (!settings.MqttEnabled || !snap.RadioKnown)
        {
            chipRadio.Text = "Radio: —";
            chipRadio.Dot = Theme.Gray;
            tips.SetToolTip(chipRadio, "Stato radio non ricevuto: in AetherSDR abilita il topic " + settings.TopicRadioState);
        }
        else
        {
            string f = snap.FreqMHz < 0 ? "" : " " + snap.FreqMHz.ToString("0.000", CultureInfo.InvariantCulture);
            chipRadio.Text = (snap.Tx ? "TX" : "RX") + f + (snap.Band != null ? "  " + snap.Band : "");
            chipRadio.Dot = snap.Tx ? Theme.Red : Theme.Green;
            tips.SetToolTip(chipRadio, snap.Tx && blocked ? "In trasmissione: cambi d'antenna bloccati" : "Stato radio da AetherSDR");
        }

        // stato principale
        if (snap.BoardError != null)
            ShowStatus("Scheda non raggiungibile", Theme.Red);
        else if (snap.Relays == null)
            ShowStatus("Connessione alla scheda...", Theme.TextDim);
        else if (blocked)
            ShowStatus("In trasmissione: cambio antenna bloccato", Theme.Red);
        else if (active == -2)
            ShowStatus("ATTENZIONE: " + controller.DescribeSelected(), Theme.Red);
        else if (active == -1)
            ShowStatus("Nessuna antenna: tutte a massa", Theme.Blue);
        else
            ShowStatus("Antenna attiva: " + settings.Names[active] +
                       (snap.PendingAuto >= 0 ? "   (dopo il TX: " + settings.Names[snap.PendingAuto] + ")" : ""),
                       Theme.Green);

        // Ultimo evento utile (cambi, blocchi, errori); i dettagli del broker restano nel log.
        string ev = snap.LastEvent;
        if (mqttError != null) ev = "MQTT non avviato: " + mqttError;
        else if (string.IsNullOrEmpty(ev) && mqttRunning) ev = "MQTT in ascolto su " + mqttEndpoint;
        eventLine.Text = ev ?? "";
        tips.SetToolTip(eventLine, string.IsNullOrEmpty(mqttLast) ? "" : "Ultimo messaggio MQTT: " + mqttLast);

        updatingUi = true;
        autoSwitch.Checked = snap.AutoEnabled;
        autoSwitch.Enabled = settings.MqttEnabled;
        autoLabel.ForeColor = settings.MqttEnabled ? Theme.Text : Theme.TextDim;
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
        Application.SetCompatibleTextRenderingDefault(false);
        string ini = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "AntennaSwitch.ini");
        Settings s;
        try { s = Settings.Load(ini); }
        catch (Exception ex)
        {
            MessageBox.Show("Errore nel file " + ini + ":\n" + ex.Message, "Commutatore antenne");
            return;
        }
        Application.Run(new MainForm(ini, s));
    }
}
