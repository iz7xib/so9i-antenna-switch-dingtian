// Finestra "Impostazioni": modifica il file .ini senza aprirlo a mano.
// Salvataggio = scrittura del .ini; la finestra principale poi si riavvia con i nuovi valori.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Threading;
using System.Windows.Forms;

public class SettingsForm : Form
{
    private readonly string iniPath;
    private readonly Settings s;

    private readonly Panel content = new Panel();
    private readonly List<Button> navButtons = new List<Button>();
    private readonly List<Panel> pages = new List<Panel>();

    // Scheda
    private readonly TextBox host = new TextBox(), user = new TextBox(), pass = new TextBox();
    private readonly ToggleSwitch showPass = new ToggleSwitch();
    private readonly NumericUpDown poll = new NumericUpDown();
    private readonly Label testResult = new Label();
    private Button testButton;
    // Antenne
    private readonly TextBox[] names = new TextBox[6];
    // Bande
    private readonly ToggleSwitch autoBand = new ToggleSwitch(), txInterlock = new ToggleSwitch();
    private readonly Dictionary<string, ComboBox> bandCombos = new Dictionary<string, ComboBox>();
    // MQTT
    private readonly ToggleSwitch mqttEnabled = new ToggleSwitch();
    private readonly ComboBox mqttListen = new ComboBox();
    private readonly NumericUpDown mqttPort = new NumericUpDown();
    private readonly TextBox mqttUser = new TextBox(), mqttPass = new TextBox();
    private readonly TextBox tSelect = new TextBox(), tSelected = new TextBox(), tOnline = new TextBox(),
                             tRadio = new TextBox(), tAuto = new TextBox(), tAutoState = new TextBox();

    public SettingsForm(string iniPath, Settings current)
    {
        this.iniPath = iniPath;
        s = current;

        Text = "Impostazioni";
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = Theme.Normal;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(500, 600);

        // Barra superiore: titolo + Salva / Annulla
        Panel top = new Panel();
        top.Dock = DockStyle.Top;
        top.Size = new Size(ClientSize.Width, 60);
        top.BackColor = Theme.Panel;
        Label title = new Label();
        title.Text = "Impostazioni";
        title.Font = Theme.Title;
        title.ForeColor = Theme.Text;
        title.AutoSize = true;
        title.Location = new Point(14, 15);
        Button save = Theme.FlatButton("💾  Salva e riavvia", Theme.GreenDark);
        save.Font = new Font("Segoe UI Semibold", 9.5f);
        save.Size = new Size(160, 36);
        save.Location = new Point(ClientSize.Width - 172, 12);
        save.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        save.Click += OnSave;
        Button cancel = Theme.FlatButton("Annulla", Theme.Back);
        cancel.Size = new Size(90, 36);
        cancel.Location = new Point(ClientSize.Width - 270, 12);
        cancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        cancel.DialogResult = DialogResult.Cancel;
        top.Controls.Add(title);
        top.Controls.Add(cancel);
        top.Controls.Add(save);
        CancelButton = cancel;

        // Barra di navigazione
        FlowLayoutPanel nav = new FlowLayoutPanel();
        nav.Dock = DockStyle.Top;
        nav.Height = 52;
        nav.Padding = new Padding(12, 12, 12, 0);
        nav.BackColor = Theme.Back;
        string[] titles = { "Scheda", "Antenne", "Bande", "MQTT" };
        for (int i = 0; i < titles.Length; i++)
        {
            Button b = Theme.FlatButton(titles[i], Theme.Panel);
            b.Size = new Size(110, 32);
            b.Margin = new Padding(0, 0, 6, 0);
            b.Tag = i;
            b.Click += delegate(object o, EventArgs e) { ShowPage((int)((Button)o).Tag); };
            navButtons.Add(b);
            nav.Controls.Add(b);
        }

        content.Dock = DockStyle.Fill;
        content.BackColor = Theme.Back;

        // l'ultimo aggiunto si aggancia per primo: barra superiore, poi schede, poi contenuto
        Controls.Add(content);
        Controls.Add(nav);
        Controls.Add(top);

        pages.Add(BuildBoardPage());
        pages.Add(BuildAntennaPage());
        pages.Add(BuildBandPage());
        pages.Add(BuildMqttPage());
        foreach (Panel p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; content.Controls.Add(p); }
        ShowPage(0);
    }

