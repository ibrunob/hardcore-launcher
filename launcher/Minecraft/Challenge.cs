using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

/// El reto en un mundo abierto: apunta en su Run lo que cuenta el servidor y lo enseña dentro del juego.
/// Cada servidor tiene el suyo, así que el mundo que se prepara mientras acaba el anterior no se mezcla con él.
class Challenge
{
    /// Lo que contesta el servidor a las órdenes de aquí. También lo usa el registro de log4j, para no escribir una línea por segundo.
    public const string Noise = @"(System chat: )?((Created custom|Custom) bossbar .*|A bossbar already exists .*|Nothing changed\..*|Showing new (sub)?title .*|Changed title display .*|Played sound .*"
        + @"|No (player|entity) was found|Test (passed|failed).*|#(cerca|dragon) has .*|Created new objective \[hcl\]|Set \[hcl\] for .*)";
    static readonly Regex Quiet = new Regex("^" + Noise + "$");
    // Los avances que cumplen cada objetivo de Runs.Steps, como los escribe el servidor y como se guardan en el mundo.
    static readonly string[] Titles = { "Acquire Hardware", "We Need to Go Deeper", "A Terrible Fortress", "Into Fire", "Eye Spy", "The End?", "Free the End" };
    static readonly string[] Ids = { "story/smelt_iron", "story/enter_the_nether", "nether/find_fortress", "nether/obtain_blaze_rod", "story/follow_ender_eye", "story/enter_the_end" };

    class Heard { public string Text; public bool Sure; public DateTime When; }

    public readonly Run Run;
    readonly Action<string> send; readonly Action save;
    readonly Causes causes;
    readonly HashSet<string> inside = new HashSet<string>();
    readonly Dictionary<string, Heard> heard = new Dictionary<string, Heard>(); // lo último que se ha dicho de cada uno
    volatile bool closed, fresh; // ya no hay servidor; ha entrado alguien y le falta la barra
    /// Se está pasando a otro mundo: aquí ya no corre el tiempo ni se pierde nada.
    public volatile bool Held;

    // El dragón, por si muere sin que nadie se lleve el avance (con una cama, por ejemplo).
    bool near, alive; int gone; long goneAt;
    string verdict; DateTime asked; // quién ha gastado la última vida, mientras se mira si el dragón ha caído a la vez

    public event Action<string> Died = delegate { }, Lost = delegate { };
    public event Action Won = delegate { };

    public Challenge(Run run, string version, Action<string> send, Action save)
    {
        Run = run; this.send = send; this.save = save;
        causes = Causes.Load(version);
    }

    /// Hasta dónde se había llegado en un mundo de antes de que hubiera historial. El dragón no cuenta: no se sabe cuándo cayó.
    public static int StepOf(IEnumerable<string> advancements)
    {
        int step = 0;
        foreach (string f in advancements)
            try { object o = Json.Parse(System.IO.File.ReadAllText(f)); for (int i = step; i < Ids.Length; i++) if (o.Str("minecraft:" + Ids[i], "done") == "True") step = i + 1; }
            catch (Exception) { }
        return step;
    }

    /// Con el servidor ya listo.
    public void Begin()
    {
        send("scoreboard objectives add hcl dummy");
        send("bossbar add hcl:reto " + Deaths.Text("Hardcore", "white"));
        send("bossbar set hcl:reto max " + Runs.Steps.Length);
        Show();
        Proxy.Spawn(Loop);
    }
    /// El servidor se ha cerrado.
    public void Close() { closed = true; save(); }

    string Text()
    {
        if (Run.won) return "Superado en " + Runs.Clock(Run.wonAt);
        return "Intento " + Run.n + " \u00B7 " + Runs.Clock(Run.played) + (Run.step < Runs.Steps.Length ? " \u00B7 " + Runs.Steps[Run.step] : "") + (Run.rules.lives > 1 ? " \u00B7 \u2764 " + Run.LivesLeft : "");
    }
    void Show()
    {
        send("bossbar set hcl:reto color " + (Run.won ? "green" : "red"));
        send("bossbar set hcl:reto value " + Run.step);
        send("bossbar set hcl:reto name " + Deaths.Text(Text(), Run.won ? "green" : "white"));
    }

