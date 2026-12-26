using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

/// Reglas opcionales con las que se crea un mundo.
class Rules
{
    public int lives = 1;     // muertes que aguanta el equipo antes de perder el intento
    public bool shared;       // todos comparten la misma barra de vida
    public string seed = "";  // semilla; vacía es al azar

    public Rules Clone() { return new Rules { lives = lives, shared = shared, seed = seed }; }
    /// Puede venir de otro PC o de un archivo tocado a mano.
    public Rules Clean()
    {
        lives = Math.Max(1, Math.Min(lives, 10));
        seed = Regex.Replace(seed ?? "", @"[^\w \-]", "").Trim(); if (seed.Length > 40) seed = seed.Substring(0, 40);
        return this;
    }
}

/// Un intento: un mundo y hasta dónde se llegó en él.
class Run
{
    public class Death { public string name = "", cause = ""; public long at; } // causa en español («fue asesinado por un creeper»); segundos de juego

    public int n;              // número de intento, desde 1
    public string version = "";
    public long start, played; // cuándo se creó (como Copy.Now) y segundos jugados con alguien dentro
    public int step;           // objetivos cumplidos: el siguiente es Runs.Steps[step]
    public bool won, over;     // dragón muerto; mundo ya cerrado
    public long wonAt;         // segundos jugados al ganar
    public int ms, wonMs;      // las milésimas que faltan en played y en wonAt, para el cronómetro
    public Rules rules = new Rules();
    public List<Death> deaths = new List<Death>();
    public List<string> players = new List<string>();
    public List<string> fallen = new List<string>(); // han muerto con vidas de sobra y aún no han vuelto a la partida

    // Las listas no se modifican, se cambian por otras: así se pueden leer y guardar desde cualquier hilo.

    public long Ms() { return played * 1000 + ms; }
    public long WonMs() { return wonAt * 1000 + wonMs; }
    public void Add(long more) { more += Ms(); played = more / 1000; ms = (int)(more % 1000); }

    public int LivesLeft { get { return Math.Max(0, rules.lives - deaths.Count); } }
}

/// El historial de intentos de una partida. El último, si no está cerrado, es el que se está jugando.
class Runs
{
    /// Lo que hay que hacer para pasarse el juego, en orden.
    public static readonly string[] Steps = { "Conseguir hierro", "Entrar al Nether", "Encontrar una fortaleza", "Conseguir varas de blaze", "Encontrar el portal del End", "Entrar al End", "Matar al dragón" };

    /// Para cambiar un intento o guardar el historial.
    public static readonly object Gate = new object();

    public Rules next = new Rules(); // para el próximo mundo
    public List<Run> all = new List<Run>();

    public Run Now() { var r = all.LastOrDefault(); return r == null || r.over ? null : r; }
    /// El mejor: ganado antes que perdido, luego el que más lejos llegó y, a igualdad, el más rápido si se ganó o el más largo si no.
    public Run Best() { return all.Where(r => r.won || r.step > 0 || r.Ms() > 0).OrderByDescending(r => r.won).ThenByDescending(r => r.step).ThenBy(r => r.won ? r.WonMs() : -r.Ms()).FirstOrDefault(); }

    /// «2:14:05», o «14:05» si no llega a la hora.
    public static string Clock(long s) { return s >= 3600 ? s / 3600 + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00") : s / 60 + ":" + (s % 60).ToString("00"); }
    /// «2 h 14 min», para leer.
    public static string Span(long s) { return s < 60 ? "menos de 1 min" : s < 3600 ? s / 60 + " min" : s / 3600 + " h" + (s / 60 % 60 == 0 ? "" : " " + s / 60 % 60 + " min"); }

    public static Runs Load(string file)
    {
        try { return Clean(Json.Convert<Runs>(Json.Parse(File.ReadAllText(file)))); }
        catch (Exception) { return new Runs(); }
    }
    public void Save(string file)
    {
        string tmp = file + ".tmp";
        lock (Gate)
            for (int i = 0; ; i++)
                try
                {
                    File.WriteAllText(tmp, Json.Write(this));
                    if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
                    return;
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                    if (i == 5) return; // el antivirus; mientras se juega se vuelve a guardar enseguida
                    Thread.Sleep(50);
                }
    }
    /// Una copia suelta, que no cambia mientras se sigue jugando.
    public Runs Clone() { lock (Gate) return Clean(Json.Convert<Runs>(Json.Parse(Json.Write(this)))); }

    /// Deja solo datos con sentido: también llega de otros PC, dentro de la copia del mundo.
    public static Runs Clean(Runs r)
    {
        r = r ?? new Runs();
        r.next = (r.next ?? new Rules()).Clean();
        r.all = (r.all ?? new List<Run>()).Where(x => x != null).Reverse().Take(1000).Reverse().ToList();
        foreach (Run x in r.all)
        {
            x.n = Math.Max(1, Math.Min(x.n, 100000)); x.step = Math.Max(0, Math.Min(x.step, Steps.Length));
            x.played = Math.Max(0, Math.Min(x.played, 100000000)); x.ms = Math.Max(0, Math.Min(x.ms, 999));
            x.wonAt = Math.Max(0, Math.Min(x.wonAt, x.played)); x.wonMs = Math.Max(0, Math.Min(x.wonMs, 999)); x.start = Math.Max(0, Math.Min(x.start, Copy.Now));
            x.version = Text(x.version, 40); x.rules = (x.rules ?? new Rules()).Clean();
            x.players = (x.players ?? new List<string>()).Where(Auth.ValidName).Distinct().Take(50).ToList();
            x.deaths = (x.deaths ?? new List<Run.Death>()).Where(d => d != null && Auth.ValidName(d.name)).Take(100).ToList();
            x.fallen = (x.fallen ?? new List<string>()).Where(Auth.ValidName).Distinct().Take(50).ToList();
            foreach (var d in x.deaths) { d.cause = Text(d.cause, 200); d.at = Math.Max(0, Math.Min(d.at, 100000000)); }
        }
        return r;
    }
    static string Text(string s, int max) { s = Regex.Replace(s ?? "", @"[\x00-\x1F\u00A7]", " ").Trim(); return s.Length > max ? s.Substring(0, max) : s; }
}
