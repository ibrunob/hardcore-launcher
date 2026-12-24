using System;
using System.Drawing;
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