    public void ShowPage(int index)
    {
        if (index == 2) RefreshBandCombos(); // i nomi possono essere appena cambiati
        for (int i = 0; i < pages.Count; i++)
        {
            pages[i].Visible = i == index;
            navButtons[i].BackColor = i == index ? Theme.Blue : Theme.Panel;
        }
    }

    // ---------- costruzione pagine ----------

    private Panel NewPage()
    {
        Panel p = new Panel();
        p.AutoScroll = true;
        p.BackColor = Theme.Back;
        p.Padding = new Padding(0, 0, 0, 10);
        return p;
    }

    private static void Header(Panel p, ref int y, string text)
    {
        Label l = new Label();
        l.Text = text;
        l.Font = Theme.Bold;
        l.ForeColor = Theme.Text;
        l.AutoSize = true;
        l.Location = new Point(18, y);
        p.Controls.Add(l);
        y += 30;
    }

    private static void Hint(Panel p, ref int y, string text)
    {
        Label l = new Label();
        l.Text = text;
        l.Font = Theme.Small;
        l.ForeColor = Theme.TextDim;
        l.Location = new Point(18, y);
        l.Size = new Size(450, 34);
        p.Controls.Add(l);
        y += 36;
    }

    // Interruttore on/off con descrizione; cliccando la descrizione si commuta anche l'interruttore.
    private static void Toggle(Panel p, ToggleSwitch t, int x, ref int y, string text, bool value)
    {
        t.Checked = value;
        t.Location = new Point(x, y);
        p.Controls.Add(t);
        Label l = new Label();
        l.Text = text;
        l.ForeColor = Theme.Text;
        l.AutoSize = true;
        l.Cursor = Cursors.Hand;
        l.Location = new Point(x + t.Width + 10, y + 3);
        l.Click += delegate { t.PerformToggle(); };
        p.Controls.Add(l);
        y += 34;
    }

    private static void Row(Panel p, ref int y, string label, Control c, int width)
    {
        Label l = new Label();
        l.Text = label;
        l.ForeColor = Theme.TextDim;
        l.Location = new Point(18, y + 4);
        l.Size = new Size(160, 22);
        p.Controls.Add(l);
        c.Location = new Point(180, y);
        c.Width = width;
        p.Controls.Add(c);
        y += 34;
    }

    private Panel BuildBoardPage()
    {
        Panel p = NewPage();
        int y = 16;
        Header(p, ref y, "Scheda relè Dingtian");
        Theme.Style(host); host.Text = s.Host;
        Theme.Style(user); user.Text = s.User;
        Theme.Style(pass); pass.Text = s.Pass; pass.UseSystemPasswordChar = true;
        Row(p, ref y, "Indirizzo IP", host, 280);
        Hint(p, ref y, "Es. 192.168.88.100. Se la scheda cambia IP, aggiornalo qui.");
        Row(p, ref y, "Utente", user, 280);
        Row(p, ref y, "Password", pass, 280);
        showPass.CheckedChanged += delegate { pass.UseSystemPasswordChar = !showPass.Checked; };
        Toggle(p, showPass, 180, ref y, "mostra password", false);
        Theme.Style(poll); poll.Minimum = 500; poll.Maximum = 60000; poll.Increment = 500;
        poll.Value = Math.Max(500, Math.Min(60000, s.PollMs));
        Row(p, ref y, "Lettura stato ogni (ms)", poll, 120);
        y += 10;
        testButton = Theme.FlatButton("Prova connessione", Theme.Blue);
        testButton.Size = new Size(170, 34);
        testButton.Location = new Point(18, y);
        testButton.Click += OnTest;
        p.Controls.Add(testButton);
        testResult.Location = new Point(200, y + 2);
        testResult.Size = new Size(280, 60);
        testResult.ForeColor = Theme.TextDim;
        testResult.Font = Theme.Small;
        p.Controls.Add(testResult);
        y += 80;
        Hint(p, ref y, "Ricorda: sulla scheda deve essere attivo \"Input Mutual Control\" (vedi README).");
        return p;
    }

