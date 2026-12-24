using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

/// Por aquí pasa el Minecraft de este PC hacia la partida, esté donde esté. Si el servidor desaparece, el juego
/// no se entera: el launcher le manda la orden de traslado que ya no puede darle nadie, y el juego vuelve a entrar
/// por aquí y espera hasta que la partida siga en otro PC.
class Relay
{
    class Conn { public TcpClient C; public readonly object Write = new object(); public volatile bool Play, Moved; public bool Compressed; public DateTime Last = DateTime.UtcNow; }

    readonly TcpListener listener;
    readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
    readonly List<Conn> open = new List<Conn>();
    volatile Tuple<string, int> target;
    volatile bool closed;

    public readonly int Port;
    /// La orden de traslado en hexadecimal y con el puerto 40000. Cambia con la versión de Minecraft, así que la da el servidor.
    public volatile string MoveOrder = "";

    /// La orden con el puerto de aquí, o null si no se sabe darla.
    byte[] Order(bool compressed)
    {
        string hex = MoveOrder; var from = Bytes(40000); var to = Bytes(Port);
        if (hex.Length > 400 || hex.Length % 2 != 0 || !System.Text.RegularExpressions.Regex.IsMatch(hex, @"\A[0-9a-f]+\z")) return null;
        var b = Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        int at = Enumerable.Range(0, b.Length).Where(i => i + from.Length <= b.Length && from.Select((v, k) => b[i + k] == v).All(x => x)).DefaultIfEmpty(-1).First();
        if (at < 0) return null;
        return (compressed ? new byte[] { 0 } : new byte[0]).Concat(b.Take(at)).Concat(to).Concat(b.Skip(at + from.Length)).ToArray(); // el 0 es «sin comprimir»
    }
    static byte[] Bytes(int v) { var m = new MemoryStream(); Proxy.WriteVarInt(m, v); return m.ToArray(); }

