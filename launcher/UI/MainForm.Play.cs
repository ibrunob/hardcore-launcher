using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

/// Jugar, alojar la partida, unirse a la de otro y cambiar de una cosa a la otra.
partial class MainForm
{
    readonly Party party;
    Relay relay; // por donde pasa el juego que está abierto
    Game playing;
    string guests = ""; // quién puede entrar en la partida de un amigo mientras se lleva aquí

    void WireParty()
    {
        party.Friends = () => { var l = Friends(); l.Insert(0, cfg.offlineName); return l; };
        party.Changed += () => UI(Refresh_);
        party.Log += l => UI(() => AddLog(l));
        party.TakeOver = (c, epoch) =>
        {
            var done = new TaskCompletionSource<bool>();
            UI(async () =>
            {
                while (busy) await Task.Delay(200);
                bool ok = false; busy = true; note = ""; Refresh_();
                try { ok = await HostFrom(c, epoch); }
                catch (Exception e) { AddLog("No se ha podido seguir la partida aquí: " + e.Message); }
                finally { busy = false; Refresh_(); }
                done.TrySetResult(ok);
            });
            return done.Task.Result;
        };
        party.Moved = who => UI(() => { Status("La partida sigue en el PC de " + who + "."); Reattach(); });
        party.Ended = why => UI(async () =>
        {
            if (why != null) Status(why);
            // El juego ya sabe que se ha acabado, o está esperando una partida que no va a volver.
            await Task.Delay(3000);
            if (party.Guest || server.Running || relay == null) return;
            relay.Close(); relay = null; server.Use(false); Refresh_();
        });
        party.CutOff = () =>
        {
            string me = cfg.offlineName;
            server.Command("title " + me + " times 10 120 20");
            server.Command("title " + me + " subtitle " + Deaths.Text("Puede que la partida siga sin ti en otro PC", "white"));
            server.Command("title " + me + " title " + Deaths.Text("Sin conexión con tus amigos", "red"));
        };
        party.Respelled = name => UI(async () =>
        {
            if (busy || Friends().Contains(name) || !Friends().Contains(name, StringComparer.OrdinalIgnoreCase)) return; // vuelve a avisar solo
            await Guard(async () => { Allow = string.Join(", ", Friends().Select(n => n.Equals(name, StringComparison.OrdinalIgnoreCase) ? name : n)); await WriteAllowed(); });
        });
        server.Answered += (id, yes) => UI(() => { var k = party.Waiting.FirstOrDefault(x => x.Id == id); if (k != null) Answer(k, yes); });
        party.Outranked = a => UI(async () =>
        {
            while (busy) await Task.Delay(200);
            await Guard(() => FollowTo(a));
        });
        server.Crashed += () =>
        {
            if (!party.Hosting) return; // aún no había terminado de encenderse: ya lo cuenta quien lo estaba encendiendo
            var r = relay; bool followed = party.NextHost != null;
            if (r != null) r.Hold();
            var info = party.Info;
            party.Crash();
            if (!followed && CanRise())
            {
                // Los amigos ven que se está encendiendo otra vez y esperan sin salir del juego.
                party.Starting(info, Math.Max(Copy.Now, info.epoch + 1));
                UI(() => RiseAgain(info));
                return;
            }
            UI(async () =>
            {
                Status("El servidor se ha cerrado solo. Mira «Registro»." + (followed ? " Si un amigo sigue la partida, entrarás en ella." : ""));
                if (followed) await Task.Delay(120000);
                if (relay == r && r != null && !party.Guest && !server.Running) { r.Close(); relay = null; }
            });
        };
    }

    readonly Queue<DateTime> falls = new Queue<DateTime>();
    /// Si se cae una y otra vez, encenderlo de nuevo no arregla nada.
    bool CanRise()
    {
        lock (falls)
        {
            while (falls.Count > 0 && (DateTime.UtcNow - falls.Peek()).TotalMinutes > 15) falls.Dequeue();
            falls.Enqueue(DateTime.UtcNow);
            return falls.Count <= 2;
        }
    }

    /// El servidor se ha cerrado solo y ningún amigo puede seguir la partida: se vuelve a encender con el mismo mundo.
    async void RiseAgain(PartyInfo info)
    {
        while (busy) await Task.Delay(200);
        if (closing || server.Running || !party.Rising) return;
        busy = true; note = ""; Refresh_(); meter.Value = -1;
        Status("El servidor se ha cerrado solo. Encendiéndolo otra vez…");
        try
        {
            string version = ServerHost.WorldVersion, uuid = Paths.Borrowed ? "" : cfg.uuid;
            var game = await Install(version, true);
            await Task.Run(() => server.Start(game, serverPort, session, uuid, Progress));
            party.BeginHost();
            SetThreadExecutionState(0x80000001);
            if (relay != null) { relay.MoveOrder = server.MoveOrder; relay.Release("127.0.0.1", serverPort); Reattach(); }
            Done("El servidor se cerró solo y ya ha vuelto. Puede faltar lo último que hicisteis.");
        }
        catch (Exception e)
        {
            AddLog("No se ha podido volver a encender: " + e.Message);
            party.Drop();
            if (relay != null) { relay.Close(); relay = null; }
            Done("El servidor se ha cerrado solo y no ha vuelto a encenderse. Mira «Registro».");
        }
        finally { busy = false; Refresh_(); }
    }

