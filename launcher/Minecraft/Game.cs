using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

/// Descarga Minecraft y Java de los servidores de Mojang y arranca el juego.
class Game
{
    const string Manifest = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    const string JavaManifest = "https://launchermeta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";

    public readonly string Id;
    readonly object json;
    string javaDir;

    Game(string id, object json) { Id = id; this.json = json; }

    public string Java(bool window) { return Path.Combine(javaDir, "bin", window ? "javaw.exe" : "java.exe"); }
    string ClientJar { get { return Path.Combine(Paths.Dir("versions", Id), "client.jar"); } }
    public string ServerJar { get { return Path.Combine(Paths.Dir("versions", Id), "server.jar"); } }

    static string ManifestText() { return Net.GetCached(Manifest, Path.Combine(Paths.Dir("versions"), "manifest.json")); }
    public static string LatestId() { return Json.Parse(ManifestText()).Str("latest", "release"); }

    // ---------- qué se puede jugar ----------

    /// Las versiones se comparan por número: 1.21.11 va antes que 26.1.
    public static Version Number(string id) { Version v; return Version.TryParse(id, out v) ? v : new Version(99, 0); }
    /// Hasta la 1.20.5 no se puede pasar a los jugadores a otro mundo ni a otro PC sin que salgan del juego.
    static readonly Version Oldest = new Version(1, 20, 5);
    /// Las que se pueden alojar, de la más nueva a la más antigua.
    public static List<string> Playable()
    {
        return Json.Parse(ManifestText()).Arr("versions").Where(v => v.Str("type") == "release").Select(v => v.Str("id")).Where(id => Number(id) >= Oldest).OrderByDescending(Number).ToList();
    }
    /// SkinsRestorer no está para las anteriores.
    public static bool HasSkins(string id) { return Number(id) >= new Version(1, 21, 6); }
    /// Los mods propios usan los nombres de Minecraft tal cual, y antes de la 26.1 venían ofuscados.
    public static bool HasHeads(string id) { return Number(id) >= new Version(26, 1); }
    /// El de las repeticiones está escrito para la 26.4.
    public static bool HasReplays(string id) { return Number(id) >= new Version(26, 4); }
    /// El de la vida compartida.
    public static bool HasShared(string id) { return Number(id) >= new Version(26, 1); }
    /// El del cronómetro, que va en el juego de cada uno.
    public static bool HasTimer(string id) { return Number(id) >= new Version(26, 1); }
    /// El de fullbright, que va en el juego de cada uno.
    public static bool HasFullbright(string id) { return Number(id) >= new Version(26, 1); }
    /// El buscador de semillas filtradas (MCSR), escrito para la 26.4.
    public static bool HasFilteredSeeds(string id) { return Number(id) >= new Version(26, 4); }

    /// La última versión descargada con servidor incluido. Null si no hay ninguna.
    public static string InstalledId()
    {
        return new DirectoryInfo(Paths.Dir("versions")).GetDirectories()
            .Where(d => new[] { "version.json", "client.jar", "server.jar" }.All(f => File.Exists(Path.Combine(d.FullName, f))))
            .OrderByDescending(d => File.GetCreationTimeUtc(Path.Combine(d.FullName, "server.jar"))).Select(d => d.Name).FirstOrDefault();
    }

    public static Game Load(string id)
    {
        var v = Json.Parse(ManifestText()).Arr("versions").FirstOrDefault(x => x.Str("id") == id);
        if (v == null) throw new UserError("El servidor usa la versión «" + id + "», que no existe en Mojang.");
        return new Game(id, Json.Parse(Net.GetCached(v.Str("url"), Path.Combine(Paths.Dir("versions"), id, "version.json"))));
    }

