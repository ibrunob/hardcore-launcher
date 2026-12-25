using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

/// Versiones nuevas del launcher: mira la última release del repositorio y se cambia a sí mismo por ella.
class Updater
{
    public const string Repo = "ibrunob/hardcore-launcher", Asset = "HardcoreLauncher.exe";
    /// Con esto se abre la versión nueva, para que espere a que se cierre la vieja.
    public const string After = "--actualizado";

    public Version Version; public string Url, Sha256; public long Size;

    public static Version Current { get { return Short(Assembly.GetExecutingAssembly().GetName().Version); } }
    static Version Short(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

    /// La versión publicada, si es más nueva que «than». Null si no la hay o no se puede saber.
    public static Updater Find(Version than)
    {
        try
        {
            object r = Json.Parse(Net.Get("https://api.github.com/repos/" + Repo + "/releases/latest"));
            Version v;
            if (!Version.TryParse((r.Str("tag_name") ?? "").TrimStart('v'), out v) || Short(v) <= than) return null;
            object a = r.Arr("assets").FirstOrDefault(x => x.Str("name") == Asset);
            if (a == null) return null;
            var u = new Updater { Version = Short(v), Url = a.Str("browser_download_url") ?? "", Sha256 = a.Str("digest") ?? "", Size = long.Parse(a.Str("size")) };
            return u.Url.StartsWith("https://github.com/" + Repo + "/releases/download/") && u.Sha256.StartsWith("sha256:") ? u : null;
        }
        catch (Exception) { return null; } // sin conexión se juega con la que hay
    }

    /// Deja la versión nueva en el sitio de «exe», que puede estar abierto. Conserva la dirección del amigo que lo mandó.
    public void Install(string exe, Action<string, double> progress)
    {
        string fresh = exe + ".nueva", old = exe + ".vieja";
        try
        {
            File.Delete(fresh);
            Net.DownloadAll(new[] { new FileJob(Url, fresh, null, Size) }, "Launcher " + Version, progress);
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(fresh))
                if ("sha256:" + BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant() != Sha256.ToLowerInvariant()) throw new IOException("La descarga ha llegado mal.");
            Invite.Carry(exe, fresh);
            File.Delete(old);
            File.Move(exe, old); // un programa abierto no se puede borrar, pero sí cambiar de nombre
            try { File.Move(fresh, exe); }
            catch (Exception) { File.Move(old, exe); throw; }
        }
        catch (Exception e)
        {
            try { File.Delete(fresh); } catch (Exception) { }
            throw new UserError("No se ha podido actualizar\n\nPuedes seguir jugando con esta versión, o descargar la nueva a mano en github.com/" + Repo + "/releases\n\n" + e.Message);
        }
    }

    /// Quita la versión anterior, que tarda un poco en cerrarse del todo.
    public static void Clean(string exe)
    {
        string old = exe + ".vieja";
        for (int i = 0; i < 20 && File.Exists(old); i++) try { File.Delete(old); } catch (Exception) { Thread.Sleep(500); }
    }

    public static void Restart(string exe) { Process.Start(new ProcessStartInfo(exe, After) { UseShellExecute = false }); }
}