    // ---------- alguien quiere entrar ----------

    /// Cada segundo: si hay alguien esperando, avisa a quien aloja aunque esté dentro del juego.
    void WatchDoor()
    {
        var all = party.Hosting && server.Running ? party.Waiting : new List<Party.Knock>();
        bool fresh = false;
        foreach (var k in all.Where(k => (DateTime.UtcNow - k.Told).TotalSeconds > 45))
        {
            fresh |= k.Told == DateTime.MinValue;
            if (!busy && server.Online.Contains(cfg.offlineName)) server.AskDoor(cfg.offlineName, k.Name, k.Id);
            else if (k.Told != DateTime.MinValue) continue; // en cuanto entre en el juego se le dice
            k.Told = busy ? DateTime.UtcNow.AddSeconds(-40) : DateTime.UtcNow;
        }
        if (fresh && ActiveForm != this) Native.Flash(Handle);
    }

    async void Answer(Party.Knock k, bool yes)
    {
        if (k.Answered) return;
        k.Answered = true; Refresh_();
        while (busy) await Task.Delay(300); // puede estar creándose un mundo nuevo
        await Guard(async () =>
        {
            if (yes)
            {
                Allow = string.Join(", ", Friends().Concat(new[] { k.Name }));
                await WriteAllowed();
                party.Pardon(k.Name);
                Done(k.Name + " ya puede entrar.", () => RemoveFriend(k.Name));
            }
            else
            {
                party.Refuse(k.Name);
                Done(k.Name + " se queda fuera.", async () => { party.Pardon(k.Name); Done(k.Name + " puede volver a pedirlo."); await Task.Yield(); });
            }
            server.Command("tellraw " + cfg.offlineName + " " + Deaths.Text(k.Name + (yes ? " ya puede entrar" : " se queda fuera"), yes ? "green" : "gray"));
        });
    }

    async Task Play()
    {
        if (!EnsureName()) return;
        session = Auth.Offline(cfg.offlineName); party.Name = cfg.offlineName;
        if (server.Running) { StartClient(await Install(ServerHost.WorldVersion, true), "127.0.0.1", serverPort); return; }
        if (hostTab.Checked) await PlayHost(); else await PlayJoin();
    }

    Task<Game> Install(string version, bool withServer) { return Task.Run(() => { var g = Game.Load(version); g.Install(withServer, Progress); return g; }); }

    // ---------- en la partida de otro ----------

    async Task PlayJoin()
    {
        string addr = cfg.address;
        if (addr == "") throw new UserError("Falta la dirección de tu amigo\n\nPídesela y pégala en la casilla, o pídele que te mande su launcher: ya la lleva puesta.");
        // Llamarse a uno mismo no contesta nunca, y se tardaba casi un minuto en decirlo.
        if (addr == cfg.hostAddress) throw new UserError("Esa dirección es la tuya\n\nPara jugar en tu partida, elige «Alojar partida». Para entrar en la de un amigo, pídele la suya.");
        bool p2p = Tunnel.IsAddress(addr);
        if (!p2p) { string h; int n; Game.SplitAddress(addr, out h, out n); }
        cfg.Save();
        Status("Buscando la partida…");
        // Si ya se ha jugado antes, puede llevarla cualquiera de los de entonces.
        var before = cfg.partyAddress == addr ? Party.Recall(cfg.party) : null;
        var all = new List<string> { addr };
        if (before != null) all.AddRange(before.known.Select(f => f.address));
        string old = null;
        var found = await Task.Run(() =>
        {
            var peers = Dial(all);
            try
            {
                // La conexión directa tarda unos segundos en establecerse.
                for (DateTime end = DateTime.UtcNow.AddSeconds(p2p ? 40 : 6); DateTime.UtcNow < end; Thread.Sleep(700))
                {
                    var said = Peer.AskAll(peers, before == null ? "" : before.id, 5000);
                    var on = said.Where(a => a.Hosting).OrderByDescending(a => a.Epoch).FirstOrDefault();
                    if (on != null) { peers.Remove(on.Peer); return on; }
                    if (said.Any(a => a.Starting)) { Progress("La partida se está encendiendo…", -1); end = end.AddSeconds(2); continue; }
                    // Un launcher antiguo, o un servidor cualquiera.
                    var first = peers.FirstOrDefault(x => x.Address == addr);
                    if (first != null && said.All(a => a.Peer != first) && (old = Game.PingVersion(first.Host, first.Port)) != null
                        && first.Ask("", 5000) == null) { // ahora que se llega a él, seguro que no es de los de ahora
                        peers.Remove(first); return new Answer { Peer = first }; }
                }
                return null;
            }
            finally { foreach (var x in peers) x.Dispose(); }
        });
        if (found != null && found.Id != null)
        {
            cfg.party = found.Id; cfg.partyAddress = addr; cfg.Save();
            if (cfg.backup == "" && Party.EnoughMemory) AskBackup(found.Name);
            await JoinPeer(found);
            return;
        }
        if (found != null)
        {
            plain = found.Peer;
            StartClient(await Install(old, false), plain.Host, plain.Port);
            return;
        }
        var mine = before != null && cfg.backup == "yes" ? party.Store(before.id).Latest : null;
        if (mine == null) throw new UserError("La partida de tu amigo no responde.\n\nComprueba que la tiene encendida y que la dirección es la que te ha pasado.");
        string owner = before.known.Where(f => f.address == addr).Select(f => f.name).FirstOrDefault() ?? "Tu amigo";
        if (!Dialog.Ask(this, owner + " no tiene la partida encendida", "Puedes encenderla tú con tu copia de " + Ago(Copy.Epoch.AddSeconds(mine.taken).ToLocalTime()) + ".\n\nDeja después tu launcher abierto, para que " + (owner == "Tu amigo" ? "tu amigo" : owner) + " recoja lo que avancéis.",
            "Encenderla aquí", "Ahora no", true)) return;
        await Standby();
        if (!party.CanHost) throw new UserError("No se ha podido preparar tu conexión.\n\nComprueba tu internet y prueba otra vez.");
        mine = await Newest(before, mine);
        if (await HostFrom(mine, Math.Max(Copy.Now, before.epoch + 1))) StartClient(await Install(mine.version, true), "127.0.0.1", serverPort);
    }
    Peer plain; // servidor sin relevo

