using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

/// El mundo siguiente, que se prepara mientras se juega por si acaso: al morir alguien solo hay que pasar a él.
/// Lo que tarda no es crear el mundo sino encender el servidor, así que se queda encendido y en pausa. Si falta memoria
/// se apaga, pero el mundo ya creado se guarda y sirve para la próxima vez.
partial class ServerHost
{
    class Spare
    {
        public string World, Seed, WantedSeed; public bool Shared, Filtered;
        public Task<Box> Boot; public volatile Box Box;
        public volatile bool Done, Taken, Dropped; // el terreno está hecho y guardado; ya no hay que tocarlo; es para tirarlo
    }

    /// Si cabe otro servidor, que ocupa algo menos de 1 GB. Si el juego aún no se ha abierto hay que contar con lo que cogerá, que son unos 5.
    static bool Fits(bool playing) { return playing ? Native.Room(1000, 2500) : Native.Room(2000, 8000); }
    const int Again = 600; // los que se esperan para volver a encenderlo si se apagó por falta de memoria o por un fallo
    const string Light = "-Xms128M -XX:+IgnoreUnrecognizedVMOptions -XX:G1PeriodicGCInterval=15000 -XX:MinHeapFreeRatio=10 -XX:MaxHeapFreeRatio=20"; // que Java devuelva la memoria que no usa

    /// Si hay que tener listo el mundo siguiente. Solo tiene sentido si se cambia de mundo al morir.
    public volatile bool Ahead;

    readonly object sparing = new object();
    Spare spare; bool watching;
    DateTime notBefore; int tight; // cuántas veces seguidas ha faltado RAM

    void Watch()
    {
        lock (sparing) { if (watching) return; watching = true; }
        Proxy.Spawn(() => { while (true) { Thread.Sleep(2000); Faults.Shield("al preparar el mundo siguiente", Look); } });
    }

    /// Cada dos segundos: enciende el servidor de reserva, lo deja como está o lo apaga.
    void Look()
    {
        if (stopping || resetting) return; // de él se encargan Stop y Reset
        if (!Ahead || !Running) { DropSpare(); return; }
        Spare s = spare;
        if (s == null)
        {
            // Cuanto antes mejor: el juego se queda con mucha memoria al abrirse, y para entonces conviene tener esto en marcha.
            if (fabric == null || !cur.Open || DateTime.UtcNow < notBefore || !Fits(proxy.Players.Any()) || Disk.Free < 1L << 30) return;
            lock (sparing)
            {
                if (stopping || resetting || spare != null) return;
                Rules next = runs.next; string readySeed; string world = Prepared(game.Id, next.seed, next.filtered, out readySeed);
                s = spare = new Spare { World = world ?? NewName(), Seed = world != null ? readySeed : next.seed, WantedSeed = next.seed, Shared = next.shared, Filtered = next.filtered, Done = world != null };
            }
            s.Boot = Task.Run(() => Run(fabric, s.World, s));
            s.Boot.ContinueWith(t => { if (t.Exception == null) Faults.Shield("al preparar el mundo siguiente", () => Generate(s)); });
            return;
        }
        if (!Suits(s)) { if (s.WantedSeed != runs.next.seed || s.Filtered != runs.next.filtered) s.Done = false; DropSpare(); return; } // han cambiado las reglas del próximo mundo
        bool dead = s.Boot != null && (s.Boot.IsFaulted || (s.Boot.IsCompleted && !s.Box.Alive));
        tight = Native.Room(250, 0) ? 0 : tight + 1;
        bool empty = !Native.Room(0, 1000);
        if (!dead && !empty && tight < 10) return;
        Log(dead ? "El mundo siguiente no se ha podido preparar; se intentará más tarde." : "Queda poca memoria: se suelta la del mundo siguiente.");
        notBefore = DateTime.UtcNow.AddSeconds(Again);
        if (empty && s.Done && s.Box != null) Kill(s.Box); // corre prisa, y ya está todo guardado
        DropSpare();
    }