    public void Install(bool server, Action<string, double> progress)
    {
        progress("Comprobando archivos…", -1);
        InstallJava(progress);

        var jobs = new List<FileJob> { Untouched(new FileJob(json.At("downloads", "client"), ClientJar)) };
        if (server) jobs.Add(new FileJob(json.At("downloads", "server"), ServerJar));
        foreach (object lib in Libraries()) jobs.Add(new FileJob(lib, LibPath(lib)));
        Net.DownloadAll(jobs, "Minecraft " + Id, progress);

        object idx = json.At("assetIndex");
        var idxJob = Untouched(new FileJob(idx, Path.Combine(Paths.Dir("assets", "indexes"), idx.Str("id") + ".json")));
        Net.DownloadAll(new[] { idxJob }, "Recursos", progress);
        string objects = Paths.Dir("assets", "objects");
        Net.DownloadAll(Json.Parse(File.ReadAllText(idxJob.Path)).Map("objects").Values.Select(o =>
        {
            string h = o.Str("hash");
            return new FileJob("https://resources.download.minecraft.net/" + h.Substring(0, 2) + "/" + h,
                Path.Combine(objects, h.Substring(0, 2), h), h, long.Parse(o.Str("size")));
        }), "Sonidos y recursos", progress);

        fabric = null; sodium = null;
        if (failed == Id) return;
        try { fabric = Fabric(progress); }
        catch (Exception) { return; } // sin Fabric para esta versión, o sin poder descargarlo, se juega igual
        if (UseSodium) try { sodium = Sodium(progress); }
        catch (Exception) { } // a una versión recién salida le falta unos días
    }

    // ---------- los mods del juego: cronómetro, fullbright y Sodium ----------

    /// Con qué se abre el juego para que cargue los mods. Null si se abre el normal.
    object fabric;
    /// El interruptor de Sodium.
    public static volatile bool UseSodium = true;
    /// El interruptor de Fullbright.
    public static volatile bool UseFullbright = true;
    /// El mod que hace que vaya más fluido. Null si no se puede usar.
    byte[] sodium;
    /// La versión en la que el juego no ha llegado a abrirse: hasta reiniciar el launcher va sin Sodium, o sin ningún mod.
    static volatile string noSodium, failed;
    /// El juego se ha cerrado al arrancar por culpa de un mod. Si se vuelve a abrir, irá sin él.
    public volatile bool Fell;

    byte[] Sodium(Action<string, double> progress)
    {
        var j = Untouched(Skins.Mod("sodium", Id, Path.Combine(Paths.Dir("versions", Id), "sodium.jar")));
        string[] last = File.Exists(SodiumFails) ? File.ReadAllLines(SodiumFails) : new string[0];
        if (last.Length > 1 && last[0] == j.Sha1) return null; // ya ha fallado dos veces: se espera a que saquen otro
        Net.DownloadAll(new[] { j }, "Sodium", progress);
        sodiumHash = j.Sha1;
        byte[] b = File.ReadAllBytes(j.Path);
        using (var sha = SHA1.Create()) if (BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant() != j.Sha1) throw new IOException("Sodium no es el original.");
        return b;
    }
    string sodiumHash;
    /// Una línea por cada vez seguida que el juego no se ha abierto con ese Sodium: con algunas tarjetas gráficas no puede.
    string SodiumFails { get { return Path.Combine(Paths.Dir("versions", Id), "sodium-falla.txt"); } }