    List<Peer> Dial(IEnumerable<string> addresses)
    {
        var l = new List<Peer>();
        foreach (string a in addresses.Distinct()) if (a != party.Address && a != cfg.hostAddress) try { l.Add(new Peer(a, Progress)); } catch (UserError) { if (l.Count == 0) throw; }
        return l;
    }

    /// Por si otro amigo tiene una copia más nueva que esta.
    Task<Copy> Newest(PartyInfo info, Copy mine)
    {
        return Task.Run(() =>
        {
            Progress("Comprobando quién tiene la copia más nueva…", -1);
            var peers = Dial(info.known.Select(f => f.address));
            try
            {
                var best = Best(Peer.AskAll(peers, info.id, 6000), mine == null ? 0 : mine.epoch, mine == null ? 0 : mine.seq);
                return best == null ? mine : party.Fetch(best.Peer, info.id, v => Progress("Trayendo la copia de " + best.Name + "…", v));
            }
            finally { foreach (var x in peers) x.Dispose(); }
        });
    }
    static Answer Best(IEnumerable<Answer> l, long epoch, int seq)
    {
        return l.Where(a => a.CopyEpoch > epoch || (a.CopyEpoch == epoch && a.CopySeq > seq)).OrderByDescending(a => a.CopyEpoch).ThenByDescending(a => a.CopySeq).FirstOrDefault();
    }

    void AskBackup(string host)
    {
        bool yes = true;
#if TEST
        if (Environment.GetEnvironmentVariable("HCL_OFFLINE") != "1")
#endif
        yes = Dialog.Ask(this, "¿Seguir jugando si se cae " + host + "?", "Tu launcher guarda una copia del mundo y la partida puede continuar en tu PC.\n\nHay que aceptar el contrato de Minecraft (EULA):\nhttps://aka.ms/MinecraftEULA", "Sí, lo acepto", "No, gracias", false);
        SetBackup(yes);
    }
    void SetBackup(bool on)
    {
        cfg.backup = on ? "yes" : "no"; if (on) cfg.eula = true;
        cfg.Save();
        if (backup.Checked != on) backup.Checked = on;
    }

    string waitingFor = ""; // de quién se espera que deje entrar
    System.Threading.CancellationTokenSource asking;

    /// Pide entrar hasta que contesten. «old» si su launcher es de los que no saben de esto.
    static string AskIn(Answer a, string name, System.Threading.CancellationToken stop)
    {
        for (int silent = 0; !stop.IsCancellationRequested; stop.WaitHandle.WaitOne(2000))
        {
            string said = a.Peer.Knock(a.Id, name);
            if (said == null) { if (++silent == 4) return "old"; continue; }
            silent = 0; if (said != "wait") return said;
        }
        return "cancel";
    }

