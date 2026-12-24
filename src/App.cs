using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Hardcore Launcher")]
[assembly: AssemblyProduct("Hardcore Launcher")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    [STAThread]
    static void Main()
    {
        bool first = true;
#if !TEST
        var mutex = new Mutex(true, "HardcoreLauncher-single", out first);
#endif
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (!first)
        {
            IntPtr open = FindWindow(null, MainForm.Title);
            if (open != IntPtr.Zero) { ShowWindow(open, 9); SetForegroundWindow(open); }
            return;
        }
        Net.Init();
        Application.Run(new MainForm());
#if !TEST
        GC.KeepAlive(mutex);
#endif
    }
}

/// La dirección del anfitrión viaja pegada al final del .exe que se manda a los amigos.
static class Invite
{
    const string Mark = "\n#HCL-SERVER:";

    static int Find(byte[] b)
    {
        string tail = Encoding.ASCII.GetString(b, Math.Max(0, b.Length - 300), Math.Min(300, b.Length));
        int i = tail.LastIndexOf(Mark, StringComparison.Ordinal);
        return i < 0 ? -1 : Math.Max(0, b.Length - 300) + i;
    }
    public static string Read()
    {
        try
        {
            byte[] b = File.ReadAllBytes(Application.ExecutablePath);
            int i = Find(b);
            return i < 0 ? "" : Encoding.ASCII.GetString(b, i + Mark.Length, b.Length - i - Mark.Length).Trim();
        }
        catch { return ""; }
    }
    public static string Create(string address)
    {
        byte[] b = File.ReadAllBytes(Application.ExecutablePath);
        int i = Find(b);
        string zip = Path.Combine(Paths.Dir("invitacion"), "Minecraft Hardcore.zip");
        File.Delete(zip);
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var s = z.CreateEntry("Minecraft Hardcore.exe").Open())
        {
            s.Write(b, 0, i < 0 ? b.Length : i);
            byte[] m = Encoding.ASCII.GetBytes(Mark + address);
            s.Write(m, 0, m.Length);
        }
        return zip;
    }
}

