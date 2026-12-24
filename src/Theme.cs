using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

/// Colores, letra de bloques y controles propios. Todo se dibuja con esquinas rectas, como el juego.
static class Theme
{
    // Pizarra profunda de fondo; el rojo se reserva para el corazón, JUGAR y las muertes, y el verde para «está dentro».
    public static readonly Color Back = Color.FromArgb(27, 28, 33), Panel = Color.FromArgb(39, 41, 48), Line = Color.FromArgb(62, 65, 75), Deep = Color.FromArgb(18, 19, 23),
        Text = Color.FromArgb(238, 235, 230), Dim = Color.FromArgb(168, 171, 181), Red = Color.FromArgb(200, 36, 42), RedText = Color.FromArgb(255, 122, 118),
        Green = Color.FromArgb(112, 200, 84), Amber = Color.FromArgb(240, 178, 70);

#if TEST
    // Para ver en una pantalla normal cómo queda al 125 % o al 150 %.
    static readonly float zoom = float.Parse(Environment.GetEnvironmentVariable("HCL_ZOOM") ?? "1", System.Globalization.CultureInfo.InvariantCulture);
#else
    const float zoom = 1;
#endif
    public static Font Letter(string face, float pt) { return new Font(face, pt * zoom); }
    public static readonly SizeF Design = new SizeF(96 / zoom, 96 / zoom);
    public static readonly Font Body = Letter("Segoe UI", 9.75f), Small = Letter("Segoe UI", 9f), Strong = Letter("Segoe UI Semibold", 9.75f), Heading = Letter("Segoe UI Semibold", 12f);

    public static Color Mix(Color a, Color b, double t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
    public static void Fill(Graphics g, Color c, float x, float y, float w, float h) { using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h); }
    /// Medidas a 96 ppp llevadas a la pantalla real.
    /// Ajusta la ventana a la escala de la pantalla; va con todos los controles ya puestos.
    /// A mano, porque el autoescalado de WinForms no llega a hacer nada en ventanas montadas sin diseñador.
    public static void Fit(Form w)
    {
        float k; using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / Design.Width;
        w.AutoScaleMode = AutoScaleMode.None;
        if (k != 1) w.Scale(new SizeF(k, k));
    }
    public static int S(Graphics g, double px) { return (int)Math.Round(px * g.DpiX / Design.Width); }

    static readonly string[] Heart = { ".XX.XX.", "XooXooX", "XwoooeX", "XooooeX", ".XoooX.", "..XoX..", "...X..." };
    public static void DrawHeart(Graphics g, int x, int y, int px)
    {
        for (int r = 0; r < 7; r++) for (int c = 0; c < 7; c++)
        {
            char k = Heart[r][c];
            if (k != '.') Fill(g, k == 'X' ? Color.FromArgb(56, 6, 10) : k == 'w' ? Color.FromArgb(255, 200, 200) : k == 'e' ? Color.FromArgb(150, 16, 22) : Color.FromArgb(222, 48, 52), x + c * px, y + r * px, px, px);
        }
    }