    object Fabric(Action<string, double> progress)
    {
        string loader = Skins.Loader(Id);
        object p = Json.Parse(Net.GetCached(Skins.Meta + "loader/" + Id + "/" + loader + "/profile/json", Path.Combine(Paths.Dir("versions", Id), "fabric-juego.json")));
        Net.DownloadAll(p.Arr("libraries").Select(l =>
        {
            string file = MavenPath(l), url = l.Str("url") + file.Replace('\\', '/'), path = Path.Combine(Paths.Dir("libraries"), file), sha1 = l.Str("sha1");
            // Del propio cargador no viene el hash en la lista, pero está al lado del archivo.
            if (sha1 == null) sha1 = Regex.Match(Net.GetCached(url + ".sha1", Path.Combine(Directory.CreateDirectory(Path.GetDirectoryName(path)).FullName, Path.GetFileName(path) + ".sha1")), "^[0-9a-f]{40}").Value;
            return Untouched(new FileJob(url, path, sha1, long.Parse(l.Str("size") ?? "-1")));
        }).ToList(), "Fabric", progress);
        return p;
    }
    /// «grupo:nombre:versión» → grupo\nombre\versión\nombre-versión.jar
    static string MavenPath(object lib)
    {
        string[] n = lib.Str("name").Split(':');
        return Path.Combine(n[0].Replace('.', '\\'), n[1], n[2], n[1] + "-" + n[2] + ".jar");
    }