    /// Entra en la partida que lleva otro. False si al final no.
    async Task<bool> JoinPeer(Answer a)
    {
        server.Use(a.Id != Party.OwnId);
        await Standby();
        string version = null; Peer p = a.Peer;
        Status("Entrando en la partida de " + a.Name + "…");
        await Task.Run(() => { for (DateTime end = DateTime.UtcNow.AddSeconds(60); (version = Game.PingVersion(p.Host, p.Port)) == null && DateTime.UtcNow < end; ) Thread.Sleep(1000); });
        if (version == null) { p.Dispose(); throw new UserError("La partida de " + a.Name + " no responde.\n\nPuede que se esté cerrando. Prueba otra vez en un momento."); }
        // Se pide entrar desde el principio: así quien aloja puede contestar mientras aquí se descarga el juego.
        Game game; string said, me = cfg.offlineName;
        asking = new System.Threading.CancellationTokenSource();
        try
        {
            var stop = asking.Token; var ask = Task.Run(() => AskIn(a, me, stop));
            game = await Install(version, false);
            await Task.WhenAny(ask, Task.Delay(1500));
            if (!ask.IsCompleted) { waitingFor = a.Name; meter.Value = percent = -1; Refresh_(); }
            said = await ask;
        }
        catch (Exception) { p.Dispose(); throw; }
        finally { asking.Cancel(); waitingFor = ""; }
        if (said != "yes" && said != "old")
        {
            p.Dispose(); server.Use(false);
            if (said == "cancel") return false;
            throw new UserError(said == "taken" ? "En esta partida ya hay un " + me + "\n\nCambia tu nombre arriba a la derecha y vuelve a pulsar JUGAR."
                : said == "gone" ? "La partida de " + a.Name + " se acaba de cerrar\n\nPídele que la encienda y prueba otra vez."
                : a.Name + " no te ha dejado entrar\n\nSi ha sido sin querer, pídele que añada a " + me + " a su lista de amigos.");
        }
        if (relay == null) relay = new Relay();
        party.BeginGuest(a, relay);
        StartClient(game, p.Host, p.Port);
        if (said == "old") Done("Si no te deja entrar, pídele a " + a.Name + " que te añada como " + me + ".");
        // Con el servidor ya descargado, si hay que seguir la partida aquí se tarda mucho menos.
        if (party.CanHost) Prepare(version);
        return true;
    }

    void Prepare(string version)
    {
        Task.Run(() =>
        {
            try { var g = Game.Load(version); g.Install(true, (s, v) => { }); Skins.Prepare(g, (s, v) => { }); }
            catch (Exception e) { UI(() => AddLog("No se ha podido dejar listo el servidor de reserva: " + e.Message)); }
        });
    }

    Task standing = Task.CompletedTask;
    /// Tiene encendida la conexión de este launcher aunque no se aloje nada, para que los demás lo encuentren.
    /// De una en una: si no, una que se rinde tarde cierra la puerta que otra acaba de abrir.
    Task Standby() { return standing = StandbyAfter(standing); }
    async Task StandbyAfter(Task before)
    {
        await before;
        party.Name = cfg.offlineName;
        if (server.Running || !Auth.ValidName(cfg.offlineName)) return;
        if (cfg.backup != "yes" || !Party.EnoughMemory) { party.CanHost = false; return; }
        if (server.Door.IsOpen && party.CanHost && party.Address != "") return;
        try
        {
            string key = P2pKey();
            await Task.Run(() =>
            {
                CloseDoor();
                int port = Tunnel.FreePort();
                server.Door.Open(port, true);
                party.Address = tunnel.Host(key, port, (s, v) => { });
            });
            party.CanHost = true;
        }
        catch (OperationCanceledException) { CloseDoor(); }
        catch (Exception e) { CloseDoor(); AddLog("Este PC no puede quedar de reserva: " + e.Message); }
    }
    void CloseDoor() { party.CanHost = false; party.Address = ""; server.Door.Close(); tunnel.Close(); }

    // ---------- cambiar de PC ----------

    /// Enciende en este PC la partida que llevaba otro.
    async Task<bool> HostFrom(Copy c, long epoch)
    {
        bool mine = c.id == Party.OwnId;
        server.Use(!mine);
        var live = Party.Live();
        party.Starting(party.Info.id == c.id ? party.Info : Party.Recall(c.id) ?? new PartyInfo { id = c.id }, epoch);
        guests = c.friends;
        if (mine) { cfg.friends = string.Join(", ", c.friends.Split(Between, StringSplitOptions.RemoveEmptyEntries).Where(n => !n.Equals(cfg.offlineName, StringComparison.OrdinalIgnoreCase))); cfg.Save(); }
        string uuid = mine ? cfg.uuid : "", me = cfg.offlineName;
        Status("Encendiendo la partida en tu PC…");
        var game = await Install(c.version, true);
        if (live.id != c.id || c.epoch > live.epoch || !ServerHost.HasWorld)
            await Task.Run(() => { Progress("Preparando la copia del mundo…", -1); server.Adopt(c, party.Store(c.id).Folder(c), uuid, me); });
        await WriteAllowed();
        ClearLog();
        await Task.Run(() => server.Start(game, server.Door.Port, session, uuid, Progress));
        serverPort = server.Door.Port; shut = "";
        party.BeginHost();
        SetThreadExecutionState(0x80000001);
        if (relay != null) { relay.MoveOrder = server.MoveOrder; relay.Release("127.0.0.1", serverPort); Reattach(); }
        Done("Ahora la partida la llevas tú. Deja el launcher abierto.");
        Announce(me);
        return true;
    }

