using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

/// Cuando la partida la lleva este PC.
partial class Party
{
    class Link
    {
        public string Name, Address, Have = "", World = "", Way = ""; public int Ms;
        public bool Backup, Owner, Left; public volatile bool Holding;
    }
    readonly List<Link> links = new List<Link>(); // por orden de llegada
    volatile bool hold;
    volatile string farewell, heir;
    List<Friend> last; // los que podían seguirla en el momento de despedirse
    DateTime since;    // cuándo se empezó a llevar
    DateTime missing = DateTime.MinValue; // cuándo se cortó con alguien sin despedirse

    /// Quién puede entrar, contando a quien la lleva.
    public Func<List<string>> Friends = () => new List<string>();
    /// Alguien de la lista ha llegado con otras mayúsculas: para el servidor sería otro jugador, así que hay que apuntarlo como se llama.
    public Action<string> Respelled = n => { };

    /// Quien no está en la lista y ha pedido entrar.
    public class Knock { public string Name; public int Id; public DateTime Seen, Told; public bool Refused, Answered; }
    readonly List<Knock> knocks = new List<Knock>(); int asked;

    /// Los que esperan respuesta ahora mismo, por orden de llegada.
    public List<Knock> Waiting { get { lock (knocks) return knocks.Where(k => !k.Refused && !k.Answered && (DateTime.UtcNow - k.Seen).TotalSeconds < 10).ToList(); } }
    public void Refuse(string name) { lock (knocks) Of(name).Refused = true; }
    /// Olvida lo que se le contestó: si lo intenta otra vez, se vuelve a preguntar.
    public void Pardon(string name) { lock (knocks) knocks.RemoveAll(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); }
    Knock Of(string name)
    {
        var k = knocks.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (k == null) knocks.Add(k = new Knock { Name = name, Id = ++asked });
        return k;
    }

    /// Qué se le contesta a quien quiere entrar: yes, no, taken (el nombre ya lo usa otro) o wait. Con canAsk, si no está en la lista se le pregunta a quien aloja.
    string Gate(string who, bool canAsk)
    {
#if TEST
        if (Environment.GetEnvironmentVariable("HCL_OFFLINE") == "1" && Environment.GetEnvironmentVariable("HCL_LIST") != "1") return "yes";
#endif
        if (!Auth.ValidName(who)) return "no";
        var all = Friends();
        if (all.Contains(who)) return "yes";
        if (who.Equals(Name, StringComparison.OrdinalIgnoreCase)) return "taken";
        if (all.Contains(who, StringComparer.OrdinalIgnoreCase))
        {
            if (server.Online.Contains(who, StringComparer.OrdinalIgnoreCase)) return "taken";
            Respelled(who); return "wait";
        }
        if (!canAsk) return "no";
        lock (knocks)
        {
            if (Waiting.Count >= 8 && !knocks.Any(x => x.Name.Equals(who, StringComparison.OrdinalIgnoreCase))) return "wait"; // ya hay bastante cola
            var k = Of(who);
            if (k.Refused) return "no";
            k.Name = who; k.Seen = DateTime.UtcNow;
        }
        Changed();
        return "wait";
    }

    /// Se ha cortado con todos los amigos a la vez y alguno podría estar siguiendo la partida.
    public bool Alone { get; private set; }
    public Action CutOff = () => { };
    /// La partida ya la lleva otro: hay que dejar la de aquí e ir a la suya.
    public Action<Answer> Outranked = a => { };

    /// A partir de este momento los demás ven que la partida se está encendiendo aquí.
    public void Starting(PartyInfo info, long epoch)
    {
        session = new object();
        info.epoch = epoch; info.host = Name; info.address = Address;
        Info = info; state = "start";
    }

    public void BeginHost()
    {
        object me = session = new object();
        lock (links) links.Clear();
        lock (knocks) knocks.Clear();
        hold = false; Alone = false; farewell = heir = null; last = null; since = DateTime.UtcNow; missing = DateTime.MinValue;
        Info.host = Name; Info.address = Address; Info.open = false;
        Info.Remember(Name, Address);
        Info.Save(LiveFile); Info.Save(InfoFile(Info.id));
        Store(Info.id).Rate = 2 << 20;
        state = "host";
        Proxy.Spawn(() => KeepCopies(me));
        Proxy.Spawn(() => Watch(me));
        Changed();
    }

