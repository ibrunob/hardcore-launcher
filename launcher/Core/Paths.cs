using System;
using System.IO;
using System.Linq;

/// Error con un mensaje pensado para enseñárselo tal cual al jugador.
class UserError : Exception { public UserError(string m) : base(m) { } }

static class Paths
{
    // Fuera de OneDrive a propósito: sincronizar un mundo abierto lo puede corromper.
    public static readonly string Root = GetRoot();
    public static string Game { get { return Dir("game"); } }
    public static string Server { get { return Dir("server"); } }
    public static string World { get { return Path.Combine(Server, WorldName); } }

    // Cada mundo va en su carpeta: el siguiente se crea mientras el anterior sigue abierto.
    static string WorldFile { get { return Path.Combine(Server, "mundo.txt"); } }
    public static string WorldName
    {
        get { try { string n = File.ReadAllText(WorldFile).Trim(); return n == "" ? "world" : n; } catch (IOException) { return "world"; } }
        set { File.WriteAllText(WorldFile, value); }
    }

    static string GetRoot()
    {
#if TEST
        return Environment.GetEnvironmentVariable("HCL_HOME");
#else
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HardcoreLauncher");
#endif
    }

    public static string Dir(params string[] parts)
    {
        string p = Path.Combine(new[] { Root }.Concat(parts).ToArray());
        Directory.CreateDirectory(p);
        return p;
    }
}
