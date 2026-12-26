using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

/// Una copia del mundo en un momento dado, con lo que hace falta para seguir la partida en otro PC.
class Copy
{
    public class Entry
    {
        public string p, h; // ruta con «/»; SHA-1 de cada bloque, seguidos y en base64
        public long n, t;   // tamaño y fecha
    }
    public static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static long Now { get { return (long)(DateTime.UtcNow - Epoch).TotalSeconds; } }

    public string id, world, version, friends = "";
    public long epoch, since, taken; // cuándo se encendió la partida, cuándo empezó el mundo y cuándo se hizo la copia
    public int seq, past;
    public Dictionary<string, int> deaths = new Dictionary<string, int>();
    public Runs runs; // el historial; null si la hizo un launcher que aún no lo llevaba
    public List<Entry> files = new List<Entry>();

    public string Key { get { return epoch + "-" + seq; } }
    public bool NewerThan(Copy o) { return o == null || epoch > o.epoch || (epoch == o.epoch && seq > o.seq); }
    public Entry Find(string p) { return files.FirstOrDefault(f => f.p == p); }

    /// Solo datos del mundo y de las skins, y siempre dentro de su carpeta: puede venir de otro PC.
    public static bool Safe(string p)
    {
        return p.Length < 200 && Regex.IsMatch(p, @"\A(world|skins/players|skins/skins)(/[\w+%()\-][\w .+%()\-]*)+\z") && !Regex.IsMatch(p, @"[. ](/|\z)|\.(exe|dll|jar|bat|cmd|ps1|lnk)\z", RegexOptions.IgnoreCase);
    }

    /// Comprueba que lo que ha llegado tiene sentido antes de usarlo.
    public static Copy Parse(object o)
    {
        var c = Json.Convert<Copy>(o);
        if (c == null || !PartyInfo.ValidId(c.id) || c.epoch <= 0 || c.seq <= 0 || c.files == null || c.files.Count > 200000 || !Regex.IsMatch(c.version ?? "", @"\A[\w.\- ]{1,40}\z")
            || c.files.Any(f => f == null || f.p == null || !Safe(f.p) || f.n < 0 || f.t < 0 || f.h == null) || c.files.Sum(f => (double)f.n) > 30e9
            || c.files.Select(f => f.p.ToLowerInvariant()).Distinct().Count() != c.files.Count || c.files.Any(f => c.Hashes(f).Length != Copies.Blocks(f.n) * 20))
            throw new IOException("Copia no válida");
        c.friends = string.Join(", ", (c.friends ?? "").Split(',').Select(n => n.Trim()).Where(Auth.ValidName));
        c.deaths = (c.deaths ?? new Dictionary<string, int>()).Where(kv => Auth.ValidName(kv.Key)).ToDictionary(kv => kv.Key, kv => Math.Max(0, kv.Value));
        c.past = Math.Max(0, Math.Min(c.past, 100000)); c.since = Math.Max(0, Math.Min(c.since, Now));
        if (c.runs != null) c.runs = Runs.Clean(c.runs);
        return c;
    }
    public byte[] Hashes(Entry e) { try { return Convert.FromBase64String(e.h); } catch (FormatException) { return new byte[1]; } }
}

/// Las copias de una partida guardadas en este PC. Entre una y la siguiente solo se escribe, y solo se manda, lo que cambia.
class Copies
{
    const int Block = 65536;
    /// Bytes por segundo al mandarlas mientras se juega, para no quitarle la conexión al juego. 0: sin límite.
    public volatile int Rate = 2 << 20;

    readonly string root;
    volatile Copy latest;
    readonly object taking = new object();
    public Copy Latest { get { return latest; } }

    public Copies(string id) : this(id, Paths.Dir("relevo", id)) { }
    /// La carpeta tiene que llamarse como la partida.
    public Copies(string id, string root)
    {
        this.root = root;
        foreach (string d in Directory.GetDirectories(root))
            try
            {
                if (!Path.GetFileName(d).StartsWith("nueva-")) { var c = Copy.Parse(Json.Parse(File.ReadAllText(Path.Combine(d, "copia.json")))); if (c.Key == Path.GetFileName(d) && c.id == id) { if (c.NewerThan(latest)) latest = c; continue; } }
                Directory.Delete(d, true);
            }
            catch (Exception) { }
    }
    /// Corto: en Windows una ruta no puede pasar de 260 letras, y las de dentro del mundo ya son largas.
    static string Fresh() { return "nueva-" + Guid.NewGuid().ToString("N").Substring(0, 6); }
    public string Folder(Copy c) { return Path.Combine(root, c.Key); }

