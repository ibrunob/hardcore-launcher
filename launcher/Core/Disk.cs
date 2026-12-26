using System;
using System.IO;
using System.Text;
using System.Threading;

/// Los archivos pequeños que no se pueden perder: la configuración, el historial, las muertes, qué mundo es el actual…
/// Se escriben enteros o nada, aunque se vaya la luz, y al lado queda el anterior por si el nuevo no se puede leer.
static class Disk
{
    const string Before = ".anterior";
    static readonly object gate = new object();

    /// False si no ha habido manera: el antivirus o una copia de seguridad pueden tenerlo abierto. Queda el que había.
    public static bool Save(string file, string text)
    {
        string tmp = file + ".tmp"; byte[] b = new UTF8Encoding(false).GetBytes(text);
        lock (gate)
            for (int i = 0; ; i++)
                try
                {
                    using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(b, 0, b.Length); f.Flush(true); }
                    if (File.Exists(file)) File.Replace(tmp, file, file + Before, true); else File.Move(tmp, file);
                    return true;
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                    if (i == 5) return false;
                    Thread.Sleep(50);
                }
    }

    /// Lo que devuelva «read» con el texto del archivo o, si no se puede leer o no se entiende, con el del anterior. Null si ninguno vale.
    public static T Load<T>(string file, Func<string, T> read) where T : class
    {
        lock (gate)
            foreach (string f in new[] { file, file + Before })
                try { string text = Read(f); T t = text == null ? null : read(text); if (t != null) return t; }
                catch (Exception) { }
        return null;
    }
    static string Read(string file)
    {
        for (int i = 0; ; i++)
            try
            {
                if (!File.Exists(file)) return null;
                using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) return r.ReadToEnd();
            }
            catch (IOException) { if (i == 10) throw; Thread.Sleep(50); }
    }
    /// Un texto de una línea. Null si no hay o está vacío.
    public static string Line(string file) { return Load(file, t => { t = t.Trim(' ', '\t', '\r', '\n', '\0'); return t == "" ? null : t; }); }

    /// Los archivos de los que se compone uno guardado aquí, para cuando hay que llevárselo.
    public static string[] Parts(string file) { return new[] { file, file + Before }; }

    /// Espacio libre donde se guarda todo, en bytes. Si no se puede saber, de sobra.
    public static long Free { get { try { return new DriveInfo(Paths.Root).AvailableFreeSpace; } catch (Exception) { return long.MaxValue; } } }

    /// Lo que ocupa una carpeta con todo lo que lleva dentro.
    public static long Size(string dir)
    {
        long n = 0;
        try { foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)) n += f.Length; }
        catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        return n;
    }
    /// «3,4 GB», «120 MB».
    public static string Text(long bytes)
    {
        return bytes >= 1L << 30 ? ((double)bytes / (1L << 30)).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + " GB" : Math.Max(1, bytes >> 20) + " MB";
    }
}
