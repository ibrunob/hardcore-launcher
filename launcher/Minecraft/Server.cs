using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

/// El servidor oficial de Minecraft, oculto y controlado por el launcher.
partial class ServerHost
{
    public event Action<string> Log = delegate { };
    public event Action Exited = delegate { };
    /// Se ha caído sin que nadie lo parase. Llega antes que Exited.
    public event Action Crashed = delegate { };

    /// Un servidor en marcha. Al cambiar de mundo hay dos a la vez durante un rato.
    class Box
    {
        public Process P; public int Port;
        public volatile bool Replay, Seen; // tiene el mod de repeticiones; ya se ha visto entera una vez
        public volatile bool Shared, Alone; // el mod de vida compartida va; hacía falta y no va
        public volatile bool Open; // ya acepta jugadores
        public volatile bool Closing; // ha empezado a pararse
        public Challenge Challenge;
        public volatile Action<string> Ear; // quien espera una respuesta suya
        /// La ventana lo pregunta cada segundo, también en el instante en que aún no se ha llegado a abrir.
        public bool Alive { get { try { return !P.HasExited; } catch (InvalidOperationException) { return false; } } }
    }
    Box cur, next;

    volatile bool stopping, resetting;
    readonly Proxy proxy = new Proxy();
    /// La puerta de entrada. No se cierra con el servidor: por ella hablan también los launchers.
    public Proxy Door { get { return proxy; } }
    readonly Deaths deaths;
    // Con qué se arrancó, para poder repetirlo.
    Game game; Session player; string oldUuid, fabric;

    /// Ha muerto un jugador (su nombre).
    public event Action<string> Died = delegate { };

    /// El historial de intentos, con las reglas del próximo mundo. Quien lo cambie, que llame a SaveRuns.
    public Runs Runs { get { return runs; } }
    public void SaveRuns() { lock (Runs.Gate) runs.Save(Paths.Runs); }
    // Estático porque los mundos también se archivan sin servidor.
    static volatile Runs runs;
    /// Intento perdido: ha muerto quien gastaba la última vida del equipo (su nombre).
    public event Action<string> Lost = delegate { };
    /// Ha muerto el dragón.
    public event Action Won = delegate { };

    public ServerHost()
    {
        runs = Runs.Load(Paths.Runs);
        deaths = new Deaths();
    }

    public bool Running { get { Box b = cur; return b != null && b.Alive; } }

    /// Este mundo debería ir con vida compartida, pero cada uno tiene la suya.
    public bool Unshared { get { return Running && cur.Alone; } }