    public static long Blocks(long size) { return (size + Block - 1) / Block; }

    /// Copia el mundo. c llega con los datos y sale con los archivos.
    public Copy Take(string world, Copy c)
    {
        lock (taking)
        {
            Copy old = latest; string tmp = Path.Combine(root, Fresh());
            try
            {
                Add(c, old, tmp, "world", world);
                foreach (string d in new[] { "players", "skins" }) Add(c, old, tmp, "skins/" + d, Paths.InServer("config", "skinsrestorer", d));
                return Finish(c, tmp);
            }
            catch (Exception) { Discard(tmp); throw; }
        }
    }

    void Add(Copy c, Copy old, string tmp, string prefix, string dir)
    {
        foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            string p = prefix + f.Substring(dir.Length).Replace('\\', '/');
            if (p.EndsWith("/session.lock") || p.EndsWith(".tmp") || !Copy.Safe(p)) continue;
            string to = Path.Combine(tmp, p); Directory.CreateDirectory(Path.GetDirectoryName(to));
            try
            {
                // Preguntando archivo por archivo: la lista de la carpeta da fechas atrasadas de los que están abiertos.
                long t = File.GetLastWriteTimeUtc(f).Ticks;
                Copy.Entry had = old == null ? null : old.Find(p);
                if (had != null && had.t == t && had.n == Length(f) && Link(Path.Combine(Folder(old), p), to)) { c.files.Add(had); continue; }
                long n = 0; var hashes = new MemoryStream();
                using (var sha = SHA1.Create())
                using (var from = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var o = File.Create(to))
                {
                    var b = new byte[Block];
                    for (int k; (k = Full(from, b)) > 0; n += k) { o.Write(b, 0, k); hashes.Write(sha.ComputeHash(b, 0, k), 0, 20); }
                }
                File.SetLastWriteTimeUtc(to, new DateTime(t, DateTimeKind.Utc));
                c.files.Add(new Copy.Entry { p = p, n = n, t = t, h = Convert.ToBase64String(hashes.ToArray()) });
            }
            catch (FileNotFoundException) { } // temporal que ya no está
        }
    }
    static long Length(string f) { return new FileInfo(f).Length; }
    static int Full(Stream s, byte[] b) { int n = 0; for (int k; n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0; ) n += k; return n; }

    static bool Link(string from, string to) { return Native.HardLink(from, to); }

    Copy Finish(Copy c, string tmp)
    {
        Copy old = latest;
        File.WriteAllText(Path.Combine(tmp, "copia.json"), Json.Write(c));
        for (int i = 0; ; i++)
            try { Directory.Move(tmp, Folder(c)); break; }
            catch (IOException) { if (i == 20) throw; Thread.Sleep(250); } // el antivirus
        latest = c;
        foreach (string d in Directory.GetDirectories(root)) if (Path.GetFileName(d) != c.Key && (old == null || Path.GetFileName(d) != old.Key)) Discard(d);
        return c;
    }
    static void Discard(string d) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (Exception) { } }

    // ---------- de un PC a otro ----------

    /// Trae la última copia del otro launcher. Con progreso, de 0 a 1.
    public Copy Pull(Wire w, Action<double> progress)
    {
        lock (taking)
        {
            w.Send(new { get = "list" });
            Copy c = Copy.Parse(w.Read()), old = latest;
            if (c.id != Path.GetFileName(root)) throw new IOException("Es de otra partida");
            if (!c.NewerThan(old)) return old;
            if (new DriveInfo(root).AvailableFreeSpace < c.files.Sum(f => f.n) + (2L << 30)) throw new UserError("No queda sitio en el disco para guardar la copia del mundo.");
            string tmp = Path.Combine(root, Fresh()); Directory.CreateDirectory(tmp);
            try
            {
                // Qué bloques faltan.
                var todo = new List<Tuple<int, List<long>>>(); long total = 0, done = 0;
                for (int i = 0; i < c.files.Count; i++)
                {
                    var f = c.files[i]; string to = Path.Combine(tmp, f.p); Directory.CreateDirectory(Path.GetDirectoryName(to));
                    var had = old == null ? null : old.Find(f.p);
                    if (had != null && had.h == f.h && had.n == f.n && had.t == f.t && Link(Path.Combine(Folder(old), f.p), to)) continue;
                    byte[] a = c.Hashes(f), b = had == null ? new byte[0] : old.Hashes(had);
                    var need = new List<long>();
                    for (long k = 0; k < Blocks(f.n); k++) if (!Same(a, b, k)) need.Add(k);
                    todo.Add(Tuple.Create(i, need)); total += need.Count;
                }
                using (var sha = SHA1.Create())
                    foreach (var job in todo)
                    {
                        var f = c.files[job.Item1]; byte[] h = c.Hashes(f), buf = new byte[Block]; string to = Path.Combine(tmp, f.p), from = old == null ? null : Path.Combine(Folder(old), f.p);
                        using (var o = File.Create(to))
                        using (var had = from != null && File.Exists(from) ? File.OpenRead(from) : Stream.Null)
                        {
                            o.SetLength(f.n);
                            var need = new HashSet<long>(job.Item2);
                            for (long k = 0; k < Blocks(f.n); k++)
                            {
                                if (need.Contains(k)) continue;
                                int n = (int)Math.Min(Block, f.n - k * Block);
                                had.Position = o.Position = k * Block; if (Full(had, buf) < n) throw new IOException("Copia anterior estropeada");
                                o.Write(buf, 0, n);
                            }
                            for (int at = 0; at < job.Item2.Count; at += 32)
                            {
                                var part = job.Item2.Skip(at).Take(32).ToList();
                                w.Send(new { get = "blocks", key = c.Key, file = job.Item1, blocks = part });
                                foreach (long k in part)
                                {
                                    int n = (int)Math.Min(Block, f.n - k * Block);
                                    w.Read(buf, n);
                                    if (!sha.ComputeHash(buf, 0, n).SequenceEqual(h.Skip((int)k * 20).Take(20))) throw new IOException("Bloque estropeado");
                                    o.Position = k * Block; o.Write(buf, 0, n);
                                    if (progress != null) progress((double)++done / total);
                                }
                            }
                        }
                        File.SetLastWriteTimeUtc(to, new DateTime(f.t, DateTimeKind.Utc));
                    }
                return Finish(c, tmp);
            }
            catch (Exception) { Discard(tmp); throw; }
        }
    }
    static bool Same(byte[] a, byte[] b, long k)
    {
        long i = k * 20; if (i + 20 > b.Length) return false;
        for (int j = 0; j < 20; j++) if (a[i + j] != b[i + j]) return false;
        return true;
    }

    /// Atiende a otro launcher que está trayéndose la copia.
    public void Serve(Wire w)
    {
        Copy c = latest; w.Timeout = 60000;
        var buf = new byte[Block]; DateTime start = DateTime.UtcNow; long sent = 0;
        while (true)
        {
            object q = w.Read();
            if (q.Str("get") == "list") { c = latest; if (c == null) return; w.Send(c); continue; }
            if (q.Str("get") != "blocks" || c == null || q.Str("key") != c.Key) return;
            var f = c.files[int.Parse(q.Str("file"))];
            using (var s = File.OpenRead(Path.Combine(Folder(c), f.p)))
                foreach (object b in q.Arr("blocks"))
                {
                    long k = Convert.ToInt64(b); if (k < 0 || k >= Blocks(f.n)) return;
                    s.Position = k * Block; int n = Full(s, buf);
                    w.Send(buf, n); sent += n;
                    int rate = Rate;
                    if (rate > 0) { double early = (double)sent / rate - (DateTime.UtcNow - start).TotalSeconds; if (early > 0) Thread.Sleep((int)Math.Min(2000, early * 1000)); else if (early < -1) { start = DateTime.UtcNow; sent = 0; } }
                }
        }
    }
}
