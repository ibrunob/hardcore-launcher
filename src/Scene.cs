using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

/// La cara de cada jugador: la de la skin que se haya puesto con /skin o, si no se sabe, una inventada a partir del nombre.
static class Heads
{
    static readonly Dictionary<string, Bitmap> made = new Dictionary<string, Bitmap>();
    static readonly Dictionary<string, KeyValuePair<DateTime, Bitmap>> real = new Dictionary<string, KeyValuePair<DateTime, Bitmap>>();
    public static event Action Changed = delegate { };

    static int Hash(string s) { uint h = 2166136261; foreach (char c in s.ToLowerInvariant()) h = (h ^ c) * 16777619; return (int)(h >> 1); }
    static readonly Color[] Hair = { Color.FromArgb(58, 36, 22), Color.FromArgb(28, 24, 26), Color.FromArgb(196, 148, 72), Color.FromArgb(142, 60, 32), Color.FromArgb(120, 118, 124) },
        Skin = { Color.FromArgb(198, 142, 106), Color.FromArgb(232, 184, 146), Color.FromArgb(142, 92, 62), Color.FromArgb(104, 66, 46) },
        Shirt = { Color.FromArgb(60, 150, 160), Color.FromArgb(176, 92, 48), Color.FromArgb(90, 132, 70), Color.FromArgb(120, 96, 170), Color.FromArgb(190, 160, 70), Color.FromArgb(76, 110, 180) };
    public static Color ShirtOf(string name) { return Shirt[Hash(name) / 31 % Shirt.Length]; }
    public static Color HairOf(string name) { return Hair[Hash(name) % Hair.Length]; }
    public static Color SkinOf(string name) { return Skin[Hash(name) / 7 % Skin.Length]; }

    static readonly string[] Face = { "HHHHHHHH", "HHHHHHHH", "HSSSSSSH", "SSSSSSSS", "SWESSEWS", "SSSNNSSS", "SSMMMMSS", "SSSSSSSS" };
    static Bitmap Make(string name)
    {
        var b = new Bitmap(8, 8);
        Color hair = HairOf(name), skin = SkinOf(name);
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
        {
            char k = Face[y][x];
            Color c = k == 'H' ? hair : k == 'W' ? Color.White : k == 'E' ? Theme.Mix(ShirtOf(name), Color.Black, 0.3) : k == 'N' ? Theme.Mix(skin, Color.Black, 0.18) : k == 'M' ? Theme.Mix(skin, Color.Black, 0.4) : skin;
            b.SetPixel(x, y, (x * 5 + y * 3) % 4 == 0 && (k == 'H' || k == 'S') ? Theme.Mix(c, Color.Black, 0.07) : c);
        }
        return b;
    }

    /// Siempre desde el hilo de la ventana. Si hay una skin nueva la baja aparte y avisa con Changed.
    public static Bitmap Get(string name)
    {
        string key = name.ToLowerInvariant();
        string file = Path.Combine(Paths.Root, "server", "config", "skinsrestorer", "players", new Guid(Auth.OfflineUuid(name)) + ".player");
        DateTime when = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
        KeyValuePair<DateTime, Bitmap> r;
        bool known = real.TryGetValue(key, out r);
        if (when != DateTime.MinValue && (!known || r.Key != when))
        {
            real[key] = new KeyValuePair<DateTime, Bitmap>(when, known ? r.Value : null);
            var ui = TaskScheduler.FromCurrentSynchronizationContext();
            Task.Run(() => Load(file)).ContinueWith(t =>
            {
                if (t.Status != TaskStatus.RanToCompletion || t.Result == null) return; // sin skin o sin internet: se queda la inventada
                real[key] = new KeyValuePair<DateTime, Bitmap>(when, t.Result);
                Changed();
            }, ui);
        }
        if (known && r.Value != null) return r.Value;
        Bitmap m;
        if (!made.TryGetValue(key, out m)) made[key] = m = Make(name);
        return m;
    }

    static string Field(string json, string name) { return Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value; }