    /// El siguiente en llevarla si este PC se cae, o null.
    public string NextHost { get { var h = Heirs().FirstOrDefault(); return h == null ? null : h.name; } }
    public Copy LastCopy { get { return PartyInfo.ValidId(Info.id) ? Store(Info.id).Latest : null; } }
    /// Cómo está la conexión con un amigo, para enseñarlo.
    public string LinkOf(string name)
    {
        lock (links) { var l = links.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); return l == null || l.Way == "" ? "" : l.Way + ", " + l.Ms + " ms"; }
    }

    /// Quiénes pueden seguirla, por orden: primero el dueño de la partida y luego según llegaron.
    List<Friend> Heirs()
    {
        var fixedList = last; if (fixedList != null) return fixedList;
        string mark = Info.epoch + "-", world = Paths.WorldName;
        lock (links) return links.Where(l => l.Backup && l.Have.StartsWith(mark) && l.World == world).OrderBy(l => l.Owner ? 0 : 1).Select(l => new Friend { name = l.Name, address = l.Address }).ToList();
    }

    /// Un amigo conectado: pregunta cada segundo y se le contesta cómo va todo.
    void Attend(Wire w, object q, string who)
    {
        object me = session;
        var l = new Link { Name = who, Address = q.Str("address") ?? "" };
        if (Info.Remember(who, l.Address)) { Info.Save(LiveFile); Info.Save(InfoFile(Info.id)); }
        lock (links) { links.RemoveAll(x => x.Name == who); links.Add(l); missing = DateTime.MinValue; }
        Changed();
        try
        {
            while (true)
            {
                object m = w.Read();
                if (session != me) return; // caído: que se note
                if (m.Str("leave") == "True") { l.Left = true; return; }
                l.Backup = m.Str("backup") == "True" && Tunnel.IsAddress(l.Address); l.Owner = m.Str("owner") == "True"; l.Have = m.Str("have") ?? ""; l.World = m.Str("world") ?? "";
                l.Way = m.Str("way") == "directa" ? "directa" : m.Str("way") == "por relé" ? "por relé" : ""; int.TryParse(m.Str("ms"), out l.Ms);
                string bye = farewell; bool h = hold; var c = LastCopy;
                List<Friend> known; lock (Info) known = Info.known;
                w.Send(new
                {
                    t = bye ?? "s", id = Info.id, epoch = Info.epoch, host = Name, address = Address, world = Paths.WorldName, move = server.MoveOrder,
                    copyEpoch = c == null ? 0 : c.epoch, copySeq = c == null ? 0 : c.seq, hold = h, to = heir ?? "", heirs = Heirs(), known = known
                });
                l.Holding = h;
                if (!Info.open && Heirs().Count > 0) { Info.open = true; Info.Save(LiveFile); }
                if (bye != null) { l.Left = true; return; }
            }
        }
        finally
        {
            lock (links) links.Remove(l);
            if (!l.Left && session == me) missing = DateTime.UtcNow;
            Changed();
        }
    }

    Copy Describe()
    {
        var s = Store(Info.id).Latest;
        return new Copy
        {
            id = Info.id, epoch = Info.epoch, seq = s != null && s.epoch == Info.epoch ? s.seq + 1 : 1, world = Paths.WorldName, version = ServerHost.WorldVersion,
            friends = string.Join(", ", Friends()), past = ServerHost.PastWorlds, deaths = server.AllDeaths, taken = Copy.Now,
            since = ServerHost.WorldStart, runs = server.Runs.Clone()
        };
    }

    void KeepCopies(object me)
    {
        var s = Store(Info.id); DateTime next = DateTime.MinValue; string world = null;
        for (; session == me; Thread.Sleep(500))
        {
            lock (links) if (!links.Any(l => l.Backup)) continue;
            string here = Paths.WorldName;
            if (here != world) { world = here; next = DateTime.MinValue; } // mundo nuevo: la copia de antes ya no vale
            if (DateTime.UtcNow < next) continue;
            var clock = Stopwatch.StartNew(); Copy made = null;
            try
            {
                server.Frozen(dir => { var c = Describe(); c.world = world = Path.GetFileName(dir); made = s.Take(dir, c); });
                next = DateTime.UtcNow.AddSeconds(made == null ? 5 : Math.Max(60, clock.Elapsed.TotalSeconds * 20));
#if TEST
                if (made != null) Log("copia " + made.Key + ": " + made.files.Count + " archivos, " + (made.files.Sum(f => f.n) >> 20) + " MB, " + clock.ElapsedMilliseconds + " ms");
#endif
            }
            catch (Exception e) { Log("No se ha podido copiar el mundo: " + e.Message); next = DateTime.UtcNow.AddSeconds(20); }
            Changed();
        }
    }

    /// Si se corta con algún amigo, puede que quien se haya quedado sin internet sea este PC y la partida siga en otro.
    void Watch(object me)
    {
        var peers = new Dictionary<string, Peer>();
        try
        {
            for (; session == me; Thread.Sleep(3000))
            {
                bool none; lock (links) none = links.Count == 0;
                bool alone = Hosting && Info.open && none && missing != DateTime.MinValue && (DateTime.UtcNow - missing).TotalSeconds > 5;
                if (alone != Alone) { Alone = alone; if (alone) CutOff(); Changed(); }
                bool cut = missing != DateTime.MinValue && (DateTime.UtcNow - missing).TotalMinutes < 15;
                if (!cut && (DateTime.UtcNow - since).TotalMinutes > 3) continue; // al principio también, por si dos la han encendido a la vez
                var a = Look(peers, 5000).Where(x => (x.Hosting || x.Starting) && (x.Epoch > Info.epoch || (x.Epoch == Info.epoch && string.CompareOrdinal(x.Name, Name) < 0))).OrderByDescending(x => x.Epoch).FirstOrDefault();
                if (a == null || !a.Hosting || session != me) continue;
                peers.Remove(a.Peer.Address);
                Outranked(a);
                return;
            }
        }
        finally { foreach (var p in peers.Values) p.Dispose(); }
    }

    /// Pregunta a todos los conocidos. Las conexiones se guardan de una vez para otra.
    List<Answer> Look(Dictionary<string, Peer> peers, int timeout, string extra = null)
    {
        List<string> all; lock (Info) all = Info.known.Select(f => f.address).ToList();
        if (!string.IsNullOrEmpty(extra)) all.Add(extra);
        foreach (string a in all.Distinct())
            if (a != Address && !peers.ContainsKey(a)) try { peers[a] = new Peer(a, (s, v) => { }); } catch (Exception) { }
        return Peer.AskAll(peers.Values, Info.id, timeout).Where(a => a.Id == Info.id).ToList();
    }

    // ---------- dejar de llevarla ----------

    /// Avisa a los amigos de que se queden esperando, porque la partida va a cambiar de PC.
    public void HoldAll()
    {
        hold = true;
        for (int i = 0; i < 40; i++) { lock (links) if (links.All(l => l.Holding)) return; Thread.Sleep(100); }
    }

    /// Con el servidor ya parado: última copia, y se espera a que la tengan.
    public void LastCopyOut(int seconds, string only, Action<string, double> progress)
    {
        var s = Store(Info.id); Copy c;
        lock (links) if (!links.Any(l => l.Backup)) return;
        s.Rate = 0;
        progress("Dejando una copia del mundo a tus amigos…", -1);
        c = s.Take(Paths.World, Describe());
        for (DateTime end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; Thread.Sleep(200))
            lock (links) if (!links.Any(l => l.Backup && l.Have != c.Key && (only == null || l.Name == only))) return;
    }

    /// Se despide. Con to, la partida sigue en el PC de ese amigo.
    public void EndHost(string to)
    {
        if (!Hosting) return;
        last = Heirs(); heir = to; farewell = to == null ? "bye" : "go";
        for (int i = 0; i < 40; i++) { lock (links) if (links.Count == 0) break; Thread.Sleep(100); }
        session = new object(); state = "idle";
        Info.open = to != null; // si sigue en otro PC, la próxima vez hay que ir a buscarla
        Info.Save(LiveFile); Info.Save(InfoFile(Info.id));
        Changed();
    }

    /// La deja sin despedirse.
    public void Drop() { session = new object(); state = "idle"; Changed(); }

    /// El servidor se ha caído: los amigos tienen que notarlo cuanto antes. Si alguno sigue la partida, se va detrás.
    public void Crash()
    {
        if (!Hosting) return;
        bool followed = NextHost != null;
        object me = session = new object(); state = "idle"; missing = since = DateTime.UtcNow;
        if (followed) Proxy.Spawn(() => Watch(me));
        Changed();
    }
}