    // Letras de 7 de alto, una fila por grupo.
    static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
    {
        {'A', "01110 10001 10001 11111 10001 10001 10001"}, {'D', "11110 10001 10001 10001 10001 10001 11110"}, {'E', "11111 10000 10000 11110 10000 10000 11111"},
        {'G', "01111 10000 10000 10011 10001 10001 01111"}, {'I', "111 010 010 010 010 010 111"}, {'J', "00111 00001 00001 00001 00001 10001 01110"},
        {'M', "10001 11011 10101 10101 10001 10001 10001"}, {'N', "10001 11001 11001 10101 10011 10011 10001"}, {'O', "01110 10001 10001 10001 10001 10001 01110"},
        {'P', "11110 10001 10001 11110 10000 10000 10000"}, {'R', "11110 10001 10001 11110 10100 10010 10001"}, {'T', "11111 00100 00100 00100 00100 00100 00100"},
        {'U', "10001 10001 10001 10001 10001 10001 01110"},
        {'0', "01110 10001 10011 10101 11001 10001 01110"}, {'1', "010 110 010 010 010 010 111"}, {' ', "000 000 000 000 000 000 000"}, {'2', "01110 10001 00001 00110 01000 10000 11111"},
        {'3', "01110 10001 00001 00110 00001 10001 01110"}, {'4', "00010 00110 01010 10010 11111 00010 00010"}, {'5', "11111 10000 11110 00001 00001 10001 01110"},
        {'6', "00110 01000 10000 11110 10001 10001 01110"}, {'7', "11111 00001 00001 00010 00100 00100 00100"}, {'8', "01110 10001 10001 01110 10001 10001 01110"},
        {'9', "01110 10001 10001 01111 00001 00010 01100"},
    };
    static int Wide(char c) { return Glyphs[c].IndexOf(' '); }
    public static int BlockWidth(string s, int px) { int w = -1; foreach (char c in s) w += Wide(c) + 1; return w * px; }
    /// Rótulo de bloques con grosor hacia abajo.
    public static void DrawBlocks(Graphics g, string s, int x, int y, int px, Color color, Color shadow)
    {
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0, at = x; i < s.Length; i++)
            {
                string glyph = Glyphs[s[i]]; int w = Wide(s[i]);
                for (int r = 0; r < 7; r++) for (int c = 0; c < w; c++)
                    if (glyph[r * (w + 1) + c] == '1') Fill(g, pass == 0 ? shadow : color, at + c * px, y + (r + 1 - pass) * px, px, px);
                at += (w + 1) * px;
            }
    }

    // ---------- ventanas de Windows en oscuro ----------

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);

    public static void DarkTitle(Form f)
    {
        f.HandleCreated += (s, e) => { int on = 1; try { DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch (Exception) { } };
    }
    public static void DarkScroll(Control c) { c.HandleCreated += (s, e) => { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { } }; }
    public static void Hint(TextBox t, string text) { t.HandleCreated += (s, e) => SendMessage(t.Handle, 0x1501, (IntPtr)1, text); }
}

enum Look { Primary, Plain, Quiet }

/// Botón de bloque: luz arriba, sombra abajo, y se hunde al pulsarlo.
class BlockButton : Button
{
    public Look Look = Look.Plain;
    public int Block; // si no es 0, el texto se dibuja con letra de bloques de este tamaño
    public string Head; // cara de jugador a la izquierda del texto
    bool over, down;

    public BlockButton(string text, Look look)
    {
        Text = text; Look = look; Cursor = Cursors.Hand; Font = Theme.Strong;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { over = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { down = true; Invalidate(); } base.OnKeyDown(e); }
    protected override void OnKeyUp(KeyEventArgs e) { down = false; Invalidate(); base.OnKeyUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int u = Theme.S(g, 2), push = down && Enabled ? u : 0;
        Color ink = Enabled ? Theme.Text : Theme.Dim;
        var r = ClientRectangle;
        if (Look == Look.Quiet)
        {
            Theme.Fill(g, Parent.BackColor, 0, 0, Width, Height);
            // Acción secundaria: solo texto subrayado, alineado con lo de encima.
            ink = Enabled ? Theme.Mix(Theme.Dim, Theme.Text, over ? 1 : 0.35) : Theme.Mix(Theme.Dim, Theme.Back, 0.45);
            Size t = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding);
            int x = Theme.S(g, 6), y = (Height - t.Height) / 2 + push;
            TextRenderer.DrawText(g, Text, Font, new Point(x, y), ink, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            if (Enabled) Theme.Fill(g, Theme.Mix(Theme.Back, ink, over ? 1 : 0.35), x, y + t.Height, t.Width, Math.Max(1, u / 2));
            if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, u)) g.DrawRectangle(p, u / 2f, u / 2f, Width - u, Height - u);
            return;
        }
        else
        {
            Color face = !Enabled ? Theme.Panel : Look == Look.Primary ? Theme.Red : Theme.Line;
            if (Enabled && over) face = Theme.Mix(face, Color.White, 0.10);
            Theme.Fill(g, face, 0, 0, Width, Height);
            if (Enabled)
            {
                int lip = Look == Look.Primary ? u * 3 : u;
                if (!down) Theme.Fill(g, Theme.Mix(face, Color.White, 0.22), 0, 0, Width, u);
                Theme.Fill(g, Theme.Mix(face, Color.Black, 0.40), 0, down ? 0 : Height - lip, Width, down ? u : lip);
                r = new Rectangle(0, 0, Width, Height - (down ? 0 : lip - u));
            }
        }
        r.Offset(0, push);
        if (!string.IsNullOrEmpty(Head))
        {
            int s = Theme.S(g, 20), pad = (Height - s) / 2;
            Heads.Draw(g, Head, pad, r.Y + (r.Height - s) / 2, s);
            r = new Rectangle(pad + s, r.Y, Width - pad * 2 - s, r.Height);
        }
        if (Block > 0)
        {
            int px = Theme.S(g, Block);
            Theme.DrawBlocks(g, Text, (Width - Theme.BlockWidth(Text, px)) / 2, r.Y + (r.Height - 7 * px) / 2, px, ink, Enabled ? Theme.Mix(Theme.Red, Color.Black, 0.55) : Theme.Back);
        }
        else TextRenderer.DrawText(g, Text, Font, r, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, u)) g.DrawRectangle(p, u * 1.5f, u * 1.5f, Width - u * 3, Height - u * 3);
    }
}

