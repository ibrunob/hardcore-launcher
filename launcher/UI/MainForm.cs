using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

/// La ventana principal.
partial class MainForm : Form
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

    public const string Title = "Hardcore Launcher";

    readonly Scene scene = new Scene();
    readonly Segment hostTab = new Segment("Alojar partida"), joinTab = new Segment("Unirme a un amigo");
    readonly BlockButton chip = new BlockButton("", Look.Plain), play = new BlockButton("JUGAR", Look.Primary) { Block = 5 };
    readonly Meter meter = new Meter();
    readonly Panel strip = new Panel { BackColor = Theme.Deep }, hostPanel = new Panel(), joinPanel = new Panel(), logPanel = new Panel { Visible = false }, pastPanel = new Panel { Visible = false };
    readonly Panel lamp = new Panel();
    readonly Label state = new Label { Font = Theme.Strong, AutoEllipsis = true, UseMnemonic = false }, detail = new Label { Font = Theme.Small, ForeColor = Theme.Dim, AutoEllipsis = true, UseMnemonic = false };
    readonly BlockButton stop = new BlockButton("Parar servidor", Look.Plain);

    readonly Panel list = new Panel { AutoScroll = true };
    readonly Label empty = new Label { ForeColor = Theme.Dim, Text = "Añade a tus amigos aquí abajo." };
    readonly Field friend = new Field("Nombre de Minecraft de tu amigo");
    readonly BlockButton addFriend = new BlockButton("Añadir", Look.Plain);
    readonly Label friendError = new Label { ForeColor = Theme.RedText, Font = Theme.Small, UseMnemonic = false };
    readonly Label inviteText = new Label { ForeColor = Theme.Dim };
    readonly BlockButton invite = new BlockButton("Crear launcher para amigos", Look.Plain), copy = new BlockButton("Copiar mi dirección", Look.Quiet), newWorld = new BlockButton("Empezar otro mundo", Look.Quiet), version = new BlockButton("", Look.Quiet);
    readonly Toggle autoReset = new Toggle("Mundo nuevo si muere alguien");

    readonly Label given = new Label { ForeColor = Theme.Dim, Text = "Ya puesta", TextAlign = ContentAlignment.MiddleRight };
    readonly Field address = new Field("Pégala aquí");
    readonly BlockButton paste = new BlockButton("Pegar", Look.Plain), changeAddress = new BlockButton("Cambiar", Look.Quiet), copyName = new BlockButton("", Look.Plain);
    readonly Toggle backup = new Toggle("") { Far = true, Font = Theme.Strong };
    readonly ToolTip tip = new ToolTip();
    bool editAddress;

    readonly TextBox log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Theme.Deep, ForeColor = Theme.Dim, Font = Theme.Letter("Consolas", 9f), TabStop = false };
    readonly BlockButton folder = new BlockButton("Abrir carpeta", Look.Quiet), showLog = new BlockButton("Ver registro", Look.Quiet), showPast = new BlockButton("Historial", Look.Quiet) { Visible = false }, wipe = new BlockButton("Reiniciar todo", Look.Quiet) { Visible = false };
    readonly RunList past = new RunList();
    readonly RecordLine record = new RecordLine();
    readonly Label tips = new Label { ForeColor = Theme.Dim, Font = Theme.Small, TextAlign = ContentAlignment.MiddleRight, Text = "En el chat:  /skin nombre   ·   /muertes   ·   v" + Updater.Current };
    readonly BlockButton updateButton = new BlockButton("", Look.Primary) { Visible = false };
    Updater update; // la versión nueva, si la hay
    readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };

    static Label Heading(string t) { return new Label { Text = t, Font = Theme.Heading }; }
    static Label Item(string t) { return new Label { Text = t, Font = Theme.Strong, TextAlign = ContentAlignment.MiddleLeft }; }

    public MainForm()
    {
        party = new Party(server);
        Text = Title;
        Font = Theme.Body;
        ClientSize = new Size(900, 634); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Back; ForeColor = Theme.Text; DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Theme.DarkTitle(this); Theme.DarkScroll(list); Theme.DarkScroll(log); Theme.DarkScroll(past);

        Put(this, scene, 0, 0, 900, 250);
        Put(scene, hostTab, 372, 14, 140, 34); Put(scene, joinTab, 512, 14, 160, 34); Put(scene, chip, 692, 14, 180, 34);
        Put(scene, play, 632, 164, 240, 66);

        Put(this, strip, 0, 250, 900, 58);
        Put(strip, meter, 0, 0, 900, 4);
        Put(strip, lamp, 28, 16, 10, 10); Put(strip, state, 46, 10, 640, 21); Put(strip, detail, 46, 31, 640, 20); Put(strip, stop, 732, 14, 140, 32);

        foreach (Panel p in new[] { hostPanel, joinPanel, logPanel, pastPanel }) Put(this, p, 0, 308, 900, 286);

        Put(hostPanel, Heading("Quién puede entrar"), 25, 18, 400, 26);
        Put(hostPanel, list, 28, 48, 500, 170); Put(hostPanel, empty, 25, 92, 500, 44);
        Put(hostPanel, friend, 28, 226, 372, 36); Put(hostPanel, addFriend, 408, 226, 120, 36);
        Put(hostPanel, friendError, 25, 265, 505, 20);
        Put(hostPanel, Heading("Invita a tus amigos"), 569, 18, 300, 26);
        Put(hostPanel, invite, 572, 50, 300, 38); Put(hostPanel, copy, 566, 94, 306, 28); Put(hostPanel, inviteText, 569, 98, 306, 40);
        Put(hostPanel, Heading("Este mundo"), 569, 158, 300, 26);
        Put(hostPanel, autoReset, 572, 190, 300, 26); Put(hostPanel, version, 566, 230, 150, 28); Put(hostPanel, newWorld, 726, 230, 146, 28);

        // Tres filas: qué es a la izquierda y qué se hace a la derecha.
        Put(joinPanel, Item("Dirección de tu amigo"), 26, 14, 300, 71);
        Put(joinPanel, address, 372, 31, 372, 38); Put(joinPanel, paste, 752, 31, 120, 38); Put(joinPanel, given, 606, 14, 203, 71); Put(joinPanel, changeAddress, 816, 35, 62, 30);
        Put(joinPanel, Item("Pásale tu nombre para que te añada"), 26, 86, 400, 71); Put(joinPanel, copyName, 632, 103, 240, 38);
        Put(joinPanel, backup, 28, 158, 844, 71);
        for (int i = 1; i < 3; i++) Put(joinPanel, new Panel { BackColor = Theme.Panel }, 28, 13 + i * 72, 844, 1);

        Put(logPanel, Heading("Registro del servidor"), 25, 18, 400, 26); Put(logPanel, log, 28, 50, 844, 228);
        Put(pastPanel, Heading("Historial"), 25, 18, 200, 26); Put(pastPanel, record, 230, 18, 642, 26); Put(pastPanel, past, 28, 50, 844, 228);

        Put(this, folder, 22, 596, 104, 28); Put(this, showLog, 134, 596, 124, 28); Put(this, showPast, 270, 596, 124, 28); Put(this, wipe, 400, 596, 110, 28); Put(this, tips, 520, 596, 355, 28); Put(this, updateButton, 652, 594, 220, 30);
        Theme.Fit(this);
        past.ItemHeight = past.Height / 6;

        string emb = Invite.Read();
        if (emb != "" && emb != cfg.embedded) { cfg.embedded = cfg.address = emb; cfg.mode = "join"; cfg.Save(); }
        autoReset.Checked = cfg.autoReset;
        autoReset.CheckedChanged += (s, e) => { cfg.autoReset = autoReset.Checked; cfg.Save(); };
        address.Box.Text = cfg.address;
        hostTab.Checked = cfg.mode != "join"; joinTab.Checked = !hostTab.Checked;

        hostTab.CheckedChanged += (s, e) => { cfg.mode = hostTab.Checked ? "host" : "join"; cfg.Save(); note = ""; logPanel.Visible = pastPanel.Visible = false; Refresh_(); };
        chip.Click += async (s, e) => await Guard(AskName);
        addFriend.Click += async (s, e) => await Guard(AddFriends);
        friend.Box.KeyDown += async (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; await Guard(AddFriends); friend.Box.Focus(); };
        friend.Box.TextChanged += (s, e) => friendError.Text = "";
        address.Box.KeyDown += async (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; await Guard(Play); };
        address.Box.TextChanged += (s, e) => { cfg.address = address.Box.Text.Trim(); };
        address.Box.Leave += (s, e) => { cfg.Save(); Refresh_(); };
        paste.Click += (s, e) => { if (Clipboard.ContainsText()) { address.Box.Text = Clipboard.GetText().Trim(); cfg.Save(); Refresh_(); } };
        changeAddress.Click += (s, e) => { editAddress = true; Refresh_(); address.Box.Focus(); address.Box.SelectAll(); };
        copyName.Click += async (s, e) => { if (cfg.offlineName == "") await Guard(AskName); else Clip(cfg.offlineName, "Nombre copiado."); };
        copy.Click += (s, e) => { cfg.shared = Share(); cfg.Save(); Clip(Share(), "Dirección copiada."); };
        tip.SetToolTip(copy, "Para amigos que ya tienen el launcher");
        tip.SetToolTip(invite, "Un .zip con la dirección de tu partida ya puesta");
        tip.SetToolTip(backup, "Tu launcher guarda una copia del mundo, y la partida puede seguir en tu PC");
        invite.Click += async (s, e) => await Guard(MakeInvite);
        folder.Click += (s, e) => Process.Start("explorer.exe", Game.Quote(Paths.Dir()));
        showLog.Click += (s, e) => { logPanel.Visible = !logPanel.Visible; pastPanel.Visible = false; Refresh_(); if (logPanel.Visible) { log.SelectionStart = log.TextLength; log.ScrollToCaret(); } };
        wipe.Click += async (s, e) => await Guard(WipeAll);
        showPast.Click += (s, e) => { pastPanel.Visible = !pastPanel.Visible; logPanel.Visible = false; Refresh_(); };
        stop.Click += async (s, e) => await Guard(() => StopServer(AskHandover()));
        newWorld.Click += async (s, e) => await Guard(NewWorld);
        version.Click += async (s, e) => await Guard(ChooseVersion);
        play.Click += async (s, e) => await Guard(Play);
        updateButton.Click += async (s, e) => await Guard(InstallUpdate);
        clock.Tick += (s, e) => { if (WindowState != FormWindowState.Minimized) Refresh_(); };
        Heads.Changed += () => { chip.Invalidate(); copyName.Invalidate(); past.Invalidate(); foreach (Control r in list.Controls) r.Invalidate(); };
        server.Log += l => UI(() => AddLog(l));
        server.Died += n => UI(() => OnDeath(n));
        server.Lost += n => UI(() => OnLost(n));
        server.Won += () => UI(Refresh_);
        server.Exited += () => UI(() => { SetThreadExecutionState(0x80000000); Refresh_(); });
        backup.Checked = cfg.backup == "yes";
        backup.CheckedChanged += async (s, e) =>
        {
            if (backup.Checked == (cfg.backup == "yes")) return;
            if (backup.Checked && !AcceptEula()) { backup.Checked = false; return; }
            SetBackup(backup.Checked);
            await Standby(); Refresh_();
        };
        WireParty();
        FormClosing += OnClosing_;
        FormClosed += (s, e) => { if (party.Guest) { party.Leave(); Thread.Sleep(400); } tunnel.Close(); };
        Shown += async (s, e) =>
        {
            Refresh_(); clock.Start(); play.Focus();
            WatchUpdates();
            if (Party.Any) Standby().ContinueWith(t => { }); // por si un amigo viene a por la copia
            if (cfg.hostAddress != "" && !Tunnel.IsAddress(cfg.hostAddress)) publicIp = await Task.Run(() => Router.PublicIp());
            Refresh_();
#if TEST
            TestHook();
#endif
        };
        Refresh_();
    }

    static void Put(Control parent, Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); parent.Controls.Add(c); }

    void UI(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }
    string note = "", doing = "";
    /// Lo último que ha pasado, o lo que se está haciendo si hay algo en marcha.
    void Status(string s) { if (busy) doing = s; else note = s; Describe(); }
    /// Resultado que se queda a la vista cuando termina lo que está en marcha.
    void Done(string s) { note = s; }
    void Progress(string s, double v) { UI(() => { if (!busy) return; meter.Value = v; percent = v; Status(s); }); }
    double percent = -1;
    void Clip(string text, string done)
    {
        try { Clipboard.SetText(text); Status(done); }
        catch (ExternalException) { Status("Otro programa está usando el portapapeles. Prueba otra vez."); }
    }
    /// Dirección para los amigos; vacía hasta que el servidor se ha encendido una vez con éxito.
    string Share() { return Paths.Borrowed ? party.Address : cfg.hostAddress == "" || Tunnel.IsAddress(cfg.hostAddress) || publicIp == null ? cfg.hostAddress : publicIp + ":" + cfg.port; }

    static string Ago(DateTime t)
    {
        TimeSpan d = DateTime.Now - t;
        if (d.TotalMinutes < 2) return "hace un momento";
        if (d.TotalHours < 1) return "hace " + (int)d.TotalMinutes + " minutos";
        if (d.TotalHours < 24) return (int)d.TotalHours == 1 ? "hace 1 hora" : "hace " + (int)d.TotalHours + " horas";
        return (int)d.TotalDays == 1 ? "hace 1 día" : "hace " + (int)d.TotalDays + " días";
    }

    string CopyAge() { var c = party.LastCopy; return c == null ? "ninguna" : Ago(Copy.Epoch.AddSeconds(c.taken).ToLocalTime()); }

    /// Si la partida de este PC tiene algo que borrar.
    bool Used { get { return ServerHost.HasWorld || ServerHost.PastWorlds > 0 || server.TotalDeaths > 0; } }

    /// El historial de la partida que se está viendo, o null si no hay nada que enseñar.
    Runs History(bool host)
    {
        Runs r = server.Runs;
        if (!host)
        {
            var c = party.Guest ? party.LastCopy : cfg.address != "" && cfg.partyAddress == cfg.address && Party.Recall(cfg.party) != null ? party.Store(cfg.party).Latest : null;
            r = c == null ? null : c.runs;
        }
        return r == null || (r.all.Count == 0 && !(host && Used)) ? null : r;
    }

    /// La franja de estado: qué pasa ahora y, debajo, qué puedes hacer.
    void Describe()
    {
        bool run = server.Running, playing = client != null && !client.HasExited, host = run || (hostTab.Checked && !party.Guest);
        string a, b; Color c;
        if (busy)
        {
            a = doing == "" ? "Un momento…" : doing; c = Theme.Amber;
            b = percent >= 0 ? (int)(percent * 100) + " %" : "";
        }
        else if (run)
        {
            int n = server.Online.Length; c = Theme.Green;
            if (party.Alone) { a = "Se ha cortado con tus amigos"; b = "Si la partida sigue en otro PC, lo que hagas ahora se perderá."; c = Theme.Amber; }
            else {
            var now = server.Runs.Now();
            a = now != null && now.won ? "¡Reto superado en " + Runs.Span(RunList.Time(now)) + "!" : "Servidor encendido";
            b = note != "" ? note : shut != "" ? shut : server.Unshared ? "La vida compartida no ha cargado: cada uno tiene la suya." : party.NextHost != null ? "Si te caes, sigue " + party.NextHost + "  ·  Copia " + CopyAge() : "No cierres el launcher.";
            }
        }
        else if (party.Guest && party.Trouble != "") { a = party.Trouble; b = "No cierres Minecraft: volverás a entrar solo."; c = Theme.Amber; }
        else if (party.Guest)
        {
            a = "Jugando en el PC de " + party.HostName; c = Theme.Green;
            string more = party.Copying >= 0 ? "Copiando el mundo, " + (int)(party.Copying * 100) + " %" : note != "" ? note : party.CanHost && party.LastCopy != null ? "Copia " + CopyAge() : "No cierres el launcher.";
            b = (party.Way == "" ? "" : "Conexión " + party.Way + ", " + party.Ms + " ms  ·  ") + more;
        }
        else if (playing && !host && plain == null && relay == null) { a = "La partida ha terminado"; b = (note + " Cierra Minecraft para volver a entrar.").Trim(); c = Theme.Dim; }
        else if (playing && host) { a = "Servidor apagado"; b = (note + " Cierra Minecraft para poder encenderlo otra vez.").Trim(); c = Theme.Dim; }
        else if (playing) { a = "Jugando"; b = note != "" ? note : "No cierres el launcher."; c = Theme.Green; }
        else
        {
            c = Theme.Dim; a = host ? "Servidor apagado" : "Listo para entrar"; b = note;
            if (cfg.offlineName == "") { a = "Falta tu nombre"; }
            else if (!host && cfg.address == "") { a = "Falta la dirección de tu amigo"; if (b == "") b = "Pídesela, o que te mande su launcher, que ya la lleva."; }
        }
        if (state.Text != a) state.Text = a; if (detail.Text != b) detail.Text = b; lamp.BackColor = c;
        detail.Visible = b != ""; // con una sola línea, centrada en la franja
        state.Top = b == "" ? (strip.Height - state.Height) / 2 : strip.Height * 10 / 58; lamp.Top = state.Top + (state.Height - lamp.Height) / 2 + 1;
    }

    void Refresh_()
    {
        bool run = server.Running, playing = client != null && !client.HasExited, host = run || (hostTab.Checked && !party.Guest), locked = busy || run || playing;
        string me = cfg.offlineName; string[] online = server.Online;
        if (!busy) { meter.Value = -2; percent = -1; doing = ""; }

        if (host)
        {
            bool world = ServerHost.HasWorld; int gone = ServerHost.PastWorlds, deaths = server.TotalDeaths;
            Run now = world ? server.Runs.Now() : null; var sub = new List<string>();
            if (!world) sub.Add("Mundo sin estrenar");
            else if (now == null) sub.Add("Empezado " + Ago(ServerHost.WorldSince)); // de antes de que hubiera historial, y sin abrir desde entonces
            else
            {
                if (RunList.Time(now) >= 60) sub.Add(Runs.Span(RunList.Time(now)));
                sub.Add(now.won ? "Intento " + (gone + 1) : Runs.Steps[Math.Min(now.step, Runs.Steps.Length - 1)]);
                if (now.rules.shared) sub.Add("Vida compartida");
            }
            if (deaths > 0) sub.Add(deaths == 1 ? "1 muerte" : deaths + " muertes");
            var all = server.Runs.all.ToArray(); int beaten = Math.Min(gone, all.Count(r => r.over && r.won)), lives = now == null || now.won ? 1 : now.rules.lives;
            scene.Show(Paths.WorldName + gone, gone - beaten, beaten + (now != null && now.won ? 1 : 0), run, online, now != null && now.won ? "SUPERADO" : "INTENTO " + (gone + 1), string.Join("  ·  ", sub), lives, now == null ? 1 : now.LivesLeft);
            string auto = (world ? lives : server.Runs.next.lives) > 1 ? "Mundo nuevo si os quedáis sin vidas" : "Mundo nuevo si muere alguien";
            if (autoReset.Text != auto) autoReset.Text = auto;
        }
        else scene.Show("amigo" + cfg.address, 0, 0, playing, playing ? new[] { me } : new string[0], "PARTIDA DE UN AMIGO", "");

        chip.Head = me; chip.Text = me == "" ? "Pon tu nombre" : me; chip.AccessibleName = me == "" ? "Pon tu nombre" : "Jugador " + me + ", cambiar nombre";
        chip.Enabled = !locked; chip.Invalidate();
        hostTab.Enabled = joinTab.Enabled = !locked;
        play.Text = playing ? "JUGANDO" : run ? "ENTRAR" : "JUGAR"; play.Enabled = !busy && !playing;
        stop.Visible = run; stop.Enabled = !busy;
        updateButton.Visible = update != null; tips.Visible = update == null; updateButton.Enabled = !locked;
        if (update != null) updateButton.Text = "Actualizar a la " + update.Version;
        var runs = History(host);
        if (!host) logPanel.Visible = false; if (runs == null) pastPanel.Visible = false;
        if (pastPanel.Visible) { past.Fill(runs, host ? ServerHost.PastWorlds : 0); record.Show(runs.all.Count > 1 ? runs.Best() : null); }
        bool below = logPanel.Visible || pastPanel.Visible;
        hostPanel.Visible = host && !below; joinPanel.Visible = !host && !below;
        showLog.Visible = host; showLog.Text = logPanel.Visible ? "Cerrar registro" : "Ver registro";
        showPast.Visible = runs != null; showPast.Text = pastPanel.Visible ? "Cerrar historial" : "Historial"; Hug(showLog); Hug(showPast); Hug(wipe);
        showPast.Left = host ? showLog.Right + strip.Height * 21 / 58 : showLog.Left;
        wipe.Visible = pastPanel.Visible && host && !Paths.Borrowed; wipe.Enabled = !busy; wipe.Left = showPast.Right + strip.Height * 21 / 58;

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
            string via = party.Hosting ? party.LinkOf(r.Player) : "";
            if (r.Remove != null) r.Remove.Enabled = !busy;
            if (r.Via == via && r.Online == on && r.Deaths == d && r.Running == run) { Heads.Get(r.Player); continue; }
            r.Via = via; r.Online = on; r.Deaths = d; r.Running = run; r.Invalidate();
        }
        empty.Top = list.Bottom + strip.Height / 6;
        empty.Visible = names.Count <= (me == "" ? 0 : 1);
        friend.Enabled = addFriend.Enabled = !busy;
        bool shareable = Share() != "";
        SetText(inviteText, run && shut != "" ? "Ahora no pueden entrar. Para el servidor y vuelve a encenderlo." : shareable ? "" : "Primero pulsa JUGAR para encender el servidor.");
        invite.Enabled = !busy && shareable; bool link = inviteText.Text == ""; copy.Visible = link; inviteText.Visible = !link;
        version.Text = cfg.version == "" ? "Versión: la última" : "Versión: " + cfg.version; version.Enabled = !locked;
        // El mundo de un amigo no es de este PC: ni se cambia por otro ni se le tocan las reglas.
        newWorld.Enabled = !busy; newWorld.Visible = !Paths.Borrowed; newWorld.Text = ServerHost.HasWorld ? "Empezar otro mundo" : "Reglas";

        bool ready = !editAddress && cfg.embedded != "" && cfg.address == cfg.embedded;
        address.Visible = paste.Visible = !ready; changeAddress.Visible = given.Visible = ready;
        address.Enabled = paste.Enabled = changeAddress.Enabled = !busy && !playing;
        string name_ = me == "" ? "Poner mi nombre" : "Copiar " + me;
        if (copyName.Text != name_) { copyName.Head = me; copyName.Text = name_; }
        copyName.Enabled = !busy;
        backup.Enabled = !locked && Party.EnoughMemory;
        backup.Text = Party.EnoughMemory ? "Seguir jugando si se cae el host" : "Seguir jugando si se cae el host (a este PC le falta memoria)";
        Describe();
    }
    string shownNames;
    /// Deja un botón de solo texto justo del ancho de lo que pone: si sobrara, taparía al de al lado.
    void Hug(BlockButton b) { int w = TextRenderer.MeasureText(b.Text, b.Font, Size.Empty, TextFormatFlags.NoPadding).Width + strip.Height * 12 / 58; if (b.Width != w) b.Width = w; }
    static void SetText(Label l, string t) { if (l.Text != t) l.Text = t; }

    void AddLog(string line)
    {
#if TEST
        File.AppendAllText(Path.Combine(Paths.Dir(), "launcher.log"), DateTime.Now.ToString("HH:mm:ss ") + line + "\n");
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

    // ---------- actualizaciones ----------

    /// Al abrir se pregunta; si dice que no, o sale mientras juega, queda el botón de abajo.
    async void WatchUpdates()
    {
        Task.Run(() => Updater.Clean(Application.ExecutablePath)).ContinueWith(t => { });
        for (bool first = true; !IsDisposed; first = false)
        {
            var u = await Task.Run(() => Updater.Find(Updater.Current));
            if (IsDisposed) return;
            if (u != null) { update = u; Refresh_(); }
            if (u != null && first && !busy && updateButton.Enabled
                && Dialog.Ask(this, "Hay una versión nueva", "Pasa de la " + Updater.Current + " a la " + u.Version + ". El launcher se reabre solo y tus mundos no se tocan.", "Actualizar", "Ahora no", false))
                await Guard(InstallUpdate);
            await Task.Delay(TimeSpan.FromHours(3));
        }
    }

    async Task InstallUpdate()
    {
        var u = update; string exe = Application.ExecutablePath;
        Status("Descargando la versión nueva…");
        await Task.Run(() => u.Install(exe, Progress));
        Updater.Restart(exe);
        closing = true; Close();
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

    static readonly char[] Between = { ',', ';', ' ', '\n', '\r', '\t' };
    string Allow { get { return Paths.Borrowed ? guests : cfg.friends; } set { if (Paths.Borrowed) guests = value; else { cfg.friends = value; cfg.Save(); } } }
    List<string> Friends() { return Allow.Split(Between, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !n.Equals(cfg.offlineName, StringComparison.OrdinalIgnoreCase)).ToList(); }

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
        Allow = string.Join(", ", now.Concat(fresh));
        await WriteAllowed();
        Done(fresh.Count == 1 ? fresh[0] + " ya puede entrar con ese nombre." : fresh.Count + " amigos añadidos.");
    }

    async Task RemoveFriend(string name)
    {
        if (server.Online.Contains(name, StringComparer.OrdinalIgnoreCase) && !Dialog.Ask(this, "¿Quitar a " + name + "?", "Está jugando y saldrá de la partida.", "Quitar", "Cancelar", true)) return;
        Allow = string.Join(", ", Friends().Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase)));
        await WriteAllowed();
        party.Forget(name);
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

    async Task MakeInvite()
    {
        string addr = Share();
        string zip = await Task.Run(() => Invite.Create(addr));
        cfg.shared = addr; cfg.Save();
        Process.Start("explorer.exe", "/select," + Game.Quote(zip));
        Done("Mándales el .zip que se acaba de abrir.");
    }

    async void OnClosing_(object sender, FormClosingEventArgs e)
    {
        if (closing) return;
        if (!server.Running)
        {
            bool cut = (party.Guest || plain != null) && client != null && !client.HasExited;
            if (cut && e.CloseReason != CloseReason.WindowsShutDown && !Dialog.Ask(this, "¿Cerrar el launcher?", "Saldrás de la partida.", "Cerrar", "Seguir jugando", true)) { e.Cancel = true; return; }
            return;
        }
        if (e.CloseReason == CloseReason.WindowsShutDown) { party.Drop(); tunnel.Close(); server.Stop(); return; } // sin despedida: los amigos siguen
        e.Cancel = true;
        if (busy) return;
        if (!Dialog.Ask(this, "¿Cerrar y apagar el servidor?", (server.Online.Length > 0 ? "Hay gente jugando y saldrá de la partida. " : "") + "El mundo se guarda antes de cerrar.", "Guardar y cerrar", "Dejarlo abierto", true)) return;
        string to = AskHandover();
        await Guard(() => StopServer(to));
        if (!server.Running) { closing = true; Close(); }
    }
}
