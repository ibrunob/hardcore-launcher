using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

class Response { public int Status; public string Body; public object Json { get { try { return global::Json.Parse(Body); } catch { return null; } } } }

/// Sha1 null y Size -1 si el origen no los publica.
class FileJob
{
    public string Url, Path, Sha1; public long Size;
    public FileJob(object d, string path) { Url = d.Str("url"); Sha1 = d.Str("sha1"); Size = long.Parse(d.Str("size")); Path = path; }
    public FileJob(string url, string path, string sha1, long size) { Url = url; Path = path; Sha1 = sha1; Size = size; }
}

static class Net
{
    public static void Init()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        ServicePointManager.DefaultConnectionLimit = 32;
        ServicePointManager.Expect100Continue = false;
        ThreadPool.SetMinThreads(40, 40);
    }

    static HttpWebRequest Req(string url)
    {
        var r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = "HardcoreLauncher/1.0";
        r.Timeout = 30000;
        r.ReadWriteTimeout = 30000;
        return r;
    }

    /// Si este PC tiene internet ahora mismo.
    public static bool Online()
    {
#if TEST
        if (Tunnel.Cut) return false;
#endif
        return new[] { "piston-meta.mojang.com", "1.1.1.1" }.AsParallel().Any(host =>
        {
            try { using (var c = new System.Net.Sockets.TcpClient()) return c.ConnectAsync(host, 443).Wait(4000); }
            catch (Exception) { return false; }
        });
    }

    public static Response Send(string method, string url, string body = null, string type = "application/json", string auth = null, string soapAction = null)
    {
        var r = Req(url);
        r.Method = method;
        r.Accept = "application/json, */*";
        if (auth != null) r.Headers["Authorization"] = auth;
        if (soapAction != null) r.Headers["SOAPAction"] = soapAction;
        try
        {
            if (body != null)
            {
                byte[] b = Encoding.UTF8.GetBytes(body);
                r.ContentType = type;
                using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (var resp = (HttpWebResponse)r.GetResponse()) return Read(resp);
        }
        catch (WebException e)
        {
            var resp = e.Response as HttpWebResponse;
            if (resp == null) throw;
            using (resp) return Read(resp);
        }
    }
    static Response Read(HttpWebResponse r)
    {
        using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
            return new Response { Status = (int)r.StatusCode, Body = sr.ReadToEnd() };
    }

    public static Response Form(string url, params string[] kv)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < kv.Length; i += 2)
            sb.Append(i > 0 ? "&" : "").Append(kv[i]).Append('=').Append(Uri.EscapeDataString(kv[i + 1]));
        return Send("POST", url, sb.ToString(), "application/x-www-form-urlencoded");
    }

    public static string Get(string url)
    {
        var r = Send("GET", url);
        if (r.Status != 200) throw new UserError("Error " + r.Status + " al descargar " + url);
        return r.Body;
    }

    /// Como Get, pero guarda una copia en disco y la usa cuando no hay conexión.
    public static string GetCached(string url, string file)
    {
        string body; bool have = File.Exists(file);
        // Sin internet cada intento puede tardar medio minuto en rendirse, y al empezar se hacen unos cuantos.
        if (have && (DateTime.UtcNow - down).TotalSeconds < 60) return File.ReadAllText(file);
        try
        {
            body = Get(url);
            if (!Whole(file, body)) throw new UserError("La respuesta de " + new Uri(url).Host + " no es la que tocaba\n\nSi estás en un wifi que pide iniciar sesión, ábrelo antes en el navegador.");
            down = DateTime.MinValue;
        }
        catch (Exception e)
        {
            var w = e as WebException; if (w != null && w.Response == null) down = DateTime.UtcNow;
            if (have) return File.ReadAllText(file);
            throw;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        try { File.WriteAllText(file, body); } catch (IOException) { } // es solo para la próxima vez
        return body;
    }
    static DateTime down; // cuándo no se ha podido llegar a internet

    /// Un wifi que pide iniciar sesión contesta con su página a cualquier dirección: eso no puede quedarse en el sitio de la copia buena.
    public static bool Whole(string file, string body)
    {
        string t = body.Trim(); char last = t == "" ? ' ' : t[t.Length - 1];
        return file.EndsWith(".json") ? (t.StartsWith("{") && last == '}') || (t.StartsWith("[") && last == ']') : !t.StartsWith("<");
    }

    public static bool Have(FileJob j)
    {
        var f = new FileInfo(j.Path);
        return f.Exists && (j.Size < 0 || f.Length == j.Size);
    }

    static void Download(FileJob j, Action<long> onBytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(j.Path));
        string tmp = j.Path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        for (int attempt = 1; ; attempt++)
        {
            long got = 0;
            try
            {
                using (var sha = SHA1.Create())
                {
                    using (var resp = Req(j.Url).GetResponse())
                    using (var s = resp.GetResponseStream())
                    using (var o = File.Create(tmp))
                    {
                        var buf = new byte[81920];
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            o.Write(buf, 0, n);
                            sha.TransformBlock(buf, 0, n, null, 0);
                            got += n; onBytes(n);
                        }
                        if (resp.ContentLength >= 0 && got != resp.ContentLength) throw new IOException("Descarga incompleta: " + j.Url);
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    string hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                    if (j.Sha1 != null && hash != j.Sha1) throw new IOException("Descarga corrupta: " + j.Url);
                }
                File.Delete(j.Path);
                File.Move(tmp, j.Path);
                return;
            }
            catch (Exception e)
            {
                onBytes(-got);
                try { File.Delete(tmp); } catch { }
                if (attempt >= 4) throw new UserError("No se pudo descargar " + Path.GetFileName(j.Path) + ": " + e.Message);
                Thread.Sleep(700 * attempt);
            }
        }
    }

    public static void DownloadAll(IEnumerable<FileJob> jobs, string what, Action<string, double> progress)
    {
        var todo = jobs.GroupBy(j => j.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Where(j => !Have(j)).ToList();
        if (todo.Count == 0) return;
        long total = Math.Max(1, todo.Sum(j => j.Size)), done = 0, last = 0;
        try
        {
            Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = 24 }, j => Download(j, n =>
            {
                long d = Interlocked.Add(ref done, n), now = Environment.TickCount, l = Interlocked.Read(ref last);
                if (Math.Abs(now - l) > 100 && Interlocked.CompareExchange(ref last, now, l) == l)
                    progress(string.Format("{0}: {1} de {2} MB", what, d >> 20, Math.Max(1, total >> 20)), Math.Min(1, (double)d / total));
            }));
        }
        catch (AggregateException e) { throw e.Flatten().InnerExceptions[0]; }
    }
}
