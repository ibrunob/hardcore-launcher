using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

/// La partida vista por este launcher: si la lleva él, si juega en la de otro, y qué hacer cuando quien la lleva desaparece.
///
/// Quien la lleva hace una copia del mundo cada minuto y los amigos se la van trayendo. Cada segundo hablan entre ellos.
/// Si deja de contestar, el primero de los que tienen la copia al día la enciende en su PC y los demás van detrás.
/// Este archivo es lo común; Party.Host.cs es quien la lleva y Party.Guest.cs quien juega en la de otro.
partial class Party
{
    readonly ServerHost server;
    readonly Dictionary<string, Copies> stores = new Dictionary<string, Copies>();
    volatile string state = "idle"; // idle, start (encendiéndola), host o guest
    volatile object session = new object(); // cambia al empezar o acabar: los hilos de antes lo notan y terminan

    public string Name = "", Address = "";
    /// Si este PC puede quedarse la partida: el jugador ha dicho que sí y tiene memoria.
    public bool CanHost;
    public PartyInfo Info = new PartyInfo();
    public event Action Changed = delegate { };
    public event Action<string> Log = delegate { };

    public Party(ServerHost server)
    {
        this.server = server;
        server.Door.Visitor = Visit;
        server.Door.Gate = (name, direct) => Gate(name, direct);
    }

    public bool Hosting { get { return state == "host"; } }
    public bool Guest { get { return state == "guest"; } }
    /// Se está encendiendo aquí.
    public bool Rising { get { return state == "start"; } }

    public static bool EnoughMemory { get { return new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory > 6UL << 30; } }

    static string LiveFile { get { return Path.Combine(Paths.Server, "partida.json"); } }
    static string InfoFile(string id) { return Path.Combine(Paths.Dir("relevo", id), "partida.json"); }

    /// La partida del mundo que hay en este PC.
    public static PartyInfo Live()
    {
        var p = PartyInfo.Load(LiveFile);
        if (p == null) { p = new PartyInfo { id = Guid.NewGuid().ToString("N") }; p.Save(LiveFile); }
        return p;
    }
    /// La que se aloja en este PC, aunque ahora se esté llevando la de un amigo.
    public static string OwnId { get { var p = PartyInfo.Load(Path.Combine(Paths.Dir("server"), "partida.json")); return p == null ? "" : p.id; } }
    /// La partida empieza de cero: las copias que tengan los amigos de los mundos de antes ya no valen.
    public static void Forgotten() { var p = Live(); p.epoch = Math.Max(Copy.Now, p.epoch + 1); p.open = false; p.Save(LiveFile); }
    /// Lo que se recuerda de una partida ajena, o null.
    public static PartyInfo Recall(string id) { return PartyInfo.ValidId(id) && Directory.Exists(Path.Combine(Paths.Root, "relevo", id)) ? PartyInfo.Load(InfoFile(id)) : null; }
    public static bool Any { get { return Directory.Exists(Path.Combine(Paths.Root, "relevo")); } }

    public Copies Store(string id)
    {
        lock (stores)
        {
            Copies c;
            if (!stores.TryGetValue(id, out c)) stores[id] = c = new Copies(id);
            return c;
        }
    }
    Copies Known(string id) { return PartyInfo.ValidId(id) && Directory.Exists(Path.Combine(Paths.Root, "relevo", id)) ? Store(id) : null; }

    /// Trae la copia de otro launcher si es más nueva que la de aquí. Devuelve la mejor de las dos.
    public Copy Fetch(Peer from, string id, Action<double> progress)
    {
        using (var w = Wire.Open(from.Host, from.Port, 60000))
        {
            w.Send(new { op = "pull", id = id, name = Name });
            return Store(id).Pull(w, progress);
        }
    }

    /// Alguien ya no juega: que no pueda reclamar la partida más adelante.
    public void Forget(string name)
    {
        var live = Hosting ? Info : Live(); var seen = Recall(live.id);
        Drop(live, name); live.Save(LiveFile);
        if (seen != null) { Drop(seen, name); seen.Save(InfoFile(seen.id)); }
    }
    static void Drop(PartyInfo p, string name) { lock (p) p.known = p.known.Where(f => !f.name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList(); }

    // ---------- lo que preguntan los demás launchers ----------

    void Visit(Wire w)
    {
        object q = w.Read(); string op = q.Str("op"), id = q.Str("id"), who = q.Str("name");
        if (op == "ask") w.Send(Describe(id));
        else if (op == "pull")
        {
            var s = Known(id);
            if (s != null && s.Latest != null && Allowed(id, who)) s.Serve(w);
        }
        else if (op == "link")
        {
            if (Hosting && (id == "" || id == Info.id) && Allowed(Info.id, who)) Attend(w, q, who);
            else w.Send(new { t = "no" });
        }
        else if (op == "knock") w.Send(new { t = state == "idle" || Guest || (id != "" && id != Info.id) ? "gone" : state == "start" ? "wait" : Gate(who, true) });
    }

    object Describe(string id)
    {
        bool mine = state != "idle" && (string.IsNullOrEmpty(id) || id == Info.id);
        if (mine) id = Info.id;
        var s = Known(id); var c = s == null ? null : s.Latest;
        return new
        {
            id = id ?? "", name = Name, state = mine ? state : "idle", epoch = mine ? Info.epoch : 0,
            copyEpoch = c == null ? 0 : c.epoch, copySeq = c == null ? 0 : c.seq,
            hears = mine && Guest && !searching && (DateTime.UtcNow - heard).TotalSeconds < 5
        };
    }

    bool Allowed(string id, string who)
    {
        IEnumerable<string> list;
        if (Hosting && id == Info.id) list = Friends();
        else { var s = Known(id); if (s == null || s.Latest == null) return false; list = s.Latest.friends.Split(',').Select(n => n.Trim()); }
        return Auth.ValidName(who) && list.Contains(who, StringComparer.OrdinalIgnoreCase);
    }

    static List<Friend> Read(object[] l) { return PartyInfo.Clean(l.Select(o => new Friend { name = o.Str("name") ?? "", address = o.Str("address") ?? "" })); }
}