    public Relay()
    {
        listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Native.Private(listener.Server);
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Proxy.Spawn(() =>
        {
            while (!closed)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); }
                catch (SocketException) { continue; }
                catch (InvalidOperationException) { return; }
                Native.Private(c.Client);
                Proxy.Spawn(() => Serve(c));
            }
        });
    }

    public void Release(string host, int port) { target = Tuple.Create(host, port); ready.Set(); }
    /// Los que lleguen a partir de ahora esperan.
    public void Hold() { ready.Reset(); }
    /// Hay un juego conectado, jugando o esperando.
    public bool InUse { get { lock (open) return open.Count > 0; } }

    public void Close()
    {
        closed = true;
        listener.Stop();
        lock (open) foreach (var c in open) c.C.Close();
    }

    /// Hace que el juego vuelva a entrar por aquí.
    public void MoveAll()
    {
        List<Conn> all; lock (open) all = open.ToList();
        foreach (var c in all) Move(c);
    }

    /// Lo mismo, pero solo si hace rato que no le llega nada: su conexión se quedó por el camino.
    public void MoveStale()
    {
        List<Conn> all; lock (open) all = open.Where(c => (DateTime.UtcNow - c.Last).TotalSeconds > 4).ToList();
        foreach (var c in all) Move(c);
    }

    void Move(Conn c)
    {
        if (c.Moved || !c.Play) return;
        byte[] order = Order(c.Compressed);
        if (order == null) { c.C.Close(); return; } // el launcher volverá a abrir el juego
        try { lock (c.Write) { c.Moved = true; Proxy.WritePacket(c.C.GetStream(), order); } }
        catch (Exception) { c.C.Close(); }
    }

    void Serve(TcpClient tcp)
    {
        var c = new Conn { C = tcp };
        TcpClient s = null;
        try
        {
            tcp.NoDelay = true;
            tcp.ReceiveTimeout = tcp.SendTimeout = 20000;
            var cs = tcp.GetStream();
            byte[] hello = Proxy.ReadPacket(cs), login = null;
            var r = new MemoryStream(hello);
            if (Proxy.ReadVarInt(r) != 0) return;
            int protocol = Proxy.ReadVarInt(r); string host = Proxy.ReadString(r); r.ReadByte(); r.ReadByte();
            int intent = Proxy.ReadVarInt(r);
            if (intent == 2 || intent == 3)
            {
                login = Proxy.ReadPacket(cs);
                lock (open) open.Add(c);
            }
            else if (!ready.IsSet) return;

            byte[] first = null; Stream ss = null;
            for (int question = 1, tries = 0; ; tries++)
            {
                if (login != null) question = Proxy.Wait(cs, ready, question);
                var to = target;
                s = new TcpClient { NoDelay = true };
                Native.Private(s.Client);
                try
                {
                    s.Connect(to.Item1, to.Item2);
                    ss = new BufferedStream(s.GetStream(), 65536);
                    Proxy.WritePacket(s.GetStream(), hello);
                    if (login == null) break;
                    Proxy.WritePacket(s.GetStream(), login);
                    // Hasta que conteste el servidor, el juego sigue esperando aquí y se puede intentar con otro.
                    while (!s.Client.Poll(4000000, SelectMode.SelectRead))
                    {
                        if (!ready.IsSet || target != to) throw new IOException();
                        Proxy.Ask(cs, question++);
                    }
                    first = ReadFrame(ss);
                    break;
                }
                catch (Exception e)
                {
                    s.Close();
                    if (login == null || closed || tries > 200 || !(e is IOException || e is SocketException)) throw;
                    Thread.Sleep(1000);
                    Proxy.Ask(cs, question++);
                }
            }

            tcp.ReceiveTimeout = tcp.SendTimeout = 0;
            var up = s.GetStream(); var back = s;
            if (login == null) { Proxy.Spawn(() => { try { ss.CopyTo(cs, 65536); } finally { tcp.Close(); back.Close(); } }); cs.CopyTo(up, 65536); return; }
            Proxy.Spawn(() => Down(c, ss, first));
            var buf = new byte[65536]; bool dead = false;
            for (int n; (n = cs.Read(buf, 0, buf.Length)) > 0; )
                if (!dead) try { up.Write(buf, 0, n); } catch (Exception) { dead = true; }
        }
        finally
        {
            lock (open) open.Remove(c);
            tcp.Close();
            if (s != null) s.Close();
        }
    }

    static byte[] ReadFrame(Stream s)
    {
        int len = Proxy.ReadVarInt(s);
        if (len < 1 || len > 1 << 23) throw new IOException();
        var b = new byte[len];
        for (int n = 0, k; n < len; n += k) if ((k = s.Read(b, n, len - n)) <= 0) throw new EndOfStreamException();
        return b;
    }

    /// Del servidor al juego, paquete a paquete: así se puede meter uno propio sin partir ninguno por la mitad.
    void Down(Conn c, Stream ss, byte[] f)
    {
        var cs = c.C.GetStream();
        int phase = 0; // 0 entrada, 1 configuración, 2 jugando
        try
        {
            for (; ; f = ReadFrame(ss))
            {
                c.Last = DateTime.UtcNow;
                lock (c.Write) { if (!c.Moved) Proxy.WritePacket(cs, f); }
                if (phase == 2) continue;
                // Con la compresión puesta va delante el tamaño original, o un 0 si el paquete no va comprimido.
                bool packed = c.Compressed && f[0] != 0; int at = c.Compressed ? 1 : 0;
                if (phase == 0)
                {
                    if (!c.Compressed && f[0] == 3) c.Compressed = true;
                    else if (packed || (f.Length > at && f[at] == 2)) phase = 1;
                }
                else if (!packed && f.Length == at + 1 && f[at] == 3) { phase = 2; c.Play = true; }
            }
        }
        catch (Exception) { }
        // El servidor ha cortado. Si ha sido por las buenas, el juego ya lo sabe y se va solo.
        // Si a los dos segundos sigue aquí, es que se ha caído.
        for (int i = 0; i < 20 && Inside(c); i++) Thread.Sleep(100);
        if (!Inside(c)) return;
        Move(c);
        for (int i = 0; i < 100 && Inside(c); i++) Thread.Sleep(100);
        c.C.Close();
    }
    bool Inside(Conn c) { lock (open) return open.Contains(c); }
}