class MainForm : Form
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);

    readonly Config cfg = Config.Load();
    readonly ServerHost server = new ServerHost();
    Session session;
    Router router;
    readonly Tunnel tunnel = new Tunnel();
    Process client;
    string publicIp;
    int serverPort;
    bool busy, closing;

    public const string Title = "Minecraft Hardcore";

    readonly Scene scene = new Scene();
    readonly Segment hostTab = new Segment("Alojar partida"), joinTab = new Segment("Unirme a un amigo");
    readonly BlockButton chip = new BlockButton("", Look.Plain), play = new BlockButton("JUGAR", Look.Primary) { Block = 5 };
    readonly Meter meter = new Meter();
    readonly Panel strip = new Panel { BackColor = Theme.Deep }, hostPanel = new Panel(), joinPanel = new Panel(), logPanel = new Panel { Visible = false };
    readonly Panel lamp = new Panel();
    readonly Label state = new Label { Font = Theme.Strong, AutoEllipsis = true, UseMnemonic = false }, detail = new Label { Font = Theme.Small, ForeColor = Theme.Dim, AutoEllipsis = true, UseMnemonic = false };
    readonly BlockButton stop = new BlockButton("Parar servidor", Look.Plain);

    readonly Panel list = new Panel { AutoScroll = true };
    readonly Label empty = new Label { ForeColor = Theme.Dim, Text = "Aún no has añadido a nadie. Escribe abajo el nombre de Minecraft de cada amigo para que pueda entrar." };
    readonly Field friend = new Field("Nombre de Minecraft de tu amigo");
    readonly BlockButton addFriend = new BlockButton("Añadir", Look.Plain);
    readonly Label friendError = new Label { ForeColor = Theme.RedText, Font = Theme.Small, UseMnemonic = false };
    readonly Label inviteText = new Label { ForeColor = Theme.Dim };
    readonly BlockButton invite = new BlockButton("Crear launcher para amigos", Look.Plain), copy = new BlockButton("Copiar mi dirección", Look.Quiet), newWorld = new BlockButton("Empezar otro mundo", Look.Quiet);
    readonly Toggle autoReset = new Toggle("Mundo nuevo si muere alguien");

    readonly Label addressText = new Label { ForeColor = Theme.Dim };
    readonly Field address = new Field("Pega aquí la dirección que te ha pasado");
    readonly BlockButton paste = new BlockButton("Pegar", Look.Plain), changeAddress = new BlockButton("Usar otra dirección", Look.Quiet), copyName = new BlockButton("Copiar mi nombre", Look.Plain);
    readonly Label tellName = new Label { ForeColor = Theme.Dim, UseMnemonic = false };
    bool editAddress;

    readonly TextBox log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Theme.Deep, ForeColor = Theme.Dim, Font = Theme.Letter("Consolas", 9f), TabStop = false };
    readonly BlockButton folder = new BlockButton("Abrir carpeta", Look.Quiet), showLog = new BlockButton("Ver registro", Look.Quiet);
    readonly Label tips = new Label { ForeColor = Theme.Dim, Font = Theme.Small, TextAlign = ContentAlignment.MiddleRight, Text = "En el chat del juego:  /skin nombre  cambia tu skin,  /muertes  repite las muertes" };
    readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };

    static Label Heading(string t) { return new Label { Text = t, Font = Theme.Heading }; }

    public MainForm()
    {
        Text = Title;
        Font = Theme.Body;
        ClientSize = new Size(900, 634); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Back; ForeColor = Theme.Text; DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Theme.DarkTitle(this); Theme.DarkScroll(list); Theme.DarkScroll(log);

        Put(this, scene, 0, 0, 900, 250);
        Put(scene, hostTab, 372, 14, 140, 34); Put(scene, joinTab, 512, 14, 160, 34); Put(scene, chip, 692, 14, 180, 34);
        Put(scene, play, 632, 164, 240, 66);

        Put(this, strip, 0, 250, 900, 58);
        Put(strip, meter, 0, 0, 900, 4);
        Put(strip, lamp, 28, 16, 10, 10); Put(strip, state, 46, 10, 640, 21); Put(strip, detail, 46, 31, 640, 20); Put(strip, stop, 732, 14, 140, 32);

        foreach (Panel p in new[] { hostPanel, joinPanel, logPanel }) Put(this, p, 0, 308, 900, 286);

        Put(hostPanel, Heading("Quién puede entrar"), 25, 18, 400, 26);
        Put(hostPanel, list, 28, 48, 500, 170); Put(hostPanel, empty, 25, 92, 500, 44);
        Put(hostPanel, friend, 28, 226, 372, 36); Put(hostPanel, addFriend, 408, 226, 120, 36);
        Put(hostPanel, friendError, 25, 265, 505, 20);
        Put(hostPanel, Heading("Invita a tus amigos"), 569, 18, 300, 26);
        Put(hostPanel, inviteText, 569, 46, 306, 40);
        Put(hostPanel, invite, 572, 92, 300, 38); Put(hostPanel, copy, 566, 136, 306, 28);
        Put(hostPanel, Heading("Este mundo"), 569, 178, 300, 26);
        Put(hostPanel, autoReset, 572, 208, 300, 26); Put(hostPanel, newWorld, 566, 242, 306, 28);

        Put(joinPanel, Heading("La partida de tu amigo"), 25, 18, 400, 26);
        Put(joinPanel, addressText, 25, 46, 506, 40);
        Put(joinPanel, address, 28, 92, 372, 38); Put(joinPanel, paste, 408, 92, 120, 38); Put(joinPanel, changeAddress, 22, 90, 200, 30);
        Put(joinPanel, new Label { ForeColor = Theme.Dim, Text = "No tienes que instalar Minecraft: al pulsar JUGAR se descarga la misma versión que usa tu amigo y entras directo." }, 25, 146, 506, 44);
        Put(joinPanel, Heading("Antes de entrar"), 569, 18, 300, 26);
        Put(joinPanel, tellName, 569, 46, 306, 40);
        Put(joinPanel, copyName, 572, 92, 300, 38);
        Put(joinPanel, new Label { ForeColor = Theme.Dim, Text = "Y asegúrate de que tiene su servidor encendido." }, 569, 146, 306, 44);

        Put(logPanel, Heading("Registro del servidor"), 25, 18, 400, 26); Put(logPanel, log, 28, 50, 844, 228);

        Put(this, folder, 22, 596, 104, 28); Put(this, showLog, 134, 596, 124, 28); Put(this, tips, 300, 596, 575, 28);
        Theme.Fit(this);

        string emb = Invite.Read();
        if (emb != "" && emb != cfg.embedded) { cfg.embedded = cfg.address = emb; cfg.mode = "join"; cfg.Save(); }
        autoReset.Checked = cfg.autoReset;
        autoReset.CheckedChanged += (s, e) => { cfg.autoReset = autoReset.Checked; cfg.Save(); };
        address.Box.Text = cfg.address;
        hostTab.Checked = cfg.mode != "join"; joinTab.Checked = !hostTab.Checked;

        hostTab.CheckedChanged += (s, e) => { cfg.mode = hostTab.Checked ? "host" : "join"; cfg.Save(); note = ""; logPanel.Visible = false; Refresh_(); };
        chip.Click += async (s, e) => await Guard(AskName);
        addFriend.Click += async (s, e) => await Guard(AddFriends);
        friend.Box.KeyDown += async (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; await Guard(AddFriends); friend.Box.Focus(); };
        friend.Box.TextChanged += (s, e) => friendError.Text = "";
        address.Box.KeyDown += async (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; await Guard(Play); };
        address.Box.TextChanged += (s, e) => { cfg.address = address.Box.Text.Trim(); };
        address.Box.Leave += (s, e) => { cfg.Save(); Refresh_(); };
        paste.Click += (s, e) => { if (Clipboard.ContainsText()) { address.Box.Text = Clipboard.GetText().Trim(); cfg.Save(); Refresh_(); } };
        changeAddress.Click += (s, e) => { editAddress = true; Refresh_(); address.Box.Focus(); address.Box.SelectAll(); };
        copyName.Click += (s, e) => Copy(cfg.offlineName, "Nombre copiado. Pásaselo a tu amigo para que te añada.");
        copy.Click += (s, e) => { cfg.shared = Share(); cfg.Save(); Copy(Share(), "Dirección copiada. Es para amigos que ya tienen el launcher."); };
        invite.Click += async (s, e) => await Guard(MakeInvite);
        folder.Click += (s, e) => Process.Start("explorer.exe", Game.Quote(Paths.Dir()));
        showLog.Click += (s, e) => { logPanel.Visible = !logPanel.Visible; Refresh_(); if (logPanel.Visible) { log.SelectionStart = log.TextLength; log.ScrollToCaret(); } };
        stop.Click += async (s, e) => await Guard(StopServer);
        newWorld.Click += async (s, e) => await Guard(NewWorld);
        play.Click += async (s, e) => await Guard(Play);
        clock.Tick += (s, e) => { if (WindowState != FormWindowState.Minimized) Refresh_(); };
        Heads.Changed += () => { chip.Invalidate(); foreach (Control r in list.Controls) r.Invalidate(); };
        server.Log += l => UI(() => AddLog(l));
        server.Died += n => UI(() => { Refresh_(); OnDeath(n); });
        server.Exited += () => UI(() => { Task.Run(() => tunnel.Close()); SetThreadExecutionState(0x80000000); if (!busy) Status("El mundo está guardado."); Refresh_(); });
        FormClosing += OnClosing_;
        FormClosed += (s, e) => tunnel.Close();
        Shown += async (s, e) =>
        {
            Refresh_(); clock.Start(); play.Focus();
            if (cfg.hostAddress != "" && !Tunnel.IsAddress(cfg.hostAddress)) publicIp = await Task.Run(() => Router.PublicIp());
            Refresh_();
#if TEST
            TestHook();
#endif
        };
        Refresh_();
    }

