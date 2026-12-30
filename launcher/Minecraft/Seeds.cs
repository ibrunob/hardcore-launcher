using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

/// Busca semillas al estilo MCSR con el generador local de Minecraft.
static class Seeds
{
    public class Pick
    {
        public string Seed = "";
        public string Summary = "";
    }

    static readonly object prepLock = new object();
    static readonly Regex OkLine = new Regex(@"\bOK (-?[0-9]+) ([A-Z]+) ([0-9]{1,3}) ([0-9]{1,3}) ([0-9]{1,3})\s*$", RegexOptions.Compiled);

    /// Busca una semilla filtrada para esa versión. Null si falla o tarda demasiado (se usa una al azar).
    public static Pick Find(Game game, Action<string> log, bool lowPriority)
    {
        if (game == null || !Game.HasFilteredSeeds(game.Id) || !File.Exists(game.ServerJar)) return null;
        try
        {
            string libs = Prepare(game);
            var start = new ProcessStartInfo(game.Java(false), "-Xmx512M -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 -cp " + Game.Quote(libs + "\\*") + " hcl.seedfilter.SeedFilter")
            {
                WorkingDirectory = libs,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(start))
            {
                if (lowPriority) try { p.PriorityClass = ProcessPriorityClass.Idle; } catch (InvalidOperationException) { }
                // Leer stderr en paralelo evita que se llene el buffer y se bloquee Java.
                var err = p.StandardError.ReadToEndAsync();
                var outTask = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(45000))
                {
                    try { p.Kill(); } catch (InvalidOperationException) { }
                    if (log != null) log("La búsqueda de semilla filtrada ha tardado demasiado; se usa una al azar.");
                    return null;
                }
                string text = outTask.Result;
                Pick pick = Parse(text);
                if (pick == null)
                {
                    if (log != null) log("No se ha encontrado semilla filtrada; se usa una al azar.");
                    return null;
                }
                if (log != null) log("Semilla filtrada localmente: " + pick.Seed + " (" + pick.Summary + ").");
                return pick;
            }
        }
        catch (Exception e)
        {
            if (log != null) log("No se ha podido buscar semilla filtrada (" + e.Message + "); se usa una al azar.");
            return null;
        }
    }

    /// Lee la línea «OK ...» que escribe SeedFilter. Null si no encaja.
    public static Pick Parse(string output)
    {
        if (string.IsNullOrEmpty(output)) return null;
        foreach (string raw in output.Split('\n'))
        {
            var m = OkLine.Match(raw.TrimEnd('\r'));
            if (!m.Success) continue;
            long seed;
            if (!long.TryParse(m.Groups[1].Value, out seed) || seed == 0) return null;
            string route;
            switch (m.Groups[2].Value)
            {
                case "VILLAGE": route = "aldea con herrero de armas"; break;
                case "PORTAL": route = "portal en ruinas"; break;
                case "SHIPWRECK": route = "naufragio"; break;
                case "TEMPLE": route = "templo del desierto"; break;
                case "TREASURE": route = "tesoro enterrado"; break;
                default: return null;
            }
            string summary = route + " a unos " + m.Groups[3].Value + " bl. del inicio, bastión a " + m.Groups[4].Value + " bl. y fortaleza a " + m.Groups[5].Value + " bl. de la entrada estimada al Nether";
            return new Pick { Seed = m.Groups[1].Value, Summary = summary };
        }
        return null;
    }

    /// Saca las librerías de server.jar una vez por versión y deja al lado seedfilter.jar.
    static string Prepare(Game game)
    {
        string dir = Paths.Dir("versions", game.Id, "filtro-libs");
        string mark = Path.Combine(dir, "listo");
        lock (prepLock)
        {
            if (!File.Exists(mark))
            {
                using (var z = ZipFile.OpenRead(game.ServerJar))
                {
                    foreach (var e in z.Entries)
                    {
                        if (e.FullName.StartsWith("META-INF/libraries/") && e.FullName.EndsWith(".jar")
                            || e.FullName.StartsWith("META-INF/versions/") && e.FullName.EndsWith(".jar"))
                        {
                            string dest = Path.Combine(dir, e.Name);
                            if (!File.Exists(dest)) e.ExtractToFile(dest, true);
                        }
                    }
                }
                File.WriteAllText(mark, "");
            }
            string helper = Path.Combine(dir, "seedfilter.jar");
            using (var from = typeof(Seeds).Assembly.GetManifestResourceStream("seedfilter.jar"))
            {
                if (from == null) throw new IOException("Falta seedfilter.jar.");
                if (!File.Exists(helper) || new FileInfo(helper).Length != from.Length)
                    using (var to = File.Create(helper)) from.CopyTo(to);
            }
        }
        return dir;
    }
}
