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