#if TEST
    async void TestHook()
    {
        string shot = Environment.GetEnvironmentVariable("HCL_SHOT");
        if (shot != null)
        {
            string what = Environment.GetEnvironmentVariable("HCL_VIEW") ?? "";
            if (what == "name") { new NameDialog("") { StartPosition = FormStartPosition.CenterScreen }.Show(); await Task.Delay(400); Snap(shot, Application.OpenForms[1]); closing = true; Environment.Exit(0); }
            if (what == "busy") { busy = true; Progress("Descargando Minecraft 26.4.1…", 0.43); }
            if (what == "log") { logPanel.Visible = true; AddLog("Prueba joined the game"); AddLog("Prueba was slain by Zombie"); }
            if (what == "ask") { UI(() => Dialog.Ask(this, "¿Empezar otro mundo?", "El mundo actual no se borra: se guarda en la carpeta «mundos_anteriores».", "Empezar otro", "Seguir en este", true)); await Task.Delay(600); Snap(shot, Application.OpenForms.OfType<Dialog>().First()); Environment.Exit(0); }
            if (what == "tell") { UI(() => Dialog.Tell(this, "El servidor de tu amigo no responde.", "Comprueba que lo tiene encendido y que la dirección es la que te ha pasado.")); await Task.Delay(600); Snap(shot, Application.OpenForms.OfType<Dialog>().First()); Environment.Exit(0); }
            if (what == "error") friendError.Text = "«a b» no vale: de 3 a 16 letras, números o guiones bajos.";
            await Task.Delay(1500); Refresh_(); await Task.Delay(200);
            Snap(shot); Close(); return;
        }
        if (Environment.GetEnvironmentVariable("HCL_AUTOPLAY") != "1") return;
        await Guard(Play);
        Task.Run(() => { for (string f = Path.Combine(Paths.Dir(), "cmd.txt"); ; Thread.Sleep(300)) try { if (File.Exists(f)) { string c = File.ReadAllText(f).Trim(); File.Delete(f); if (c.StartsWith("@")) UI(() => Drive(c.Substring(1).Split(new[] { ' ' }, 2))); else server.Command(c); } } catch { } });
        await Task.Delay(int.Parse(Environment.GetEnvironmentVariable("HCL_SECONDS") ?? "60") * 1000);
        Snap(Path.Combine(Paths.Dir(), "ui.png"));
        try { client.Kill(); } catch { }
        await StopServer();
        closing = true; Close();
    }
    /// Pulsa los controles de verdad desde las pruebas: «@add nombre», «@remove nombre», «@ok», «@stop», «@close», «@snap fichero».
    void Drive(string[] c)
    {
        Dialog d = Application.OpenForms.OfType<Dialog>().FirstOrDefault();
        if (c[0] == "add") { friend.Box.Text = c[1]; addFriend.PerformClick(); }
        if (c[0] == "remove") list.Controls.OfType<PlayerRow>().First(r => r.Player == c[1]).Remove.PerformClick();
        if (c[0] == "ok" && d != null) d.Controls.OfType<BlockButton>().First(x => x.DialogResult == DialogResult.OK).PerformClick();
        if (c[0] == "stop") stop.PerformClick();
        if (c[0] == "close") Close();
        if (c[0] == "snap") Snap(c[1], d ?? (Form)this);
    }
    void Snap(string f, Form w = null) { w = w ?? this; using (var b = new Bitmap(w.Width, w.Height)) { w.DrawToBitmap(b, new Rectangle(0, 0, w.Width, w.Height)); b.Save(f); } }