    static readonly Dictionary<string, FileStream> modLocks = new Dictionary<string, FileStream>();
    /// Con Fabric cualquiera podría meter otro mod, y los hay de rayos X. En vez de la carpeta «mods» del juego lee esta, que solo tiene
    /// los de aquí: Windows no deja añadirle nada y, mientras el launcher esté abierto, tampoco cambiar los archivos ni la carpeta.
    static string LockMods(Dictionary<string, byte[]> mine)
    {
        string dir = Paths.Dir("mods-cerrados");
        if (!Same(dir, mine))
        {
            foreach (var f in modLocks.Values) f.Dispose();
            modLocks.Clear();
            Empty(dir);
            foreach (var m in mine)
            {
                string f = Path.Combine(dir, m.Key);
                File.WriteAllBytes(f, m.Value);
                modLocks[m.Key] = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
        }
        Closed(dir, true);
        if ((new DirectoryInfo(dir).Attributes & FileAttributes.ReparsePoint) != 0 || !Same(dir, mine)) throw new IOException("Hay algo más en " + dir);

        string before = Path.Combine(Paths.Root, "cronometro"); // la carpeta de las versiones 1.4 y 1.5
        if (Directory.Exists(before)) try { Empty(before); Directory.Delete(before); } catch (Exception) { }

        // Fabric deja aquí los mods que van dentro de otros y el juego traducido, y la próxima vez se fía de lo que encuentre.
        string cache = Path.Combine(Paths.Game, ".fabric");
        if (Directory.Exists(cache)) Directory.Delete(cache, true);
        return dir;
    }
    /// Si en la carpeta están esos archivos, bloqueados y sin tocar, y nada más.
    static bool Same(string dir, Dictionary<string, byte[]> mine)
    {
        if (modLocks.Count != mine.Count || Directory.GetFileSystemEntries(dir).Length != mine.Count) return false;
        foreach (var m in mine)
        {
            FileStream f;
            if (!modLocks.TryGetValue(m.Key, out f) || f.Length != m.Value.Length) return false;
            var now = new byte[f.Length]; f.Position = 0;
            for (int n = 0, k; n < now.Length; n += k) if ((k = f.Read(now, n, now.Length - n)) <= 0) return false;
            if (!now.SequenceEqual(m.Value)) return false;
        }
        return true;
    }
    static void Empty(string dir)
    {
        Closed(dir, false);
        foreach (string d in Directory.GetDirectories(dir)) Directory.Delete(d, true);
        foreach (string f in Directory.GetFiles(dir)) File.Delete(f);
    }
    static byte[] Embedded(string name)
    {
        using (var from = typeof(Game).Assembly.GetManifestResourceStream(name))
        using (var m = new MemoryStream()) { from.CopyTo(m); return m.ToArray(); }
    }
    /// Prohíbe crear nada en la carpeta, o lo vuelve a permitir.
    static void Closed(string dir, bool yes)
    {
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var acl = Directory.GetAccessControl(dir, AccessControlSections.Access);
        if (yes) acl.AddAccessRule(rule); else acl.RemoveAccessRule(rule);
        Directory.SetAccessControl(dir, acl);
    }

    void InstallJava(Action<string, double> progress)
    {
        string comp = json.Str("javaVersion", "component");
        object rt = Json.Parse(Net.GetCached(JavaManifest, Path.Combine(Paths.Dir("java"), "all.json"))).Arr("windows-x64", comp).FirstOrDefault();
        if (rt == null) throw new UserError("Mojang no ofrece Java (" + comp + ") para este Windows.");
        javaDir = Paths.Dir("java", comp + "-" + rt.Str("version", "name"));
        Net.DownloadAll(Json.Parse(Net.GetCached(rt.Str("manifest", "url"), javaDir + ".json")).Map("files")
            .Where(f => f.Value.Str("type") == "file")
            .Select(f => new FileJob(f.Value.At("downloads", "raw"), Path.Combine(javaDir, f.Key.Replace('/', '\\')))), "Java", progress);
    }

    IEnumerable<object> Libraries()
    {
        return json.Arr("libraries").Where(l => Allowed(l) && l.At("downloads", "artifact") != null).Select(l => l.At("downloads", "artifact"));
    }
    static string LibPath(object a) { return Path.Combine(Paths.Dir("libraries"), a.Str("path").Replace('/', '\\')); }

    static bool Allowed(object o)
    {
        object[] rules = o.Arr("rules");
        if (rules.Length == 0) return true;
        bool ok = false;
        foreach (object r in rules)
        {
            string name = r.Str("os", "name"), arch = r.Str("os", "arch");
            if (name != null && name != "windows") continue;
            if (arch == "x86" || arch == "arm64") continue;
            string min = r.Str("os", "versionRange", "min"), max = r.Str("os", "versionRange", "max");
            Version os = Environment.OSVersion.Version;
            if (min != null && os < new Version(min)) continue;
            if (max != null && os >= new Version(max)) continue;
            if (r.Map("features").Any(f => f.Key != "is_quick_play_multiplayer")) continue;
            ok = r.Str("action") == "allow";
        }
        return ok;
    }

    static IEnumerable<string> Args(object[] list)
    {
        foreach (object a in list)
        {
            if (a is string) { yield return (string)a; continue; }
            if (!Allowed(a)) continue;
            object v = a.At("value");
            if (v is string) yield return (string)v;
            else foreach (object s in (object[])v) yield return (string)s;
        }
    }

    public Process Launch(Session s, string address)
    {
        string natives = Paths.Dir("versions", Id, "natives");
        foreach (string d in new[] { "java", "jna", "lwjgl", "netty" }) Directory.CreateDirectory(Path.Combine(natives, d));
        WriteFirstOptions();
        string noPacks = LockPacks(), mods = null;
        var use = new Dictionary<string, byte[]>(); bool fast = UseSodium && sodium != null && noSodium != Id;
        if (HasTimer(Id)) use["cronometro.jar"] = Embedded("speedrun.jar");
        if (HasFullbright(Id) && UseFullbright) use["fullbright.jar"] = Embedded("fullbright.jar");
        if (fast) use["sodium.jar"] = sodium;
        if (fabric != null && failed != Id && use.Count > 0) try { mods = LockMods(use); } catch (Exception) { }
        object with = mods == null ? null : fabric;

        var vars = new Dictionary<string, string>
        {
            { "auth_player_name", s.Name }, { "auth_uuid", s.Uuid }, { "auth_access_token", s.Token }, { "auth_xuid", s.Xuid },
            { "clientid", "" }, { "user_type", "msa" }, { "version_name", Id }, { "version_type", json.Str("type") },
            { "game_directory", Paths.Game }, { "assets_root", Paths.Dir("assets") }, { "assets_index_name", json.Str("assetIndex", "id") },
            { "natives_directory", natives }, { "launcher_name", "HardcoreLauncher" }, { "launcher_version", "1.0" },
            { "classpath", string.Join(";", with.Arr("libraries").Select(l => Path.Combine(Paths.Dir("libraries"), MavenPath(l))).Concat(Libraries().Select(LibPath)).Concat(new[] { ClientJar })) },
            { "quickPlayMultiplayer", address }
        };
        var args = Args(json.Arr("arguments", "default-user-jvm"))
            .Concat(Args(json.Arr("arguments", "jvm")))
            .Concat(Args(with.Arr("arguments", "jvm")))
            .Concat(with == null ? new string[0] : new[] { "-Dfabric.modsFolder=" + mods, "-Dfabric.noGui=true" })
            .Concat(new[] { with.Str("mainClass") ?? json.Str("mainClass") })
            .Concat(Args(json.Arr("arguments", "game")))
            .Concat(new[] { "--resourcePackDir", noPacks })
            .Select(a => vars.Aggregate(a, (x, kv) => x.Replace("${" + kv.Key + "}", kv.Value)));

        var start = new ProcessStartInfo(Java(true), string.Join(" ", args.Select(Quote))) { WorkingDirectory = Paths.Game, UseShellExecute = false };
        // Java añade a la orden lo que haya en estas variables, y por ahí también se podría colar otra carpeta de mods.
        foreach (string v in new[] { "_JAVA_OPTIONS", "JAVA_TOOL_OPTIONS", "JDK_JAVA_OPTIONS" }) start.EnvironmentVariables.Remove(v);
        Fell = false;
        DateTime began = DateTime.UtcNow;
        var p = new Process { StartInfo = start, EnableRaisingEvents = true };
        if (with != null) p.Exited += (o, e) =>
        {
            bool soon = (DateTime.UtcNow - began).TotalSeconds < 90;
            if (fast && !soon) File.Delete(SodiumFails);
            if (p.ExitCode == 0 || p.ExitCode == -1 || !soon) return; // -1: lo ha cerrado el launcher
            if (fast) { noSodium = Id; Remember(); } else failed = Id;
            Fell = true;
        };
        p.Start();
        return p;
    }

    /// Olvida los fallos de Sodium, para volver a intentarlo.
    public static void RetrySodium()
    {
        noSodium = null;
        foreach (string d in Directory.GetDirectories(Paths.Dir("versions"))) try { File.Delete(Path.Combine(d, "sodium-falla.txt")); } catch (IOException) { }
    }
    void Remember()
    {
        try { var l = File.Exists(SodiumFails) ? File.ReadAllLines(SodiumFails) : new string[0]; File.WriteAllLines(SodiumFails, l.Where(x => x == sodiumHash).Concat(new[] { sodiumHash })); }
        catch (IOException) { }
    }

    static FileStream packLock;
    /// Sin resource packs, que con uno de rayos X se ven los diamantes. Al juego se le da un archivo como carpeta de packs:
    /// no puede leer ni guardar ninguno, y su botón de abrir la carpeta enseña el aviso. Mientras el launcher esté abierto
    /// nadie puede borrar el archivo para poner una carpeta en su sitio.
    static string LockPacks()
    {
        string f = Path.Combine(Paths.Game, "sin resource packs.txt");
        if (packLock != null) return f;
        if (Directory.Exists(f)) throw new UserError("Borra la carpeta «" + f + "» para poder jugar.");
        if (!File.Exists(f)) File.WriteAllText(f, "En esta partida no se pueden usar resource packs, para que nadie vea a través de los bloques.\r\n", Encoding.UTF8);
        packLock = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read);
        return f;
    }