    void Loop()
    {
        var clock = Stopwatch.StartNew(); long ms = 0; bool playing = false;
        for (int i = 1; !closed; i++)
        {
            Thread.Sleep(Math.Max(100, 1000 - (int)ms)); // justo al cumplirse el segundo, para que la barra no se salte ninguno
            long passed = Math.Min(clock.ElapsedMilliseconds, 5000); clock.Restart(); // si el PC se suspende, ese rato no se ha jugado
            string late = null;
            lock (heard) if (verdict != null && (DateTime.UtcNow - asked).TotalSeconds > 5) { late = verdict; verdict = null; }
            if (late != null) Lost(late);
            string[] here; lock (inside) here = inside.ToArray();
            if (closed || here.Length == 0 || Held)
            {
                // Sin nadie dentro no se manda nada, y así el servidor puede pausarse.
                if (playing) save();
                playing = false; ms = 0; near = alive = false; gone = 0;
                continue;
            }
            if (!playing) { playing = true; passed = Math.Min(passed, 1000); }
            ms += passed;
            lock (Runs.Gate) Run.played += ms / 1000;
            ms %= 1000;
            if (i % 10 == 0) save();

            if (fresh || i % 10 == 0) { fresh = false; send("bossbar set hcl:reto players @a"); }
            if (!Run.won) send("bossbar set hcl:reto name " + Deaths.Text(Text(), "white"));
            // Quien muere en hardcore reaparece de espectador: en cuanto lo hace, vuelve a la partida.
            foreach (string n in Run.fallen) if (here.Contains(n)) send("gamemode survival @a[name=" + n + ",gamemode=spectator]");
            if (Run.step >= Ids.Length && !Run.won && i % 5 == 0) Look();
        }
    }

    void Look()
    {
        const string There = "execute in minecraft:the_end positioned 0 64 0 ";
        send(There + "store result score #cerca hcl if entity @a[distance=..150]");
        // Sus partes también son «ender_dragon» y siguen ahí mientras cae: solo cuenta la que tiene fase, y @e no ve a los muertos.
        send("scoreboard players set #dragon hcl 0");
        send(There + "as @e[type=minecraft:ender_dragon,distance=..400] if data entity @s DragonPhase run scoreboard players set #dragon hcl 1");
        send("scoreboard players get #cerca hcl");
        send("scoreboard players get #dragon hcl");
    }

    /// Recibe cada línea del servidor. True si es la respuesta a una orden de aquí y no hay que enseñarla.
    public bool Read(string line)
    {
        line = Regex.Replace(line, @"^\[[\d:]+\] \[[^\]]*\]: (System chat: )?", "");
        Match m = Regex.Match(line, @"^#(cerca|dragon) has (\d+) \[hcl\]$");
        if (m.Success) { Seen(m.Groups[1].Value, m.Groups[2].Value != "0"); return true; }
        m = Regex.Match(line, @"^Set (\w{3,16})'s game mode to Survival Mode$");
        if (m.Success && Run.fallen.Contains(m.Groups[1].Value))
        {
            lock (Runs.Gate) Run.fallen = Run.fallen.Where(n => n != m.Groups[1].Value).ToList();
            save(); return true;
        }
        if (Quiet.IsMatch(line)) return true;
        Listen(line);
        return false;
    }

