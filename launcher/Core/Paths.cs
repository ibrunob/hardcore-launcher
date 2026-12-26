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
    /// La partida propia va en «server». Si toca seguir la de un amigo va en otra carpeta, para no mezclarla con la de uno.
    public static bool Borrowed;
    static string Slot { get { return Borrowed ? "-amigo" : ""; } }
    public static string Server { get { return Dir("server" + Slot); } }
    public static string InServer(params string[] parts) { return Dir(new[] { "server" + Slot }.Concat(parts).ToArray()); }
    public static string Past { get { return Dir("mundos_anteriores" + Slot); } }
    public static string Deaths { get { return Path.Combine(Dir(), "muertes" + Slot + ".json"); } }
    public static string Runs { get { return Path.Combine(Dir(), "historial" + Slot + ".json"); } }
    public static string World { get { return Path.Combine(Server, WorldName); } }

    // Cada mundo va en su carpeta: el siguiente se crea mientras el anterior sigue abierto.
    static string WorldFile { get { return Path.Combine(Server, "mundo.txt"); } }
    public static string WorldName
    {
        get { return Disk.Line(WorldFile) ?? "world"; }
        set { if (!Disk.Save(WorldFile, value)) throw new IOException("No se ha podido apuntar cuál es el mundo actual en " + WorldFile); }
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
