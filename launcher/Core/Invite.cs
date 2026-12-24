using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Forms;

/// La dirección del anfitrión viaja pegada al final del .exe que se manda a los amigos.
static class Invite
{
    const string Mark = "\n#HCL-SERVER:";

    static int Find(byte[] b)
    {
        string tail = Encoding.ASCII.GetString(b, Math.Max(0, b.Length - 300), Math.Min(300, b.Length));
        int i = tail.LastIndexOf(Mark, StringComparison.Ordinal);
        return i < 0 ? -1 : Math.Max(0, b.Length - 300) + i;
    }
    public static string Read()
    {
        try
        {
            byte[] b = File.ReadAllBytes(Application.ExecutablePath);
            int i = Find(b);
            return i < 0 ? "" : Encoding.ASCII.GetString(b, i + Mark.Length, b.Length - i - Mark.Length).Trim();
        }
        catch { return ""; }
    }
    public static string Create(string address)
    {
        byte[] b = File.ReadAllBytes(Application.ExecutablePath);
        int i = Find(b);
        string zip = Path.Combine(Paths.Dir("invitacion"), "Hardcore Launcher.zip");
        File.Delete(zip);
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var s = z.CreateEntry("Hardcore Launcher.exe").Open())
        {
            s.Write(b, 0, i < 0 ? b.Length : i);
            byte[] m = Encoding.ASCII.GetBytes(Mark + address);
            s.Write(m, 0, m.Length);
        }
        return zip;
    }
}