    private Panel BuildAntennaPage()
    {
        Panel p = NewPage();
        int y = 16;
        Header(p, ref y, "Nomi delle antenne");
        Hint(p, ref y, "Compaiono sui pulsanti e in ant/selected (AetherSDR).");
        for (int i = 0; i < 6; i++)
        {
            names[i] = new TextBox();
            Theme.Style(names[i]);
            names[i].Text = s.Names[i];
            Row(p, ref y, "Antenna " + (i + 1) + "  (relè " + (i + 1) + ")", names[i], 280);
        }
        return p;
    }

    private Panel BuildBandPage()
    {
        Panel p = NewPage();
        int y = 16;
        Header(p, ref y, "Sicurezza e automatismo");
        Toggle(p, txInterlock, 18, ref y, "Blocca i cambi d'antenna durante il TX", s.TxInterlock);
        Toggle(p, autoBand, 18, ref y, "Cambio automatico per banda attivo all'avvio", s.AutoBand);
        Hint(p, ref y, "Servono i dati radio di AetherSDR (topic aethersdr/radio/state abilitato).");
        Header(p, ref y, "Antenna per banda  (MHz)");
        foreach (Band b in Bands.All)
        {
            ComboBox c = new ComboBox();
            Theme.StyleList(c);
            bandCombos[b.Name] = c;
            Row(p, ref y, b.Name + "   " + b.LowMHz.ToString("0.###") + "–" + b.HighMHz.ToString("0.###"), c, 260);
        }
        RefreshBandCombos();
        foreach (Band b in Bands.All)
        {
            int a;
            bandCombos[b.Name].SelectedIndex = (s.BandMap.TryGetValue(b.Name, out a) && a >= 1 && a <= 6) ? a : 0;
        }
        return p;
    }

    private void RefreshBandCombos()
    {
        foreach (KeyValuePair<string, ComboBox> kv in bandCombos)
        {
            ComboBox c = kv.Value;
            int sel = c.SelectedIndex;
            c.BeginUpdate();
            c.Items.Clear();
            c.Items.Add("— nessun cambio —");
            for (int i = 0; i < 6; i++)
            {
                string n = names[i] != null && names[i].Text.Trim().Length > 0 ? names[i].Text.Trim() : "Antenna " + (i + 1);
                c.Items.Add((i + 1) + " - " + n);
            }
            c.EndUpdate();
            if (sel >= 0 && sel < c.Items.Count) c.SelectedIndex = sel;
        }
    }

    private Panel BuildMqttPage()
    {
        Panel p = NewPage();
        int y = 16;
        Header(p, ref y, "Broker MQTT integrato (AetherSDR)");
        Toggle(p, mqttEnabled, 18, ref y, "Avvia il broker MQTT", s.MqttEnabled);
        Theme.Style(mqttListen); mqttListen.DropDownStyle = ComboBoxStyle.DropDown;
        mqttListen.Items.Add("127.0.0.1"); mqttListen.Items.Add("0.0.0.0"); mqttListen.Text = s.MqttListen;
        Row(p, ref y, "In ascolto su", mqttListen, 160);
        Hint(p, ref y, "127.0.0.1 = solo questo PC (AetherSDR qui).  0.0.0.0 = tutta la rete: imposta utente e password.");
        Theme.Style(mqttPort); mqttPort.Minimum = 1; mqttPort.Maximum = 65535; mqttPort.Value = s.MqttPort;
        Row(p, ref y, "Porta", mqttPort, 100);
        Theme.Style(mqttUser); mqttUser.Text = s.MqttUser;
        Row(p, ref y, "Utente", mqttUser, 200);
        Theme.Style(mqttPass); mqttPass.Text = s.MqttPass; mqttPass.UseSystemPasswordChar = true;
        Row(p, ref y, "Password", mqttPass, 200);
        Hint(p, ref y, "Vuoti = nessuna autenticazione. In AetherSDR usa gli stessi valori.");
        Header(p, ref y, "Topic (avanzato)");
        TextBox[] boxes = { tSelect, tSelected, tOnline, tRadio, tAuto, tAutoState };
        string[] labels = { "Comando antenna", "Antenna attiva", "Disponibilità", "Stato radio", "Comando automatismo", "Stato automatismo" };
        string[] values = { s.TopicSelect, s.TopicSelected, s.TopicOnline, s.TopicRadioState, s.TopicAuto, s.TopicAutoState };
        for (int i = 0; i < boxes.Length; i++)
        {
            Theme.Style(boxes[i]);
            boxes[i].Text = values[i];
            Row(p, ref y, labels[i], boxes[i], 260);
        }
        return p;
    }

