using System;
using System.IO;
using System.Net.Sockets;
using System.Text;

/// Los fallos que nadie esperaba se apuntan en «fallos.log», para poder arreglarlos. No sale del PC.
static class Faults
{
    static readonly object gate = new object();
    public static string FilePath { get { return Path.Combine(Paths.Dir(), "fallos.log"); } }

    public static void Note(string where, Exception e)
    {
        try
        {
            lock (gate)
            {
                var f = new FileInfo(FilePath);
                if (f.Exists && f.Length > 200000) f.Delete(); // interesan los últimos
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Updater.Current + "  " + where + "\r\n" + e + "\r\n\r\n", Encoding.UTF8);
            }
        }
        catch (Exception) { }
    }

    /// Que se corte una conexión es lo normal: no hay nada que arreglar.
    public static bool Expected(Exception e)
    {
        var all = e as AggregateException;
        return all != null ? all.InnerException != null && Expected(all.InnerException) : e is UserError || e is IOException || e is SocketException || e is ObjectDisposedException || e is TimeoutException || e is InvalidOperationException || e is System.Net.WebException;
    }

    /// Hace algo que no puede tirar el launcher, pase lo que pase: con la partida encendida se caerían todos.
    public static void Shield(string where, Action a) { try { a(); } catch (Exception e) { Note(where, e); } }
}
