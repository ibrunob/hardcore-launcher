using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

/// Marcador de muertes en el lateral y corazones en la lista de jugadores (Tab).
/// Usa el marcador normal de Minecraft, pero la cuenta se guarda aquí porque el mundo se reinicia.
class Deaths
{
    const string Title = "\u2620 Muertes";
    readonly Dictionary<string, int> count = new Dictionary<string, int>();
    readonly HashSet<string> seen = new HashSet<string>();

    public Deaths() { Load(); }

    /// Las de la partida en curso, que puede ser la propia o la de un amigo.
    public void Load()
    {
        lock (seen) seen.Clear();
        lock (count)
        {
            count.Clear();
            foreach (var kv in Disk.Load(Paths.Deaths, t => Json.Parse(t).Map().Where(k => Auth.ValidName(k.Key)).ToDictionary(k => k.Key, k => Convert.ToInt32(k.Value))) ?? new Dictionary<string, int>()) count[kv.Key] = kv.Value;
        }
    }
    /// Si algo tiene abierto el archivo se vuelve a intentar un poco más tarde: mientras tanto la cuenta buena es la de aquí.
    void Save(string file, int tries = 0)
    {
        bool ok; lock (count) ok = file != Paths.Deaths || Disk.Save(file, Json.Write(count));
        if (!ok && tries < 20) Task.Delay(3000).ContinueWith(t => Save(file, tries + 1));
    }
    public Dictionary<string, int> All { get { lock (count) return new Dictionary<string, int>(count); } }

    public int Of(string name) { int n; lock (count) return count.TryGetValue(name, out n) ? n : 0; }
    public int Total { get { lock (count) return count.Values.Sum(); } }

    /// Al arrancar un mundo, nuevo o no.
    public void Setup(string version, Action<string> command)
    {
        command("scoreboard objectives add muertes deathCount " + Text(Title, "red"));
        command("scoreboard objectives setdisplay sidebar muertes");
        command("scoreboard objectives add vidas health " + Text("Vidas", "red"));
        command("scoreboard objectives modify vidas rendertype hearts");
        command("scoreboard objectives setdisplay list vidas");
        // La barra que indica hacia dónde están los demás. Existe desde la 1.21.6 y en la 1.21.11 cambió de nombre.
        Version v = Game.Number(version);
        if (v >= new Version(1, 21, 6)) command("gamerule " + (v >= new Version(1, 21, 11) ? "locator_bar" : "locatorBar") + " true");
        lock (count) foreach (var kv in count) command("scoreboard players set " + kv.Key + " muertes " + kv.Value);
    }

    /// Texto de Minecraft en ASCII, para que la consola del servidor no estropee tildes ni símbolos.
    public static string Text(string text, string color)
    {
        return Skins.Escape(Json.Write(new { text = text, color = color, bold = true }));
    }

    /// Recibe cada línea del servidor. True si es la respuesta a uno de estos comandos y no hay que enseñarla.
    public bool Read(string line, Action<string> command, Action<string> died)
    {
        line = Regex.Replace(line, @"^\[[\d:]+\] \[[^\]]*\]: (System chat: )?", "");
        var m = Regex.Match(line, @"^(\w{3,16}) has (\d+) \[" + Title + @"\]$");
        if (m.Success) { if (Update(m.Groups[1].Value, int.Parse(m.Groups[2].Value))) died(m.Groups[1].Value); return true; }
        if (Regex.IsMatch(line, @"^[A-Z][^<>]*\[(" + Title + @"|Vidas)\]|^An objective already exists|^Nothing changed\.|^Game ?rule locator_?[bB]ar ")) return true;

        m = Regex.Match(line, @"^(\w{3,16}) (\(formerly known as \w+\) )?joined the game$");
        if (m.Success)
        {
            lock (seen) seen.Add(m.Groups[1].Value);
            command("scoreboard players add " + m.Groups[1].Value + " muertes 0"); // que salga también quien lleva cero
            return false;
        }
        // Hay decenas de mensajes de muerte, y en alguno el nombre no va el primero: ante cualquiera que no sea del chat se consulta el marcador.
        if (line != "" && "<[*".IndexOf(line[0]) < 0)
            lock (seen) foreach (string n in seen) if (Regex.IsMatch(line, @"\b" + n + @"\b")) command("scoreboard players get " + n + " muertes");
        return false;
    }

    bool Update(string name, int now)
    {
        lock (count)
        {
            int before;
            count.TryGetValue(name, out before);
            if (now <= before) return false;
            count[name] = now;
        }
        Save(Paths.Deaths);
        return true;
    }
}
