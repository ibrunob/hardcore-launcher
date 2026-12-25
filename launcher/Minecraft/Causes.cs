using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// De qué ha muerto alguien, en español. El servidor solo lo dice en inglés: su línea se busca entre las plantillas de
/// Minecraft y se rellena la misma en español, con los archivos de idioma que ya están descargados.
class Causes
{
    class Line { public Regex En; public string Es; public int Weight; }
    readonly List<Line> lines = new List<Line>();
    readonly Dictionary<string, string> names = new Dictionary<string, string>(); // criaturas y objetos
    const string Hole = @"%(?:(\d)\$)?s";

    /// Null si falta algún archivo.
    public static Causes Load(string version)
    {
        try
        {
            string dir = Paths.Dir("versions", version), assets = Paths.Dir("assets");
            object en, index = Json.Parse(File.ReadAllText(Path.Combine(assets, "indexes", Json.Parse(File.ReadAllText(Path.Combine(dir, "version.json"))).Str("assetIndex", "id") + ".json")));
            using (var zip = ZipFile.OpenRead(Path.Combine(dir, "client.jar")))
            using (var r = new StreamReader(zip.GetEntry("assets/minecraft/lang/en_us.json").Open(), Encoding.UTF8)) en = Json.Parse(r.ReadToEnd());
            string hash = index.Str("objects", "minecraft/lang/es_es.json", "hash");
            return new Causes(en.Map(), Json.Parse(File.ReadAllText(Path.Combine(assets, "objects", hash.Substring(0, 2), hash))).Map());
        }
        catch (Exception) { return null; }
    }

    Causes(Dictionary<string, object> en, Dictionary<string, object> es)
    {
        foreach (var kv in en.OrderBy(k => k.Key.StartsWith("entity.") ? 0 : 1).ThenBy(k => k.Key.Length))
        {
            string from = kv.Value as string, to = es.ContainsKey(kv.Key) ? es[kv.Key] as string : null;
            if (from == null || to == null) continue;
            if (Regex.IsMatch(kv.Key, @"^(entity|item|block)\.minecraft\.|^death\.attack\.badRespawnPoint\.link$")) { if (!names.ContainsKey(from)) names[from] = to; }
            else if (kv.Key.StartsWith("death.") && from.Contains("%1$s"))
            {
                int at = 0; var sb = new StringBuilder("^");
                foreach (Match m in Regex.Matches(from, Hole))
                {
                    sb.Append(Regex.Escape(from.Substring(at, m.Index - at)));
                    at = m.Index + m.Length;
                    sb.Append(m.Groups[1].Value == "1" ? @"(?<v>\w{3,16})" : m.Groups[1].Value == "2" ? "(?<k>.+?)" : @"(?<o>\[.*\])"); // quién muere, quién mata y con qué
                }
                sb.Append(Regex.Escape(from.Substring(at))).Append("$");
                lines.Add(new Line { En = new Regex(sb.ToString()), Es = to, Weight = Regex.Replace(from, Hole, "").Length });
            }
        }
        // Primero las que más dicen: «… by X using Y» también encaja en «… by X».
        lines = lines.OrderByDescending(l => l.Weight).ToList();
    }

    /// Si la línea es una muerte, de quién y la causa sin su nombre delante. player dice si un nombre es el de un jugador.
    public bool Read(string line, Func<string, bool> player, out string name, out string cause)
    {
        foreach (Line l in lines)
        {
            Match m = l.En.Match(line);
            if (!m.Success || !player(m.Groups["v"].Value)) continue;
            name = m.Groups["v"].Value;
            string who = name;
            cause = Regex.Replace(Regex.Replace(l.Es, @"^(A )?%1\$s ", ""), Hole, h => h.Groups[1].Value == "1" ? who : Name(m.Groups[h.Groups[1].Value == "2" ? "k" : "o"].Value, player));
            return true;
        }
        name = cause = null;
        return false;
    }

    string Name(string s, Func<string, bool> player)
    {
        string es;
        if (player(s)) return s;
        if (s.StartsWith("[") && s.EndsWith("]")) return names.TryGetValue(s.Substring(1, s.Length - 2), out es) ? "[" + es + "]" : s;
        return names.TryGetValue(s, out es) ? es : s;
    }
}
