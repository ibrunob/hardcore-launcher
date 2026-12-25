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
        string missing = !Game.HasSkins(id) ? "Sin /skin, cronómetro, vida compartida ni repeticiones." : !Game.HasTimer(id) ? "Sin cronómetro, vida compartida ni repeticiones." : !Game.HasReplays(id) ? "Sin repeticiones de las muertes." : "";
        string change = world == null || world == id ? "" : Game.Number(id) < Game.Number(world) ? "Habría que empezar otro mundo: el vuestro es de la " + world + "." : "Habría que actualizar vuestro mundo, que es de la " + world + ".";
        return (change + " " + missing).Trim();
    }
}

/// Reglas del próximo mundo, y de los que vengan detrás.
class RulesDialog : Dialog
{
    readonly HeartPicker lives = new HeartPicker { AccessibleName = "Vidas del equipo" };
    readonly Toggle shared = new Toggle("Vida compartida") { Far = true, Font = Theme.Strong };
    readonly Field seed = new Field("Al azar");
    readonly ToolTip tip = new ToolTip();
    public Rules Value { get { return new Rules { lives = lives.Value, shared = shared.Checked, seed = seed.Box.Text }.Clean(); } }

    /// world: ya hay un mundo, y aceptar es dejarlo por otro. canShare: la versión con la que se va a jugar admite la vida compartida.
    public RulesDialog(Rules now, bool world, bool running, bool canShare)
        : base(world ? "¿Empezar otro mundo?" : "Reglas del mundo", world ? (running ? "Se para el servidor y sale todo el mundo. " : "") + "El actual se guarda en «mundos_anteriores»." : "",
            world ? "Empezar otro" : "Guardar", world ? "Seguir en este" : "Cancelar", 146)
    {
        lives.Value = now.lives; shared.Checked = now.shared && canShare; seed.Box.Text = now.seed;
        if (!canShare) { shared.Text = "Vida compartida (desde la 26.1)"; shared.Enabled = false; }
        int y = bottom + 14;
        Caption("Vidas del equipo", y); lives.SetBounds(269, y + 2, 160, 36);
        shared.SetBounds(24, y + 46, 400, 40);
        Caption("Semilla", y + 92); seed.SetBounds(224, y + 94, 200, 36);
        Controls.Add(lives); Controls.Add(shared); Controls.Add(seed);
        seed.Box.MaxLength = 40; seed.Box.AccessibleName = "Semilla";
        // Lo que no vale en una semilla no llega a escribirse.
        seed.Box.TextChanged += (s, e) =>
        {
            string t = Regex.Replace(seed.Box.Text, @"[^\w \-]", ""); if (t == seed.Box.Text) return;
            int at = Math.Max(0, seed.Box.SelectionStart - (seed.Box.TextLength - t.Length)); seed.Box.Text = t; seed.Box.SelectionStart = at;
        };
        tip.SetToolTip(lives, "Muertes que aguantáis entre todos antes de perder el mundo");
        tip.SetToolTip(shared, "El daño que recibe uno lo recibís todos");
        tip.SetToolTip(seed.Box, "Se repite en cada intento");
        Theme.Fit(this);
        lives.TabIndex = 0; shared.TabIndex = 1; seed.TabIndex = 2; ok.TabIndex = 3; no.TabIndex = 4; ActiveControl = lives;
        if (world) AcceptButton = null; // que un Intro en la semilla no se lleve el mundo por delante
    }
    void Caption(string text, int y) { Controls.Add(new Label { Text = text, Font = Theme.Strong, TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(22, y, 190, 40) }); }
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