    static Bitmap Load(string file)
    {
        string id = Field(File.ReadAllText(file), "identifier");
        if (!Regex.IsMatch(id, @"^[\w-]+$")) return null;
        string skins = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(file)), "skins");
        string skin = Directory.GetFiles(skins, id + ".*").FirstOrDefault();
        if (skin == null) return null;
        string data = Encoding.UTF8.GetString(Convert.FromBase64String(Field(File.ReadAllText(skin), "value")));
        // Las skins están en el servidor de texturas de Mojang; solo se acepta esa dirección.
        string hash = Regex.Match(data, @"""SKIN""\s*:\s*\{\s*""url""\s*:\s*""https?://textures\.minecraft\.net/texture/([0-9a-f]+)""").Groups[1].Value;
        if (hash == "") return null;
        string png = Path.Combine(Paths.Dir("caras"), hash + ".png");
        if (!File.Exists(png))
            using (var w = new WebClient()) { byte[] b = w.DownloadData("https://textures.minecraft.net/texture/" + hash); File.WriteAllBytes(png, b); }
        using (var ms = new MemoryStream(File.ReadAllBytes(png)))
        using (var full = new Bitmap(ms))
        {
            var head = new Bitmap(8, 8);
            // En las skins antiguas (64x32) el hueco del gorro venía relleno, y el juego lo ignora si no tiene nada transparente.
            bool hatOk = full.Height > 32 || Enumerable.Range(0, 64).Any(i => full.GetPixel(40 + i % 8, 8 + i / 8).A < 128);
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
            {
                Color hat = full.GetPixel(40 + x, 8 + y);
                head.SetPixel(x, y, hatOk && hat.A > 127 ? hat : full.GetPixel(8 + x, 8 + y));
            }
            return head;
        }
    }

    public static void Draw(Graphics g, string name, int x, int y, int size)
    {
        var old = g.InterpolationMode; var off = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(Get(name), new Rectangle(x, y, size, size), 0, 0, 8, 8, GraphicsUnit.Pixel);
        g.InterpolationMode = old; g.PixelOffsetMode = off;
    }
}

/// El paisaje de arriba. Cada mundo tiene el suyo, con una lápida por cada intento perdido
/// y, si el servidor está encendido, una hoguera con quienes estén dentro.
class Scene : Control
{
    const int Cell = 5, W = 180, H = 50; // celdas; la vista mide 900x250
    string seed = "", title = "", subtitle = ""; int graves; bool fire; string[] people = new string[0];
    Bitmap art;

    public Scene()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Theme.Back;
    }
    public void Show(string seed, int graves, bool fire, string[] people, string title, string subtitle)
    {
        if (seed != this.seed || graves != this.graves || fire != this.fire || !people.SequenceEqual(this.people)) { if (art != null) art.Dispose(); art = null; }
        else if (title == this.title && subtitle == this.subtitle) return;
        this.seed = seed; this.graves = graves; this.fire = fire; this.people = people; this.title = title; this.subtitle = subtitle;
        AccessibleName = title + ". " + subtitle;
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
        int shown = Math.Min(graves, spots.Count - 3);
        for (int i = 0; i < shown; i++) Grave(b, spots[i], top);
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
        TextRenderer.DrawText(g, "Minecraft Hardcore", Theme.Heading, new Point(m + Theme.S(g, 36), Theme.S(g, 20)), Theme.Text, TextFormatFlags.NoPadding);
        Theme.DrawBlocks(g, title, m, Theme.S(g, 170), Theme.S(g, title.Length > 12 ? 4 : 5), Theme.Text, Color.FromArgb(30, 14, 18));
        TextRenderer.DrawText(g, subtitle, Theme.Body, new Rectangle(m, Theme.S(g, 217), Theme.S(g, 560), Theme.S(g, 24)), Color.FromArgb(214, 210, 208), TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// Una fila de la lista: cara, nombre, si está dentro y cuántas veces ha muerto.
class PlayerRow : Control
{
    public readonly string Player; readonly bool me;
    public bool Online; public int Deaths; public bool Running;
    public readonly BlockButton Remove;

    public PlayerRow(string name, bool me)
    {
        Player = name; this.me = me; BackColor = Theme.Back;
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
            TextRenderer.DrawText(g, "dentro", Theme.Small, new Rectangle(x + d + Theme.S(g, 8), 0, Theme.S(g, 70), Height), Theme.Green, f);
        }
        string deaths = Deaths == 0 ? "sin muertes" : Deaths == 1 ? "1 muerte" : Deaths + " muertes";
        TextRenderer.DrawText(g, deaths, Theme.Small, new Rectangle(right - Theme.S(g, 110), 0, Theme.S(g, 110), Height), Deaths == 0 ? Theme.Dim : Theme.RedText, f | TextFormatFlags.Right);
        Theme.Fill(g, Theme.Panel, 0, Height - 1, Width, 1);
    }
}