    async void Announce(string who)
    {
        await Task.Delay(12000);
        if (!server.Running) return;
        server.Command("title @a times 10 80 20");
        server.Command("title @a subtitle " + Deaths.Text("Sigue en el PC de " + who, "white"));
        server.Command("title @a title " + Deaths.Text("La partida continúa", "green"));
    }

    /// Otro ha seguido la partida mientras este PC no estaba: se deja la de aquí y se va a la suya.
    async Task FollowTo(Answer a)
    {
        Status("La partida sigue en el PC de " + a.Name + ". Cambiando…");
        bool inside = client != null && !client.HasExited && relay != null;
        if (inside) { relay.Hold(); relay.MoveAll(); }
        party.Drop();
        await Task.Run(() => server.Stop());
        SetThreadExecutionState(0x80000000);
        if (!inside) { a.Peer.Dispose(); Done("La partida sigue en el PC de " + a.Name + ". Pulsa JUGAR para entrar."); return; }
        server.Use(a.Id != Party.OwnId);
        relay.Release(a.Peer.Host, a.Peer.Port);
        party.BeginGuest(a, relay);
        Reattach();
        Done("La partida sigue en el PC de " + a.Name + ".");
    }

    /// Si el juego no ha podido volver a entrar solo, se cierra y se abre otra vez.
    async void Reattach()
    {
        var p = client; var r = relay;
        await Task.Delay(25000);
        if (p == null || p != client || r != relay || r == null || p.HasExited || r.InUse || !(party.Guest || server.Running)) return;
        Status("Abriendo Minecraft otra vez…");
        try { p.Kill(); } catch (InvalidOperationException) { } catch (Win32Exception) { }
        Launch(playing);
        await Task.Delay(8000);
        if (note == "Abriendo Minecraft otra vez…") { note = ""; Refresh_(); } // ya se ha abierto
    }

    void StartClient(Game game, string host, int port)
    {
        if (relay == null) relay = new Relay();
        if (server.Running) relay.MoveOrder = server.MoveOrder;
        relay.Release(host, port);
        Launch(game);
    }

    void Launch(Game game)
    {
        playing = game;
#if TEST
        var p = Environment.GetEnvironmentVariable("HCL_NOGAME") == "1" ? Process.Start(new ProcessStartInfo("powershell", "-c Start-Sleep 3600") { UseShellExecute = false, CreateNoWindow = true }) : game.Launch(session, "127.0.0.1:" + relay.Port);
#else
        var p = game.Launch(session, "127.0.0.1:" + relay.Port);
#endif
        client = p;
        DateTime started = DateTime.Now;
        p.EnableRaisingEvents = true;
        p.Exited += (s, e) => UI(() =>
        {
            if (client != p) return; // se ha abierto otro
            if (game.Fell && relay != null) { Launch(game); return; } // no ha arrancado con algún mod: se abre sin él
            if (relay != null) { relay.Close(); relay = null; }
            if (plain != null) { plain.Dispose(); plain = null; }
            if (party.Guest) party.Leave();
            if (!server.Running) server.Use(false);
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (p.ExitCode != 0 && (DateTime.Now - started).TotalSeconds < 90)
                Status("Minecraft se ha cerrado con un error. Mira game\\logs\\latest.log en «Registro», «Abrir carpeta».");
            else Status(server.Running ? "Has salido del juego. Tus amigos pueden seguir." : "");
            Refresh_();
        });
        if (!server.Running) { WindowState = FormWindowState.Minimized; }
    }

    // ---------- alojar la propia ----------

    bool AcceptEula()
    {
#if TEST
        cfg.eula = true;
#endif
        if (!cfg.eula && !Dialog.Ask(this, "Contrato de Minecraft", "Para alojar hay que aceptarlo (EULA):\n\nhttps://aka.ms/MinecraftEULA", "Lo acepto", "Ahora no", false)) { Done("Para alojar la partida hace falta aceptar el contrato de Minecraft."); return false; }
        cfg.eula = true;
        if (cfg.backup == "") SetBackup(true); else cfg.Save();
        return true;
    }

