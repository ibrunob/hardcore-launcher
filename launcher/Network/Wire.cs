using System;
using System.IO;
using System.Net.Sockets;
using System.Text;

/// Conversación entre dos launchers. Entra por la misma puerta que Minecraft, con un saludo que el juego nunca usa,
/// y sigue con un mensaje JSON por línea.
class Wire : IDisposable
{
    public const string Host = "hcl"; public const int Intent = 9;
    const int MaxLine = 32 << 20;

    readonly TcpClient c;
    readonly Stream s;
    readonly byte[] buf = new byte[65536]; int from, to;

    public Wire(TcpClient c, int timeout)
    {
        this.c = c; c.NoDelay = true;
        c.ReceiveTimeout = c.SendTimeout = timeout;
        s = c.GetStream();
    }

    public static Wire Open(string host, int port, int timeout)
    {
        var c = new TcpClient();
        Native.Private(c.Client);
        try
        {
            if (!c.ConnectAsync(host, port).Wait(timeout)) throw new IOException("Sin respuesta");
            var w = new Wire(c, timeout);
            var hello = new MemoryStream();
            Proxy.WriteVarInt(hello, 0); Proxy.WriteVarInt(hello, 0); Proxy.WriteString(hello, Host);
            hello.WriteByte(0); hello.WriteByte(0); Proxy.WriteVarInt(hello, Intent);
            Proxy.WritePacket(w.s, hello.ToArray());
            return w;
        }
        catch (Exception e) { c.Close(); if (e is AggregateException) throw new IOException("Sin respuesta", e); throw; }
    }

    public int Timeout { set { c.ReceiveTimeout = c.SendTimeout = value; } }

    public void Send(object o)
    {
        byte[] b = Encoding.UTF8.GetBytes(Json.Write(o) + "\n");
        s.Write(b, 0, b.Length);
    }
    public void Send(byte[] b, int n) { s.Write(b, 0, n); }

    bool Fill()
    {
        from = 0; to = s.Read(buf, 0, buf.Length);
        return to > 0;
    }

    public object Read()
    {
        var line = new MemoryStream();
        while (true)
        {
            if (from == to && !Fill()) throw new EndOfStreamException();
            int i = Array.IndexOf(buf, (byte)'\n', from, to - from), n = (i < 0 ? to : i) - from;
            line.Write(buf, from, n); from += n;
            if (line.Length > MaxLine) throw new IOException("Mensaje demasiado largo");
            if (i < 0) continue;
            from++;
            try { return Json.Parse(Encoding.UTF8.GetString(line.ToArray())); }
            catch (ArgumentException e) { throw new IOException("Mensaje incomprensible", e); }
        }
    }

    public void Read(byte[] b, int n)
    {
        for (int k = 0; k < n; )
        {
            if (from == to && !Fill()) throw new EndOfStreamException();
            int m = Math.Min(n - k, to - from);
            Buffer.BlockCopy(buf, from, b, k, m); from += m; k += m;
        }
    }

    public void Dispose() { c.Close(); }
}
