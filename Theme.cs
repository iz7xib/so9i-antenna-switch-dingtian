// Tema grafico (scuro) e controlli disegnati per la finestra Windows.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public static class Theme
{
    public static readonly Color Back = Color.FromArgb(24, 26, 31);
    public static readonly Color Panel = Color.FromArgb(38, 41, 49);
    public static readonly Color PanelHover = Color.FromArgb(50, 54, 64);
    public static readonly Color Input = Color.FromArgb(30, 32, 38);
    public static readonly Color Border = Color.FromArgb(62, 66, 78);
    public static readonly Color Text = Color.FromArgb(236, 238, 242);
    public static readonly Color TextDim = Color.FromArgb(150, 156, 170);
    public static readonly Color Green = Color.FromArgb(46, 184, 104);
    public static readonly Color GreenDark = Color.FromArgb(28, 120, 68);
    public static readonly Color Amber = Color.FromArgb(240, 168, 48);
    public static readonly Color Red = Color.FromArgb(232, 76, 61);
    public static readonly Color Blue = Color.FromArgb(52, 132, 214);
    public static readonly Color BlueDark = Color.FromArgb(34, 88, 150);
    public static readonly Color Gray = Color.FromArgb(110, 116, 130);

    public static readonly Font Title = new Font("Segoe UI Semibold", 14f);
    public static readonly Font Subtitle = new Font("Segoe UI", 9f);
    public static readonly Font TileTitle = new Font("Segoe UI Semibold", 12f);
    public static readonly Font TileSub = new Font("Segoe UI", 8.5f);
    public static readonly Font Badge = new Font("Segoe UI Semibold", 13f);
    public static readonly Font Normal = new Font("Segoe UI", 9.5f);
    public static readonly Font Small = new Font("Segoe UI", 8.5f);
    public static readonly Font Bold = new Font("Segoe UI Semibold", 10f);

    public static GraphicsPath Rounded(Rectangle r, int radius)
    {
        GraphicsPath p = new GraphicsPath();
        int d = radius * 2;
        if (d > r.Height) d = r.Height;
        if (d > r.Width) d = r.Width;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Dim(Color c)
    {
        return Color.FromArgb(c.A, (c.R + Back.R * 2) / 3, (c.G + Back.G * 2) / 3, (c.B + Back.B * 2) / 3);
    }

    // ---- stile dei controlli standard (finestra impostazioni) ----
    public static void Style(TextBox t)
    {
        t.BackColor = Input; t.ForeColor = Text; t.BorderStyle = BorderStyle.FixedSingle; t.Font = Normal;
    }

    public static void Style(NumericUpDown n)
    {
        n.BackColor = Input; n.ForeColor = Text; n.BorderStyle = BorderStyle.FixedSingle; n.Font = Normal;
    }

    public static void Style(ComboBox c)
    {
        c.BackColor = Input; c.ForeColor = Text; c.FlatStyle = FlatStyle.Flat; c.Font = Normal;
    }

    /// <summary>Elenco a scelta fissa disegnato a mano: con lo stile di sistema resterebbe bianco.</summary>
    public static void StyleList(ComboBox c)
    {
        Style(c);
        c.DropDownStyle = ComboBoxStyle.DropDownList;
        c.DrawMode = DrawMode.OwnerDrawFixed;
        c.ItemHeight = 20;
        c.DrawItem += delegate(object sender, DrawItemEventArgs e)
        {
            ComboBox cb = (ComboBox)sender;
            bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (SolidBrush b = new SolidBrush(sel ? Blue : Input)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index < 0) return;
            string t = cb.Items[e.Index].ToString();
            Color fc = e.Index == 0 ? TextDim : Text; // "— nessun cambio —" più tenue
            if (sel) fc = Text;
            TextRenderer.DrawText(e.Graphics, t, Normal, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height),
                fc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
    }

    public static void Style(CheckBox c)
    {
        // Stile piatto con riquadro scuro e spunta su fondo verde quando attiva (visibile sul tema scuro).
        c.ForeColor = Text; c.FlatStyle = FlatStyle.Flat; c.Font = Normal; c.BackColor = Color.Transparent;
        c.FlatAppearance.BorderColor = TextDim;
        c.FlatAppearance.CheckedBackColor = Green;
        c.FlatAppearance.MouseOverBackColor = PanelHover;
    }

    public static Button FlatButton(string text, Color back)
    {
        Button b = new Button();
        b.Text = text;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.15f);
        b.BackColor = back;
        b.ForeColor = Text;
        b.Font = Bold;
        b.Cursor = Cursors.Hand;
        b.UseVisualStyleBackColor = false;
        return b;
    }
}

public enum TileState { Normal, Active, Pending }

/// <summary>Riquadro cliccabile di un'antenna (o "tutte a massa").</summary>
public class AntennaTile : Control
{
    private bool hover;
    private TileState state = TileState.Normal;
    private string badge = "1";
    private string subtitle = "";
    public Color ActiveColor = Theme.GreenDark;
    public Color ActiveAccent = Theme.Green;
    public string ActiveLabel = "IN USO";

    public AntennaTile()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Back;
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 0, 0, 8);
    }

    public TileState State { get { return state; } set { if (state != value) { state = value; Invalidate(); } } }
    public string Badge { get { return badge; } set { badge = value; Invalidate(); } }
    public string Subtitle { get { return subtitle; } set { subtitle = value ?? ""; Invalidate(); } }

    // Solo il tasto sinistro comanda l'antenna (il destro apre il menu).
    private MouseButtons lastButton;
    protected override void OnMouseDown(MouseEventArgs e) { lastButton = e.Button; base.OnMouseDown(e); }
    protected override void OnClick(EventArgs e) { if (lastButton == MouseButtons.Left) base.OnClick(e); }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);

        Color fill = Theme.Panel, border = Theme.Border, badgeBack = Theme.Input, badgeText = Theme.Text;
        if (state == TileState.Active) { fill = ActiveColor; border = ActiveAccent; badgeBack = ActiveAccent; }
        else if (hover && Enabled) fill = Theme.PanelHover;
        if (state == TileState.Pending) border = Theme.Amber;
        Color title = Theme.Text, sub = state == TileState.Active ? Color.FromArgb(220, 240, 228) : Theme.TextDim;
        if (!Enabled) { fill = Theme.Dim(fill); border = Theme.Dim(border); badgeBack = Theme.Dim(badgeBack); title = Theme.Dim(title); sub = Theme.Dim(sub); badgeText = Theme.Dim(badgeText); }

        using (GraphicsPath p = Theme.Rounded(r, 10))
        using (SolidBrush b = new SolidBrush(fill))
        using (Pen pen = new Pen(border, state == TileState.Normal ? 1f : 2f))
        {
            g.FillPath(b, p);
            g.DrawPath(pen, p);
        }

        int bs = Math.Min(Height - 20, 40);
        Rectangle br = new Rectangle(14, (Height - bs) / 2, bs, bs);
        using (SolidBrush b = new SolidBrush(badgeBack)) g.FillEllipse(b, br);
        TextRenderer.DrawText(g, badge, Theme.Badge, br, badgeText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        int x = br.Right + 14;
        int right = Width - 14;
        if (state == TileState.Active || state == TileState.Pending)
        {
            string tag = state == TileState.Active ? ActiveLabel : "DOPO IL TX";
            Size ts = TextRenderer.MeasureText(tag, Theme.Small);
            Rectangle tr = new Rectangle(right - ts.Width - 12, (Height - 22) / 2, ts.Width + 12, 22);
            using (GraphicsPath p = Theme.Rounded(tr, 11))
            using (SolidBrush b = new SolidBrush(state == TileState.Active ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(70, Theme.Amber)))
                g.FillPath(b, p);
            TextRenderer.DrawText(g, tag, Theme.Small, tr, state == TileState.Active ? Theme.Text : Theme.Amber,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            right = tr.X - 8;
        }

        bool hasSub = subtitle.Length > 0;
        Rectangle titleR = new Rectangle(x, hasSub ? Height / 2 - 22 : 0, right - x, hasSub ? 24 : Height);
        TextRenderer.DrawText(g, Text, Theme.TileTitle, titleR, title,
            TextFormatFlags.Left | (hasSub ? TextFormatFlags.Bottom : TextFormatFlags.VerticalCenter) | TextFormatFlags.EndEllipsis);
        if (hasSub)
        {
            Rectangle subR = new Rectangle(x, Height / 2 + 2, right - x, 20);
            TextRenderer.DrawText(g, subtitle, Theme.TileSub, subR, sub, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis);
        }
    }
}