    async Task PlayHost()
    {
        if (!AcceptEula()) return;
        server.Use(false);
        var info = Party.Live(); var seen = Party.Recall(info.id);
        if (seen != null) foreach (var f in Enumerable.Reverse(seen.known)) info.Remember(f.name, f.address);
        if (info.known.Any(f => f.address != cfg.hostAddress))
        {
            Status("Mirando si la partida ha seguido en el PC de algún amigo…");
            var best = party.Store(info.id).Latest; if (best != null && best.epoch <= info.epoch) best = null;
            List<Answer> said = null; Answer on = null;
            await Task.Run(() =>
            {
                var peers = Dial(info.known.Select(f => f.address));
                try
                {
                    for (DateTime end = DateTime.UtcNow.AddSeconds(info.open ? 15 : 7); ; Thread.Sleep(500))
                    {
                        said = Peer.AskAll(peers, info.id, 5000);
                        on = said.Where(a => (a.Hosting || a.Starting) && a.Epoch > info.epoch).OrderByDescending(a => a.Epoch).FirstOrDefault();
                        if (on != null && on.Starting) { end = DateTime.UtcNow.AddSeconds(30); continue; }
                        if (on != null || said.Count == peers.Count || DateTime.UtcNow > end) break;
                    }
                    if (on != null) { peers.Remove(on.Peer); return; }
                    var newer = Best(said, best == null ? info.epoch : best.epoch, best == null ? int.MaxValue : best.seq);
                    if (newer != null) best = party.Fetch(newer.Peer, info.id, v => Progress("Recogiendo lo que habéis avanzado en el PC de " + newer.Name + "…", v));
                }
                finally { foreach (var x in peers) x.Dispose(); }
            });
            if (on != null) { if (await JoinPeer(on)) Done("La partida la lleva ahora " + on.Name + "."); return; }
            if (best == null && info.open && said.Count == 0 &&
                !Dialog.Ask(this, "Puede que falte lo último", "Quizá un amigo siguió la partida en su PC, y ahora ninguno contesta. Pídeles que abran el launcher y vuelve a pulsar JUGAR.\n\nSi enciendes tu copia, lo que avanzaran sin ti no estará.", "Encender mi copia", "Esperar", true)) { Done("Cuando tu amigo tenga el launcher abierto, vuelve a pulsar JUGAR."); return; }
            if (best != null && best.epoch > info.epoch)
            {
                string uuid = cfg.uuid, me = cfg.offlineName; var c = best;
                await Task.Run(() => { Progress("Preparando el mundo…", -1); server.Adopt(c, party.Store(c.id).Folder(c), uuid, me); });
                info.epoch = c.epoch;
            }
        }
        string version = await PickVersion();
        long free = await Task.Run(() => Disk.Free);
        if (free < 2L << 30 && !Dialog.Ask(this, "Queda poco sitio en el disco", "Solo hay " + Disk.Text(free) + " libres, y si se llena mientras jugáis el mundo se puede estropear.\n\nEn «Registro» puedes borrar los mundos perdidos.", "Encender igualmente", "Ahora no", true)) return;
        var game = await Install(version, true);
        await StartServer(game, info);
        StartClient(game, "127.0.0.1", serverPort);
    }