    /// Las texturas también se pueden cambiar dentro del propio juego: si el archivo no es el de Mojang, se vuelve a descargar.
    static FileJob Untouched(FileJob j)
    {
        if (!Net.Have(j)) return j;
        string hash;
        using (var sha = SHA1.Create())
        using (var f = new FileStream(j.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            hash = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        if (j.Sha1 != null && hash != j.Sha1) File.Delete(j.Path);
        return j;
    }

    /// Evita las pantallas de bienvenida para que entre directo al servidor.
    static void WriteFirstOptions()
    {
        string f = Path.Combine(Paths.Game, "options.txt");
        if (File.Exists(f)) return;
        string o = "onboardAccessibility:false\nskipMultiplayerWarning:true\njoinedFirstServer:true\n";
        if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es") o += "lang:es_es\n";
        File.WriteAllText(f, o);
    }

    public static string Quote(string a)
    {
        if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
        var sb = new StringBuilder("\"");
        int bs = 0;
        foreach (char c in a)
        {
            if (c == '\\') { bs++; continue; }
            sb.Append('\\', c == '"' ? bs * 2 + 1 : bs).Append(c);
            bs = 0;
        }
        return sb.Append('\\', bs * 2).Append('"').ToString();
    }

    public static void SplitAddress(string addr, out string host, out int port)
    {
        addr = (addr ?? "").Trim();
        int i = addr.LastIndexOf(':');
        host = i < 0 ? addr : addr.Substring(0, i);
        port = 25565;
        if (host.Length == 0 || host.IndexOfAny(new[] { ' ', '/', ':' }) >= 0 || (i >= 0 && (!int.TryParse(addr.Substring(i + 1), out port) || port < 1 || port > 65535)))
            throw new UserError("La dirección no es válida. Debe ser algo como 83.45.12.7:25565");
    }

    /// Pregunta al servidor su versión (el mismo «ping» de la lista de servidores). Null si no responde.
    public static string PingVersion(string host, int port)
    {
        string v = PingOnce(host, port);
        if (v != null || Regex.IsMatch(host, @"^[\d.]+$")) return v;
        // Igual que Minecraft: el dominio puede apuntar a otro puerto con un registro SRV.
        try
        {
            string srv = Json.Parse(Net.Get("https://dns.google/resolve?type=SRV&name=_minecraft._tcp." + Uri.EscapeDataString(host))).Arr("Answer")
                .Where(a => a.Str("type") == "33").Select(a => a.Str("data")).FirstOrDefault();
            if (srv == null) return null;
            string[] p = srv.Split(' ');
            return PingOnce(p[3].TrimEnd('.'), int.Parse(p[2]));
        }
        catch { return null; }
    }

    static string PingOnce(string host, int port)
    {
        try
        {
            using (var c = new TcpClient())
            {
                if (!c.ConnectAsync(host, port).Wait(6000)) return null;
                c.ReceiveTimeout = c.SendTimeout = 6000;
                var s = c.GetStream();
                var hs = new MemoryStream();
                Proxy.WriteVarInt(hs, 0); Proxy.WriteVarInt(hs, -1);
                byte[] h = Encoding.UTF8.GetBytes(host);
                Proxy.WriteVarInt(hs, h.Length); hs.Write(h, 0, h.Length);
                hs.WriteByte((byte)(port >> 8)); hs.WriteByte((byte)port);
                Proxy.WriteVarInt(hs, 1);
                var o = new MemoryStream();
                Proxy.WriteVarInt(o, (int)hs.Length); hs.WriteTo(o);
                Proxy.WriteVarInt(o, 1); Proxy.WriteVarInt(o, 0);
                s.Write(o.ToArray(), 0, (int)o.Length);
                Proxy.ReadVarInt(s); Proxy.ReadVarInt(s);
                int len = Proxy.ReadVarInt(s);
                if (len <= 0 || len > 1 << 20) return null;
                var buf = new byte[len];
                for (int n = 0, k; n < len; n += k) if ((k = s.Read(buf, n, len - n)) <= 0) return null;
                return Json.Parse(Encoding.UTF8.GetString(buf)).Str("version", "name");
            }
        }
        catch { return null; }
    }
}