    // ---------- azioni ----------

    private void OnTest(object sender, EventArgs e)
    {
        string h = host.Text.Trim(), u = user.Text, pw = pass.Text;
        testButton.Enabled = false;
        testResult.ForeColor = Theme.TextDim;
        testResult.Text = "Connessione a " + h + "...";
        ThreadPool.QueueUserWorkItem(delegate
        {
            string msg; bool ok;
            try
            {
                int[] r = new DingtianBoard(h, u, pw).GetRelays();
                string[] t = new string[r.Length];
                for (int i = 0; i < r.Length; i++) t[i] = r[i].ToString();
                msg = "OK: scheda raggiungibile, " + r.Length + " relè.\nStato: " + string.Join(" ", t);
                ok = true;
            }
            catch (Exception ex) { msg = "Errore: " + ex.Message; ok = false; }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    testButton.Enabled = true;
                    testResult.ForeColor = ok ? Theme.Green : Theme.Red;
                    testResult.Text = msg;
                });
            }
            catch (InvalidOperationException) { } // finestra chiusa
        });
    }

    private void OnSave(object sender, EventArgs e)
    {
        string h = host.Text.Trim();
        if (h.Length == 0)
        {
            ShowPage(0);
            MessageBox.Show(this, "Inserisci l'indirizzo IP della scheda.", "Impostazioni", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string listen = mqttListen.Text.Trim();
        IPAddress ip;
        if (!IPAddress.TryParse(listen, out ip))
        {
            ShowPage(3);
            MessageBox.Show(this, "Indirizzo di ascolto MQTT non valido (es. 127.0.0.1 o 0.0.0.0).", "Impostazioni", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (mqttEnabled.Checked && !IPAddress.IsLoopback(ip) && mqttUser.Text.Trim().Length == 0)
        {
            ShowPage(3);
            if (MessageBox.Show(this, "Il broker sarà raggiungibile dalla rete senza utente e password:\nchiunque in rete potrà commutare le antenne.\n\nSalvare comunque?",
                    "Impostazioni", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        }

        Settings n = new Settings();
        n.Host = h;
        n.User = user.Text.Trim();
        n.Pass = pass.Text;
        n.PollMs = (int)poll.Value;
        for (int i = 0; i < 6; i++)
            n.Names[i] = names[i].Text.Trim().Length > 0 ? names[i].Text.Trim() : "Antenna " + (i + 1);
        n.TxInterlock = txInterlock.Checked;
        n.AutoBand = autoBand.Checked;
        foreach (Band b in Bands.All) n.BandMap[b.Name] = Math.Max(0, bandCombos[b.Name].SelectedIndex);
        n.MqttEnabled = mqttEnabled.Checked;
        n.MqttListen = listen;
        n.MqttPort = (int)mqttPort.Value;
        n.MqttUser = mqttUser.Text.Trim();
        n.MqttPass = mqttPass.Text;
        n.TopicSelect = NonEmpty(tSelect.Text, s.TopicSelect);
        n.TopicSelected = NonEmpty(tSelected.Text, s.TopicSelected);
        n.TopicOnline = NonEmpty(tOnline.Text, s.TopicOnline);
        n.TopicRadioState = NonEmpty(tRadio.Text, s.TopicRadioState);
        n.TopicAuto = NonEmpty(tAuto.Text, s.TopicAuto);
        n.TopicAutoState = NonEmpty(tAutoState.Text, s.TopicAutoState);
        try
        {
            n.Save(iniPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Impossibile salvare " + iniPath + ":\n" + ex.Message, "Impostazioni", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }

    private static string NonEmpty(string v, string fallback)
    {
        v = v.Trim();
        return v.Length > 0 ? v : fallback;
    }
}