    async Task ChooseVersion()
    {
        Status("Mirando qué versiones hay…");
        var ids = await Task.Run(() => Game.Playable().ToArray());
        string world = ServerHost.WorldVersion;
        using (var d = new VersionDialog(ids, cfg.version, world))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            cfg.version = d.Value; cfg.Save();
        }
        string want = cfg.version == "" ? ids[0] : cfg.version;
        if (DropShared()) Done("Sin vida compartida: hace falta la 26.1.");
        else Done(world == null || world == want ? "" : "Al pulsar JUGAR te preguntará qué hacer con el mundo.");
    }

    /// La última siempre admite la vida compartida; una elegida, según cuál.
    bool CanShare { get { return cfg.version == "" || Game.HasShared(cfg.version); } }
    bool CanFilter { get { return cfg.version == "" || Game.HasFilteredSeeds(cfg.version); } }
    /// La apaga si con la versión elegida no se puede. True si estaba puesta.
    bool DropShared()
    {
        if (CanShare || !server.Runs.next.shared) return false;
        server.Runs.next.shared = false; server.SaveRuns();
        return true;
    }

    /// La versión elegida, salvo que el mundo sea de otra: actualizarlo no tiene vuelta atrás y bajarlo no se puede, así que se pregunta.
    async Task<string> PickVersion()
    {
        string latest = cfg.version != "" ? cfg.version : await Task.Run(() => Game.LatestId()), current = ServerHost.WorldVersion;
        if (current == null || current == latest) return latest;
        if (Game.Number(latest) < Game.Number(current))
        {
            if (Dialog.Ask(this, "Vuestro mundo es de la " + current, "La " + latest + " es más antigua y no puede abrirlo: hay que empezar otro.\n\nEl actual se guarda en «mundos_anteriores».",
                "Empezar otro mundo", "Seguir en la " + current, true)) { await Task.Run(() => ServerHost.ArchiveWorld()); return latest; }
            cfg.version = current; cfg.Save();
            return current;
        }
        if (!Dialog.Ask(this, cfg.version != "" ? "¿Actualizar el mundo a la " + latest + "?" : "Ha salido Minecraft " + latest, "Vuestro mundo está en la " + current + ". Al actualizarlo no se puede volver atrás, pero antes se guarda una copia.",
            "Actualizar el mundo", "Seguir en la " + current, true)) { if (cfg.version != "") { cfg.version = current; cfg.Save(); } return current; }
        Status("Guardando una copia del mundo…");
        await Task.Run(() => ServerHost.BackupWorld());
        return latest;
    }

    string shut = ""; // por qué no se puede entrar desde fuera; vacío si se puede
    async Task StartServer(Game game, PartyInfo info)
    {
        // Al abrir el launcher se prepara la conexión de reserva. Si aún está en ello, que lo deje antes de poner la de verdad.
        tunnel.Close(); await standing;
        await Task.Run(() => CloseDoor());
        await WriteAllowed();
        int port = serverPort = cfg.port;
        string key = await ChooseRoute();
#if !TEST
        if (key == null && !await Task.Run(() => Router.FirewallOpen(port)))
        {
            Status("Windows va a pedir permiso para abrir el puerto en el firewall…");
            if (!await Task.Run(() => Router.OpenFirewall(port)))
                Dialog.Tell(this, "Windows no ha dado permiso", "Puede que tus amigos no puedan entrar. Se volverá a pedir la próxima vez.");
        }
#endif
        ClearLog();
        party.Starting(info, Math.Max(Copy.Now, info.epoch + 1));
        string noSkins;
        try { noSkins = await Task.Run(() => server.Start(game, port, session, cfg.uuid, Progress)); }
        catch (Exception) { party.Drop(); throw; }
        SetThreadExecutionState(0x80000001); // que el PC no se suspenda con amigos dentro
        // Si falla la conexión con el exterior, quien aloja puede jugar igual.
        string result; shut = "";
        try { result = await Task.Run(() => key != null ? OpenTunnel(key, port) : OpenRouter(port)); party.Address = cfg.hostAddress; }
        catch (Exception e) { result = shut = "Tus amigos aún no pueden entrar. " + e.Message.Replace("\n", " "); }
        party.BeginHost();
        if (shut == "" && Friends().Count == 0) result = "Ahora mándales el launcher a tus amigos.";
        Done(noSkins == null || !Game.HasSkins(game.Id) ? result : result + " Esta vez sin /skin: mira el registro.");
        Refresh_();
    }

    /// Decide cómo entran los amigos: devuelve la clave de la conexión directa, o null para abrir el puerto en el router.
    async Task<string> ChooseRoute()
    {
#if TEST
        if (Environment.GetEnvironmentVariable("HCL_OFFLINE") == "1" && Environment.GetEnvironmentVariable("HCL_P2P") != "1") return null;
        if (Environment.GetEnvironmentVariable("HCL_P2P") == "1") return P2pKey();
#endif
        if (Tunnel.IsAddress(cfg.hostAddress)) return P2pKey(); // la que ya tienen los amigos
        Status("Comprobando tu conexión…");
        string ext = null;
        await Task.Run(() => { router = Router.Find(); publicIp = Router.PublicIp(); if (router.Found) ext = router.ExternalIp(); });
        // Con CG-NAT la IP del router no es la pública: abrir el puerto no serviría de nada.
        return router.Found && ext != null && ext == publicIp ? null : P2pKey();
    }

    string P2pKey()
    {
        string key = Auth.Unprotect(cfg.p2p);
        if (key == null) { key = Tunnel.NewKey(); cfg.p2p = Auth.Protect(key); cfg.Save(); }
        return key;
    }

    string Ready(string address, string text)
    {
        cfg.hostAddress = address; cfg.Save();
        return cfg.shared != "" && cfg.shared != address ? "Tu dirección ha cambiado: mándasela otra vez a tus amigos." : text;
    }

    string OpenTunnel(string key, int port)
    {
        return Ready(tunnel.Host(key, port, Progress), "Tus amigos ya pueden entrar con el launcher.");
    }

    string OpenRouter(int port)
    {
#if TEST
        throw new UserError("Prueba sin conexión con el exterior.");
#else
        Progress("Abriendo el puerto en el router…", -1);
        if (router.Open(port) != null) return OpenTunnel(P2pKey(), port);
        return Ready(publicIp + ":" + port, "Tus amigos ya pueden entrar con el launcher.");
#endif
    }

    // ---------- parar ----------

    /// Si hay amigos dentro y alguno puede seguir la partida, pregunta. Devuelve a quién pasársela, o null.
    string AskHandover()
    {
        string next = party.NextHost, me = cfg.offlineName;
        if (next == null || !server.Online.Any(n => !n.Equals(me, StringComparison.OrdinalIgnoreCase))) return null;
        return Dialog.Ask(this, "¿Que sigan sin ti?", next + " tiene el mundo al día y la partida puede seguir en su PC.", "Que sigan sin mí", "Apagarla para todos", false) ? next : null;
    }

    async Task StopServer(string to = null)
    {
        if (!server.Running) return;
        Status(to == null ? "Guardando el mundo y parando el servidor…" : "Pasando la partida a " + to + "…");
        var r = router; int port = serverPort; string me = cfg.offlineName;
        bool ok = await Task.Run(() =>
        {
            if (to != null) { party.HoldAll(); server.SendAway(me); }
            if (!server.Stop()) return false;
            try { party.LastCopyOut(to == null ? 30 : 180, to, Progress); }
            catch (Exception e) { UI(() => AddLog("Los amigos se quedan con la copia anterior: " + e.Message)); }
            party.EndHost(to);
            CloseDoor();
            if (r != null && r.Found) r.Close(port);
            return true;
        });
        if (ok) { server.Use(false); if (relay != null) { relay.Close(); relay = null; } }
        Done(!ok ? "El servidor tarda en parar. No apagues el PC todavía." : to != null ? "La partida sigue en el PC de " + to + "." : "El mundo está guardado.");
        if (ok && !closing) Standby().ContinueWith(t => { });
    }

    void OnDeath(string name)
    {
        var now = server.Runs.Now(); int left = now == null || now.won || now.rules.lives < 2 ? 0 : now.LivesLeft;
        if (left > 0) note = "Ha muerto " + name + ". " + (left == 1 ? "Queda 1 vida." : "Quedan " + left + " vidas.");
        Refresh_();
    }

    bool resetPending;
    async void OnLost(string name)
    {
        Refresh_();
        if (!cfg.autoReset || resetPending || !server.Running) return;
        resetPending = true;
        try
        {
            while (busy) await Task.Delay(500);
            if (!server.Running) return;
            string me = session.Name, addr = Tunnel.IsAddress(Share()) ? "" : Share();
            await Guard(async () =>
            {
                await Task.Run(() => server.Reset(name, me, addr, Progress));
                Done("Ha muerto " + name + ". Mundo nuevo en marcha; el anterior está en «mundos_anteriores».");
            });
        }
        finally { resetPending = false; }
    }

    async Task NewWorld()
    {
        bool world = ServerHost.HasWorld;
        using (var d = new RulesDialog(server.Runs.next, world, server.Running, CanShare, CanFilter))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            server.Runs.next = d.Value; server.SaveRuns();
        }
        if (!world) return;
        await StopServer();
        if (server.Running) throw new UserError("El servidor todavía se está cerrando. Prueba en unos segundos.");
        await Task.Run(() => ServerHost.ArchiveWorld());
        Done("Pulsa JUGAR para crear el mundo nuevo.");
    }

    long lostSize; bool measuring;
    /// Mira cuánto ocupan los mundos perdidos. Son miles de archivos, así que se hace aparte.
    async void MeasureLost()
    {
        if (measuring) return;
        measuring = true;
        try { lostSize = await Task.Run(() => ServerHost.LostWorlds().Sum(d => Disk.Size(d))); }
        catch (Exception e) { if (!Faults.Expected(e)) throw; lostSize = 0; }
        finally { measuring = false; }
        Refresh_();
    }

    async Task FreeSpace()
    {
        var lost = await Task.Run(() => ServerHost.LostWorlds());
        if (lost.Count == 0) { MeasureLost(); return; }
        if (!Dialog.Ask(this, lost.Count == 1 ? "¿Borrar el mundo perdido?" : "¿Borrar los " + lost.Count + " mundos perdidos?",
            "Se liberan " + Disk.Text(lostSize) + ". No van a la Papelera, así que no se pueden recuperar.\n\nSe quedan el mundo actual, los superados, el historial y las repeticiones.", "Borrar", "Cancelar", true)) return;
        Status("Borrando los mundos perdidos…");
        long before = lostSize;
        await Task.Run(() => ServerHost.Forget(lost));
        lostSize = await Task.Run(() => ServerHost.LostWorlds().Sum(d => Disk.Size(d)));
        Done(before > lostSize ? "Liberados " + Disk.Text(before - lostSize) + "." : "No se han podido borrar: algún programa los tiene abiertos.");
    }

    async Task WipeAll()
    {
        if (!Dialog.Ask(this, "¿Reiniciar todo?", (server.Running ? "Se para el servidor y sale todo el mundo. " : "") + "Se borran todos los mundos, el historial y las muertes con sus repeticiones. Volvéis al intento 1.", "Borrar todo", "Cancelar", true)) return;
        await StopServer();
        if (server.Running) throw new UserError("El servidor todavía se está cerrando. Prueba en unos segundos.");
        Status("Borrando los intentos…");
        await Task.Run(() => server.Wipe());
        homeTab.Checked = true;
        Done("Todo a cero. Pulsa JUGAR para el intento 1.");
    }
}
