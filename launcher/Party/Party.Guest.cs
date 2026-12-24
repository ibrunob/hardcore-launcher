using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

/// Cuando se juega en el PC de otro.
partial class Party
{
    Peer peer; Relay relay;
    volatile bool searching, leaving; int pulling;
    DateTime heard;
    List<Friend> heirs = new List<Friend>(); string world = "", chosen = ""; // a quién le ha dejado la partida quien la llevaba

    /// Quién lleva la partida, cómo se llega a él y qué está pasando, para enseñarlo.
    public string HostName { get { return Info.host; } }
    public string Way { get { var p = peer; return p == null ? "" : p.Way; } }
    public int Ms { get; private set; }
    /// Lo que se está haciendo para seguir jugando, o vacío si todo va bien.
    public string Trouble = "";
    /// Progreso de la primera copia, de 0 a 1; -1 si no hay ninguna en marcha.
    public double Copying = -1;

    /// Enciende la partida en este PC con esa copia. Devuelve si ha salido bien.
    public Func<Copy, long, bool> TakeOver = (c, e) => false;
    /// Se ha acabado: el motivo, o null si ha sido cosa de este jugador.
    public Action<string> Ended = why => { };
    /// La partida sigue en otro PC.
    public Action<string> Moved = who => { };

    public void BeginGuest(Answer a, Relay through)
    {
        object me = session = new object();
        var known = Recall(a.Id) ?? new PartyInfo { id = a.Id };
        known.host = a.Name; known.address = a.Peer.Address; known.epoch = a.Epoch; known.open = false;
        known.Remember(a.Name, a.Peer.Address);
        Info = known; Info.Save(InfoFile(Info.id));
        peer = a.Peer; relay = through; heirs = new List<Friend>(); world = ""; Trouble = ""; heard = DateTime.UtcNow;
        searching = leaving = false; state = "guest";
        Proxy.Spawn(() => Follow(me));
        Changed();
    }

    /// Deja la partida de otro.
    public void Leave()
    {
        if (!Guest) return;
        leaving = true;
        var p = peer; object me = session;
        Task.Run(() => { Thread.Sleep(1500); if (session != me) return; session = new object(); state = "idle"; if (p != null) p.Dispose(); Changed(); });
    }

    void Follow(object me)
    {
        while (session == me && !leaving)
        {
            string end = Talk(me);
            if (session != me || leaving || end == "left") return;
            if (end == "bye") { Finish(me, Info.host + " ha apagado la partida."); return; }
            if (end == "no")
            {
                // La lleva todavía, pero no nos cuenta: este jugador ya no está en la lista.
                var a = peer.Ask(Info.id, 4000);
                if (a != null && a.Hosting) { Thread.Sleep(5000); continue; }
            }
            relay.Hold();
            if (end != "go")
            {
                // Puede ser solo un bache.
                searching = true;
                Say("Se ha cortado con " + Info.host + ". Probando otra vez…");
                bool back = false;
                for (DateTime until = DateTime.UtcNow.AddSeconds(9); DateTime.UtcNow < until && session == me && !leaving && !back; Thread.Sleep(300))
                {
                    var a = peer.Ask(Info.id, 3000);
                    back = a != null && a.Hosting && a.Epoch >= Info.epoch;
                    if (a != null && !a.Hosting) break; // el launcher contesta, pero ya no la lleva
                }
                if (back)
                {
                    relay.Release(peer.Host, peer.Port); searching = false; Say("");
                    Task.Run(() => { Thread.Sleep(3000); relay.MoveStale(); });
                    continue;
                }
            }
            searching = true;
            if (!Search(me, end == "go")) return;
            searching = false; Say("");
        }
    }

    void Say(string s) { if (s != "" && s != Trouble) Log(s); Trouble = s; Changed(); }

    void Finish(object me, string why)
    {
        if (session != me) return;
        session = new object(); state = "idle"; Trouble = "";
        peer.Dispose();
        Ended(why); Changed();
    }

    /// Habla con quien la lleva hasta que algo cambia. Devuelve qué: bye, go, no, lost o left.
    string Talk(object me)
    {
        try
        {
            using (var w = Wire.Open(peer.Host, peer.Port, 6000))
            {
                var s = Store(Info.id); bool changed = true;
                w.Send(new { op = "link", id = Info.id, name = Name, address = Address });
                while (true)
                {
                    if (leaving || session != me) { w.Send(new { leave = true }); return "left"; }
                    var clock = Stopwatch.StartNew(); Copy c = s.Latest;
                    w.Send(new { backup = CanHost, owner = Info.id == OwnId, have = c == null ? "" : c.Key, world = c == null ? "" : c.world, way = Way, ms = Ms });
                    object r = w.Read(); string t = r.Str("t");
                    if (t == "no") return "no";
                    Ms = (int)clock.ElapsedMilliseconds; heard = DateTime.UtcNow;
                    if (r.Str("id") != Info.id) return "no";
                    long epoch = long.Parse(r.Str("epoch"));
                    relay.MoveOrder = r.Str("move") ?? "";
                    heirs = Read(r.Arr("heirs")); world = r.Str("world") ?? "";
                    var known = Read(r.Arr("known"));
                    lock (Info)
                    {
                        changed |= epoch != Info.epoch || known.Count != Info.known.Count;
                        Info.epoch = epoch; if (known.Count > 0) Info.known = known;
                    }
                    if (changed) { Info.Save(InfoFile(Info.id)); changed = false; }
                    if (t == "go") { chosen = r.Str("to"); return "go"; }
                    if (t == "bye") return "bye";
                    if (r.Str("hold") == "True") relay.Hold();
                    long ce = long.Parse(r.Str("copyEpoch")); int cs = int.Parse(r.Str("copySeq"));
                    if (CanHost && ce > 0 && (c == null || ce > c.epoch || (ce == c.epoch && cs > c.seq))) Bring(me);
                    Changed();
                    for (int i = 0; i < 10 && !leaving; i++) Thread.Sleep(100);
                }
            }
        }
        catch (Exception) { return leaving ? "left" : "lost"; }
    }