/// <summary>Indicatore di stato: pallino colorato + testo su fondo arrotondato.</summary>
public class StatusChip : Control
{
    private Color dot = Theme.Gray;

    public StatusChip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Back;
        Height = 26;
        Margin = new Padding(0, 0, 8, 0);
    }

    public Color Dot { get { return dot; } set { if (dot != value) { dot = value; Invalidate(); } } }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Width = TextRenderer.MeasureText(Text, Theme.Small).Width + 34;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Theme.Rounded(r, 12))
        using (SolidBrush b = new SolidBrush(Theme.Panel))
            g.FillPath(b, p);
        using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, 10, (Height - 9) / 2, 9, 9);
        TextRenderer.DrawText(g, Text, Theme.Small, new Rectangle(24, 0, Width - 28, Height), Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Interruttore on/off disegnato.</summary>
public class ToggleSwitch : Control
{
    private bool on;
    public event EventHandler CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Back;
        Size = new Size(44, 24);
        Cursor = Cursors.Hand;
    }

    public bool Checked
    {
        get { return on; }
        set { if (on != value) { on = value; Invalidate(); } }
    }

    private MouseButtons lastButton;
    protected override void OnMouseDown(MouseEventArgs e) { lastButton = e.Button; base.OnMouseDown(e); }

    protected override void OnClick(EventArgs e)
    {
        if (lastButton != MouseButtons.Left) return; // il tasto destro non commuta
        base.OnClick(e);
        PerformToggle();
    }

    /// <summary>Commuta come un clic dell'utente (con evento CheckedChanged).</summary>
    public void PerformToggle()
    {
        if (!Enabled) return;
        on = !on;
        Invalidate();
        EventHandler h = CheckedChanged;
        if (h != null) h(this, EventArgs.Empty);
    }

    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color track = on ? Theme.Green : Theme.Border;
        if (!Enabled) track = Theme.Dim(track);
        using (GraphicsPath p = Theme.Rounded(r, Height / 2))
        using (SolidBrush b = new SolidBrush(track))
            g.FillPath(b, p);
        int k = Height - 6;
        int x = on ? Width - k - 3 : 3;
        using (SolidBrush b = new SolidBrush(Enabled ? Color.White : Theme.TextDim)) g.FillEllipse(b, x, 3, k, k);
    }
}