    /// Quién está dentro ahora mismo.
    public string[] Online { get { return Running ? proxy.Players.Select(p => p.Name).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0]; } }
    public int DeathsOf(string name) { return deaths.Of(name); }
    public System.Collections.Generic.Dictionary<string, int> AllDeaths { get { return deaths.All; } }
    public int TotalDeaths { get { return deaths.Total; } }
    /// Mundos perdidos o dejados atrás. Manda la cuenta de las carpetas, pero si alguien borra alguna para hacer sitio el historial se acuerda.
    public static int PastWorlds
    {
        get
        {
            int n; Runs h = runs; Run last = h == null ? null : h.all.LastOrDefault();
            return Math.Max(last == null ? 0 : last.over ? last.n : last.n - 1, Directory.GetDirectories(Paths.Past).Length + (int.TryParse(Disk.Line(PastFile), out n) ? n : 0));
        }
        // Los que se perdieron en el PC de otro no están en esta carpeta, pero cuentan igual.
        set { Disk.Save(PastFile, (value - Directory.GetDirectories(Paths.Past).Length).ToString()); }
    }
    static string PastFile { get { return Path.Combine(Paths.Server, "intentos.txt"); } }
    public static DateTime WorldSince { get { return Directory.GetCreationTime(Paths.World); } }
    /// Lo mismo, como Copy.Now. Es lo que dice si un intento del historial es el de este mundo.
    public static long WorldStart { get { return Seconds(Paths.World); } }
    static long Seconds(string dir) { return (long)(Directory.GetCreationTimeUtc(dir) - Copy.Epoch).TotalSeconds; }

    /// Prepara la carpeta de un mundo que se va a crear. La fecha se pone a mano: Windows le daría la de otra con el mismo nombre recién quitada.
    static long NewFolder(string dir)
    {
        Directory.CreateDirectory(dir);
        Directory.SetCreationTimeUtc(dir, DateTime.UtcNow);
        return Seconds(dir);
    }

    /// Deja abierto en el historial el intento del mundo que se va a encender, y ningún otro.
    void OpenRun()
    {
        lock (Runs.Gate)
        {
            Run r = runs.Now(); bool made = HasWorld, same = r != null && Math.Abs(r.start - WorldStart) <= 5;
            if (made && same) r.version = game.Id; // puede haberse actualizado
            else
            {
                if (r != null && !made)
                    if (r.played == 0 && r.players.Count == 0) runs.all = runs.all.Take(runs.all.Count - 1).ToList(); // no llegó a crearse
                    else r.over = true;
                // Si ya hay uno hecho y sin estrenar, es ese.
                string readySeed = "";
                string ready = made ? null : Prepared(game.Id, runs.next.seed, runs.next.filtered, out readySeed);
                if (ready != null) { Paths.WorldName = ready; Used(); }
                // Un mundo de antes de que hubiera historial: solo se sabe hasta dónde llegaron, por los avances que tiene guardados.
                r = made ? new Run { start = WorldStart, step = Challenge.StepOf(PlayerFiles(Paths.World, "*").Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "advancements")) }
                    : new Run { start = NewFolder(Paths.World), rules = runs.next.Clone() };
                if (ready != null && r.rules.seed == "" && readySeed != "") r.rules.seed = readySeed;
                r.n = PastWorlds + 1; r.version = game.Id;
                runs.all = runs.all.Concat(new[] { r }).ToList();
            }
            foreach (Run x in runs.all) if (x != r) x.over = true;
        }
        SaveRuns();
    }

    static string VersionFile { get { return Path.Combine(Paths.Server, "version.txt"); } }
    public static bool HasWorld { get { return File.Exists(Path.Combine(Paths.World, "level.dat")); } }
    public static string WorldVersion { get { return HasWorld && File.Exists(VersionFile) ? Disk.Line(VersionFile) : null; } }

    public static void BackupWorld()
    {
        string f = Path.Combine(Paths.Dir("copias"), "mundo-" + WorldVersion + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
        ZipFile.CreateFromDirectory(Paths.World, f);
    }

    public static void ArchiveWorld()
    {
        RestorePlayer();
        Archive(Paths.World);
        if (runs == null) runs = Runs.Load(Paths.Runs);
        lock (Runs.Gate) foreach (Run r in runs.all) r.over = true;
        runs.Save(Paths.Runs);
    }

    /// Vuelve al intento 1: fuera todos los mundos de la partida propia, el historial y las muertes con sus repeticiones.
    /// Primero se aparta todo junto, que es instantáneo y no deja nada a medias, y luego va a la Papelera por si alguien se arrepiente.
    public void Wipe()
    {
        if (Running || Paths.Borrowed) return;
        string aside = Paths.Dir("Partida borrada " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss"));
        var dirs = Directory.GetDirectories(Paths.Server).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^world(-\d{8}-\d{6})?$")).Concat(new[] { Path.Combine(Paths.Server, "repeticiones"), Paths.Past });
        foreach (string d in dirs.Where(Directory.Exists).ToList()) Retry(() => Directory.Move(d, Path.Combine(aside, Path.GetFileName(d))));
        lock (Runs.Gate)
        {
            foreach (string f in new[] { Paths.Runs, Paths.Deaths, PastFile, SwapFile, NextFile, Path.Combine(Paths.Server, "mundo.txt") }.SelectMany(Disk.Parts).Where(File.Exists)) Retry(() => File.Move(f, Path.Combine(aside, Path.GetFileName(f))));
            runs = new Runs { next = runs.next }; // las reglas elegidas se quedan
        }
        SaveRuns();
        deaths.Load();
        Party.Forgotten();
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(aside, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    /// Los mundos perdidos que se pueden borrar para hacer sitio. Los superados no: esos se guardan de recuerdo.
    public static List<string> LostWorlds()
    {
        Runs h = runs;
        return Directory.GetDirectories(Paths.Past).Where(d => (h == null || !h.all.Any(r => r.won && Math.Abs(r.start - Seconds(d)) <= 5))
            && !PlayerFiles(d, "*").Any(f => Path.GetFileName(Path.GetDirectoryName(f)) == "advancements" && Challenge.Killed(f))).ToList();
    }
    /// Los borra. La cuenta de intentos y el historial se quedan como están.
    public static void Forget(IEnumerable<string> lost)
    {
        int count = PastWorlds;
        try { foreach (string d in lost) try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        finally { PastWorlds = count; }
    }

    static void Archive(string world)
    {
        File.Delete(LogFile(Path.GetFileName(world)));
        if (Directory.Exists(world))
        {
            string name = Path.Combine(Paths.Past, "mundo-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")), dest = name;
            for (int i = 2; Directory.Exists(dest); i++) dest = name + "-" + i;
            Directory.Move(world, dest);
        }
    }

    /// Mundos que quedaron sin archivar porque el launcher se cerró de golpe en pleno cambio.
    void ArchiveStrays()
    {
        string keepSeed;
        string keep = Prepared(game.Id, runs.next.seed, runs.next.filtered, out keepSeed);
        foreach (string d in Directory.GetDirectories(Paths.Server))
            if (Regex.IsMatch(Path.GetFileName(d), @"^world(-\d{8}-\d{6})?$") && Path.GetFileName(d) != Paths.WorldName && Path.GetFileName(d) != keep)
                try
                {
                    if (PlayerFiles(d, "*").Any()) Archive(d);
                    else Directory.Delete(d, true); // el que se estaba creando: no llegó a entrar nadie, así que no cuenta como intento
                }
                catch (IOException) { } // se reintenta la próxima vez
                catch (UnauthorizedAccessException) { }
    }

    // Sin conexión el servidor identifica al jugador con otro UUID. Para no perder inventario, vida ni logros,
    // sus archivos cambian de nombre mientras dura la partida y vuelven al suyo al parar.
    static readonly object swapLock = new object();
    static string SwapFile { get { return Path.Combine(Paths.Server, "offline-player.txt"); } }

    static IEnumerable<string> PlayerFiles(string world, string uuid)
    {
        return new[] { "playerdata", "stats", "advancements", @"players\data", @"players\stats", @"players\advancements" }
            .Select(d => Path.Combine(world, d)).Where(Directory.Exists)
            .SelectMany(d => Directory.GetFiles(d, uuid + ".*")).ToList();
    }

    static void RenamePlayer(string world, string from, string to)
    {
        foreach (string f in PlayerFiles(world, from))
        {
            string dest = Path.Combine(Path.GetDirectoryName(f), to + Path.GetFileName(f).Substring(from.Length));
            if (File.Exists(dest)) File.Replace(f, dest, dest + ".bak");
            else File.Move(f, dest);
        }
    }

    static void SwapPlayer(string real, string offline)
    {
        lock (swapLock)
        {
            if (real == offline) return;
            // Restos de otra partida con ese nombre: se apartan para que no pisen los datos buenos.
            foreach (string f in PlayerFiles(Paths.World, offline)) File.Move(f, Path.Combine(Path.GetDirectoryName(f), "old-" + Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(f)));
            File.WriteAllText(SwapFile, real + "\n" + offline);
            RenamePlayer(Paths.World, real, offline);
        }
    }

    /// Deshace el cambio. También sirve si el launcher se cerró de golpe la última vez.
    static void RestorePlayer(string world = null)
    {
        lock (swapLock)
        {
            if (!File.Exists(SwapFile)) return;
            string[] id = File.ReadAllLines(SwapFile);
            if (id.Length == 2) RenamePlayer(world ?? Paths.World, id[1], id[0]);
            File.Delete(SwapFile);
        }
    }

    /// seed es null si el mundo ya existe.
    static void WriteProperties(int port, string world, string seed)
    {
        string f = Path.Combine(Paths.Server, "server.properties");
        var p = new SortedDictionary<string, string>();
        bool first = !File.Exists(f);
        if (first)
        {
            p["motd"] = "Mundo Hardcore"; p["gamemode"] = "survival"; p["max-players"] = "8";
            p["view-distance"] = "12"; p["spawn-protection"] = "0";
        }
        else foreach (string line in File.ReadAllLines(f))
        {
            int i = line.IndexOf('=');
            if (i > 0 && line[0] != '#') p[line.Substring(0, i)] = line.Substring(i + 1);
        }
        p["hardcore"] = "true"; p["difficulty"] = "hard"; p["level-name"] = world; p["server-port"] = port.ToString();
        // Siempre sin verificación de cuentas; la lista de permitidos usa los UUID locales.
        p["online-mode"] = "false";
        p["white-list"] = p["enforce-whitelist"] = "true";
        p["server-ip"] = "127.0.0.1"; // se entra a través de Proxy
        p["broadcast-console-to-ops"] = "false"; // las órdenes del launcher no son para el chat de nadie
        if (seed != null) p["level-seed"] = Skins.Escape(seed);
#if TEST
        if (Environment.GetEnvironmentVariable("HCL_OFFLINE") == "1" && Environment.GetEnvironmentVariable("HCL_LIST") != "1") { p["white-list"] = "false"; p["enforce-whitelist"] = "false"; }
#endif
        File.WriteAllLines(f, p.Select(k => k.Key + "=" + k.Value));
    }

    /// Escribe la lista de jugadores permitidos. Devuelve los nombres no válidos.
    public List<string> WriteWhitelist(IEnumerable<string> names)
    {
        var ok = new List<object>(); var bad = new List<string>();
        foreach (string n in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Auth.ValidName(n)) { bad.Add(n); continue; }
            ok.Add(new { uuid = Auth.OfflineUuid(n), name = n });
        }
        File.WriteAllText(Path.Combine(Paths.Server, "whitelist.json"), Json.Write(ok));
        if (Running) Command("whitelist reload");
        return bad;
    }

    public static bool PortBusy(int port)
    {
        return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);
    }

    /// Arranca y no vuelve hasta que el mundo está listo para entrar.
    /// realUuid es el identificador de la cuenta antigua a la que pertenecen los datos del jugador (vacío si nunca hubo una).
    /// Devuelve null si el comando /skin está disponible, o el motivo por el que no.
    public string Start(Game g, int port, Session offline, string realUuid, Action<string, double> progress)
    {
        stopping = false;
        DropSpare();
        if (!proxy.IsOpen && PortBusy(port))
            throw new UserError("El puerto " + port + " ya está en uso. ¿Hay otro servidor de Minecraft abierto?\n\nSi el launcher se cerró de golpe, termina el proceso «java.exe» desde el Administrador de tareas.");
        CloseLeftover(progress);
        game = g; player = offline; oldUuid = realUuid;
        ArchiveStrays();
        string problem = null;
        try { fabric = Skins.Prepare(g, progress); }
        catch (Exception e) { fabric = null; problem = e.Message; }
        problem = Boot(progress) ?? problem;
        if (problem != null) Log("Sin comando /skin: " + problem);
        else Log("En el chat del juego: /skin nombre para cambiar de skin" + (cur.Replay ? ", /muertes para volver a ver las muertes" : ""));
        try { proxy.Open(port); }
        catch (SocketException e) { Stop(); throw new UserError("No se pudo abrir el puerto " + port + ": " + e.Message); }
        Watch();
        return problem;
    }

    /// Si el launcher se cerró de golpe, su servidor sigue abierto con el mundo. Ya no se le puede hablar,
    /// pero al minuto de quedarse vacío guarda todo y se pausa: entonces se puede cerrar sin perder nada.
    void CloseLeftover(Action<string, double> progress)
    {
        foreach (var p in Process.GetProcessesByName("java"))
            try
            {
                if (!p.MainModule.FileName.StartsWith(Paths.Root + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                progress("Cerrando el servidor que se quedó abierto (hasta 1 minuto)…", -1);
                for (int i = 0; i < 80 && !p.HasExited && !Paused(); i++) Thread.Sleep(1000);
                p.Kill();
                p.WaitForExit(10000);
            }
            catch (System.ComponentModel.Win32Exception) { } // de otro usuario, o ya cerrándose
            catch (InvalidOperationException) { }
    }

    // Un registro por mundo: con dos servidores a la vez, el latest.log de siempre se lo pisarían.
    static string LogFile(string world) { return Path.Combine(Directory.CreateDirectory(Path.Combine(Paths.Server, "logs")).FullName, world + ".log"); }
    static string LogConfig { get { return Path.Combine(Paths.Server, "registro.xml"); } }
    const string LogXml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Configuration status=""WARN"">
  <Appenders>
    <Console name=""Out"" target=""SYSTEM_OUT""><PatternLayout pattern=""[%d{HH:mm:ss}] [%t/%level]: %msg{nolookups}%n""/></Console>
    <File name=""File"" fileName=""logs/${sys:hcl.mundo}.log"" append=""false""><RegexFilter regex=""" + Challenge.Noise + @""" onMatch=""DENY"" onMismatch=""NEUTRAL""/><PatternLayout pattern=""[%d{HH:mm:ss}] [%t/%level]: %msg{nolookups}%n""/></File>
  </Appenders>
  <Loggers><Root level=""info""><AppenderRef ref=""Out""/><AppenderRef ref=""File""/></Root></Loggers>
</Configuration>";

    static bool Paused()
    {
        try
        {
            string log = LogFile(Paths.WorldName);
            if (!File.Exists(log)) log = LogFile("latest");
            using (var f = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(f, Encoding.UTF8))
            {
                string last = "", l;
                while ((l = r.ReadLine()) != null) if (l != "") last = l;
                return last.EndsWith("seconds, pausing");
            }
        }
        catch (IOException) { return false; }
    }

    /// Arranca con mods y, si no hay manera, sin ellos: las skins son un extra. Devuelve por qué fallaron.
    string Boot(Action<string, double> progress)
    {
        string problem = null;
        OpenRun();
        // La primera vez Fabric termina de instalarse solo y puede fallarle una descarga: por eso se repite.
        for (int i = 0; i < 3 && fabric != null; i++)
        {
            if (stopping) throw new UserError("Se ha parado el servidor.");
            progress(HasWorld ? "Arrancando el servidor…" : "Creando el mundo hardcore…", -1);
            // El de las repeticiones es el más atado a la versión de Minecraft: el último intento va sin él.
            if (i == 2) File.Delete(Path.Combine(Paths.Server, "mods", "replay.jar"));
            try { Run(fabric, null); return null; }
            catch (UserError e) { problem = e.Message; Log("Intento " + (i + 1) + " con mods: " + problem); }
        }
        fabric = null;
        if (stopping) throw new UserError("Se ha parado el servidor.");
        progress(HasWorld ? "Arrancando el servidor…" : "Creando el mundo hardcore…", -1);
        Run(game.ServerJar, null);
        return problem;
    }

    /// Ha muerto alguien: se ve la repetición mientras se crea otro mundo, y todos pasan a él sin salir del juego.
    /// publicAddress es la dirección de los amigos, por si la que usaron no sirve para volver.
    public void Reset(string dead, string hostName, string publicAddress, Action<string, double> progress)
    {
        if (!Running) return;
        lock (freezing) resetting = true;
        bool ok = false;
        Box old = cur;
        old.Challenge.Held = true;
        try
        {
            Spare ahead = TakeSpare();
            Send(old, "title @a times 5 " + (old.Replay ? 45 : 160) + " 10");
            Send(old, "title @a subtitle " + Deaths.Text(old.Replay ? "Ahora, la repetición" : "Mundo nuevo en unos segundos", "white"));
            Send(old, "title @a title " + Deaths.Text("Ha muerto " + dead, "red"));
            progress("Ha muerto " + dead + (ahead != null && ahead.Boot.IsCompleted ? ". El mundo nuevo ya está listo." : ". Creando un mundo nuevo…"), -1);
            DateTime started = DateTime.UtcNow;

            // Si el siguiente no está ya encendido se enciende ahora, a la vez que se ve la repetición y si hay memoria para dos servidores.
            bool both = Fits(true);
#if TEST
            string force = Environment.GetEnvironmentVariable("HCL_BOTH");
            Log("TEST a la vez: " + both + " forzado: " + force);
            if (force != null) both = force == "1";
#endif
            string readySeed = "";
            string world = ahead != null ? ahead.World : (both ? Prepared(game.Id, runs.next.seed, runs.next.filtered, out readySeed) : null) ?? NewName();
            Task<Box> boot = ahead != null ? ahead.Boot : fabric != null && both ? Task.Run(() => Run(fabric, world, null, readySeed)) : null;

            if (old.Replay)
            {
                Thread.Sleep(2500); // lo que se graba después de la muerte, y que dé tiempo a leer el título
                Send(old, "hclreplay");
                for (int i = 0; i < 900 && !old.Seen && !old.P.HasExited && proxy.Players.Any(); i++) Thread.Sleep(100);
            }
            else while ((DateTime.UtcNow - started).TotalSeconds < 10) Thread.Sleep(100);

            Box fresh = null;
            if (boot != null)
                try { fresh = boot.GetAwaiter().GetResult(); }
                catch (UserError e) { Log("El mundo nuevo no ha arrancado a la primera: " + e.Message); }
            next = null;
            if (stopping)
            {
                if (fresh != null) try { fresh.P.Kill(); } catch (InvalidOperationException) { }
                throw new UserError("Se ha parado el servidor.");
            }
            if (fresh != null && !fresh.Alive) fresh = null;
            if (fresh != null) Switch(old, fresh, ahead, world, hostName, publicAddress, progress);
            else Restart(old, world, hostName, publicAddress, progress);
            ok = true;
        }
        finally
        {
            resetting = false;
            if (cur == old) old.Challenge.Held = false;
            if (!ok && !Running) { proxy.Hold(); Exited(); }
        }
    }

    /// Pasa a los jugadores al servidor nuevo, que ya está listo, y cierra el viejo.
    void Switch(Box old, Box fresh, Spare ahead, string world, string hostName, string publicAddress, Action<string, double> progress)
    {
        progress("Entrando en el mundo nuevo…", -1);
        string oldWorld = Paths.World;
        Wake(fresh, world, ahead);
        proxy.Release(fresh.Port);
        Transfer(old, hostName, publicAddress);
        cur = fresh;
        Paths.WorldName = world;
        lock (Runs.Gate)
        {
            foreach (Run r in runs.all) r.over = true;
            runs.all = runs.all.Concat(new[] { fresh.Challenge.Run }).ToList();
        }
        SaveRuns();
        Free(fresh, ProcessPriorityClass.Normal);
        Unleash(fresh);
        if (fresh.Alone) Log("La vida compartida no funciona en esta partida: el mod no ha cargado.");

        Send(old, "stop");
        if (!old.P.WaitForExit(120000)) { old.P.Kill(); old.P.WaitForExit(); }
        RestorePlayer(oldWorld);
        // Los datos de quien aloja vuelven a su identificador real cuando se cierre también este mundo.
        Guid real;
        if (player != null && Guid.TryParse(oldUuid, out real) && real != new Guid(player.Uuid)) lock (swapLock) File.WriteAllText(SwapFile, real + "\n" + new Guid(player.Uuid));
        Retry(() => Archive(oldWorld));
    }

    /// Sin memoria para dos servidores: se cierra uno y se abre otro. Los jugadores esperan en la puerta.
    void Restart(Box old, string failed, string hostName, string publicAddress, Action<string, double> progress)
    {
        proxy.Hold();
        Transfer(old, hostName, publicAddress);
        progress("Guardando el mundo perdido…", -1);
        Send(old, "stop");
        if (!old.P.WaitForExit(120000)) throw new UserError("El servidor no termina de pararse, así que no se ha podido crear el mundo nuevo.");
        Retry(ArchiveWorld);
        failed = Path.Combine(Paths.Server, failed);
        if (Directory.Exists(failed)) try { Directory.Delete(failed, true); } catch (IOException) { } // a medio crear, sin estrenar
        Boot(progress);
    }

    void Transfer(Box old, string hostName, string publicAddress)
    {
        foreach (var p in proxy.Players)
        {
            string host = p.Host; int port = p.Port;
            if (p.Name.Equals(hostName, StringComparison.OrdinalIgnoreCase)) host = "127.0.0.1";
            else if (!Reachable(host))
            {
                if (publicAddress == "") continue; // tendrá que volver a entrar a mano
                Game.SplitAddress(publicAddress, out host, out port);
            }
            if (Auth.ValidName(p.Name)) Send(old, "transfer \"" + host + "\" " + port + " " + p.Name);
        }
        for (int i = 0; i < 50 && proxy.Players.Any(p => p.Server == old.Port); i++) Thread.Sleep(100);
    }

    /// El antivirus puede tener abierto algún archivo del mundo recién cerrado.
    static void Retry(Action a)
    {
        for (int i = 0; ; i++)
            try { a(); return; }
            catch (IOException) { if (i == 20) throw; Thread.Sleep(500); }
    }

    static bool Reachable(string host)
    {
        if (!Regex.IsMatch(host, @"^[A-Za-z0-9.:-]+$")) return false;
        try { return Dns.GetHostAddresses(host).Length > 0; } catch (Exception) { return false; }
    }

    /// Arranca un servidor y espera a que acepte jugadores. Con newWorld se crea ese mundo sin tocar el que está en uso; si además es el de reserva, sin prisa.
    Box Run(string jar, string newWorld, Spare ahead = null, string readySeed = "")
    {
        bool main = newWorld == null;
        var box = new Box { Port = Tunnel.FreePort() };
        if (main) RestorePlayer();
        string world = newWorld ?? Paths.WorldName;
        // El de un mundo que se prepara aparte no entra en el historial hasta que se pasa a él; el anterior aún está sin archivar.
        Run run = main ? runs.Now() : new Run { n = PastWorlds + 2, version = game.Id, start = NewFolder(Path.Combine(Paths.Server, world)), rules = runs.next.Clone() };
        // Al reabrir una reserva ya generada, el terreno y el historial deben conservar la misma semilla.
        if (ahead != null) readySeed = ahead.Seed;
        if (readySeed != "") run.rules.seed = readySeed;
        var reto = box.Challenge = new Challenge(run, game.Id, c => Send(box, c), SaveRuns);
        reto.Died += n => Died(n);
        reto.Lost += n => { if (box == cur) Lost(n); };
        reto.Won += () => Won();
        if ((!main || !HasWorld) && run.rules.seed == "" && run.rules.filtered && Game.HasFilteredSeeds(game.Id))
        {
            Log("Buscando una semilla con el filtro local estilo MCSR…");
            Seeds.Pick pick = Seeds.Find(game, Log, ahead != null);
            if (pick != null)
            {
                run.rules.seed = pick.Seed;
                if (ahead != null) ahead.Seed = pick.Seed;
                if (main) SaveRuns();
            }
        }
        WriteProperties(box.Port, world, main && HasWorld ? null : run.rules.seed);
        File.Delete(LogFile(world));
        File.WriteAllText(LogConfig, LogXml);
        File.WriteAllText(Path.Combine(Paths.Server, "eula.txt"), "eula=true\n");
        Disk.Save(VersionFile, game.Id);

        ulong ramGb = new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory >> 30;
        int gb = (int)Math.Max(1, Math.Min(4, ramGb / 5));
        var ready = new TaskCompletionSource<bool>();
        var tail = new Queue<string>();
        var p = box.P = new Process
        {
            EnableRaisingEvents = true,
            StartInfo = new ProcessStartInfo(game.Java(false), (main ? "-Xms512M" : Light + " -XX:ActiveProcessorCount=" + Environment.ProcessorCount) + " -Xmx" + gb + "G -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 -Dhcl.mundo=" + world + (run.rules.shared ? " -Dhcl.vida=compartida" : "") + " -Dlog4j.configurationFile=registro.xml -jar " + Game.Quote(jar) + " nogui")
            {
                WorkingDirectory = Paths.Server, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            }
        };
        // Aquí un fallo cerraría el launcher, y con él la partida de todos.
        DataReceivedEventHandler onLine = (s, e) => Faults.Shield("al leer el servidor", () =>
        {
            if (e.Data == null) return;
            lock (tail) { tail.Enqueue(e.Data); if (tail.Count > 6) tail.Dequeue(); }
            string line = Regex.Replace(e.Data, @"\x1B\[[\d;]*m", ""); // sin colores de consola
            Match moved = Regex.Match(line, @"\]: hcl-replay traslado ([0-9a-f]+)$");
            if (moved.Success) MoveOrder = moved.Groups[1].Value;
            var ear = box.Ear;
            if (ear != null) ear(line);
            var wait = box == cur ? saved : null; // el de reserva también guarda
            if (wait != null && Regex.IsMatch(line, @"\]: (System chat: )?Saved the game$")) wait.Set();
            if (line.EndsWith("]: Stopping server")) box.Closing = true;
            else if (box.Closing && line.EndsWith("All dimensions are saved")) Finish(box);
            if (line.EndsWith("]: hcl-vida lista")) box.Shared = true;
            if (line.EndsWith("]: hcl-replay lista")) box.Replay = true;
            else if (line.Contains("]: hcl-replay vista") || line.Contains("]: hcl-replay error")) box.Seen = true;
            bool quiet = ReadDoor(line) || reto.Read(line) || deaths.Read(line, c => Send(box, c), reto.Dead) || (Regex.IsMatch(line, @"\]: hcl-(replay|vida) ") && !line.Contains("error"))
                || Regex.IsMatch(line, @"\]: (System chat: )?(Automatic saving is now (dis|en)abled|Saving is already turned (off|on)|Saving the game \(|Saved the game$|ThreadedAnvilChunkStorage)") || (saved != null && line.Contains("]: Saving chunks for level"));
#if TEST
            if (box != cur) Log("(nuevo) " + line); else
#endif
            if (!quiet && box == cur) Log(line);
            if (e.Data.Contains("]: Done (")) ready.TrySetResult(true);
        });
        p.OutputDataReceived += onLine;
        p.ErrorDataReceived += onLine;
        p.Exited += (s, e) => Faults.Shield("al cerrarse el servidor", () =>
        {
            reto.Close();
            p.WaitForExit(); // las últimas líneas, que son las que dicen qué ha pasado, llegan después que este aviso
            string last; lock (tail) last = string.Join("\n", tail);
            if (box == cur && !resetting)
                try { RestorePlayer(); } catch (Exception x) { Log("No se pudieron recolocar los datos del jugador, se reintentará al encender: " + x.Message); }
            ready.TrySetException(new UserError("El servidor no ha podido arrancar:\n\n" + last));
            if (resetting || box != cur) return;
            proxy.Hold();
            if (!stopping) { notBefore = DateTime.UtcNow.AddSeconds(Again); Crashed(); } // por si ha sido la memoria
            Exited();
        });
        Guid real;
        if (main && player != null && Guid.TryParse(oldUuid, out real)) SwapPlayer(real.ToString(), new Guid(player.Uuid).ToString());
        if (main) { cur = box; p.Start(); }
        else lock (sparing)
        {
            if (ahead != null && ahead.Dropped) throw new UserError("Se ha parado el servidor.");
            next = box; p.Start();
            // Que crear el mundo no le quite fluidez a la repetición ni al juego.
            if (ahead != null) { ahead.Box = box; Confine(p); }
            if (ahead == null || spare != ahead) Free(box, ProcessPriorityClass.BelowNormal);
        }
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        ready.Task.GetAwaiter().GetResult();
        deaths.Setup(game.Id, c => Send(box, c));
        reto.Begin();
        // En un mundo recién creado dice «Done» un poco antes de aceptar a nadie, y corta a quien entre en ese momento.
        for (int i = 0; i < 120 && !p.HasExited && Game.PingVersion("127.0.0.1", box.Port) == null; i++) Thread.Sleep(500);
#if TEST
        Log("TEST acepta conexiones");
#endif
        box.Alone = run.rules.shared && !box.Shared;
        if (box.Alone && main) Log("La vida compartida no funciona en esta partida: el mod no ha cargado.");
        box.Open = true;
        if (main) proxy.Release(box.Port);
        return box;
    }

    /// Con Minecraft 1.21, el mod de skins deja el proceso abierto para siempre aunque el servidor ya haya terminado
    /// y guardado todo: se le da un margen y se cierra.
    static async void Finish(Box box)
    {
        await Task.Delay(5000);
        try { if (!box.P.HasExited) box.P.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { } // se estaba cerrando justo ahora
    }

    /// La orden de traslado de esta versión de Minecraft, que da el mod; vacía si no ha podido.
    public volatile string MoveOrder = "";

    readonly object freezing = new object();
    volatile ManualResetEventSlim saved;
    /// Guarda el mundo y, mientras el servidor sigue jugando sin tocar el disco, lo deja copiar. False si no era buen momento.
    public bool Frozen(Action<string> copy)
    {
        lock (freezing)
        {
            if (!Running || resetting || stopping) return false;
            Box box = cur;
            try
            {
                saved = new ManualResetEventSlim(false);
                Send(box, "save-off"); Send(box, "save-all flush");
                if (!saved.Wait(60000)) return false;
                copy(Paths.World);
                return Running && !stopping;
            }
            finally { saved = null; Send(box, "save-on"); }
        }
    }

    /// Cambia entre la partida propia y la de un amigo.
    public void Use(bool borrowed)
    {
        if (Paths.Borrowed == borrowed || Running) return;
        lock (Runs.Gate) { Paths.Borrowed = borrowed; runs = Runs.Load(Paths.Runs); } // a la vez, para que nadie guarde uno en el archivo del otro
        deaths.Load();
    }

    /// Pone como mundo actual una copia traída de otro PC. El que hubiera se aparta, no se borra.
    public void Adopt(Copy c, string from, string realUuid, string name)
    {
        RestorePlayer();
        if (Directory.Exists(Paths.World))
        {
            string aside = Paths.Dir("copias");
            Retry(() => Directory.Move(Paths.World, Path.Combine(aside, "sustituido-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"))));
            foreach (string old in Directory.GetDirectories(aside, "sustituido-*").OrderByDescending(d => d).Skip(3))
                try { Directory.Delete(old, true); } catch (IOException) { }
        }
        string world = "world-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), dir = Path.Combine(Paths.Server, world), skins = Paths.InServer("config", "skinsrestorer");
        foreach (var f in c.files)
        {
            string rel = f.p.Replace('/', '\\'), to = rel.StartsWith("world\\") ? Path.Combine(dir, rel.Substring(6)) : Path.Combine(skins, rel.Substring(6));
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(Path.Combine(from, rel), to, true); // conserva la fecha
        }
        Directory.CreateDirectory(dir);
        Directory.SetCreationTimeUtc(dir, Copy.Epoch.AddSeconds(c.since));
        // En la copia, quien juega con una cuenta antigua está con su identificador local.
        Guid real;
        if (Guid.TryParse(realUuid, out real)) RenamePlayer(dir, Auth.OfflineUuid(name), real.ToString());
        Paths.WorldName = world;
        Disk.Save(VersionFile, c.version);
        PastWorlds = c.past;
        Disk.Save(Paths.Deaths, Json.Write(c.deaths));
        deaths.Load();
        // Si quien la llevaba tenía un launcher sin historial, se sigue con el de aquí, siempre que sea el de esta partida.
        var here = PartyInfo.Load(Path.Combine(Paths.Server, "partida.json"));
        runs = c.runs != null ? c.runs.Clone() : here != null && here.id == c.id ? Runs.Load(Paths.Runs) : new Runs();
        SaveRuns();
    }

    /// Manda a los amigos a la puerta de su propio launcher, que los tendrá esperando mientras la partida cambia de PC.
    public void SendAway(string hostName)
    {
        foreach (var p in proxy.Players)
            if (p.Host == "127.0.0.1" && Auth.ValidName(p.Name) && !p.Name.Equals(hostName, StringComparison.OrdinalIgnoreCase)) Command("transfer \"127.0.0.1\" " + p.Port + " " + p.Name);
        for (int i = 0; i < 50 && proxy.Players.Any(p => !p.Name.Equals(hostName, StringComparison.OrdinalIgnoreCase)); i++) Thread.Sleep(100);
    }

    // ---------- alguien quiere entrar ----------

    /// Quien aloja ha contestado desde el juego: el número de la petición y si le deja.
    public event Action<int, bool> Answered = delegate { };
    volatile string doorman = ""; // a quién se le ha preguntado; lo que pulsen los demás no cuenta

    /// Le pregunta a quien aloja, en el chat de su juego, si deja entrar a alguien. Los botones usan /trigger, que no pide ser operador.
    public void AskDoor(string host, string who, int id)
    {
        bool old = Game.Number(game.Id) < new Version(1, 21, 5); // ahí cambió cómo se escriben los clics
        Func<string, string, int, object> button = (text, color, n) =>
        {
            string order = "/trigger hclpuerta set " + n;
            return old ? (object)new { text = "[" + text + "]", color = color, bold = true, clickEvent = new { action = "run_command", value = order } }
                : new { text = "[" + text + "]", color = color, bold = true, click_event = new { action = "run_command", command = order } };
        };
        doorman = host;
        Command("scoreboard objectives add hclpuerta trigger \"Puerta\"");
        Command("scoreboard players enable " + host + " hclpuerta");
        Command("tellraw " + host + " " + Skins.Escape(Json.Write(new object[] { "", new { text = who, color = "yellow", bold = true }, new { text = " quiere entrar en la partida.  " }, button("Dejar entrar", "green", id * 2 + 1), new { text = "  " }, button("No", "red", id * 2) })));
        Command("execute as " + host + " at @s run playsound minecraft:block.note_block.bell master @s");
    }

    static readonly Regex DoorNoise = new Regex(@"^(Created new objective \[Puerta\]|Enabled trigger \[Puerta\] for .*|An objective already exists.*|Nothing changed\. That trigger is already enabled)$");
    /// Recibe cada línea del servidor. True si es de la puerta y no hay que enseñarla.
    bool ReadDoor(string line)
    {
        line = Regex.Replace(line, @"^\[[\d:]+\] \[[^\]]*\]: (System chat: )?", "");
        Match m = Regex.Match(line, @"^\[(\w{3,16}): Triggered \[Puerta\] \(set value to (\d{1,6})\)\]$");
        if (!m.Success) return DoorNoise.IsMatch(line);
        int n = int.Parse(m.Groups[2].Value);
        if (m.Groups[1].Value == doorman) Answered(n / 2, n % 2 == 1);
        return true;
    }

    public void Command(string c) { Send(cur, c); }

    static void Send(Box box, string c)
    {
        lock (box) try { box.P.StandardInput.WriteLine(c); box.P.StandardInput.Flush(); } catch (Exception) { }
    }

    /// Guarda el mundo y para. True si terminó por las buenas.
    public bool Stop()
    {
        if (!Running) { DropSpare(); return true; }
        stopping = true;
        Spare s = spare; var n = next;
        if (s != null && s.Box == n) n = null;
        var away = Task.Run((Action)DropSpare); // a la vez que el otro
        if (n != null) try { n.P.Kill(); } catch (Exception) { } // a medio crear, sin estrenar
        Command("stop");
        if (!cur.P.WaitForExit(120000)) return false;
        cur.Challenge.Close();
        proxy.Hold();
        RestorePlayer();
        away.Wait();
        return true;
    }
}
