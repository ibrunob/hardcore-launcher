using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

/// El paisaje de arriba. Cada mundo tiene el suyo, con una lápida por cada intento perdido, una bandera por cada uno superado
/// y, si el servidor está encendido, una hoguera con quienes estén dentro.
class Scene : Control
{
    const int Cell = 5, W = 180, H = 50; // celdas; la vista mide 900x250
    string seed = "", title = "", subtitle = ""; int graves, flags, lives = 1, left = 1; bool fire; string[] people = new string[0];
    Bitmap art;

    public Scene()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Theme.Back; TabStop = false;
    }
    /// lives y left: las vidas del equipo y las que quedan; con una sola no se pintan.
    public void Show(string seed, int graves, int flags, bool fire, string[] people, string title, string subtitle, int lives = 1, int left = 1)
    {
        if (seed != this.seed || graves != this.graves || flags != this.flags || fire != this.fire || !people.SequenceEqual(this.people)) { if (art != null) art.Dispose(); art = null; }
        else if (title == this.title && subtitle == this.subtitle && lives == this.lives && left == this.left) return;
        this.lives = lives; this.left = left; this.flags = flags;
        this.seed = seed; this.graves = graves; this.fire = fire; this.people = people; this.title = title; this.subtitle = subtitle;
        AccessibleName = title + ". " + (lives > 1 ? "Vidas: " + left + " de " + lives + ". " : "") + subtitle;
        Invalidate();
    }

    static readonly Color Night = Color.FromArgb(17, 20, 36), Dusk = Color.FromArgb(74, 40, 62), Ember = Color.FromArgb(206, 92, 58), Glow = Color.FromArgb(250, 172, 96),
        Far = Color.FromArgb(84, 44, 60), Near = Color.FromArgb(48, 34, 50), Grass = Color.FromArgb(72, 98, 56), Dirt = Color.FromArgb(66, 49, 42), Stone = Color.FromArgb(150, 152, 158);

    /// Relieve suave: alturas al azar cada «step» celdas, unidas por escalones.
    static int[] Hills(Random r, int low, int high, int step)
    {
        var knots = Enumerable.Range(0, W / step + 3).Select(i => low + r.NextDouble() * (high - low)).ToArray();
        return Enumerable.Range(0, W).Select(x =>
        {
            double t = x % step / (double)step; t = t * t * (3 - 2 * t);
            return (int)Math.Round(knots[x / step] * (1 - t) + knots[x / step + 1] * t);
        }).ToArray();
    }

    Bitmap Paint_()
    {
        uint h = 2166136261; foreach (char c in seed) h = (h ^ c) * 16777619;
        var r = new Random((int)(h >> 1));
        var b = new Bitmap(W, H);
        int[] far = Hills(r, 20, 28, 22), near = Hills(r, 25, 31, 15), top = Hills(r, 29, 33, 26);

        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            // Bandas de color con un poco de trama, como un cielo de pocos colores.
            double t = Math.Min(1, (y + ((x + y) % 2) * 0.8) / 30.0); t = Math.Floor(t * 11) / 11;
            b.SetPixel(x, y, t < 0.55 ? Theme.Mix(Night, Dusk, t / 0.55) : Theme.Mix(Dusk, Ember, (t - 0.55) / 0.45));
        }
        for (int i = 0; i < 34; i++) { int x = r.Next(W), y = r.Next(15); if (x < 48 && y > 1 && y < 11) continue; b.SetPixel(x, y, Theme.Mix(b.GetPixel(x, y), Color.White, 0.25 + r.NextDouble() * 0.5)); }
        int sun = r.Next(78, 126), rise = far[sun + 4] - 9;
        for (int y = 0; y < 9; y++) for (int x = 0; x < 9; x++) if (rise + y < H) b.SetPixel(sun + x, rise + y, Theme.Mix(Glow, Color.White, x > 1 && x < 7 && y > 1 && y < 7 ? 0.45 : 0.1));

        for (int x = 0; x < W; x++)
        {
            for (int y = far[x]; y < H; y++) b.SetPixel(x, y, Far);
            for (int y = near[x]; y < H; y++) b.SetPixel(x, y, Near);
            for (int y = top[x]; y < H; y++)
            {
                int d = y - top[x]; double deep = Math.Min(1, d / 15.0), grain = r.NextDouble() * 0.16;
                Color c = d == 0 ? Theme.Mix(Grass, Color.White, 0.12) : d == 1 || d == 2 && r.Next(2) == 0 ? Grass : Dirt;
                b.SetPixel(x, y, Theme.Mix(Theme.Mix(c, Color.Black, grain), Theme.Back, deep));
            }
        }

        // Sitios libres sobre la hierba, dejando hueco para la hoguera.
        int camp = 112;
        var spots = Enumerable.Range(1, 19).Select(i => i * 9 + r.Next(4) - 1).Where(x => x < W - 6 && (x < camp - 12 || x > camp + 22)).OrderBy(x => r.Next()).ToList();
        int shown = Math.Min(graves + flags, spots.Count - 3);
        for (int i = 0; i < shown; i++) if (i < flags) Flag(b, spots[i], top); else Grave(b, spots[i], top);
        for (int i = shown; i < Math.Min(spots.Count, shown + 3); i++) Tree(b, spots[i], top, r);

        if (fire)
        {
            int g = top[camp];
            for (int dy = -7; dy <= 4; dy++) for (int dx = -14; dx <= 14; dx++)
            {
                double d = Math.Sqrt(dx * dx / 3.0 + dy * dy * 1.4);
                if (d < 8) Blend(b, camp + dx, g + dy, Glow, 0.34 * (1 - d / 8));
            }
            Set(b, camp - 1, g - 1, Color.FromArgb(96, 62, 38)); Set(b, camp, g - 1, Color.FromArgb(120, 78, 46)); Set(b, camp + 1, g - 1, Color.FromArgb(96, 62, 38));
            Set(b, camp - 1, g - 2, Ember); Set(b, camp, g - 2, Color.FromArgb(255, 226, 130)); Set(b, camp + 1, g - 2, Ember); Set(b, camp, g - 3, Glow); Set(b, camp, g - 4, Ember);
            for (int i = 0; i < Math.Min(people.Length, 8); i++) Person(b, camp + (i % 2 == 0 ? 1 : -1) * (5 + i / 2 * 4), top, people[i]);
        }
        return b;
    }

    static void Set(Bitmap b, int x, int y, Color c) { if (x >= 0 && y >= 0 && x < W && y < H) b.SetPixel(x, y, c); }
    static void Blend(Bitmap b, int x, int y, Color c, double t) { if (x >= 0 && y >= 0 && x < W && y < H) b.SetPixel(x, y, Theme.Mix(b.GetPixel(x, y), c, t)); }

    static void Grave(Bitmap b, int x, int[] top)
    {
        int g = top[x + 1]; Color dark = Theme.Mix(Stone, Color.Black, 0.35);
        for (int y = 1; y <= 5; y++) for (int i = 0; i < 4; i++)
        {
            if (y == 5 && (i == 0 || i == 3)) continue;
            Set(b, x + i, g - y, i == 3 ? dark : y == 5 || i == 0 ? Theme.Mix(Stone, Color.White, 0.2) : Stone);
        }
        Set(b, x + 1, g - 3, dark); Set(b, x + 2, g - 3, dark);
        Set(b, x + 3, top[x + 3] - 1, dark); Set(b, x - 1, g - 1, Theme.Mix(Grass, Color.White, 0.1)); // apoyada aunque haya un escalón
    }
    static void Flag(Bitmap b, int x, int[] top)
    {
        int g = top[x]; Color cloth = Theme.Green;
        for (int y = 1; y <= 9; y++) Set(b, x, g - y, Theme.Mix(Stone, Color.White, 0.25));
        for (int y = 5; y <= 8; y++) for (int i = 1; i <= 5; i++) if (i < 5 || y == 5 || y == 8) Set(b, x + i, g - y, y == 5 ? Theme.Mix(cloth, Color.Black, 0.25) : cloth);
    }
    static void Tree(Bitmap b, int x, int[] top, Random r)
    {
        int g = top[x], h = 4 + r.Next(3);
        for (int y = 1; y <= h; y++) Set(b, x, g - y, Color.FromArgb(74, 52, 38));
        for (int y = 0; y < 4; y++) for (int i = -(y < 2 ? 2 : 1); i <= (y < 2 ? 2 : 1); i++)
            Set(b, x + i, g - h - y, Theme.Mix(Color.FromArgb(44, 66, 42), Color.Black, r.NextDouble() * 0.3));
    }
    static void Person(Bitmap b, int x, int[] top, string name)
    {
        int g = top[x]; Color shirt = Heads.ShirtOf(name), pants = Color.FromArgb(52, 50, 84);
        for (int i = 0; i < 2; i++)
        {
            Set(b, x + i, g - 7, Heads.HairOf(name)); Set(b, x + i, g - 6, Heads.SkinOf(name));
            for (int y = 3; y <= 5; y++) Set(b, x + i, g - y, i == 0 ? shirt : Theme.Mix(shirt, Color.Black, 0.15));
            Set(b, x + i, g - 2, pants); Set(b, x + i, g - 1, pants);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width == 0) return;
        Graphics g = e.Graphics;
        if (art == null) art = Paint_();
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(art, ClientRectangle, 0, 0, W, H, GraphicsUnit.Pixel);
        g.PixelOffsetMode = PixelOffsetMode.Default;

        int m = Theme.S(g, 28);
        Theme.DrawHeart(g, m, Theme.S(g, 19), Theme.S(g, 4));
        TextRenderer.DrawText(g, "Hardcore Launcher", Theme.Heading, new Point(m + Theme.S(g, 36), Theme.S(g, 20)), Theme.Text, TextFormatFlags.NoPadding);
        int px = Theme.S(g, title.Length > 12 ? 4 : 5), y = Theme.S(g, subtitle == "" ? 182 : 170);
        Theme.DrawBlocks(g, title, m, y, px, Theme.Text, Color.FromArgb(30, 14, 18));
        if (lives > 1) for (int i = 0, hx = Theme.S(g, 3); i < lives; i++) Theme.DrawHeart(g, m + Theme.BlockWidth(title, px) + Theme.S(g, 20 + i * 25), y + (7 * px - 7 * hx) / 2, hx, i < left);
        TextRenderer.DrawText(g, subtitle, Theme.Body, new Rectangle(m, Theme.S(g, 217), Theme.S(g, 560), Theme.S(g, 24)), Color.FromArgb(214, 210, 208), TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// Una fila de la lista: cara, nombre, si está dentro y cuántas veces ha muerto.
class PlayerRow : Control
{
    public readonly string Player; readonly bool me;
    public string Via = ""; // cómo está su conexión
    public bool Online; public int Deaths; public bool Running;
    public readonly BlockButton Remove;

    public PlayerRow(string name, bool me)
    {
        Player = name; this.me = me; BackColor = Theme.Back; TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        if (!me) { Remove = new BlockButton("Quitar", Look.Quiet) { Font = Theme.Small, AccessibleName = "Quitar a " + name }; Controls.Add(Remove); }
    }
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (Remove != null) { int w = Height * 3 / 2; Remove.SetBounds(Width - w, 1, w, Height - 2); } }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; int head = Theme.S(g, 28), y = (Height - head) / 2, x = head + Theme.S(g, 12), right = Width - Height * 3 / 2 - Theme.S(g, 8);
        Heads.Draw(g, Player, 0, y, head);
        if (Running && !Online) Theme.Fill(g, Color.FromArgb(120, Theme.Back), 0, y, head, head);
        const TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        int w = TextRenderer.MeasureText(g, Player, Theme.Strong, Size.Empty, f).Width;
        TextRenderer.DrawText(g, Player, Theme.Strong, new Rectangle(x, 0, w + 4, Height), Theme.Text, f);
        x += w + Theme.S(g, 8);
        if (me) { TextRenderer.DrawText(g, "tú", Theme.Small, new Rectangle(x, 0, 60, Height), Theme.Dim, f); x += Theme.S(g, 22); }
        if (Online)
        {
            int d = Theme.S(g, 8);
            Theme.Fill(g, Theme.Green, x + 2, (Height - d) / 2 + 1, d, d);
            TextRenderer.DrawText(g, Via == "" ? "dentro" : "dentro, " + Via, Theme.Small, new Rectangle(x + d + Theme.S(g, 8), 0, Theme.S(g, 170), Height), Theme.Green, f);
        }
        string deaths = Deaths == 0 ? "" : Deaths == 1 ? "1 muerte" : Deaths + " muertes";
        TextRenderer.DrawText(g, deaths, Theme.Small, new Rectangle(right - Theme.S(g, 110), 0, Theme.S(g, 110), Height), Theme.RedText, f | TextFormatFlags.Right);
        Theme.Fill(g, Theme.Panel, 0, Height - 1, Width, 1);
    }
}