/// Una de las dos pestañas de arriba.
class Segment : RadioButton
{
    bool over;
    public Segment(string text)
    {
        Text = text; Cursor = Cursors.Hand; Font = Theme.Strong; Appearance = Appearance.Button; TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; int u = Theme.S(g, 2);
        Theme.Fill(g, Checked ? Theme.Line : over && Enabled ? Theme.Panel : Theme.Deep, 0, 0, Width, Height);
        if (Checked) Theme.Fill(g, Enabled ? Theme.Text : Theme.Dim, 0, Height - u, Width, u);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Checked ? Theme.Text : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, u)) g.DrawRectangle(p, u, u, Width - u * 2, Height - u * 2);
    }
}

/// Interruptor con su texto al lado.
class Toggle : CheckBox
{
    public Toggle(string text)
    {
        Text = text; Cursor = Cursors.Hand; AutoSize = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; int u = Theme.S(g, 2), w = Theme.S(g, 40), h = Theme.S(g, 22), y = (Height - h) / 2, k = h - u * 2;
        Theme.Fill(g, Parent.BackColor, 0, 0, Width, Height);
        Theme.Fill(g, Checked ? Theme.Mix(Theme.Green, Color.Black, 0.35) : Theme.Line, 0, y, w, h);
        int x = Checked ? w - k - u : u;
        Theme.Fill(g, Checked ? Theme.Text : Theme.Dim, x, y + u, k, k);
        Theme.Fill(g, Color.FromArgb(70, 0, 0, 0), x, y + u + k - u, k, u);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(w + Theme.S(g, 12), 0, Width - w - Theme.S(g, 12), Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, 1)) g.DrawRectangle(p, 0, y - 1, w, h + 1);
    }
}

/// Campo de texto con borde propio, que se ilumina al escribir y se pone rojo si el valor no vale.
class Field : Panel
{
    public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Deep, ForeColor = Theme.Text, Font = Theme.Letter("Segoe UI", 11) };
    bool bad;
    public bool Bad { get { return bad; } set { bad = value; Invalidate(); } }
    public Field(string hint)
    {
        BackColor = Theme.Deep; DoubleBuffered = true; Cursor = Cursors.IBeam;
        Controls.Add(Box); Theme.Hint(Box, hint);
        Box.GotFocus += (s, e) => Invalidate(); Box.LostFocus += (s, e) => Invalidate();
        Click += (s, e) => Box.Focus();
        Box.TextChanged += (s, e) => { if (bad) Bad = false; };
    }
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); int m = Height / 4; Box.SetBounds(m, (Height - Box.PreferredHeight) / 2 + 1, Width - m * 2, Box.PreferredHeight); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int u = Theme.S(e.Graphics, 2);
        using (var p = new Pen(bad ? Theme.RedText : Box.Focused ? Theme.Text : Theme.Line, u)) e.Graphics.DrawRectangle(p, u / 2f, u / 2f, Width - u, Height - u);
    }
}

/// Barra de progreso por bloques. -1: trabajando sin saber cuánto falta; -2: nada en marcha.
class Meter : Control
{
    double value = -2; int step;
    readonly Timer timer = new Timer { Interval = 110 };
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint b, ref bool v, uint c);
    readonly bool animate = true;

    public Meter()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SystemParametersInfo(0x1042, 0, ref animate, 0); // «Mostrar animaciones en Windows»
        timer.Tick += (s, e) => { step++; Invalidate(); };
        AccessibleRole = AccessibleRole.ProgressBar;
    }
    public double Value
    {
        get { return value; }
        set { if (this.value == value) return; this.value = value; timer.Enabled = value == -1 && animate; Invalidate(); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; int cell = Theme.S(g, 10), gap = Theme.S(g, 2), n = Width / cell + 1;
        Theme.Fill(g, Theme.Deep, 0, 0, Width, Height);
        if (value == -2) return;
        for (int i = 0; i < n; i++)
        {
            double lit = value >= 0 ? (i < value * n ? 1 : 0.12) : !animate ? 0.5 : Math.Max(0.12, 1 - ((step - i) % n + n) % n / 14.0);
            Theme.Fill(g, Theme.Mix(Theme.Deep, Theme.Amber, lit), i * cell, 0, cell - gap, Height);
        }
    }
}