    /// Lo que dice la gente en el chat va detrás de «<nombre>», «[nombre]» o «* nombre»: por eso cada línea se mira desde el principio.
    void Listen(string line)
    {
        Match m = Regex.Match(line, @"^(\w{3,16}) (?:\(formerly known as \w+\) )?(joined|left) the game$");
        if (m.Success)
        {
            string n = m.Groups[1].Value; bool into = m.Groups[2].Value == "joined";
            lock (inside) if (into) inside.Add(n); else inside.Remove(n);
            if (into) { lock (Runs.Gate) if (!Run.players.Contains(n)) Run.players = Run.players.Concat(new[] { n }).ToList(); fresh = true; save(); }
            return;
        }
        m = Regex.Match(line, @"^\w{3,16} has (?:made the advancement|reached the goal|completed the challenge) \[(.+)\]$");
        if (m.Success)
        {
            int i = Array.IndexOf(Titles, m.Groups[1].Value);
            if (i < 0 || Run.won || Held || i < Run.step) return;
            if (i == Titles.Length - 1) { Win(Run.played); return; }
            lock (Runs.Gate) Run.step = i + 1;
            save(); Show();
            return;
        }
        if (line == "" || "<[*".IndexOf(line[0]) >= 0) return;
        string who; lock (inside) who = inside.FirstOrDefault(n => Regex.IsMatch(line, @"\b" + n + @"\b"));
        if (who == null) return;
        string name = null, cause = null;
        bool sure = causes != null && causes.Read(line, n => { lock (inside) return inside.Contains(n); }, out name, out cause);
        if (!sure) { if (!line.StartsWith(who + " ")) return; name = who; cause = line.Substring(who.Length + 1); }
        lock (heard)
        {
            Heard old;
            if (!sure && heard.TryGetValue(name, out old) && old.Sure && (DateTime.UtcNow - old.When).TotalSeconds < 5) return;
            heard[name] = new Heard { Text = cause, Sure = sure, When = DateTime.UtcNow };
        }
    }

    /// El marcador confirma que ha muerto alguien. El mensaje con la causa ha llegado un poco antes.
    public void Dead(string name)
    {
        string cause = "", judge = null; bool back;
        lock (heard)
        {
            Heard h;
            if (heard.TryGetValue(name, out h) && (DateTime.UtcNow - h.When).TotalSeconds < 5) cause = h.Text;
            heard.Remove(name);
        }
        lock (Runs.Gate)
        {
            Run.deaths = Run.deaths.Concat(new[] { new Run.Death { name = name, cause = cause, at = Run.played } }).ToList();
            back = Run.won || Run.LivesLeft > 0;
            if (back) Run.fallen = Run.fallen.Union(new[] { name }).ToList();
        }
        save();
        if (back && !Held) Revive(name);
        Died(name);
        if (back || Held) return;
        lock (heard) if (alive && near) { verdict = judge = name; asked = DateTime.UtcNow; }
        if (judge != null) Look(); else Lost(name);
    }

    // El botón que sale al morir en hardcore, como se llama en el Minecraft en español.
    static readonly string How = Deaths.Text("Pulsa \u00ABObservar mundo\u00BB para volver", "yellow");

    void Revive(string name)
    {
        int left = Run.LivesLeft;
        send("title @a times 5 80 15");
        if (!Run.won) send("title @a subtitle " + Deaths.Text(left == 1 ? "Os queda 1 vida" : "Os quedan " + left + " vidas", "white"));
        send("title " + name + " subtitle " + How);
        send("title @a title " + Deaths.Text("Ha muerto " + name, "red"));
        send("tellraw " + name + " " + How);
    }

    /// Lo que contesta el sondeo del dragón.
    void Seen(string what, bool any)
    {
        if (what == "cerca") { near = any; return; }
        string dead; bool win;
        lock (heard)
        {
            // Solo vale si no se ha dejado de estar cerca: al llegar, el dragón tarda un poco en aparecer.
            if (!near) { alive = false; gone = 0; }
            else if (any) { alive = true; gone = 0; }
            else if (alive && ++gone == 1) goneAt = Run.played;
            dead = verdict; verdict = null;
            win = gone >= 2 || (gone > 0 && dead != null);
        }
        if (Run.won || Held) return;
        if (win)
        {
            Win(goneAt);
            if (dead == null) return;
            lock (Runs.Gate) Run.fallen = Run.fallen.Union(new[] { dead }).ToList();
            save();
            send("tellraw " + dead + " " + How);
        }
        else if (dead != null) Lost(dead);
    }

    void Win(long at)
    {
        lock (Runs.Gate)
        {
            if (Run.won) return;
            Run.won = true; Run.wonAt = at; Run.step = Runs.Steps.Length;
        }
        save(); Show();
        send("title @a times 10 140 30");
        send("title @a subtitle " + Deaths.Text("Hab\u00E9is matado al drag\u00F3n en " + Runs.Clock(at), "white"));
        send("title @a title " + Deaths.Text("\u00A1Superado!", "green"));
        send("execute as @a at @s run playsound minecraft:ui.toast.challenge_complete master @s");
        Won();
    }
}
