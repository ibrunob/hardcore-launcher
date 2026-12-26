using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

/// Une el launcher de quien aloja con el de cada amigo, sin abrir puertos ni cuentas.
/// Usa dumbpipe (github.com/n0-computer/dumbpipe): conexión directa y cifrada entre los dos PC,
/// o a través de un relé público si sus redes no la permiten.
class Tunnel
{
    // Fijado por hash.
    static readonly FileJob Zip = new FileJob("https://github.com/n0-computer/dumbpipe/releases/download/v0.40.4/dumbpipe-v0.40.4-windows-x86_64.zip",
        Path.Combine(Paths.Dir("p2p"), "dumbpipe-0.40.4.zip"), "1769104a7331373d29369625315f397f2f90511b", 2659552);
    const long ExeSize = 5592576;

    static bool clean;
    Process proc;
#if TEST
    public static volatile bool Cut; // como si se fuera internet
    static readonly List<Tunnel> all = new List<Tunnel>();
    public static void SetCut(bool on)
    {
        Cut = on;
        if (on) lock (all) foreach (var t in all) { var p = t.proc; if (p != null) try { p.Kill(); } catch (Exception) { } }
    }
#endif
    volatile string way = "";
    /// Por dónde van los datos: «directa», «por relé», o vacío si aún no se sabe.
    public string Way { get { return way; } }

    public static bool IsAddress(string a) { return Regex.IsMatch(a ?? "", "\\Aendpoint[a-z2-7]{50,}\\z"); }

    /// La dirección que hay en lo que alguien ha pegado: puede venir con saltos de línea o dentro de un mensaje entero.
    public static string CleanAddress(string text)
    {
        text = (text ?? "").Trim();
        Match m = Regex.Match(text, "endpoint[a-z2-7]{50,}");
        return m.Success ? m.Value : text;
    }

    /// La clave decide la dirección: mientras se conserve, la dirección no cambia.
    public static string NewKey()
    {
        var b = new byte[32];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
        return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
    }

    static string Exe(Action<string, double> progress)
    {
        string exe = Path.ChangeExtension(Zip.Path, ".exe");
        lock (Zip)
        {
            if (!clean) foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                try { if (p.MainModule.FileName.Equals(exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); } } catch (Exception) { } // restos de un cierre brusco
            clean = true;
            if (File.Exists(exe) && new FileInfo(exe).Length == ExeSize) return exe;
            Net.DownloadAll(new[] { Zip }, "Conexión", progress);
            using (var z = ZipFile.OpenRead(Zip.Path)) z.Entries.First(e => e.Name == "dumbpipe.exe").ExtractToFile(exe, true);
            return exe;
        }
    }

    /// Deja entrar a los amigos al puerto local indicado. Devuelve la dirección que hay que darles.
    public string Host(string key, int port, Action<string, double> progress)
    {
        Close();
        string exe = Exe(progress);
        progress("Preparando tu dirección…", -1);
        var found = new TaskCompletionSource<string>();
        Run(exe, "listen-tcp --host 127.0.0.1:" + port, key, l =>
        {
            var m = Regex.Match(l, @"\bendpoint([a-z2-7]{50,})");
            if (m.Success) found.TrySetResult("endpoint" + OnlyId(m.Groups[1].Value));
        });
        for (DateTime end = DateTime.UtcNow.AddSeconds(30); DateTime.UtcNow < end; )
        {
            if (found.Task.Wait(200)) return found.Task.Result;
            if (proc == null) throw new OperationCanceledException(); // lo han cerrado: ya no hace falta
        }
        Close();
        throw new UserError("No se ha podido preparar la conexión. Comprueba tu internet, para el servidor y prueba otra vez.");
    }

    /// Conecta con quien aloja. Devuelve el puerto de este PC por el que se entra a su servidor.
    public int Join(string address, Action<string, double> progress)
    {
        Close();
        string exe = Exe(progress);
        int port = FreePort();
        Run(exe, "connect-tcp --addr 127.0.0.1:" + port + " " + address, null, l =>
        {
            var m = Regex.Match(Regex.Replace(l, @"\x1B\[[\d;]*m", ""), @"path::selected: .*?\bnetwork_path=(Ip|Relay)\(");
            if (m.Success) way = m.Groups[1].Value == "Ip" ? "directa" : "por relé";
        });
        return port;
    }

    void Run(string exe, string args, string key, Action<string> onLine)
    {
        var p = new Process
        {
            EnableRaisingEvents = true,
            StartInfo = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true }
        };
        if (key != null) p.StartInfo.EnvironmentVariables["IROH_SECRET"] = key;
        else p.StartInfo.EnvironmentVariables.Remove("IROH_SECRET");
        p.StartInfo.EnvironmentVariables["RUST_LOG"] = "iroh::_events::path=debug"; // cuenta por dónde va
        DataReceivedEventHandler read = (s, e) => { if (e.Data != null) onLine(e.Data); };
        p.OutputDataReceived += read;
        p.ErrorDataReceived += read;
        p.Exited += (s, e) =>
        {
            Thread.Sleep(2000);
#if TEST
            while (Cut && proc == p) Thread.Sleep(200);
#endif
            if (proc == p) try { Run(exe, args, key, onLine); } catch (Exception) { } // se ha caído solo
        };
        proc = p;
#if TEST
        lock (all) all.Add(this);
        if (Cut) p.StartInfo.Arguments = "help";
#endif
        p.Start();
        Native.DieWithMe(p);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
    }

    public void Close()
    {
        var p = proc; proc = null;
        if (p == null) return;
        try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
    }

    public static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try { return ((IPEndPoint)l.LocalEndpoint).Port; } finally { l.Stop(); }
    }

    /// La dirección que da dumbpipe lleva dentro las IP de este momento. Se deja solo el identificador
    /// (versión y clave pública, 33 bytes) y cero direcciones: así no caduca ni enseña la IP a nadie.
    static string OnlyId(string ticket)
    {
        const string abc = "abcdefghijklmnopqrstuvwxyz234567";
        var bytes = new List<byte>();
        int acc = 0, bits = 0;
        foreach (char c in ticket)
        {
            acc = (acc << 5 | abc.IndexOf(c)) & 0xfff; bits += 5;
            if (bits >= 8) { bits -= 8; bytes.Add((byte)(acc >> bits)); }
        }
        var id = bytes.Take(33).Concat(new byte[] { 0 });
        string s = "";
        acc = bits = 0;
        foreach (byte b in id)
        {
            acc = (acc << 8 | b) & 0xffff; bits += 8;
            while (bits >= 5) { bits -= 5; s += abc[acc >> bits & 31]; }
        }
        return bits > 0 ? s + abc[acc << 5 - bits & 31] : s;
    }
}