#endif

    static void Put(Control parent, Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); parent.Controls.Add(c); }

    void UI(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }
    string note = "", doing = "";
    /// Lo último que ha pasado, o lo que se está haciendo si hay algo en marcha.
    void Status(string s) { if (busy) doing = s; else note = s; Describe(); }
    /// Resultado que se queda a la vista cuando termina lo que está en marcha.
    void Done(string s) { note = s; }
    void Progress(string s, double v) { UI(() => { if (!busy) return; meter.Value = v; percent = v; Status(s); }); }
    double percent = -1;
    void Copy(string text, string done)
    {
        try { Clipboard.SetText(text); Status(done); }
        catch (ExternalException) { Status("Otro programa está usando el portapapeles. Prueba otra vez."); }
    }
    /// Dirección para los amigos; vacía hasta que el servidor se ha encendido una vez con éxito.
    string Share() { return cfg.hostAddress == "" || Tunnel.IsAddress(cfg.hostAddress) || publicIp == null ? cfg.hostAddress : publicIp + ":" + cfg.port; }

    static string Ago(DateTime t)
    {
        TimeSpan d = DateTime.Now - t;
        if (d.TotalMinutes < 2) return "hace un momento";
        if (d.TotalHours < 1) return "hace " + (int)d.TotalMinutes + " minutos";
        if (d.TotalHours < 24) return (int)d.TotalHours == 1 ? "hace 1 hora" : "hace " + (int)d.TotalHours + " horas";
        return (int)d.TotalDays == 1 ? "hace 1 día" : "hace " + (int)d.TotalDays + " días";
    }

    /// La franja de estado: qué pasa ahora y, debajo, qué puedes hacer.
    void Describe()
    {
        bool run = server.Running, playing = client != null && !client.HasExited, host = hostTab.Checked;
        string a, b; Color c;
        if (busy)
        {
            a = doing == "" ? "Un momento…" : doing; c = Theme.Amber;
            b = percent >= 0 ? (int)(percent * 100) + " %. La primera vez hay que descargar el juego; las siguientes es casi inmediato." : "";
        }
        else if (run)
        {
            int n = server.Online.Length; c = Theme.Green;
            a = "Servidor encendido, " + (n == 0 ? "sin nadie dentro" : n == 1 ? "1 jugador dentro" : n + " jugadores dentro");
            b = note != "" ? note : shut != "" ? shut : "Tus amigos pueden entrar mientras este launcher siga abierto.";
        }
        else if (playing && host) { a = "Servidor apagado"; b = (note + " Cierra Minecraft para poder encenderlo otra vez.").Trim(); c = Theme.Dim; }
        else if (playing) { a = "Jugando"; b = note != "" ? note : "Deja el launcher abierto hasta que termines."; c = Theme.Green; }
        else
        {
            c = Theme.Dim; a = host ? "Servidor apagado" : "Listo para entrar"; b = note;
            if (cfg.offlineName == "") { a = "Falta tu nombre"; if (b == "") b = "Pulsa JUGAR y te lo pregunto."; }
            else if (!host && cfg.address == "") { a = "Falta la dirección de tu amigo"; if (b == "") b = "Pídesela, o pídele que te mande su launcher: ya la lleva puesta."; }
            else if (b == "") b = host ? "Pulsa JUGAR para encenderlo y entrar." : "Pulsa JUGAR para entrar en su partida.";
        }
        if (state.Text != a) state.Text = a; if (detail.Text != b) detail.Text = b; lamp.BackColor = c;
    }

    void Refresh_()
    {
        bool run = server.Running, playing = client != null && !client.HasExited, host = hostTab.Checked, locked = busy || run || playing;
        string me = cfg.offlineName; string[] online = server.Online;
        if (!busy) { meter.Value = -2; percent = -1; doing = ""; }

        if (host)
        {
            bool world = ServerHost.HasWorld; int past = ServerHost.PastWorlds, deaths = server.TotalDeaths;
            string sub = !world ? "El mundo se crea al pulsar JUGAR" : "Empezado " + Ago(ServerHost.WorldSince) + "  ·  Minecraft " + ServerHost.WorldVersion;
            if (deaths > 0) sub += "  ·  " + (deaths == 1 ? "1 muerte" : deaths + " muertes") + " en total";
            scene.Show(Paths.WorldName + past, past, run, online, "INTENTO " + (past + 1), sub);
        }
        else scene.Show("amigo" + cfg.address, 0, playing, playing ? new[] { me } : new string[0], "PARTIDA DE UN AMIGO", "Hardcore: una sola vida para todos");

        chip.Head = me; chip.Text = me == "" ? "Pon tu nombre" : me; chip.AccessibleName = me == "" ? "Pon tu nombre" : "Jugador " + me + ", cambiar nombre";
        chip.Enabled = !locked; chip.Invalidate();
        hostTab.Enabled = joinTab.Enabled = !locked;
        play.Text = playing ? "JUGANDO" : run ? "ENTRAR" : "JUGAR"; play.Enabled = !busy && !playing;
        stop.Visible = run; stop.Enabled = !busy;
        hostPanel.Visible = host && !logPanel.Visible; joinPanel.Visible = !host && !logPanel.Visible;
        showLog.Visible = host; showLog.Text = logPanel.Visible ? "Cerrar registro" : "Ver registro";

        // Jugadores: primero uno mismo, luego la lista, y por último quien esté dentro sin estar en ella.
        var names = Friends(); if (me != "") names.Insert(0, me);
        foreach (string o in online) if (!names.Contains(o, StringComparer.OrdinalIgnoreCase)) names.Add(o);
        string key = me + "|" + string.Join(",", names);
        if (key != shownNames)
        {
            shownNames = key;
            list.SuspendLayout();
            foreach (Control old in list.Controls.Cast<Control>().ToList()) old.Dispose();
            int h = strip.Height * 34 / 58, y = 0; list.Height = Math.Min(names.Count, 5) * h;
            int w = list.Width - (names.Count > 5 ? SystemInformation.VerticalScrollBarWidth : 0);
            foreach (string n in names)
            {
                string name = n;
                var row = new PlayerRow(name, name == me);
                row.SetBounds(0, y, w, h); y += h;
                if (row.Remove != null) row.Remove.Click += async (s, e) => await Guard(() => RemoveFriend(name));
                list.Controls.Add(row);
            }
            list.ResumeLayout();
        }
        foreach (PlayerRow r in list.Controls)
        {
            bool on = online.Contains(r.Player, StringComparer.OrdinalIgnoreCase); int d = server.DeathsOf(r.Player);
            if (r.Remove != null) r.Remove.Enabled = !busy;
            if (r.Online == on && r.Deaths == d && r.Running == run) { Heads.Get(r.Player); continue; }
            r.Online = on; r.Deaths = d; r.Running = run; r.Invalidate();
        }
        empty.Top = list.Bottom + strip.Height / 6;
        empty.Visible = names.Count <= (me == "" ? 0 : 1);
        friend.Enabled = addFriend.Enabled = !busy;
        bool shareable = Share() != "";
        SetText(inviteText, run && shut != "" ? "Ahora no pueden entrar desde fuera. Para el servidor y vuelve a encenderlo para reintentarlo." : shareable ? "Mándales un launcher que ya sabe llegar a tu partida. Solo tienen que pulsar JUGAR." : "Podrás invitarlos en cuanto enciendas el servidor por primera vez. Pulsa JUGAR.");
        invite.Enabled = !busy && shareable; copy.Visible = shareable;
        newWorld.Enabled = !busy; newWorld.Visible = ServerHost.HasWorld;

        bool given = !editAddress && cfg.embedded != "" && cfg.address == cfg.embedded;
        SetText(addressText, given ? "Tu amigo te ha mandado este launcher con su dirección ya puesta. No tienes que hacer nada más." : "Escribe la dirección que te ha pasado. La encuentra en su launcher, en «Copiar mi dirección».");
        address.Visible = paste.Visible = !given; changeAddress.Visible = given;
        address.Enabled = paste.Enabled = changeAddress.Enabled = !busy && !playing;
        SetText(tellName, me == "" ? "Tu amigo tiene que añadir tu nombre a su lista. Primero ponte uno." : "Tu amigo tiene que añadirte a su lista con este nombre: " + me);
        copyName.Enabled = me != "";
        Describe();
    }
    string shownNames;
    static void SetText(Label l, string t) { if (l.Text != t) l.Text = t; }

    void AddLog(string line)
    {
#if TEST
        File.AppendAllText(Path.Combine(Paths.Dir(), "launcher.log"), line + "\n");
#endif
        line = Regex.Replace(line, @"^\[[\d:]+\] \[[^\]]*\]: ", "");
        if (log.TextLength > 60000) log.Text = log.Text.Substring(30000);
        log.AppendText(line + "\r\n");
    }

    async Task Guard(Func<Task> work)
    {
        if (busy) return;
        busy = true; note = ""; Refresh_(); meter.Value = -1;
        try { await work(); }
        catch (Exception e)
        {
            note = "";
            // El primer párrafo dice qué ha pasado y el resto qué hacer.
            string m = e is System.Net.WebException ? "Fallo de conexión\n\n" + e.Message : e.Message;
            int i = m.IndexOf("\n\n");
            if (i > 0 && i < 140) Dialog.Tell(this, m.Substring(0, i), m.Substring(i + 2));
            else Dialog.Tell(this, "Algo no ha ido bien", m);
        }
        finally { busy = false; Refresh_(); }
    }

    // ---------- jugador ----------

    Task AskName()
    {
#if TEST
        if (cfg.offlineName == "" && Environment.GetEnvironmentVariable("HCL_OFFLINE") == "1") cfg.offlineName = Environment.GetEnvironmentVariable("HCL_NAME") ?? "Prueba";
        if (Environment.GetEnvironmentVariable("HCL_OFFLINE") == "1") return Task.CompletedTask;
#endif
        using (var d = new NameDialog(cfg.offlineName != "" ? cfg.offlineName : cfg.account))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return Task.CompletedTask;
            cfg.offlineName = d.Value; cfg.Save();
        }
        session = null;
        return Task.CompletedTask;
    }

    /// Se asegura de que hay un nombre válido antes de jugar.
    bool EnsureName()
    {
        if (Auth.ValidName(cfg.offlineName)) return true;
#if TEST
        if (Environment.GetEnvironmentVariable("HCL_OFFLINE") == "1") { cfg.offlineName = Environment.GetEnvironmentVariable("HCL_NAME") ?? "Prueba"; return true; }
#endif
        using (var d = new NameDialog(cfg.offlineName != "" ? cfg.offlineName : cfg.account))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return false;
            cfg.offlineName = d.Value; cfg.Save();
        }
        return true;
    }

    // ---------- jugar ----------

    async Task Play()
    {
        if (!EnsureName()) return;
        session = Auth.Offline(cfg.offlineName);
        if (hostTab.Checked) await PlayHost(); else await PlayJoin();
    }

    async Task PlayJoin()
    {
        string host = "127.0.0.1", addr = cfg.address, version = null; int port = 0;
        bool p2p = Tunnel.IsAddress(addr);
        if (!p2p) Game.SplitAddress(addr, out host, out port);
        if (addr == "") throw new UserError("Falta la dirección de tu amigo\n\nPídesela y pégala en la casilla, o pídele que te mande su launcher: ya la lleva puesta.");
        cfg.Save();
        Status("Buscando el servidor…");
        await Task.Run(() =>
        {
            if (p2p) port = tunnel.Join(addr, Progress);
            Progress("Buscando el servidor…", -1);
            // La conexión directa tarda unos segundos en establecerse.
            for (DateTime end = DateTime.UtcNow.AddSeconds(p2p ? 45 : 0); (version = Game.PingVersion(host, port)) == null && DateTime.UtcNow < end; ) Thread.Sleep(1000);
        });
        if (version == null)
        {
            tunnel.Close();
            throw new UserError("El servidor de tu amigo no responde.\n\nComprueba que lo tiene encendido y que la dirección es la que te ha pasado.");
        }
        var game = await Task.Run(() => { var g = Game.Load(version); g.Install(false, Progress); return g; });
        StartClient(game, host + ":" + port);
    }

    async Task PlayHost()
    {
        Game game;
        if (server.Running)
        {
            string v = ServerHost.WorldVersion;
            game = await Task.Run(() => { var g = Game.Load(v); g.Install(true, Progress); return g; });
        }
        else
        {
            if (!AcceptEula()) return;
            string version = await PickVersion();
            game = await Task.Run(() => { var g = Game.Load(version); g.Install(true, Progress); return g; });
            await StartServer(game);
        }
        StartClient(game, "127.0.0.1:" + serverPort);
    }

    void StartClient(Game game, string addr)
    {
        var p = game.Launch(session, addr);
        client = p;
        DateTime started = DateTime.Now;
        p.EnableRaisingEvents = true;
        p.Exited += (s, e) => UI(() =>
        {
            if (!server.Running && client == p) tunnel.Close();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (p.ExitCode != 0 && (DateTime.Now - started).TotalSeconds < 90)
                Status("Minecraft se ha cerrado con un error. Mira game\\logs\\latest.log en «Abrir carpeta».");
            else Status(server.Running ? "Has salido del juego, pero el servidor sigue encendido para tus amigos." : "");
            Refresh_();
        });
        if (!server.Running) { WindowState = FormWindowState.Minimized; }
    }

    // ---------- servidor ----------

    bool AcceptEula()
    {
#if TEST
        cfg.eula = true;
#endif
        if (cfg.eula) return true;
        if (!Dialog.Ask(this, "Contrato de Minecraft", "Para alojar una partida hay que aceptar el contrato de usuario de Minecraft (EULA). Puedes leerlo en:\n\nhttps://aka.ms/MinecraftEULA", "Lo acepto", "Ahora no", false)) { Done("Para alojar la partida hace falta aceptar el contrato de Minecraft."); return false; }
        cfg.eula = true; cfg.Save();
        return true;
    }

    /// Última versión, salvo que el mundo ya exista en otra: actualizarlo no tiene vuelta atrás, así que se pregunta.
    async Task<string> PickVersion()
    {
        string latest = await Task.Run(() => Game.LatestId()), current = ServerHost.WorldVersion;
        if (current == null || current == latest) return latest;
        if (!Dialog.Ask(this, "Ha salido Minecraft " + latest, "Vuestro mundo está en la " + current + ". Si lo actualizas no se puede volver atrás, aunque antes se guarda una copia.\n\nTambién podéis seguir en la " + current + " y decidirlo otro día.",
            "Actualizar el mundo", "Seguir en la " + current, true)) return current;
        Status("Guardando una copia del mundo…");
        await Task.Run(() => ServerHost.BackupWorld());
        return latest;
    }

    static readonly char[] Between = { ',', ';', ' ', '\n', '\r', '\t' };
    List<string> Friends() { return cfg.friends.Split(Between, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !n.Equals(cfg.offlineName, StringComparison.OrdinalIgnoreCase)).ToList(); }

    /// Se pueden pegar varios nombres de golpe, separados como sea.
    async Task AddFriends()
    {
        var now = Friends(); var typed = friend.Box.Text.Split(Between, StringSplitOptions.RemoveEmptyEntries);
        if (typed.Length == 0) return;
        string bad = typed.FirstOrDefault(n => !Auth.ValidName(n));
        if (bad != null) { friend.Bad = true; friendError.Text = "«" + bad + "» no vale: de 3 a 16 letras, números o guiones bajos."; return; }
        var fresh = typed.Where(n => !now.Contains(n, StringComparer.OrdinalIgnoreCase) && !n.Equals(cfg.offlineName, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        friend.Box.Text = "";
        if (fresh.Count == 0) { friendError.Text = typed.Length == 1 ? typed[0] + " ya está en la lista." : "Ya estaban todos en la lista."; return; }
        cfg.friends = string.Join(", ", now.Concat(fresh)); cfg.Save();
        await WriteAllowed();
        Done(fresh.Count == 1 ? fresh[0] + " ya puede entrar con ese nombre." : fresh.Count + " amigos añadidos.");
    }

    async Task RemoveFriend(string name)
    {
        if (server.Online.Contains(name, StringComparer.OrdinalIgnoreCase) && !Dialog.Ask(this, "¿Quitar a " + name + "?", "Está jugando ahora mismo. Si le quitas de la lista, sale de la partida.", "Quitar", "Cancelar", true)) return;
        cfg.friends = string.Join(", ", Friends().Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase))); cfg.Save();
        await WriteAllowed();
        Done(name + " ya no puede entrar.");
    }

    async Task WriteAllowed()
    {
#if TEST
        if (Environment.GetEnvironmentVariable("HCL_OFFLINE") == "1" && Environment.GetEnvironmentVariable("HCL_LIST") != "1") return;
#endif
        var l = Friends(); string me = session != null ? session.Name : cfg.offlineName;
        if (!string.IsNullOrEmpty(me)) l.Insert(0, me);
        await Task.Run(() => server.WriteWhitelist(l));
    }

    string shut = ""; // por qué no se puede entrar desde fuera; vacío si se puede
    async Task StartServer(Game game)
    {
        await WriteAllowed();
        int port = serverPort = cfg.port;
        string key = await ChooseRoute();
#if !TEST
        if (key == null && !await Task.Run(() => Router.FirewallOpen(port)))
        {
            Status("Windows va a pedir permiso para abrir el puerto en el firewall…");
            if (!await Task.Run(() => Router.OpenFirewall(port)))
                Dialog.Tell(this, "Windows no ha dado permiso", "Es posible que tus amigos no puedan entrar. Tú puedes jugar igualmente, y se volverá a pedir la próxima vez.");
        }
#endif
        log.Clear();
        string noSkins = await Task.Run(() => server.Start(game, port, session, cfg.uuid, Progress));
        SetThreadExecutionState(0x80000001); // que el PC no se suspenda con amigos dentro
        // Si falla la conexión con el exterior, quien aloja puede jugar igual.
        string result; shut = "";
        try { result = await Task.Run(() => key != null ? OpenTunnel(key, port) : OpenRouter(port)); }
        catch (Exception e) { result = shut = "Tus amigos aún no pueden entrar. " + e.Message.Replace("\n", " "); }
        Done(noSkins == null ? result : result + " Esta vez sin /skin: mira el registro.");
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

    async Task StopServer()
    {
        if (!server.Running) return;
        Status("Guardando el mundo y parando el servidor…");
        var r = router; int port = serverPort;
        bool ok = await Task.Run(() => { bool x = server.Stop(); tunnel.Close(); if (r != null && r.Found) r.Close(port); return x; });
        Done(ok ? "El mundo está guardado." : "El servidor tarda en parar. No apagues el PC todavía.");
    }

    bool resetPending;
    async void OnDeath(string name)
    {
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
        if (!Dialog.Ask(this, "¿Empezar otro mundo?", (server.Running ? "Se para el servidor y sale todo el mundo. " : "") + "El mundo actual no se borra: se guarda en la carpeta «mundos_anteriores».", "Empezar otro", "Seguir en este", true)) return;
        await StopServer();
        if (server.Running) throw new UserError("El servidor todavía se está cerrando. Prueba en unos segundos.");
        await Task.Run(() => ServerHost.ArchiveWorld());
        Done("Pulsa JUGAR para crear el mundo nuevo.");
    }

    async Task MakeInvite()
    {
        string addr = Share();
        string zip = await Task.Run(() => Invite.Create(addr));
        cfg.shared = addr; cfg.Save();
        Process.Start("explorer.exe", "/select," + Game.Quote(zip));
        Done("Manda a tus amigos el .zip que se acaba de abrir en la carpeta.");
    }

    async void OnClosing_(object sender, FormClosingEventArgs e)
    {
        if (closing) return;
        if (!server.Running)
        {
            bool cut = joinTab.Checked && Tunnel.IsAddress(cfg.address) && client != null && !client.HasExited;
            if (cut && e.CloseReason != CloseReason.WindowsShutDown && !Dialog.Ask(this, "¿Cerrar el launcher?", "Estás jugando a través de él: si lo cierras, se corta tu conexión con la partida.", "Cerrar", "Seguir jugando", true)) { e.Cancel = true; return; }
            return;
        }
        if (e.CloseReason == CloseReason.WindowsShutDown) { server.Stop(); tunnel.Close(); return; }
        e.Cancel = true;
        if (busy) return;
        if (!Dialog.Ask(this, "¿Cerrar y apagar el servidor?", (server.Online.Length > 0 ? "Hay gente jugando y saldrá de la partida. " : "") + "El mundo se guarda antes de cerrar.", "Guardar y cerrar", "Dejarlo abierto", true)) return;
        await Guard(StopServer);
        if (!server.Running) { closing = true; Close(); }
    }
}
