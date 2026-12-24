using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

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

static class Json
{
    static JavaScriptSerializer S() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
    public static object Parse(string s) { return S().DeserializeObject(s); }
    public static string Write(object o) { return S().Serialize(o); }

    public static object At(this object o, params string[] path)
    {
        foreach (string key in path)
        {
            var d = o as Dictionary<string, object>;
            if (d == null || !d.TryGetValue(key, out o)) return null;
        }
        return o;
    }
    public static string Str(this object o, params string[] path)
    {
        object v = o.At(path);
        return v == null ? null : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
    }
    public static object[] Arr(this object o, params string[] path) { return o.At(path) as object[] ?? new object[0]; }
    public static Dictionary<string, object> Map(this object o, params string[] path)
    {
        return o.At(path) as Dictionary<string, object> ?? new Dictionary<string, object>();
    }
}

class Config
{
    public string mode = "host";
    public string address = "";
    public string embedded = "";
    public string friends = "";
    public int port = 25565;
    public string shared = "";      // última dirección enviada a los amigos
    public string hostAddress = ""; // dirección con la que se entra a este servidor
    public string p2p = "";         // clave cifrada de la conexión directa; de ella sale la dirección
    public string account = "";    // nombre de la última cuenta Microsoft, solo para rellenar el nombre
    public string uuid = "";       // identificador real de la cuenta antigua, para conservar sus datos
    public string offlineName = ""; // nombre con el que se juega
    public bool eula;
    public bool autoReset = true;  // empezar otro mundo cuando muere alguien

    static string FilePath { get { return Path.Combine(Paths.Dir(), "config.json"); } }

    public static Config Load()
    {
        try { return new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(FilePath)) ?? new Config(); }
        catch { return new Config(); }
    }
    public void Save()
    {
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, Json.Write(this));
        File.Delete(FilePath);
        File.Move(tmp, FilePath);
    }
}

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
        string body;
        try { body = Get(url); }
        catch (Exception)
        {
            if (File.Exists(file)) return File.ReadAllText(file);
            throw;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, body);
        return body;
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
