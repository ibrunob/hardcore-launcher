using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// Añade el comando /skin al servidor: Fabric con el mod SkinsRestorer.
/// Los jugadores no instalan nada: funciona también con un Minecraft normal.
static class Skins
{
    public const string Meta = "https://meta.fabricmc.net/v2/versions/", Modrinth = "https://api.modrinth.com/v2/project/";

    /// Descarga lo que falte y devuelve el .jar con el que arrancar el servidor.
    public static string Prepare(Game g, Action<string, double> progress)
    {
        progress("Preparando el comando /skin…", -1);
        string dir = Paths.Dir("versions", g.Id);
        string loader = Loader(g.Id);
        string installer = Newest(Json.Parse(Net.GetCached(Meta + "installer", Path.Combine(dir, "fabric-installer.json")))).Str("version");
        string jar = Path.Combine(dir, "fabric-" + loader + "-" + installer + ".jar");
        Net.DownloadAll(new[]
        {
            new FileJob(Meta + "loader/" + g.Id + "/" + loader + "/" + installer + "/server/jar", jar, null, -1),
            Mod("skinsrestorer", g.Id, null), Mod("fabric-api", g.Id, null)
        }, "Comando /skin", progress);

        // El mod no debe actualizarse por su cuenta: lo hace el launcher en cada arranque.
        File.WriteAllText(Path.Combine(Paths.InServer("config", "skinsrestorer"), "noautoupdate.txt"), "");
        HideWarning(Path.Combine(Paths.Server, "config", "skinsrestorer", "config.yml"));
        Own("tabheads.jar", Game.HasHeads(g.Id));
        Own("replay.jar", Game.HasReplays(g.Id));
        Own("sharedlife.jar", Game.HasShared(g.Id)); // no hace nada si el mundo no se creó con esa regla
        File.WriteAllText(Path.Combine(Paths.Server, "fabric-server-launcher.properties"), "serverJar=" + Escape(g.ServerJar.Replace('\\', '/')) + "\n");
        return jar;
    }

    static void Own(string mod, bool use)
    {
        string f = Path.Combine(Paths.Server, "mods", mod);
        if (!use) { File.Delete(f); return; }
        using (var from = typeof(Skins).Assembly.GetManifestResourceStream(mod))
        using (var to = File.Create(f)) from.CopyTo(to);
    }

    /// El aviso de «Minecraft pirateado» es para launchers que cambian las skins; este no lo hace.
    static void HideWarning(string file)
    {
        if (!File.Exists(file)) { File.WriteAllText(file, "login:\n    offlineModeWarning:\n        enabled: false\n"); return; }
        string old = File.ReadAllText(file);
        string now = Regex.Replace(old, @"(offlineModeWarning:[ \t]*\r?\n(?:[ \t]*#.*\r?\n)*[ \t]*enabled:[ \t]*)true", "${1}false");
        if (now != old) File.WriteAllText(file, now);
    }

    /// El cargador de Fabric para esta versión, que es el mismo para el servidor y para el juego.
    public static string Loader(string version)
    {
        return Newest(Json.Parse(Net.GetCached(Meta + "loader/" + version, Path.Combine(Paths.Dir("versions", version), "fabric.json"))), "loader").Str("loader", "version");
    }

    static object Newest(object list, params string[] path)
    {
        var all = list as object[] ?? new object[0];
        object v = all.FirstOrDefault(x => x.Str(path.Concat(new[] { "stable" }).ToArray()) == "True") ?? all.FirstOrDefault();
        if (v == null) throw new UserError("Fabric todavía no admite esta versión de Minecraft.");
        return v;
    }

    /// La descarga de un mod de Modrinth para esa versión, en «path» o, si es null, en la carpeta de mods del servidor.
    public static FileJob Mod(string project, string version, string path)
    {
        var ids = Compatible(version);
        string url = Modrinth + project + "/version?loaders=" + Uri.EscapeDataString("[\"fabric\"]") + "&game_versions=" + Uri.EscapeDataString(Json.Write(ids));
        var found = Json.Parse(Net.GetCached(url, Path.Combine(Paths.Dir("versions", version), project + ".json"))) as object[] ?? new object[0];
        // Modrinth las da de la más nueva a la más antigua. Se prefiere una hecha para esta versión exacta, y estable.
        object v = found.OrderBy(x => ids.FindIndex(id => x.Arr("game_versions").Contains(id))).ThenBy(x => x.Str("version_type") == "release" ? 0 : 1).FirstOrDefault();
        if (v == null) throw new UserError("El mod " + project + " todavía no está para Minecraft " + version + ".");
        object f = v.Arr("files").OrderBy(x => x.Str("primary") == "True" ? 0 : 1).First();
        return new FileJob(f.Str("url"), path ?? Path.Combine(Paths.InServer("mods"), project + ".jar"), f.Str("hashes", "sha1"), long.Parse(f.Str("size")));
    }

    /// 26.4.2 → 26.4.2, 26.4.1, 26.4: los mods de una versión suelen valer para sus parches.
    /// Si no fuera así, Fabric se niega a arrancar y se usa el servidor normal.
    static List<string> Compatible(string version)
    {
        var ids = new List<string> { version };
        string[] p = version.Split('.');
        int patch;
        if (p.Length != 3 || !int.TryParse(p[2], out patch)) return ids;
        for (int i = patch - 1; i > 0; i--) ids.Add(p[0] + "." + p[1] + "." + i);
        ids.Add(p[0] + "." + p[1]);
        return ids;
    }

    /// Solo ASCII: lo exigen los .properties de Java y la consola del servidor.
    public static string Escape(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s) if (c < 128) sb.Append(c); else sb.Append("\\u").Append(((int)c).ToString("x4"));
        return sb.ToString();
    }
}
