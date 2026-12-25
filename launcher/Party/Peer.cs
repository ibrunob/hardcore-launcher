using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

class Friend { public string name = "", address = ""; }

/// Lo que cada launcher recuerda de una partida: quién la lleva y dónde encontrar a los demás.
class PartyInfo
{
    public string id = "", host = "", address = "";
    public long epoch;          // cuándo la encendió quien la lleva: entre dos versiones de la partida, manda la mayor
    public bool open;           // encendida en este PC y con alguien que puede seguirla. Si se queda así, es que se cortó
    public List<Friend> known = new List<Friend>();

    public static bool ValidId(string id) { return Regex.IsMatch(id ?? "", @"\A[0-9a-f]{32}\z"); }
    public static bool ValidAddress(string a) { return Regex.IsMatch(a ?? "", @"\A[\w.:\-]{3,200}\z"); }

    public static PartyInfo Load(string file)
    {
        try { var p = Json.Convert<PartyInfo>(Json.Parse(File.ReadAllText(file))); if (p != null && ValidId(p.id)) { p.known = Clean(p.known); return p; } }
        catch (Exception) { }
        return null;
    }
    public void Save(string file)
    {
        string text; lock (this) text = Json.Write(this);
        for (int i = 0; ; i++) try { File.WriteAllText(file, text); return; } catch (IOException) { if (i == 5) return; Thread.Sleep(50); }
    }
    public static List<Friend> Clean(IEnumerable<Friend> l)
    {
        return (l ?? new Friend[0]).Where(f => f != null && Auth.ValidName(f.name) && ValidAddress(f.address)).GroupBy(f => f.name.ToLowerInvariant()).Select(g => g.First()).Take(16).ToList();
    }
    /// Apunta la dirección de alguien. True si no se sabía.
    public bool Remember(string name, string address)
    {
        if (!Auth.ValidName(name) || !ValidAddress(address)) return false;
        lock (this)
        {
            if (known.Any(f => f.name == name && f.address == address)) return false;
            known = Clean(new[] { new Friend { name = name, address = address } }.Concat(known));
            return true;
        }
    }
}

/// El launcher de otro jugador.
class Peer : IDisposable
{
    public readonly string Address;
    public string Host; public int Port;
    Tunnel tunnel;

    public Peer(string address, Action<string, double> progress)
    {
        Address = address;
        if (Tunnel.IsAddress(address)) { tunnel = new Tunnel(); Host = "127.0.0.1"; Port = tunnel.Join(address, progress); }
        else Game.SplitAddress(address, out Host, out Port);
    }

    /// Cómo se llega a él: «directa», «por relé» o nada si aún no se sabe.
    public string Way { get { return tunnel == null ? "directa" : tunnel.Way; } }

    /// Pregunta cómo está la partida en ese launcher. Null si no contesta.
    public Answer Ask(string id, int timeout)
    {
        try
        {
            using (var w = Wire.Open(Host, Port, timeout))
            {
                w.Send(new { op = "ask", id = id });
                object o = w.Read(); long e = 0, ce = 0; int cs = 0;
                long.TryParse(o.Str("epoch"), out e); long.TryParse(o.Str("copyEpoch"), out ce); int.TryParse(o.Str("copySeq"), out cs);
                if (!PartyInfo.ValidId(o.Str("id")) || !Auth.ValidName(o.Str("name"))) return null;
                return new Answer { Peer = this, Id = o.Str("id"), Name = o.Str("name"), State = o.Str("state"), Epoch = e, CopyEpoch = ce, CopySeq = cs, Hears = o.Str("hears") == "True" };
            }
        }
        catch (Exception) { return null; }
    }

    /// Pide entrar en la partida. Devuelve lo que contesta: yes, no, taken, wait o gone. Null si no contesta o si su launcher es de los de antes.
    public string Knock(string id, string name)
    {
        try { using (var w = Wire.Open(Host, Port, 6000)) { w.Send(new { op = "knock", id = id, name = name }); return w.Read().Str("t"); } }
        catch (Exception) { return null; }
    }

    /// Pregunta a todos a la vez.
    public static List<Answer> AskAll(IEnumerable<Peer> peers, string id, int timeout)
    {
        var t = peers.Select(p => Task.Run(() => p.Ask(id, timeout))).ToArray();
        Task.WaitAll(t);
        return t.Select(x => x.Result).Where(a => a != null).ToList();
    }

    public void Dispose() { if (tunnel != null) tunnel.Close(); }
}

class Answer
{
    public Peer Peer; public string Id, Name, State; public long Epoch, CopyEpoch; public int CopySeq;
    public bool Hears; // sigue en contacto con quien lleva la partida
    public bool Hosting { get { return State == "host"; } }
    public bool Starting { get { return State == "start"; } }
}
