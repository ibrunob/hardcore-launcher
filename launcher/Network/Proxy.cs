using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

/// Puerta de entrada al servidor. Los jugadores se conectan aquí y no al servidor directamente,
/// así pueden quedarse esperando mientras se crea un mundo nuevo.
class Proxy
{
    public class Player { public string Name, Host; public int Port, Server; }

    TcpListener listener;
    volatile int target;
    readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
    readonly Dictionary<TcpClient, Player> open = new Dictionary<TcpClient, Player>(); // Player es null si aún no juega

    public bool IsOpen { get { return listener != null; } }
    public int Port { get; private set; }
    /// Otro launcher que quiere hablar con este.
    public Action<Wire> Visitor = w => { };
    /// Si puede pasar quien dice llamarse así: yes, wait (hay que preguntárselo a quien aloja), taken o no.
    /// El segundo dato es si llega por la conexión directa, que solo la tiene quien ha recibido la dirección.
    public Func<string, bool, string> Gate = (name, direct) => "yes";
    /// Quien está dentro del servidor ahora mismo, y la dirección que usó para entrar.
    public List<Player> Players { get { lock (open) return open.Values.Where(p => p != null).ToList(); } }

    /// Con local solo se entra desde este PC, que es por donde llega la conexión directa.
    public void Open(int port, bool local = false)
    {
        if (listener != null) return;
        Port = port;
#if TEST
        var l = new TcpListener(IPAddress.Loopback, port);
        l.Start();
#else
        TcpListener l;
        if (local) { l = new TcpListener(IPAddress.Loopback, port); l.Start(); }
        else try { l = new TcpListener(IPAddress.IPv6Any, port); l.Server.DualMode = true; l.Start(); }
        catch (SocketException) { l = new TcpListener(IPAddress.Any, port); l.Start(); } // Windows sin IPv6
#endif
        Native.Private(l.Server);
        listener = l;
        Spawn(() =>
        {
            while (true)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); }
                catch (SocketException) { if (listener != l) return; continue; }
                catch (InvalidOperationException) { return; }
                Native.Private(c.Client);
                lock (open) open[c] = null;
                Spawn(() => Serve(c));
            }
        });
    }

    /// Deja pasar hacia el servidor que escucha en ese puerto local.
    public void Release(int port) { target = port; ready.Set(); }
    /// A partir de ahora los que lleguen esperan.
    public void Hold() { ready.Reset(); }

    public void Close()
    {
        var l = listener; listener = null;
        ready.Reset();
        if (l != null) l.Stop();
        lock (open) { foreach (var c in open.Keys) c.Close(); }
    }

    public static void Spawn(Action a)
    {
        new Thread(() =>
        {
            try { a(); }
#if TEST
            catch (Exception e) { lock (typeof(Proxy)) File.AppendAllText(Path.Combine(Paths.Dir(), "proxy.log"), DateTime.Now.ToString("HH:mm:ss.fff ") + e + "\n"); }
#else
            catch (Exception e) { if (!Faults.Expected(e)) Faults.Note("en segundo plano", e); }
#endif
        }) { IsBackground = true }.Start();
    }

    void Serve(TcpClient c)
    {
        TcpClient s = null;
        try
        {
            c.NoDelay = true;
            c.ReceiveTimeout = c.SendTimeout = 20000;
            var cs = c.GetStream();

            // Saludo: versión, dirección usada, puerto y qué quiere (1 estado, 2 entrar, 3 entrar tras un traslado).
            var r = new MemoryStream(ReadPacket(cs));
            if (ReadVarInt(r) != 0) return;
            int protocol = ReadVarInt(r);
            string host = ReadString(r);
            int port = r.ReadByte() << 8 | r.ReadByte(), intent = ReadVarInt(r);
            if (intent == Wire.Intent && host == Wire.Host)
            {
                lock (open) open.Remove(c); // no es un jugador
                using (var w = new Wire(c, 12000)) Visitor(w);
                return;
            }
            byte[] login = null;
            Player me = null;
            if (intent == 2 || intent == 3)
            {
                login = ReadPacket(cs);
                var lr = new MemoryStream(login);
                if (ReadVarInt(lr) != 0) return;
                me = new Player { Name = ReadString(lr), Host = host.Split('\0')[0].TrimEnd('.'), Port = port };
                int asked = 1; bool direct = Local(c); string said = Gate(me.Name, direct);
                for (; said == "wait" && asked < 150; said = Gate(me.Name, direct)) { Ask(cs, asked++); Thread.Sleep(2000); }
                if (said != "yes")
                {
                    Refuse(cs, said == "taken" ? "Ese nombre ya lo usa otro en esta partida. Cambia el tuyo en el launcher." : said == "wait" ? "Quien aloja no ha contestado. Prueba otra vez." : "Quien aloja no te ha dejado entrar. P\u00EDdele que a\u00F1ada a " + me.Name + " a su lista.");
                    return;
                }
                if (asked > 1) Thread.Sleep(1500); // lo que tarda el servidor en leer la lista nueva
                Wait(cs, ready, asked);
            }
            else if (!ready.IsSet) return;

            s = new TcpClient { NoDelay = true };
            Native.Private(s.Client);
            int server = target;
            s.Connect(IPAddress.Loopback, server);
            if (me != null) me.Server = server;
            var ss = s.GetStream();
            var hello = new MemoryStream();
            WriteVarInt(hello, 0); WriteVarInt(hello, protocol); WriteString(hello, host);
            hello.WriteByte((byte)(port >> 8)); hello.WriteByte((byte)port);
            WriteVarInt(hello, intent == 3 ? 2 : intent); // para el servidor es una entrada normal
            WritePacket(ss, hello.ToArray());
            if (login != null) WritePacket(ss, login);

            c.ReceiveTimeout = c.SendTimeout = 0;
            lock (open) if (open.ContainsKey(c)) open[c] = me;
            var back = s;
            Spawn(() => { try { ss.CopyTo(cs, 65536); } finally { c.Close(); back.Close(); } });
            cs.CopyTo(ss, 65536);
        }
        finally
        {
            lock (open) open.Remove(c);
            c.Close();
            if (s != null) s.Close();
        }
    }

    static bool Local(TcpClient c)
    {
        IPAddress from = ((IPEndPoint)c.Client.RemoteEndPoint).Address;
        return IPAddress.IsLoopback(from.IsIPv4MappedToIPv6 ? from.MapToIPv4() : from);
    }

    /// Echa a quien está entrando y le dice por qué, en vez del aviso en inglés del servidor.
    static void Refuse(Stream cs, string why)
    {
        var o = new MemoryStream();
        WriteVarInt(o, 0); WriteString(o, Json.Write(new { text = why }));
        WritePacket(cs, o.ToArray());
        Thread.Sleep(500); // que le dé tiempo a leerlo antes de cortar
    }

    /// Minecraft corta a los 30 s sin noticias, así que se le hace una pregunta sin importancia cada pocos segundos.
    /// Devuelve el número de la siguiente pregunta.
    public static int Wait(Stream cs, ManualResetEventSlim ready, int i)
    {
        for (int end = i + 75; !ready.Wait(4000); i++)
        {
            if (i > end) throw new TimeoutException();
            Ask(cs, i);
        }
        return i;
    }
    public static void Ask(Stream cs, int i)
    {
        var q = new MemoryStream();
        WriteVarInt(q, 4); WriteVarInt(q, i); WriteString(q, "hcl:espera");
        WritePacket(cs, q.ToArray());
        if (ReadPacket(cs)[0] != 2) throw new IOException();
    }

    public static byte[] ReadPacket(Stream s)
    {
        int len = ReadVarInt(s);
        if (len < 1 || len > 8192) throw new IOException();
        var b = new byte[len];
        for (int n = 0, k; n < len; n += k) if ((k = s.Read(b, n, len - n)) <= 0) throw new EndOfStreamException();
        return b;
    }
    public static void WritePacket(Stream s, byte[] body)
    {
        var o = new MemoryStream();
        WriteVarInt(o, body.Length); o.Write(body, 0, body.Length);
        s.Write(o.ToArray(), 0, (int)o.Length);
    }
    public static string ReadString(Stream s)
    {
        int len = ReadVarInt(s);
        if (len < 0 || len > 4096) throw new IOException();
        var b = new byte[len];
        if (s.Read(b, 0, len) != len) throw new EndOfStreamException(); // siempre desde memoria
        return Encoding.UTF8.GetString(b);
    }
    public static void WriteString(Stream s, string v)
    {
        byte[] b = Encoding.UTF8.GetBytes(v);
        WriteVarInt(s, b.Length); s.Write(b, 0, b.Length);
    }

    public static void WriteVarInt(Stream s, int v)
    {
        uint u = (uint)v;
        while (u > 127) { s.WriteByte((byte)(u & 127 | 128)); u >>= 7; }
        s.WriteByte((byte)u);
    }
    public static int ReadVarInt(Stream s)
    {
        int r = 0;
        for (int i = 0; i < 35; i += 7)
        {
            int b = s.ReadByte();
            if (b < 0) throw new EndOfStreamException();
            r |= (b & 127) << i;
            if (b < 128) return r;
        }
        throw new IOException();
    }
}
