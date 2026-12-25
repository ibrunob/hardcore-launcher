using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

enum Look { Primary, Plain, Yes, Quiet, Nav }

/// Botón de bloque: luz arriba, sombra abajo, y se hunde al pulsarlo.
class BlockButton : Button
{
    public Look Look = Look.Plain;
    public int Block; // si no es 0, el texto se dibuja con letra de bloques de este tamaño
    public string Head; // cara de jugador a la izquierda del texto
    public bool End; // el texto de los secundarios, pegado a la derecha
    public string Key; // en el menú de arriba, la tecla que hace lo mismo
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
            int x = End ? Width - t.Width - Theme.S(g, 6) : Theme.S(g, 6), y = (Height - t.Height) / 2 + push;
            TextRenderer.DrawText(g, Text, Font, new Point(x, y), ink, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            if (Enabled) Theme.Fill(g, Theme.Mix(Theme.Back, ink, over ? 1 : 0.35), x, y + t.Height, t.Width, Math.Max(1, u / 2));
            if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, u)) g.DrawRectangle(p, u / 2f, u / 2f, Width - u, Height - u);
            return;
        }
        else if (Look == Look.Nav)
        {
            Theme.Fill(g, over ? Theme.Panel : Parent.BackColor, 0, 0, Width, Height);
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            int tw = TextRenderer.MeasureText(g, Text, Font, Size.Empty, f).Width, kw = TextRenderer.MeasureText(g, Key, Theme.Small, Size.Empty, f).Width, gap = Theme.S(g, 8), pad = Theme.S(g, 5), kh = Theme.S(g, 20);
            int x = (Width - tw - gap - kw - pad * 2) / 2;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, push, tw + 4, Height), over ? Theme.Text : Theme.Dim, f);
            x += tw + gap; int y = (Height - kh) / 2 + push + u / 2;
            // La tecla, dibujada como una tecla.
            Theme.Fill(g, Theme.Line, x, y, kw + pad * 2, kh); Theme.Fill(g, Theme.Mix(Theme.Line, Color.Black, 0.4), x, y + kh - u, kw + pad * 2, u);
            TextRenderer.DrawText(g, Key, Theme.Small, new Rectangle(x + pad, y, kw + 4, kh - u), Theme.Text, f);
            if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, u)) g.DrawRectangle(p, u, u, Width - u * 2, Height - u * 2);
            return;
        }
        else
        {
            Color face = !Enabled ? Theme.Panel : Look == Look.Primary ? Theme.Red : Look == Look.Yes ? Theme.Mix(Theme.Green, Color.Black, 0.45) : Theme.Line;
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

/// Una pestaña: las del menú de arriba, y las de alojar o unirse.
class Segment : RadioButton
{
    bool over;
    public bool Nav; // en el menú, sin caja: solo la raya de debajo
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
        Theme.Fill(g, Checked && !Nav ? Theme.Line : over && Enabled ? Theme.Panel : Theme.Deep, 0, 0, Width, Height);
        int side = Nav ? Theme.S(g, 12) : 0, lip = Nav ? u + Theme.S(g, 1) : u;
        if (Checked) Theme.Fill(g, Enabled ? Theme.Text : Theme.Dim, side, Height - lip, Width - side * 2, lip);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Checked ? Theme.Text : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, u)) g.DrawRectangle(p, u, u, Width - u * 2, Height - u * 2);
    }
}

/// El corazón y el nombre, a la izquierda del menú.
class Brand : Control
{
    public Brand() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Text = "Hardcore Launcher"; Font = Theme.Heading; TabStop = false; }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; int px = Theme.S(g, 4);
        Theme.Fill(g, Parent.BackColor, 0, 0, Width, Height);
        Theme.DrawHeart(g, 0, (Height - 7 * px) / 2, px);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.S(g, 36), 0, Width, Height), Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
    }
}

/// Interruptor con su texto al lado.
class Toggle : CheckBox
{
    public bool Far; // el texto a la izquierda y el interruptor en la otra punta
    public Toggle(string text)
    {
        Text = text; Cursor = Cursors.Hand; AutoSize = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; int u = Theme.S(g, 2), w = Theme.S(g, 40), h = Theme.S(g, 22), y = (Height - h) / 2, k = h - u * 2;
        Theme.Fill(g, Parent.BackColor, 0, 0, Width, Height);
        int left = Far ? Width - w : 0;
        Theme.Fill(g, Checked ? Theme.Mix(Theme.Green, Color.Black, 0.35) : Theme.Line, left, y, w, h);
        int x = left + (Checked ? w - k - u : u);
        Theme.Fill(g, Checked ? Theme.Text : Theme.Dim, x, y + u, k, k);
        Theme.Fill(g, Color.FromArgb(70, 0, 0, 0), x, y + u + k - u, k, u);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Far ? 0 : w + Theme.S(g, 12), 0, Width - w - Theme.S(g, 12), Height), Enabled ? Theme.Text : Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, 1)) g.DrawRectangle(p, left == 0 ? 0 : left - 1, y - 1, w, h + 1);
    }
}

/// Vidas del equipo: tantos corazones como se pulsen, o con las flechas y los números.
class HeartPicker : Control
{
    const int Max = 5;
    int value = 1, over;
    public HeartPicker()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Slider;
    }
    public int Value
    {
        get { return value; }
        set
        {
            value = Math.Max(1, Math.Min(value, Max)); if (value == this.value) return;
            this.value = value; Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }
    class Spoken : ControlAccessibleObject
    {
        readonly HeartPicker of;
        public Spoken(HeartPicker of) : base(of) { this.of = of; }
        public override string Value { get { return of.Value + ""; } set { int n; if (int.TryParse(value, out n)) of.Value = n; } }
    }
    protected override AccessibleObject CreateAccessibilityInstance() { return new Spoken(this); }

    int At(int x) { return Math.Max(1, Math.Min(x * Max / Math.Max(1, Width) + 1, Max)); }
    protected override void OnMouseMove(MouseEventArgs e) { if (At(e.X) != over) { over = At(e.X); Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { over = 0; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Focus(); Value = At(e.X); } base.OnMouseDown(e); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        Keys k = e.KeyCode;
        if (k == Keys.Left || k == Keys.Down) Value--;
        else if (k == Keys.Right || k == Keys.Up) Value++;
        else if (k == Keys.Home) Value = 1;
        else if (k == Keys.End) Value = Max;
        else if (k >= Keys.D1 && k < Keys.D1 + Max) Value = k - Keys.D0;
        else if (k >= Keys.NumPad1 && k < Keys.NumPad1 + Max) Value = k - Keys.NumPad0;
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; int px = Theme.S(g, 3), u = Theme.S(g, 2), cell = Width / Max;
        Theme.Fill(g, Parent.BackColor, 0, 0, Width, Height);
        for (int i = 0; i < Max; i++)
        {
            int x = i * cell + (cell - 7 * px) / 2, y = (Height - 7 * px) / 2;
            if (over > 0 && i < over && i >= value) Theme.Fill(g, Theme.Panel, i * cell, 0, cell, Height);
            Theme.DrawHeart(g, x, y, px, i < value);
        }
        if (Focused && ShowFocusCues) using (var p = new Pen(Theme.Text, u)) g.DrawRectangle(p, u / 2f, u / 2f, Width - u, Height - u);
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
        Controls.Add(Box); Theme.Hint(Box, hint); Box.AccessibleName = hint;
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
        AccessibleRole = AccessibleRole.ProgressBar; TabStop = false;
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