/// Aviso o pregunta con el aspecto del launcher, en vez de la ventana gris de Windows.
class Dialog : Form
{
    protected readonly BlockButton ok, no;
    protected readonly int bottom; // dónde acaba el texto
    protected Dialog(string title, string text, string yes, string cancel, int extra)
    {
        Text = "Minecraft Hardcore";
        Font = Theme.Body;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; ShowIcon = false;
        StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Back; ForeColor = Theme.Text;
        Theme.DarkTitle(this);
        float k; using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / Theme.Design.Width;
        int h1 = (int)Math.Ceiling(TextRenderer.MeasureText(title, Theme.Heading, new Size((int)(392 * k), 0), TextFormatFlags.WordBreak).Height / k);
        int h2 = (int)Math.Ceiling(TextRenderer.MeasureText(text, Theme.Body, new Size((int)(392 * k), 0), TextFormatFlags.WordBreak).Height / k);
        Controls.Add(new Label { Text = title, Font = Theme.Heading, Bounds = new Rectangle(21, 22, 406, h1 + 2), UseMnemonic = false });
        Controls.Add(new Label { Text = text, ForeColor = Theme.Dim, Bounds = new Rectangle(21, 32 + h1, 406, h2 + 4), UseMnemonic = false });
        bottom = 32 + h1 + h2 + 4;
        int y = bottom + extra + 20;
        ok = new BlockButton(yes, Look.Primary) { DialogResult = DialogResult.OK };
        ok.SetBounds(cancel == null ? 224 : 24, y, cancel == null ? 200 : 194, 40);
        AcceptButton = ok;
        if (cancel != null)
        {
            no = new BlockButton(cancel, Look.Plain) { DialogResult = DialogResult.Cancel };
            no.SetBounds(230, y, 194, 40);
            CancelButton = no;
        }
        else CancelButton = ok;
        ClientSize = new Size(448, y + 62);
        Controls.Add(ok); if (no != null) Controls.Add(no);
    }
    public static void Tell(IWin32Window owner, string title, string text) { using (var d = new Dialog(title, text, "Entendido", null, 0)) { Theme.Fit(d); d.ShowDialog(owner); } }
    /// careful: la opción por defecto es no hacerlo.
    public static bool Ask(IWin32Window owner, string title, string text, string yes, string cancel, bool careful)
    {
        using (var d = new Dialog(title, text, yes, cancel, 0))
        {
            Theme.Fit(d);
            if (careful) { d.AcceptButton = d.no; d.ActiveControl = d.no; }
            return d.ShowDialog(owner) == DialogResult.OK;
        }
    }
}

/// Pide el nombre de jugador.
class NameDialog : Dialog
{
    readonly Field field = new Field("Tu nombre de Minecraft");
    readonly Label error = new Label { ForeColor = Theme.RedText, Font = Theme.Small };
    public string Value { get { return field.Box.Text.Trim(); } }

    public NameDialog(string name) : base("¿Cómo te llamas en la partida?", "Tus amigos necesitan este nombre para dejarte entrar. Si lo cambias, empiezas con otro personaje.", "Guardar", "Cancelar", 68)
    {
        field.Box.MaxLength = 16; field.Box.Text = name;
        field.SetBounds(24, bottom + 12, 400, 38); error.SetBounds(22, bottom + 54, 402, 20);
        Controls.Add(field); Controls.Add(error);
        Theme.Fit(this);
        field.TabIndex = 0; ActiveControl = field.Box;
        ok.DialogResult = DialogResult.None;
        field.Box.TextChanged += (s, e) => error.Text = "";
        ok.Click += (s, e) =>
        {
            if (Auth.ValidName(Value)) { DialogResult = DialogResult.OK; return; }
            field.Bad = true; error.Text = "De 3 a 16 letras, números o guiones bajos, sin espacios.";
            field.Box.Focus();
        };
    }
}