    static string NewName() { return "world-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"); }
    static bool Suits(Spare s) { Rules next = runs.next; return s.WantedSeed == next.seed && s.Shared == next.shared && s.Filtered == next.filtered; }

    /// Crea el terreno que se ve al entrar, a trocitos y sin prisa, y lo guarda. Si alguien muere a medias, sigue mientras se ve la repetición.
    void Generate(Spare s)
    {
        Box box = s.Box; string said = null; var heard = new AutoResetEvent(false);
        box.Ear = line => { if (Regex.IsMatch(line, @"\]: (System chat: )?(Marked |No chunks? |Unmarked |That position|Saved the game$)")) { said = line; heard.Set(); } };
        Func<string, bool> ask = c => { lock (sparing) { if (s.Taken) return false; Send(box, c); } if (!heard.WaitOne(90000)) return false; Thread.Sleep(30); return true; };
        // La pausa entre órdenes es para que el servidor acabe su ciclo: las que le llegan seguidas las hace en el mismo, y si uno dura un minuto se cierra solo.
        try
        {
            lock (sparing) { if (s.Taken) return; Send(box, "tick freeze"); } // que al estrenarlo sea la primera mañana
            if (!s.Done)
            {
                int r = Sight() + 2;
                foreach (var c in Strips(r)) if (!ask("forceload add ~" + c[0] * 16 + " ~" + c[2] * 16 + " ~" + c[1] * 16 + " ~" + c[2] * 16)) return;
                if (!ask("forceload remove all") || !ask("save-all flush") || !said.EndsWith("Saved the game")) return;
                lock (sparing)
                {
                    if (s.Taken) return;
                    s.Done = true;
                    Disk.Save(NextFile, Json.Write(new { world = s.World, version = game.Id, seed = s.Seed, filtered = s.Filtered && s.WantedSeed == "" && s.Seed != "", filterVersion = FilterVersion }));
                }
            }
            if (spare != s) return; // ya se está pasando a él
            Log("El mundo siguiente ya está listo, por si acaso.");
            Tune(box, "GC.run", "VM.set_flag G1PeriodicGCInterval 0");
            Thread.Sleep(65000); // al minuto de estar vacío el servidor se pausa, y ya no toca nada
            if (spare == s) Native.Rest(box.P);
        }
        finally { box.Ear = null; }
    }

    /// El cuadrado de terreno de ese radio, en tiras de hasta cuatro trozos y del centro hacia fuera: x inicial, x final y z.
    /// Tiras cortas porque el servidor hace cada una de golpe.
    public static IEnumerable<int[]> Strips(int r)
    {
        return from z in Enumerable.Range(-r, 2 * r + 1)
               from i in Enumerable.Range(0, (2 * r + 4) / 4)
               let x = -r + i * 4
               let end = Math.Min(x + 3, r)
               orderby Math.Max(Math.Abs(z), x > 0 ? x : end < 0 ? -end : 0)
               select new[] { x, end, z };
    }

    /// Los trozos que se ven a la redonda, según server.properties.
    static int Sight()
    {
        int n; string f = Path.Combine(Paths.Server, "server.properties");
        string line = File.Exists(f) ? File.ReadAllLines(f).FirstOrDefault(l => l.StartsWith("view-distance=")) : null;
        return line != null && int.TryParse(line.Substring(14), out n) ? Math.Max(2, Math.Min(n, 16)) : 12;
    }

    // Cuál es el mundo que ya está hecho y sin estrenar.
    public static string NextFile { get { return Path.Combine(Paths.Server, "proximo.json"); } }
    const int FilterVersion = 2; // Las reservas anteriores solo comprobaban el bioma de la aldea.
    /// Su carpeta, si sirve para esa versión y esa semilla; si no, null.
    public static string Prepared(string version, string seed)
    {
        string ignored;
        return Prepared(version, seed, false, out ignored);
    }
    /// Igual que Prepared, pero además admite un mundo ya generado con semilla filtrada (MCSR) cuando no se pide una semilla fija.
    public static string Prepared(string version, string seed, bool filtered, out string actualSeed)
    {
        actualSeed = "";
        object o = Disk.Load(NextFile, t => Json.Parse(t));
        string world = o == null ? null : o.Str("world");
        if (world == null || !Regex.IsMatch(world, @"\Aworld-\d{8}-\d{6}\z") || world == Paths.WorldName || o.Str("version") != version) return null;
        string saved = o.Str("seed") ?? "";
        bool wasFiltered = o.Str("filtered") == "True" && o.Str("filterVersion") == FilterVersion.ToString();
        bool match = filtered && seed == "" ? wasFiltered && saved != "" : saved == seed;
        if (!match || !File.Exists(Path.Combine(Paths.Server, world, "level.dat"))) return null;
        actualSeed = saved;
        return world;
    }
    static void Used() { foreach (string f in Disk.Parts(NextFile).Where(File.Exists)) File.Delete(f); }

    /// El servidor de reserva para jugar en él ya, aunque esté a medias; null si no lo hay o no vale. Quien lo coge se encarga de él.
    Spare TakeSpare()
    {
        lock (sparing)
        {
            Spare s = spare;
            if (s != null && s.Boot != null && !s.Boot.IsFaulted && Suits(s) && (!s.Boot.IsCompleted || s.Box.Alive))
            {
                spare = null;
                if (s.Box != null) Free(s.Box, ProcessPriorityClass.BelowNormal);
                if (s.Done && s.Box != null) Task.Run(() => Tune(s.Box, "GC.run")); // que recupere la RAM que soltó mientras se ve la repetición
                return s;
            }
        }
        Task.Run((Action)DropSpare);
        return null;
    }

    /// Lo pone como si se acabara de crear.
    void Wake(Box box, string world, Spare s)
    {
        if (s != null) lock (sparing) s.Taken = true;
        string dir = Path.Combine(Paths.Server, world);
        lock (Runs.Gate)
        {
            Run r = box.Challenge.Run;
            string picked = r.rules.seed;
            r.start = NewFolder(dir); r.n = PastWorlds + 2; r.rules = runs.next.Clone(); r.version = game.Id;
            if (r.rules.seed == "" && picked != "") r.rules.seed = picked;
        }
        Send(box, "forceload remove all");
        Send(box, "tick unfreeze");
        Send(box, "whitelist reload"); // puede haber entrado gente nueva desde que se encendió
        deaths.Setup(game.Id, c => Send(box, c));
        Used();
        notBefore = DateTime.MinValue;
    }

    /// Apaga el servidor de reserva, si lo hay. El mundo se queda solo si está terminado.
    void DropSpare()
    {
        Spare s;
        lock (sparing) { s = spare; spare = null; if (s == null) return; s.Taken = s.Dropped = true; }
        Box box = s.Box;
        if (box != null)
        {
            if (next == box) next = null;
            if (s.Done && s.Boot.Status == TaskStatus.RanToCompletion) { Free(box, ProcessPriorityClass.BelowNormal); Send(box, "stop"); }
            else Kill(box);
            if (!box.P.WaitForExit(15000)) { Kill(box); box.P.WaitForExit(5000); }
        }
        if (!s.Done) try { Directory.Delete(Path.Combine(Paths.Server, s.World), true); } catch (IOException) { } catch (UnauthorizedAccessException) { } // al encender se vuelve a mirar
    }
    static void Kill(Box box) { try { box.P.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }

    /// Que no se note: solo usa lo que sobra, y como mucho un núcleo. En los procesadores mixtos los últimos son los pequeños.
    static void Confine(Process p)
    {
        try
        {
            p.PriorityClass = ProcessPriorityClass.Idle;
            int n = Math.Min(Environment.ProcessorCount, 62), use = n >= 4 ? 2 : 1;
            p.ProcessorAffinity = (IntPtr)(((1L << use) - 1) << (n - use));
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
    static void Free(Box box, ProcessPriorityClass how)
    {
        try { box.P.ProcessorAffinity = Process.GetCurrentProcess().ProcessorAffinity; box.P.PriorityClass = how; }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    /// Le pide algo a Java con su propia herramienta. Si esa versión no la trae, se queda como está.
    void Tune(Box box, params string[] orders)
    {
        string tool = Path.Combine(Path.GetDirectoryName(game.Java(false)), "jcmd.exe");
        if (!File.Exists(tool)) return;
        foreach (string o in orders)
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(tool, box.P.Id + " " + o) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    try { p.PriorityClass = ProcessPriorityClass.Idle; } catch (InvalidOperationException) { }
                    p.StandardOutput.ReadToEnd(); p.WaitForExit();
                }
            }
            catch (InvalidOperationException) { return; }
            catch (System.ComponentModel.Win32Exception) { return; }
    }
    /// Ya se juega en él: a gastar la memoria como cualquier otro, que da menos tirones.
    void Unleash(Box box) { Task.Run(() => Tune(box, "VM.set_flag MaxHeapFreeRatio 70", "VM.set_flag MinHeapFreeRatio 40", "VM.set_flag G1PeriodicGCInterval 0")); }
}