    /// Trae la copia nueva sin parar la conversación.
    void Bring(object me)
    {
        if (Interlocked.Exchange(ref pulling, 1) == 1) return;
        Peer from = peer; bool first = Store(Info.id).Latest == null;
        Proxy.Spawn(() =>
        {
            try
            {
                if (first) Copying = 0;
                var c = Fetch(from, Info.id, v => Copying = first ? v : -1);
                if (c != null) Log("Copia del mundo al día: " + c.Key);
            }
            catch (Exception e) { Log("No se ha podido traer la copia del mundo: " + e.Message); Thread.Sleep(5000); }
            finally { Copying = -1; pulling = 0; Changed(); }
        });
    }

    /// Busca quién sigue la partida, o la sigue este PC. False si ya no hay que hacer nada más como invitado.
    bool Search(object me, bool agreed)
    {
        var peers = new Dictionary<string, Peer>(); peers[peer.Address] = peer;
        string old = Info.host; relay.Hold();
        if (!agreed) relay.MoveAll();
        Say(agreed ? (chosen == Name ? old + " te deja la partida…" : old + " deja la partida a " + chosen + "…") : "El PC de " + old + " no contesta. Buscando quién sigue la partida…");
        var mine = Store(Info.id).Latest;
        bool able = CanHost && mine != null && mine.epoch == Info.epoch && mine.world == world;
        if (agreed) heirs = heirs.OrderBy(h => h.name == chosen ? 0 : 1).ToList();
        int place = heirs.FindIndex(h => h.address == Address); if (place < 0) place = able ? heirs.Count : int.MaxValue;
        Peer next = null;
        try
        {
            DateTime start = DateTime.UtcNow;
            for (int round = 0; (DateTime.UtcNow - start).TotalMinutes < 4.5 && session == me && !leaving; round++, Thread.Sleep(700))
            {
                var all = Look(peers, 3500);
                var on = all.Where(a => a.Hosting && (a.Epoch > Info.epoch || (a.Epoch == Info.epoch && !agreed))).OrderByDescending(a => a.Epoch).FirstOrDefault();
                if (on != null)
                {
                    next = on.Peer; peer = next;
                    lock (Info) { Info.host = on.Name; Info.address = next.Address; Info.epoch = on.Epoch; }
                    Info.Remember(on.Name, next.Address); Info.Save(InfoFile(Info.id));
                    heard = DateTime.UtcNow;
                    relay.Release(next.Host, next.Port);
                    if (on.Name != old) Moved(on.Name);
                    return true;
                }
                var begun = all.FirstOrDefault(a => a.Starting && a.Epoch > Info.epoch);
                if (begun != null) { Say("La partida sigue en el PC de " + begun.Name + ". Encendiéndola…"); continue; }
                if (!agreed && all.Any(a => a.Hears)) { Say("Los demás siguen conectados con " + old + ": el corte es de tu conexión. Reintentando…"); continue; }
                if (!able) continue;
                // Primero quien va delante, si contesta; pero sin esperarle para siempre.
                int ahead = heirs.Take(Math.Min(place, heirs.Count)).Count(h => all.Any(a => a.Peer.Address == h.address));
                if (ahead > 0 && round < 12 * ahead) continue;
                if (place > 0 && (DateTime.UtcNow - start).TotalSeconds < (agreed ? 60 : 6)) continue;
                if (!Net.Online()) { Say("Este PC se ha quedado sin internet. Reintentando…"); continue; }
                Say("La partida sigue en tu PC. Encendiéndola…");
                Copy c = Store(Info.id).Latest; long epoch = Math.Max(Copy.Now, Info.epoch + 1);
                peer = null;
                if (TakeOver(c, epoch)) return false;
                if (session != me && state == "start") { session = me; state = "guest"; }
                able = false; Say("Este PC no ha podido seguir la partida. Buscando a otro…");
            }
            if (session != me || leaving) return false;
        }
        finally { foreach (var p in peers.Values) if (p != next) p.Dispose(); if (peer == null && next == null && session == me) peer = peers.Values.First(); }
        Finish(me, "No se ha podido seguir la partida: nadie más tiene una copia del mundo al día.");
        return false;
    }
}
