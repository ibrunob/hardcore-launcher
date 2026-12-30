using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

/// Pruebas de lo que, si falla, le cuesta a alguien un mundo. Sin Minecraft, sin internet y sin abrir ventanas: tardan segundos.
/// Uso: powershell -ExecutionPolicy Bypass -File test.ps1
static class Tests
{
    static int bad; static string home;

    static void Check(string what, bool ok) { if (!ok) { bad++; Console.WriteLine("    MAL: " + what); } }
    static void Same<T>(string what, T want, T got) { Check(what + ": se esperaba «" + want + "» y ha salido «" + got + "»", Equals(want, got)); }
    static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }
    static bool Until(Func<bool> done, int ms = 5000) { for (var end = DateTime.UtcNow.AddMilliseconds(ms); DateTime.UtcNow < end; Thread.Sleep(20)) if (done()) return true; return done(); }

    [STAThread]
    static int Main(string[] only)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string root = Path.Combine(Path.GetTempPath(), "hcl-pruebas-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        home = root; Environment.SetEnvironmentVariable("HCL_HOME", root); Environment.SetEnvironmentVariable("HCL_HIDDEN", "1"); // antes de que Paths lo lea
        Directory.CreateDirectory(root);
        return Go(root, only);
    }

    // Aparte: .NET prepara Paths antes de entrar en el método que lo nombra.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Go(string root, string[] only)
    {
        try
        {
            var all = typeof(Tests).GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Where(m => m.Name.StartsWith("T_") && (only.Length == 0 || only.Contains(m.Name.Substring(2)))).ToList();
            foreach (var m in all)
            {
                Paths.Borrowed = false;
                foreach (string d in Directory.GetDirectories(root)) Directory.Delete(d, true);
                foreach (string f in Directory.GetFiles(root)) File.Delete(f);
                int before = bad;
                try { m.Invoke(null, null); } catch (System.Reflection.TargetInvocationException e) { bad++; Console.WriteLine("    MAL: " + e.InnerException); }
                Console.WriteLine((bad == before ? "bien  " : "MAL   ") + m.Name.Substring(2));
            }
            Console.WriteLine(bad == 0 ? all.Count + " pruebas, todo bien." : bad + " fallos.");
        }
        finally { try { Directory.Delete(root, true); } catch (Exception) { } }
        return bad == 0 ? 0 : 1;
    }

    // ---------- lo que se guarda ----------

    static void T_Guardar()
    {
        string f = Path.Combine(home, "x.txt");
        Check("guarda", Disk.Save(f, "uno") && Disk.Save(f, "dos")); Same("lee lo último", "dos", Disk.Line(f));
        File.WriteAllText(f, ""); Same("si está vacío, lo anterior", "uno", Disk.Line(f));
        File.WriteAllBytes(f, new byte[40]); Same("si está lleno de ceros, lo anterior", "uno", Disk.Line(f));
        File.Delete(f); Same("si falta, lo anterior", "uno", Disk.Line(f));
        using (new FileStream(f, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) Check("bloqueado: avisa sin lanzar", !Disk.Save(f, "tres"));
        Check("no quedan bloqueos", Disk.Save(f, "cuatro")); Same("y ya guarda", "cuatro", Disk.Line(f));
        Same("sin nada", null, Disk.Line(Path.Combine(home, "no")));
    }

    static void T_Configuracion()
    {
        var c = new Config { offlineName = "Ana", p2p = "clave" }; c.Save(); c.friends = "Luis"; c.Save();
        string f = Path.Combine(home, "config.json");
        File.WriteAllText(f, "{\"offlineNa");
        Same("a medio escribir: se recupera el nombre", "Ana", Config.Load().offlineName); Same("y la clave de la dirección", "clave", Config.Load().p2p);
        File.WriteAllText(f, "{\"friends\":null,\"port\":0,\"offlineName\":\"Eva\"}");
        Same("un null no es null", "", Config.Load().friends); Same("puerto imposible", 25565, Config.Load().port);
    }

    static void T_MundoActual()
    {
        Same("de serie", "world", Paths.WorldName);
        Paths.WorldName = "world-20260101-000000"; Paths.WorldName = "world-20260102-000000";
        string f = Path.Combine(Paths.Server, "mundo.txt");
        File.WriteAllText(f, ""); Check("vacío: no se cambia al de serie", Paths.WorldName != "world");
        Paths.WorldName = "world-20260103-000000";
        var l = new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Task.Delay(200).ContinueWith(t => l.Dispose());
        Same("abierto un momento por otro: se espera", "world-20260103-000000", Paths.WorldName);
    }

    static void T_MundoSiguiente()
    {
        foreach (int r in new[] { 4, 5, 14 })
        {
            var all = ServerHost.Strips(r).ToList();
            var cells = all.SelectMany(c => Enumerable.Range(c[0], c[1] - c[0] + 1).Select(x => x + "," + c[2])).ToList();
            Same("el cuadrado entero de radio " + r, (2 * r + 1) * (2 * r + 1), cells.Distinct().Count()); Same("sin repetir", cells.Count, cells.Distinct().Count());
            Check("empieza por el centro", all[0][0] <= 0 && all[0][1] >= 0 && all[0][2] == 0); Check("tiras cortas", all.All(c => c[1] - c[0] < 4));
        }
        string dir = Path.Combine(Paths.Server, "world-20260105-000000"); Directory.CreateDirectory(dir);
        Action<string> mark = world => Disk.Save(ServerHost.NextFile, Json.Write(new { world = world, version = "26.4.1", seed = "abc" }));
        mark("world-20260105-000000"); Same("sin terminar de crear no vale", null, ServerHost.Prepared("26.4.1", "abc"));
        File.WriteAllText(Path.Combine(dir, "level.dat"), "x"); Same("ya hecho", "world-20260105-000000", ServerHost.Prepared("26.4.1", "abc"));
        Same("otra semilla", null, ServerHost.Prepared("26.4.1", "")); Same("otra versión", null, ServerHost.Prepared("26.5", "abc"));
        string now = Paths.WorldName; Paths.WorldName = "world-20260105-000000"; Same("el que se está jugando no", null, ServerHost.Prepared("26.4.1", "abc")); Paths.WorldName = now;
        mark("..\\world-20260105-000000"); Same("fuera de su carpeta no", null, ServerHost.Prepared("26.4.1", "abc"));
        foreach (string f in Disk.Parts(ServerHost.NextFile)) File.Delete(f);
        Same("sin apuntar", null, ServerHost.Prepared("26.4.1", "abc")); Directory.Delete(dir, true);
    }

    static void T_SemillasFiltradas()
    {
        var p = Seeds.Parse("[20:42:29] [main/INFO]: [STDOUT]: OK -1846046818173500294 VILLAGE 51 94 158\r\n");
        Check("lee la salida", p != null && p.Seed == "-1846046818173500294");
        Check("resumen en español", p != null && p.Summary.Contains("aldea con herrero") && p.Summary.Contains("51 bl.") && p.Summary.Contains("bastión a 94") && p.Summary.Contains("fortaleza a 158"));
        foreach (var route in new Dictionary<string, string> { { "PORTAL", "portal en ruinas" }, { "SHIPWRECK", "naufragio" }, { "TEMPLE", "templo del desierto" }, { "TREASURE", "tesoro enterrado" } })
        {
            p = Seeds.Parse("OK 123 " + route.Key + " 36 113 107");
            Check(route.Key, p != null && p.Summary.StartsWith(route.Value) && !p.Summary.Contains("aldea"));
        }
        Same("basura", null, Seeds.Parse("FAIL\nno es una semilla"));
        Same("número imposible", null, Seeds.Parse("OK 99999999999999999999999 PORTAL 36 113 107"));
        Same("tipo desconocido", null, Seeds.Parse("OK 123 UNKNOWN 36 113 107"));
        Same("sin fortaleza", null, Seeds.Parse("OK 123 PORTAL 36 113"));
        Same("filtro antiguo", null, Seeds.Parse("OK 123 minecraft:savanna 40 104 111 56 72 91 minecraft:nether_wastes 72 136 140 -88 56 102"));

        string dir = Path.Combine(Paths.Server, "world-20260106-000000"); Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "level.dat"), "x");
        Disk.Save(ServerHost.NextFile, Json.Write(new { world = "world-20260106-000000", version = "26.4.1", seed = "123456", filtered = true }));
        string saved;
        Same("no reutiliza una aldea del filtro anterior", null, ServerHost.Prepared("26.4.1", "", true, out saved));
        Same("semilla fija aunque cambie el filtro", "world-20260106-000000", ServerHost.Prepared("26.4.1", "123456", true, out saved));
        Disk.Save(ServerHost.NextFile, Json.Write(new { world = "world-20260106-000000", version = "26.4.1", seed = "123456", filtered = true, filterVersion = 2 }));
        Same("reutiliza el mundo filtrado", "world-20260106-000000", ServerHost.Prepared("26.4.1", "", true, out saved));
        Same("conserva la semilla", "123456", saved);
        Same("no vale si se pide otra fija", null, ServerHost.Prepared("26.4.1", "999", true, out saved));
        Same("no vale si se desactiva el filtro", null, ServerHost.Prepared("26.4.1", "", false, out saved));
        foreach (string f in Disk.Parts(ServerHost.NextFile)) File.Delete(f);
        Directory.Delete(dir, true);
    }

    static void T_Muertes()
    {
        string line = "[10:00:00] [Server thread/INFO]: Ana has 1 [\u2620 Muertes]"; int died = 0;
        var d = new Deaths();
        d.Read(line, c => { }, n => died++); d.Read(line, c => { }, n => died++);
        Same("la misma cuenta no es otra muerte", 1, died);
        using (new FileStream(Paths.Deaths, FileMode.Open, FileAccess.Read, FileShare.Read))
            Check("archivo ocupado: no lanza", !Throws(() => d.Read(line.Replace("1 [", "2 ["), c => { }, n => died++)));
        Same("y cuenta igual", 2, d.Of("Ana")); Check("y se guarda en cuanto puede", Until(() => new Deaths().Of("Ana") == 2, 8000));
        var asked = new List<string>();
        d.Read("[10:00:00] [Server thread/INFO]: Ana joined the game", asked.Add, n => { }); asked.Clear();
        d.Read("[10:00:00] [Server thread/INFO]: <Luis> Ana was slain by Zombie", asked.Add, n => { }); Same("el chat no consulta", 0, asked.Count);
        d.Read("[10:00:00] [Server thread/INFO]: Ana was slain by Zombie", asked.Add, n => { }); Same("un mensaje de muerte sí", 1, asked.Count);
    }

    // ---------- los intentos ----------

    static void T_CuentaDeIntentos()
    {
        var s = new ServerHost();
        for (int i = 1; i <= 3; i++)
        {
            string w = Path.Combine(Paths.Past, "mundo-" + i); Directory.CreateDirectory(w);
            Directory.SetCreationTimeUtc(w, Copy.Epoch.AddSeconds(1700000000 + i * 1000));
            s.Runs.all.Add(new Run { n = i, over = true, won = i == 2, start = 1700000000 + i * 1000 });
        }
        Same("pasados", 3, ServerHost.PastWorlds);
        var lost = ServerHost.LostWorlds(); Check("el superado no se borra", lost.Count == 2 && !lost.Any(d => d.EndsWith("mundo-2")));
        string old = Directory.CreateDirectory(Path.Combine(Paths.Past, "mundo-0", "advancements")).FullName; ServerHost.PastWorlds = 4;
        File.WriteAllText(Path.Combine(old, "a.json"), "{\"minecraft:end/kill_dragon\":{\"done\":true}}");
        Check("uno superado de antes del historial tampoco", !ServerHost.LostWorlds().Any(d => d.EndsWith("mundo-0")));
        ServerHost.Forget(ServerHost.LostWorlds());
        Same("quedan los superados", 2, Directory.GetDirectories(Paths.Past).Length); Same("la cuenta no baja", 4, ServerHost.PastWorlds);
        Directory.Delete(Path.Combine(Paths.Past, "mundo-2"), true); Check("ni borrando a mano", ServerHost.PastWorlds >= 3);
        s.Runs.all.Add(new Run { n = 5 }); Same("con uno en marcha", 4, ServerHost.PastWorlds);
        s.SaveRuns(); Disk.Save(Paths.Runs, Json.Write(s.Runs)); s.Wipe();
        Same("reiniciar deja todo a cero", 0, ServerHost.PastWorlds); Same("también al volver a abrir", 0, new ServerHost().Runs.all.Count);
    }

    static void T_Historial()
    {
        var r = new Runs(); r.all.Add(new Run { n = 1, step = 6, played = 9000 }); r.all.Add(new Run { n = 2, won = true, wonAt = 100, wonMs = 500, played = 200 }); r.all.Add(new Run { n = 3, won = true, wonAt = 100, wonMs = 200, played = 200 });
        Same("el récord desempata por milésimas", 3, r.Best().n);
        Same("reloj", "2:14:05", Runs.Clock(8045)); Same("reloj corto", "14:05", Runs.Clock(845)); Same("para leer", "2 h 14 min", Runs.Span(8045)); Same("sin minutos", "2 h", Runs.Span(7200));
        var dirty = Runs.Clean(Json.Convert<Runs>(Json.Parse("{\"all\":[null,{\"n\":-4,\"step\":99,\"played\":5,\"wonAt\":50,\"players\":[\"a b\",\"Ana\"],\"rules\":{\"lives\":99,\"seed\":\"x\\ny\"},\"deaths\":[{\"name\":\"Ana\",\"cause\":\"a\\u00a7c\"}]}]}")));
        var x = dirty.all.Single(); Check("lo que llega de fuera se limpia", x.n == 1 && x.step == 7 && x.wonAt == 5 && x.players.Single() == "Ana" && x.rules.lives == 10 && x.rules.seed == "xy" && !x.deaths[0].cause.Contains("\u00a7"));
        var t = new Run(); t.Add(1500); t.Add(700); Check("suma milésimas", t.played == 2 && t.ms == 200);
        Check("busca sin tildes ni mayúsculas", RunList.Matches("Murió en la Fortaleza", "murio") && !RunList.Matches("Nether", "end"));
    }

    static void T_Reto()
    {
        var run = new Run { rules = new Rules { lives = 2 } }; var sent = new List<string>(); string lost = null; int won = 0;
        var c = new Challenge(run, "ninguna", s => { lock (sent) sent.Add(s); }, () => { }); c.Lost += n => lost = n; c.Won += () => won++;
        Action<string> say = l => c.Read("[10:00:00] [Server thread/INFO]: " + l);
        say("Ana joined the game"); say("<Ana> Luis has made the advancement [We Need to Go Deeper]"); Same("un avance dicho en el chat no cuenta", 0, run.step);
        say("Ana has made the advancement [We Need to Go Deeper]"); Same("de verdad sí", 2, run.step);
        say("Ana has made the advancement [Acquire Hardware]"); Same("uno anterior no hace retroceder", 2, run.step);
        say("Ana was slain by Zombie"); c.Dead("Ana");
        Check("con otra vida se sigue", lost == null && run.LivesLeft == 1 && run.fallen.Contains("Ana")); Same("se apunta la causa", "was slain by Zombie", run.deaths[0].cause);
        say("Set Ana's game mode to Survival Mode"); Same("ya ha vuelto", 0, run.fallen.Count);
        c.Dead("Ana"); Same("con la última se pierde", "Ana", lost);
        say("Ana has made the advancement [Free the End]"); Check("se gana una sola vez", won == 1 && run.won); say("Ana has made the advancement [Free the End]"); Same("solo una", 1, won);
        lost = null; c.Dead("Ana"); Same("después de ganar no se pierde", null, lost);
        c.Close();
    }

    static void T_Causas()
    {
        string dir = Paths.Dir("versions", "p"), assets = Paths.Dir("assets"); Directory.CreateDirectory(Path.Combine(assets, "indexes")); Directory.CreateDirectory(Path.Combine(assets, "objects", "ab"));
        File.WriteAllText(Path.Combine(dir, "version.json"), "{\"assetIndex\":{\"id\":\"i\"}}"); File.WriteAllText(Path.Combine(assets, "indexes", "i.json"), "{\"objects\":{\"minecraft/lang/es_es.json\":{\"hash\":\"abc\"}}}");
        using (var z = ZipFile.Open(Path.Combine(dir, "client.jar"), ZipArchiveMode.Create)) using (var w = new StreamWriter(z.CreateEntry("assets/minecraft/lang/en_us.json").Open()))
            w.Write("{\"entity.minecraft.zombie\":\"Zombie\",\"death.attack.mob\":\"%1$s was slain by %2$s\",\"death.attack.mob.item\":\"%1$s was slain by %2$s using %3$s\"}");
        File.WriteAllText(Path.Combine(assets, "objects", "ab", "abc"), "{\"entity.minecraft.zombie\":\"Zombi\",\"death.attack.mob\":\"%1$s fue asesinado por %2$s\",\"death.attack.mob.item\":\"%1$s fue asesinado por %2$s con %3$s\"}");
        var c = Causes.Load("p"); string who, why;
        Check("la entiende", c != null && c.Read("Ana was slain by Zombie using [Hacha]", n => n == "Ana", out who, out why) && who == "Ana" && why == "fue asesinado por Zombi con [Hacha]");
        Check("si no es un jugador, no", !c.Read("Pepe was slain by Zombie", n => n == "Ana", out who, out why));
    }

    // ---------- entre dos PC ----------

    static void T_RutasDeLaCopia()
    {
        foreach (string ok in new[] { "world/level.dat", "world/region/r.0.-1.mca", "skins/players/a.player", "world/datapacks/a b/pack.mcmeta" }) Check("vale " + ok, Copy.Safe(ok));
        foreach (string no in new[] { "world/../../x", "world/a/../b", "world\\x", "../world/x", "C:/x", "world/x.exe", "world/x.JAR", "mods/x", "world/x.", "world/x /y", "world//x", "world/x\n", "world/a:b" }) Check("no vale " + no, !Copy.Safe(no));
    }

    static void T_CopiaDeMundo()
    {
        const string id = "0123456789abcdef0123456789abcdef";
        string world = Path.Combine(home, "mundo"); Directory.CreateDirectory(Path.Combine(world, "region"));
        var rnd = new Random(1); var big = new byte[300000]; rnd.NextBytes(big);
        File.WriteAllBytes(Path.Combine(world, "region", "r.0.0.mca"), big); File.WriteAllText(Path.Combine(world, "level.dat"), "uno"); File.WriteAllText(Path.Combine(world, "session.lock"), "x");
        Func<int, Copy> make = seq => new Copy { id = id, epoch = 5, seq = seq, world = "w", version = "26.4.1", friends = "Ana", runs = new Runs() };
        var here = new Copies(id, Paths.Dir("a", id)); var there = new Copies(id, Paths.Dir("b", id)); here.Rate = 0;
        here.Take(world, make(1)); Check("sin session.lock", here.Latest.Find("world/session.lock") == null);
        long sent; Copy got = Pull(here, there, out sent); string f = "world/region/r.0.0.mca";
        Check("llega igual", File.ReadAllBytes(Path.Combine(there.Folder(got), f)).SequenceEqual(big) && File.ReadAllText(Path.Combine(there.Folder(got), "world/level.dat")) == "uno");
        big[200000] ^= 1; File.WriteAllBytes(Path.Combine(world, "region", "r.0.0.mca"), big); here.Take(world, make(2));
        got = Pull(here, there, out sent); Check("la segunda también", got.seq == 2 && File.ReadAllBytes(Path.Combine(there.Folder(got), f)).SequenceEqual(big));
        Check("y solo se manda el bloque que cambia (" + sent + " bytes)", sent < 100000);
        Check("la primera sigue intacta", File.ReadAllBytes(Path.Combine(here.Folder(make(1)), f))[200000] != big[200000]);
        Same("al volver a abrir está la última", 2, new Copies(id, Paths.Dir("b", id)).Latest.seq);
        Check("otra partida no entra", Throws(() => { long n; Pull(here, new Copies(id.Replace('0', '1'), Paths.Dir("c", id.Replace('0', '1'))), out n); }));
        Check("rutas malas fuera", Throws(() => Copy.Parse(Json.Parse(Json.Write(here.Latest).Replace("world/level.dat", "world/../l.dat")))));
    }
    /// Trae una copia por una conexión de verdad y cuenta los bytes que han pasado.
    static Copy Pull(Copies from, Copies to, out long sent)
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        Task.Run(() => { var c = l.AcceptTcpClient(); Proxy.ReadPacket(c.GetStream()); try { from.Serve(new Wire(c, 10000)); } catch (Exception) { } finally { c.Close(); } });
        int blocks = 0;
        try { using (var w = Wire.Open("127.0.0.1", ((IPEndPoint)l.LocalEndpoint).Port, 10000)) { Copy c = to.Pull(w, v => blocks++); sent = blocks * 65536L; return c; } }
        finally { l.Stop(); }
    }

    static void T_Puerta()
    {
        var real = new TcpListener(IPAddress.Loopback, 0); real.Start(); // hace de servidor de Minecraft: devuelve lo que le llega
        Task.Run(() => { while (true) { var c = real.AcceptTcpClient(); Task.Run(() => { var s = c.GetStream(); while (true) Proxy.WritePacket(s, Proxy.ReadPacket(s)); }); } });
        var door = new Proxy(); int port = Tunnel.FreePort(); door.Open(port, true);
        door.Gate = (name, direct) => name == "Ana" ? "yes" : name == "Doble" ? "taken" : "no";
        using (var c = Enter(port, "Luis")) { var r = new MemoryStream(Proxy.ReadPacket(c.GetStream())); Check("a quien no está se le echa con su motivo", Proxy.ReadVarInt(r) == 0 && Proxy.ReadString(r).Contains("no te ha dejado")); }
        using (var c = Enter(port, "Ana"))
        {
            var s = c.GetStream(); Thread.Sleep(300); Same("aún no juega", 0, door.Players.Count);
            door.Release(((IPEndPoint)real.LocalEndpoint).Port); // el servidor ya está listo
            var hello = new MemoryStream(); // si ha preguntado algo mientras tanto, se le contesta
            byte[] p = Proxy.ReadPacket(s); while (p[0] == 4) { var q = new MemoryStream(p); q.ReadByte(); int n = Proxy.ReadVarInt(q); hello = new MemoryStream(); Proxy.WriteVarInt(hello, 2); Proxy.WriteVarInt(hello, n); hello.WriteByte(0); Proxy.WritePacket(s, hello.ToArray()); p = Proxy.ReadPacket(s); }
            var h = new MemoryStream(p); Proxy.ReadVarInt(h); Same("el saludo llega entero", 770, Proxy.ReadVarInt(h)); Same("con su dirección", "mi.casa", Proxy.ReadString(h));
            h.ReadByte(); h.ReadByte(); Same("un traslado es una entrada normal", 2, Proxy.ReadVarInt(h));
            var me = door.Players.Single(); Check("se sabe quién es y por dónde ha entrado", me.Name == "Ana" && me.Host == "mi.casa" && me.Port == 25565);
        }
        Check("al irse deja de contar", Until(() => door.Players.Count == 0));
        using (var c = new TcpClient("127.0.0.1", port)) { c.GetStream().Write(new byte[] { 255, 255, 255, 255, 255, 255 }, 0, 6); c.ReceiveTimeout = 3000; int got = 0; try { got = c.GetStream().ReadByte(); } catch (IOException) { got = -1; } Same("a la basura se le corta", -1, got); }
        string heard = null; door.Visitor = w => { heard = w.Read().Str("op"); w.Send(new { t = "hola" }); };
        using (var w = Wire.Open("127.0.0.1", port, 3000)) { w.Send(new { op = "ask" }); Same("otro launcher habla por la misma puerta", "hola", w.Read().Str("t")); } Same("y se le entiende", "ask", heard);
        door.Close(); real.Stop();
    }
    static TcpClient Enter(int port, string name)
    {
        var c = new TcpClient("127.0.0.1", port) { ReceiveTimeout = 8000 }; var s = c.GetStream(); var h = new MemoryStream();
        Proxy.WriteVarInt(h, 0); Proxy.WriteVarInt(h, 770); Proxy.WriteString(h, "mi.casa"); h.WriteByte(25565 >> 8); h.WriteByte(25565 & 255); Proxy.WriteVarInt(h, 3); Proxy.WritePacket(s, h.ToArray());
        var l = new MemoryStream(); Proxy.WriteVarInt(l, 0); Proxy.WriteString(l, name); l.Write(new byte[16], 0, 16); Proxy.WritePacket(s, l.ToArray());
        return c;
    }

    // ---------- lo demás ----------

    static void T_Direcciones()
    {
        string a = "endpoint" + new string('a', 58);
        Same("dentro de un mensaje", a, Tunnel.CleanAddress("Entra aquí:\r\n " + a + " \n¡corre!")); Same("una IP se queda igual", "83.45.12.7:25565", Tunnel.CleanAddress(" 83.45.12.7:25565\n")); Same("nada", "", Tunnel.CleanAddress(null));
        string h; int p; Game.SplitAddress("casa.es", out h, out p); Check("puerto de siempre", h == "casa.es" && p == 25565); Game.SplitAddress("1.2.3.4:99", out h, out p); Same("otro puerto", 99, p);
        foreach (string no in new[] { "", "a b", "http://x", "x:0", "x:70000", "x:y" }) Check("no vale " + no, Throws(() => Game.SplitAddress(no, out h, out p)));
    }

    static void T_Jugadores()
    {
        Same("el UUID es el que da Minecraft", "b50ad385-829d-3141-a216-7e7d7539ba7f", Auth.OfflineUuid("Notch"));
        Check("nombres", Auth.ValidName("Ana_1") && !Auth.ValidName("ab") && !Auth.ValidName("a b c") && !Auth.ValidName("ñandu") && !Auth.ValidName("x\"; stop") && !Auth.ValidName(null) && !Auth.ValidName("Ana\n"));
        Same("lo cifrado se descifra", "hola", Auth.Unprotect(Auth.Protect("hola"))); Same("y lo roto no lanza", null, Auth.Unprotect("??"));
    }

    static void T_Ordenes()
    {
        Same("espacios", "\"a b\"", Game.Quote("a b")); Same("comillas", "\"a\\\"b\"", Game.Quote("a\"b")); Same("barra final", "\"a b\\\\\"", Game.Quote("a b\\")); Same("simple", "ab", Game.Quote("ab"));
        Check("versiones por número", Game.Number("1.21.11") < Game.Number("26.1") && Game.Number("1.20.5") < Game.Number("1.21"));
        foreach (int v in new[] { 0, 1, 127, 128, 25565, int.MaxValue, -1 }) { var m = new MemoryStream(); Proxy.WriteVarInt(m, v); m.Position = 0; Same("número " + v, v, Proxy.ReadVarInt(m)); }
    }

    static void T_Internet()
    {
        Check("la página de un wifi no es JSON", !Net.Whole("a.json", "<html>Inicia sesión</html>") && !Net.Whole("a.sha1", " <!DOCTYPE html>") && !Net.Whole("a.json", "") && !Net.Whole("a.json", "{\"a\":[1,"));
        Check("lo bueno sí", Net.Whole("a.json", "{\"a\":1}\n") && Net.Whole("a.json", "[]") && Net.Whole("a.sha1", "da39a3ee5e6b4b0d3255bfef95601890afd80709"));
        string f = Path.Combine(home, "c.json"); File.WriteAllText(f, "{\"bueno\":1}");
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); byte[] page = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 13\r\nConnection: close\r\n\r\n<html></html>");
        Task.Run(() => { using (var c = l.AcceptTcpClient()) { c.GetStream().Read(new byte[4096], 0, 4096); c.GetStream().Write(page, 0, page.Length); } });
        Same("y no pisa la copia buena", "{\"bueno\":1}", Net.GetCached("http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port + "/", f)); Same("en el disco tampoco", "{\"bueno\":1}", File.ReadAllText(f)); l.Stop();
    }

    static void T_Invitacion()
    {
        string a = Path.Combine(home, "a.exe"), b = Path.Combine(home, "b.exe"); File.WriteAllText(a, new string('x', 5000) + "\n#HCL-SERVER:casa.es:1"); File.WriteAllText(b, "nuevo");
        Invite.Carry(a, b); Same("la dirección pasa a la versión nueva", "nuevo\n#HCL-SERVER:casa.es:1", File.ReadAllText(b));
        File.WriteAllText(a, "sin nada"); Invite.Carry(a, b); Check("y si no la lleva, no pasa nada", File.ReadAllText(b).EndsWith("casa.es:1"));
    }

    static void T_Fallos()
    {
        Faults.Shield("prueba", () => { throw new Exception("vaya"); }); Check("se apunta", File.ReadAllText(Faults.FilePath).Contains("vaya"));
        Check("un corte es normal", Faults.Expected(new AggregateException(new SocketException())) && !Faults.Expected(new NullReferenceException()));
        Check("memoria", Native.Room(1, 1) && !Native.Room(1 << 30, 1));
        Same("tamaños", "3,4 GB", Disk.Text((long)(3.4 * (1L << 30)))); Same("pequeños", "120 MB", Disk.Text(120L << 20));
    }

    static void T_Ventanas()
    {
        using (var w = new MainForm()) Check("se monta la principal", w.Controls.Count > 0 && w.Text == MainForm.Title);
        using (var d = new GuideDialog(true, false, "", true)) Check("la guía", d.Host);
        using (var d = new RulesDialog(new Rules { lives = 3, seed = "ab" }, true, true, true)) Check("las reglas", d.Value.lives == 3 && d.Value.seed == "ab");
        using (var d = new VersionDialog(new[] { "26.4.1", "26.1" }, "26.1", "26.4.1")) Same("la versión", "26.1", d.Value);
    }
}
