using System;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

/// Aviso o pregunta con el aspecto del launcher, en vez de la ventana gris de Windows.
class Dialog : Form
{
    protected readonly BlockButton ok, no;
    protected readonly int bottom; // dónde acaba el texto
    protected Dialog(string title, string text, string yes, string cancel, int extra)
    {
        Text = "Hardcore Launcher";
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
    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        if (k != Keys.F1) return base.ProcessCmdKey(ref m, k);
        MainForm.OpenHelp(); return true;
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

/// Elige la versión de Minecraft con la que se aloja.
class VersionDialog : Dialog
{
    readonly ListBox list = new ListBox { BorderStyle = BorderStyle.None, BackColor = Theme.Deep, ForeColor = Theme.Text, Font = Theme.Body, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false };
    readonly Label note = new Label { ForeColor = Theme.Dim, Font = Theme.Small, UseMnemonic = false };
    readonly string[] ids;
    /// Vacío es «siempre la última».
    public string Value { get { return list.SelectedIndex <= 0 ? "" : ids[list.SelectedIndex - 1]; } }

    /// world: la versión del mundo que hay, o null.
    public VersionDialog(string[] ids, string now, string world) : base("¿Con qué versión queréis jugar?", "Tus amigos usarán la misma sin tocar nada.", "Elegir", "Cancelar", 262)
    {
        this.ids = ids;
        Theme.DarkScroll(list);
        list.Items.Add("Siempre la última (" + ids[0] + ")"); list.Items.AddRange(ids.Select(v => v == world ? v + "  ·  la de este mundo" : v).ToArray());
        list.SetBounds(24, bottom + 12, 400, 196); note.SetBounds(21, bottom + 218, 406, 40);
        Controls.Add(list); Controls.Add(note);
        Theme.Fit(this);
        list.ItemHeight = list.Height / 7;
        list.DrawItem += (s, e) =>
        {
            if (e.Index < 0) return;
            bool on = (e.State & DrawItemState.Selected) != 0;
            Theme.Fill(e.Graphics, on ? Theme.Line : Theme.Deep, e.Bounds.X, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height);
            var r = e.Bounds; r.X += Theme.S(e.Graphics, 10);
            TextRenderer.DrawText(e.Graphics, (string)list.Items[e.Index], list.Font, r, Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        };
        list.SelectedIndexChanged += (s, e) => note.Text = Note(Value == "" ? ids[0] : Value, world);
        list.DoubleClick += (s, e) => { if (list.SelectedIndex >= 0) DialogResult = DialogResult.OK; };
        list.SelectedIndex = Math.Max(0, Array.IndexOf(ids, now) + 1);
        list.TabIndex = 0; ActiveControl = list;
    }

    static string Note(string id, string world)
    {
        string missing = !Game.HasSkins(id) ? "Sin /skin, cronómetro, fullbright, vida compartida ni repeticiones." : !Game.HasTimer(id) ? "Sin cronómetro, fullbright, vida compartida ni repeticiones." : !Game.HasReplays(id) ? "Sin repeticiones de las muertes." : "";
        string change = world == null || world == id ? "" : Game.Number(id) < Game.Number(world) ? "Habría que empezar otro mundo: el vuestro es de la " + world + "." : "Habría que actualizar vuestro mundo, que es de la " + world + ".";
        return (change + " " + missing).Trim();
    }
}

/// Reglas del próximo mundo, y de los que vengan detrás.
class RulesDialog : Dialog
{
    readonly HeartPicker lives = new HeartPicker { AccessibleName = "Vidas del equipo" };
    readonly Toggle shared = new Toggle("Vida compartida") { Far = true, Font = Theme.Strong };
    readonly Toggle filtered = new Toggle("Semillas filtradas (estilo MCSR)") { Far = true, Font = Theme.Strong };
    readonly Field seed = new Field("Al azar");
    readonly ToolTip tip = new ToolTip();
    public Rules Value { get { return new Rules { lives = lives.Value, shared = shared.Checked, filtered = filtered.Checked, seed = seed.Box.Text }.Clean(); } }

    /// world: ya hay un mundo, y aceptar es dejarlo por otro. canShare: la versión con la que se va a jugar admite la vida compartida. canFilter: admite el buscador de semillas filtradas.
    public RulesDialog(Rules now, bool world, bool running, bool canShare, bool canFilter = true)
        : base(world ? "¿Empezar otro mundo?" : "Reglas del mundo", world ? (running ? "Se para el servidor y sale todo el mundo. " : "") + "El actual se guarda en «mundos_anteriores»." : "",
            world ? "Empezar otro" : "Guardar", world ? "Seguir en este" : "Cancelar", 192)
    {
        lives.Value = now.lives; shared.Checked = now.shared && canShare; filtered.Checked = now.filtered && canFilter; seed.Box.Text = now.seed;
        if (!canShare) { shared.Text = "Vida compartida (desde la 26.1)"; shared.Enabled = false; }
        if (!canFilter) { filtered.Text = "Semillas filtradas (desde la 26.4)"; filtered.Enabled = false; }
        int y = bottom + 14;
        Caption("Vidas del equipo", y); lives.SetBounds(269, y + 2, 160, 36);
        shared.SetBounds(24, y + 46, 400, 40);
        filtered.SetBounds(24, y + 92, 400, 40);
        Caption("Semilla", y + 138); seed.SetBounds(224, y + 140, 200, 36);
        Controls.Add(lives); Controls.Add(shared); Controls.Add(filtered); Controls.Add(seed);
        seed.Box.MaxLength = 40; seed.Box.AccessibleName = "Semilla";
        // Lo que no vale en una semilla no llega a escribirse.
        seed.Box.TextChanged += (s, e) =>
        {
            string t = Regex.Replace(seed.Box.Text, @"[^\w \-]", ""); if (t == seed.Box.Text) return;
            int at = Math.Max(0, seed.Box.SelectionStart - (seed.Box.TextLength - t.Length)); seed.Box.Text = t; seed.Box.SelectionStart = at;
        };
        tip.SetToolTip(lives, "Muertes que aguantáis entre todos antes de perder el mundo");
        tip.SetToolTip(shared, "El daño que recibe uno lo recibís todos");
        tip.SetToolTip(filtered, "Con la semilla vacía, el filtro local sortea una salida cerca de una aldea con herrero,\nun portal en ruinas, un naufragio, un templo del desierto o un tesoro enterrado.\nTambién busca un bastión y una fortaleza en el Nether.");
        tip.SetToolTip(seed.Box, "Se repite en cada intento");
        Theme.Fit(this);
        lives.TabIndex = 0; shared.TabIndex = 1; filtered.TabIndex = 2; seed.TabIndex = 3; ok.TabIndex = 4; no.TabIndex = 5; ActiveControl = lives;
        if (world) AcceptButton = null; // que un Intro en la semilla no se lleve el mundo por delante
    }
    void Caption(string text, int y) { Controls.Add(new Label { Text = text, Font = Theme.Strong, TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(22, y, 190, 40) }); }
}

/// Los primeros pasos: qué hay que hacer para alojar o para unirse, con los mismos botones que se van a ver en la ventana.
class GuideDialog : Dialog
{
    /// Un botón de muestra: se ve igual que el de verdad, pero ni se pulsa ni se le llega con el tabulador.
    class Sample : BlockButton
    {
        public Sample(string text, Look look) : base(text, look) { TabStop = false; SetStyle(ControlStyles.Selectable, false); AccessibleRole = AccessibleRole.Graphic; }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x84) m.Result = (IntPtr)(-1); else base.WndProc(ref m); } // el ratón pasa de largo
    }

    class Step : Control
    {
        readonly string number, line;
        public Step(int n, string title, string line, Sample sample)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            number = n + ""; Text = title; this.line = line; Font = Theme.Strong; TabStop = false; Size = new Size(552, 60);
            AccessibleRole = AccessibleRole.StaticText; AccessibleName = n + ". " + title + ". " + line;
            if (sample == null) return;
            sample.SetBounds(332, 12, 220, 36); Controls.Add(sample);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; int px = Theme.S(g, 3), x = Theme.S(g, 38), w = (Controls.Count > 0 ? Controls[0].Left : Width) - x;
            Theme.Fill(g, Parent.BackColor, 0, 0, Width, Height); Theme.Fill(g, Theme.Panel, 0, Height - 1, Width, 1);
            Theme.DrawBlocks(g, number, 0, (Height - 8 * px) / 2, px, Theme.Text, Theme.Line);
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, Theme.S(g, 10), w, Height), Theme.Text, f);
            TextRenderer.DrawText(g, line, Theme.Small, new Rectangle(x, Theme.S(g, 31), w, Height), Theme.Dim, f);
        }
    }

    readonly Segment host = new Segment("Alojar partida"), join = new Segment("Unirme a un amigo");
    public bool Host { get { return host.Checked; } }

    /// invited: el launcher se lo ha mandado un amigo, con la dirección ya puesta. first: se abre por primera vez.
    public GuideDialog(bool hosting, bool invited, string name, bool first)
        : base(first ? "¡Hola! ¿Qué quieres hacer?" : "Primeros pasos", "", first ? "Empezar" : "Entendido", null, 330)
    {
        host.Checked = hosting; join.Checked = !hosting;
        int y = bottom + 2;
        host.SetBounds(24, y, 160, 36); join.SetBounds(184, y, 180, 36);
        Controls.Add(host); Controls.Add(join);

        const string download = "La primera vez tarda: descarga el juego.";
        Func<int, Step> named = n => new Step(n, "Pon tu nombre", "El que usas en Minecraft.", new Sample(name == "" ? "Pon tu nombre" : name, Look.Plain) { Head = name });
        Func<int, Step> played = n => new Step(n, "Pulsa JUGAR", download, new Sample("JUGAR", Look.Primary) { Block = 3 });
        Panel a = Page(y + 48, "No cierres el launcher mientras jugáis: apagarías la partida.",
            named(1), played(2),
            new Step(3, "Mándales el launcher a tus amigos", "Es un .zip con tu partida ya puesta.", new Sample("Crear launcher para amigos", Look.Plain)),
            new Step(4, "Déjales entrar", "Te avisa aquí y en el chat del juego.", new Sample("Dejar entrar", Look.Yes)));
        Panel b = Page(y + 48, "Cuando te deje entrar, Minecraft se abre solo.",
            named(1),
            invited ? new Step(2, "La dirección de tu amigo ya está puesta", "Venía en el launcher que te ha mandado.", null)
                : new Step(2, "Pega la dirección de tu amigo", "Que te la pase, o que te mande su launcher.", new Sample("Pegar", Look.Plain)),
            played(3),
            new Step(4, "Espera a que tu amigo te deje entrar", "Le sale un aviso con tu nombre. Solo pasa la primera vez.", null));
        EventHandler show = (s, e) => { a.Visible = host.Checked; b.Visible = !host.Checked; };
        host.CheckedChanged += show; show(null, null);

        ClientSize = new Size(600, ClientSize.Height); ok.Left = 376;
        Theme.Fit(this);
        host.TabIndex = 0; join.TabIndex = 1; ok.TabIndex = 2; ActiveControl = ok;
    }

    Panel Page(int y, string note, params Step[] steps)
    {
        var p = new Panel { Bounds = new Rectangle(24, y, 552, 278) };
        for (int i = 0; i < steps.Length; i++) { steps[i].Top = i * 60; p.Controls.Add(steps[i]); }
        p.Controls.Add(new Label { Text = note, ForeColor = Theme.Dim, Bounds = new Rectangle(-3, 252, 552, 22) });
        Controls.Add(p); return p;
    }
}

/// Pide el nombre de jugador.
class NameDialog : Dialog
{
    readonly Field field = new Field("Tu nombre de Minecraft");
    readonly Label error = new Label { ForeColor = Theme.RedText, Font = Theme.Small };
    public string Value { get { return field.Box.Text.Trim(); } }

    public NameDialog(string name) : base("¿Cómo te llamas en la partida?", "Si lo cambias, empiezas con otro personaje.", "Guardar", "Cancelar", 68)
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
