using System;
using System.Collections.Generic;
using System.ComponentModel;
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

    // El menú de arriba. Las tres primeras cambian lo que se ve debajo.
    readonly Panel nav = new Panel { BackColor = Theme.Deep };
    readonly Segment homeTab = new Segment("Partida") { Nav = true, Checked = true }, pastTab = new Segment("Historial") { Nav = true }, logTab = new Segment("Registro") { Nav = true };
    readonly BlockButton help = new BlockButton("Ayuda", Look.Nav) { Key = "F1", AccessibleName = "Ayuda, se abre en el navegador" };

    readonly Scene scene = new Scene();
    readonly Segment hostTab = new Segment("Alojar partida"), joinTab = new Segment("Unirme a un amigo");
    readonly BlockButton chip = new BlockButton("", Look.Plain), play = new BlockButton("JUGAR", Look.Primary) { Block = 5 };
    readonly Meter meter = new Meter();
    readonly Panel strip = new Panel { BackColor = Theme.Deep }, hostPanel = new Panel(), joinPanel = new Panel(), logPanel = new Panel { Visible = false }, pastPanel = new Panel { Visible = false };
    readonly Panel lamp = new Panel();
    readonly Label state = new Label { Font = Theme.Strong, AutoEllipsis = true, UseMnemonic = false }, detail = new Label { Font = Theme.Small, ForeColor = Theme.Dim, AutoEllipsis = true, UseMnemonic = false };
    readonly BlockButton stop = new BlockButton("Parar servidor", Look.Plain), undo = new BlockButton("Deshacer", Look.Quiet) { Visible = false }, letIn = new BlockButton("Dejar entrar", Look.Yes) { Visible = false }, keepOut = new BlockButton("No", Look.Quiet) { Visible = false, AccessibleName = "No dejar entrar" };

    readonly Panel list = new Panel { AutoScroll = true };
    readonly Label empty = new Label { ForeColor = Theme.Dim, Text = "También pueden pedir entrar: cuando pulsen JUGAR en su launcher, te saldrá un aviso aquí y en el juego." };
    readonly Field friend = new Field("Nombre de Minecraft de tu amigo");
    readonly BlockButton addFriend = new BlockButton("Añadir", Look.Plain);
    const string ListHint = "Solo entran los que estén en esta lista.";
    readonly Label friendHint = new Label { ForeColor = Theme.Dim, Font = Theme.Small, UseMnemonic = false, Text = ListHint };
    readonly Label inviteText = new Label { ForeColor = Theme.Dim };
    readonly BlockButton invite = new BlockButton("Crear launcher para amigos", Look.Plain), copy = new BlockButton("Copiar mi dirección", Look.Quiet), newWorld = new BlockButton("Empezar otro mundo", Look.Quiet), version = new BlockButton("", Look.Quiet);
    readonly Toggle autoReset = new Toggle("Mundo nuevo si muere alguien");

    readonly Label given = new Label { ForeColor = Theme.Dim, Text = "Ya puesta", TextAlign = ContentAlignment.MiddleRight }, myName = new Label { ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleRight, UseMnemonic = false };
    readonly Field address = new Field("Pégala aquí");
    readonly BlockButton paste = new BlockButton("Pegar", Look.Plain), changeAddress = new BlockButton("Cambiar", Look.Quiet), changeName = new BlockButton("Cambiar", Look.Quiet) { AccessibleName = "Cambiar tu nombre" }, setName = new BlockButton("Poner mi nombre", Look.Plain);
    readonly Toggle backup = new Toggle("") { Far = true, Font = Theme.Strong };
    readonly ToolTip tip = new ToolTip();
    bool editAddress;

    readonly TextBox log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Theme.Deep, ForeColor = Theme.Dim, Font = Theme.Letter("Consolas", 9f), AccessibleName = "Mensajes del servidor" };
    readonly BlockButton folder = new BlockButton("Abrir carpeta", Look.Quiet), copyLog = new BlockButton("Copiar", Look.Quiet) { AccessibleName = "Copiar el registro" }, space = new BlockButton("", Look.Quiet) { Visible = false }, wipe = new BlockButton("Reiniciar todo", Look.Quiet);
    readonly Label noLog = new Label { ForeColor = Theme.Dim, Text = "Aquí sale lo que dice el servidor cuando alojas la partida." }, noPast = new Label { ForeColor = Theme.Dim, Text = "Todavía no hay intentos. Aparecerán aquí en cuanto juguéis." };
    readonly Field findPast = new Field("Buscar intento, jugador, objetivo o causa…"), findLog = new Field("Filtrar mensajes del servidor…");
    readonly Label summary = new Label { ForeColor = Theme.Dim, Font = Theme.Small, TextAlign = ContentAlignment.MiddleRight };
    readonly BlockButton copyRun = new BlockButton("Copiar intento", Look.Quiet);
    readonly Toggle follow = new Toggle("Seguir en directo") { Checked = true };
    readonly System.Collections.Generic.Queue<string> messages = new System.Collections.Generic.Queue<string>();
    int messageLength;
    string[] pausedMessages;
    readonly RunList past = new RunList();
    readonly RecordLine record = new RecordLine();
    readonly Label tips = new Label { ForeColor = Theme.Dim, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft, Text = "En el chat:  /skin nombre   ·   /muertes" }, number = new Label { ForeColor = Theme.Dim, Font = Theme.Small, TextAlign = ContentAlignment.MiddleRight, Text = "v" + Updater.Current };
    readonly Toggle sodium = new Toggle("Usar Sodium"), fullbright = new Toggle("Fullbright");
    readonly BlockButton guide = new BlockButton("Primeros pasos", Look.Quiet);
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
        ClientSize = new Size(900, 653); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Back; ForeColor = Theme.Text; DoubleBuffered = true;
#if TEST
        // Fuera de la pantalla, para probar sin molestar a quien esté usando el PC.
        if (Environment.GetEnvironmentVariable("HCL_HIDDEN") == "1") { StartPosition = FormStartPosition.Manual; Location = new Point(-5000, 0); ShowInTaskbar = false; }
#endif
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Theme.DarkTitle(this); Theme.DarkScroll(list); Theme.DarkScroll(log); Theme.DarkScroll(past);

        Put(this, nav, 0, 0, 900, 48);
        Put(nav, new Brand(), 28, 0, 184, 48);
        Put(nav, homeTab, 228, 0, 86, 48); Put(nav, pastTab, 314, 0, 92, 48); Put(nav, logTab, 406, 0, 92, 48); Put(nav, help, 498, 0, 106, 48); Put(nav, chip, 692, 7, 180, 34);

        Put(this, scene, 0, 48, 900, 225);
        Put(scene, hostTab, 28, 16, 140, 34); Put(scene, joinTab, 168, 16, 160, 34);
        Put(scene, play, 632, 139, 240, 66);

        Put(this, strip, 0, 273, 900, 58);
        Put(strip, meter, 0, 0, 900, 4);
        Put(strip, lamp, 28, 16, 10, 10); Put(strip, state, 46, 10, 640, 21); Put(strip, detail, 46, 31, 640, 20); Put(strip, undo, 640, 15, 80, 28); Put(strip, stop, 732, 14, 140, 32); Put(strip, letIn, 732, 14, 140, 32); Put(strip, keepOut, 680, 15, 40, 28);

        foreach (Panel p in new[] { hostPanel, joinPanel }) Put(this, p, 0, 331, 900, 286);
        foreach (Panel p in new[] { logPanel, pastPanel }) Put(this, p, 0, 106, 900, 511); // sin el paisaje: aquí hay cosas que leer

        // La casilla va lo primero: debajo de la lista no la encontraba nadie.
        Put(hostPanel, Heading("Añade a tus amigos"), 25, 18, 400, 26);
        Put(hostPanel, friend, 28, 50, 372, 38); Put(hostPanel, addFriend, 408, 50, 120, 38);
        Put(hostPanel, friendHint, 25, 93, 505, 20);
        Put(hostPanel, list, 28, 116, 500, 170); Put(hostPanel, empty, 25, 160, 500, 44);
        Put(hostPanel, Heading("Mándales el launcher"), 569, 18, 300, 26);
        Put(hostPanel, invite, 572, 50, 300, 38); Put(hostPanel, copy, 566, 94, 306, 28); Put(hostPanel, inviteText, 569, 98, 306, 40);
        Put(hostPanel, Heading("Este mundo"), 569, 158, 300, 26);
        Put(hostPanel, autoReset, 572, 190, 300, 26); Put(hostPanel, version, 566, 230, 150, 28); Put(hostPanel, newWorld, 726, 230, 146, 28);

        // Tres filas: qué es a la izquierda y qué se hace a la derecha.
        Put(joinPanel, Item("Dirección de tu amigo"), 26, 14, 300, 71);
        Put(joinPanel, address, 372, 31, 372, 38); Put(joinPanel, paste, 752, 31, 120, 38); Put(joinPanel, given, 606, 14, 203, 71); Put(joinPanel, changeAddress, 816, 35, 62, 30);
        Put(joinPanel, Item("Tu nombre en la partida"), 26, 86, 400, 71); Put(joinPanel, myName, 506, 86, 303, 71); Put(joinPanel, changeName, 816, 107, 62, 30); Put(joinPanel, setName, 632, 103, 240, 38);
        Put(joinPanel, backup, 28, 158, 844, 71);
        for (int i = 1; i < 3; i++) Put(joinPanel, new Panel { BackColor = Theme.Panel }, 28, 13 + i * 72, 844, 1);

        Put(logPanel, Heading("Registro del servidor"), 25, 18, 400, 26); Put(logPanel, space, 420, 17, 170, 28); Put(logPanel, copyLog, 692, 17, 60, 28); Put(logPanel, folder, 768, 17, 104, 28);
        Put(logPanel, findLog, 28, 54, 554, 34); Put(logPanel, follow, 684, 58, 188, 26);
        Put(logPanel, noLog, 28, 104, 600, 24); Put(logPanel, log, 28, 100, 844, 403);
        Put(pastPanel, Heading("Historial"), 25, 18, 200, 26); Put(pastPanel, record, 230, 18, 510, 26); Put(pastPanel, wipe, 762, 17, 110, 28);
        Put(pastPanel, findPast, 28, 54, 356, 34); Put(pastPanel, summary, 390, 54, 336, 34);
        Put(pastPanel, copyRun, 742, 54, 130, 34);
        Put(pastPanel, noPast, 28, 104, 600, 24); Put(pastPanel, past, 28, 100, 844, 406);

        Put(this, guide, 22, 619, 110, 28); Put(this, tips, 144, 619, 228, 28); Put(this, sodium, 386, 620, 148, 26); Put(this, fullbright, 544, 620, 128, 26); Put(this, number, 682, 619, 193, 28); Put(this, updateButton, 682, 618, 194, 30);
        Theme.Fit(this);
        past.ItemHeight = past.Height / 11;
        foreach (var b in new[] { copyLog, folder, wipe, undo, space }) b.End = true;
        foreach (var b in new[] { copyLog, folder, wipe, undo }) Hug(b);
        space.Left = copyLog.Left - space.Width - (folder.Left - copyLog.Right);
        log.Height -= log.Height % log.Font.Height; // sin media línea al final

        string emb = Invite.Read();
        if (emb != "" && emb != cfg.embedded) { cfg.embedded = cfg.address = emb; cfg.mode = "join"; cfg.Save(); }
        autoReset.Checked = server.Ahead = cfg.autoReset;
        autoReset.CheckedChanged += (s, e) => { cfg.autoReset = server.Ahead = autoReset.Checked; cfg.Save(); };
        sodium.Checked = Game.UseSodium = cfg.sodium;
        sodium.CheckedChanged += (s, e) => { cfg.sodium = Game.UseSodium = sodium.Checked; cfg.Save(); if (sodium.Checked) Game.RetrySodium(); };
        tip.SetToolTip(sodium, "Un mod que puede hacer que el juego vaya más fluido. Si te da problemas, apágalo. Solo afecta a este PC");
        fullbright.Checked = Game.UseFullbright = cfg.fullbright;
        fullbright.CheckedChanged += (s, e) => { cfg.fullbright = Game.UseFullbright = fullbright.Checked; cfg.Save(); };
        tip.SetToolTip(fullbright, "Ilumina las cuevas y la noche (desde la 26.1). En el juego se alterna con la tecla G. Solo afecta a este PC");
        address.Box.Text = cfg.address; address.Box.AccessibleName = "Dirección de tu amigo";
        hostTab.Checked = cfg.mode != "join"; joinTab.Checked = !hostTab.Checked;

        hostTab.CheckedChanged += (s, e) => { cfg.mode = hostTab.Checked ? "host" : "join"; cfg.Save(); note = ""; Refresh_(); };
        foreach (var t in new[] { homeTab, pastTab, logTab }) t.CheckedChanged += (s, e) =>
        {
            if (!((Segment)s).Checked) return;
            if (logTab.Checked) MeasureLost();
            Refresh_(); if (logTab.Checked && follow.Checked) { log.SelectionStart = log.TextLength; log.ScrollToCaret(); }
        };
        help.Click += (s, e) => OpenHelp();
        guide.Click += (s, e) => ShowGuide(false);
        tip.SetToolTip(homeTab, "Ctrl+1"); tip.SetToolTip(pastTab, "Ctrl+2"); tip.SetToolTip(logTab, "Ctrl+3"); tip.SetToolTip(help, "Abre la página del proyecto en el navegador");
        const string locked = "Se puede cambiar con el servidor parado y Minecraft cerrado.";
        Explain(locked, chip, hostTab, joinTab, version); Explain("Se puede cambiar con Minecraft cerrado.", changeAddress, address, paste, changeName, setName, sodium, fullbright);
        chip.Click += async (s, e) => await Guard(AskName);
        addFriend.Click += async (s, e) => await Guard(AddFriends);
        friend.Box.KeyDown += async (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; await Guard(AddFriends); friend.Box.Focus(); };
        friend.Box.TextChanged += (s, e) => Hint(ListHint, false);
        address.Box.KeyDown += async (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; await Guard(Play); };
        address.Box.TextChanged += (s, e) => { cfg.address = Tunnel.CleanAddress(address.Box.Text); };
        address.Box.Leave += (s, e) => { cfg.Save(); Refresh_(); };
        paste.Click += (s, e) =>
        {
            try { if (Clipboard.ContainsText()) { address.Box.Text = Tunnel.CleanAddress(Clipboard.GetText()); cfg.Save(); Refresh_(); } }
            catch (ExternalException) { Status("Otro programa está usando el portapapeles. Prueba otra vez."); }
        };
        changeAddress.Click += (s, e) => { editAddress = true; Refresh_(); address.Box.Focus(); address.Box.SelectAll(); };
        foreach (var b in new[] { changeName, setName }) b.Click += async (s, e) => await Guard(AskName);
        letIn.Click += (s, e) => { var k = party.Waiting.FirstOrDefault(); if (k != null) Answer(k, true); };
        keepOut.Click += (s, e) => { var k = party.Waiting.FirstOrDefault(); if (k != null) Answer(k, false); };
        copy.Click += (s, e) => { cfg.shared = Share(); cfg.Save(); Clip(Share(), "Dirección copiada."); };
        tip.SetToolTip(copy, "Para amigos que ya tienen el launcher");
        tip.SetToolTip(invite, "Un .zip con la dirección de tu partida ya puesta");
        tip.SetToolTip(backup, "Tu launcher guarda una copia del mundo, y la partida puede seguir en tu PC");
        invite.Click += async (s, e) => await Guard(MakeInvite);
        folder.Click += (s, e) => Process.Start("explorer.exe", Game.Quote(Paths.Dir()));
        findPast.Box.TextChanged += (s, e) => { Refresh_(); if (past.Items.Count > 0) past.TopIndex = 0; };
        past.SelectedIndexChanged += (s, e) => copyRun.Enabled = past.Details != "";
        copyRun.Click += (s, e) => CopyAttempt();
        findLog.Box.TextChanged += (s, e) => RenderLog();
        follow.CheckedChanged += (s, e) =>
        {
            pausedMessages = follow.Checked ? null : messages.ToArray();
            if (follow.Checked) RenderLog();
        };
        tip.SetToolTip(copyLog, "Copia solo los mensajes visibles");
        copyLog.Click += (s, e) => Clip(log.Text, "Registro copiado.");
        undo.Click += async (s, e) => await Guard(undoWork);
        space.Click += async (s, e) => await Guard(FreeSpace);
        tip.SetToolTip(space, "Borra los mundos perdidos. El historial se queda");
        wipe.Click += async (s, e) => await Guard(WipeAll);
        stop.Click += async (s, e) => { if (waitingFor != "") { asking.Cancel(); return; } await Guard(() => StopServer(AskHandover())); };
        newWorld.Click += async (s, e) => await Guard(NewWorld);
        version.Click += async (s, e) => await Guard(ChooseVersion);
        play.Click += async (s, e) => await Guard(Play);
        updateButton.Click += async (s, e) => await Guard(InstallUpdate);
        clock.Tick += (s, e) => { WatchDoor(); if (WindowState != FormWindowState.Minimized) Refresh_(); };
        Heads.Changed += () => { chip.Invalidate(); past.Invalidate(); foreach (Control r in list.Controls) r.Invalidate(); };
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
            if (!cfg.guide && cfg.offlineName == "") { ShowGuide(true); await Guard(AskName); play.Focus(); }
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

#if TEST
    protected override bool ShowWithoutActivation { get { return Environment.GetEnvironmentVariable("HCL_HIDDEN") == "1"; } }
#endif

    /// Teclas de toda la ventana.
    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        var search = pastTab.Checked ? findPast.Box : logTab.Checked ? findLog.Box : null;
        if (search != null && k == (Keys.Control | Keys.F)) { search.Focus(); search.SelectAll(); }
        else if (search != null && k == Keys.Escape && search.TextLength > 0) search.Clear();
        else if (past.Focused && k == (Keys.Control | Keys.C)) CopyAttempt();
        else if (k == Keys.F1) OpenHelp();
        else if (k == (Keys.Control | Keys.D1) || k == (Keys.Control | Keys.NumPad1) || (k == Keys.Escape && !homeTab.Checked)) homeTab.Checked = true;
        else if (k == (Keys.Control | Keys.D2) || k == (Keys.Control | Keys.NumPad2)) pastTab.Checked = true;
        else if (k == (Keys.Control | Keys.D3) || k == (Keys.Control | Keys.NumPad3)) logTab.Checked = true;
        else return base.ProcessCmdKey(ref m, k);
        return true;
    }

    /// La ayuda es el README del repositorio.
    public static void OpenHelp()
    {
        const string url = "https://github.com/" + Updater.Repo + "#readme";
        try { Process.Start(url); }
        catch (Win32Exception) { Dialog.Tell(ActiveForm, "No se ha podido abrir el navegador", "La ayuda está en " + url); }
    }

    /// Los primeros pasos. La primera vez, además, deja elegida la pestaña de lo que se va a hacer.
    void ShowGuide(bool first)
    {
        using (var d = new GuideDialog(hostTab.Checked, cfg.embedded != "" && cfg.address == cfg.embedded, cfg.offlineName, first))
        {
            bool yes = d.ShowDialog(this) == DialogResult.OK;
            if (!first) return;
            if (yes) { homeTab.Checked = true; (d.Host ? hostTab : joinTab).Checked = true; }
            cfg.guide = true; cfg.Save();
        }
    }

    /// Dice por qué está apagado un control al pasar por encima. Windows no avisa a los que lo están, así que lo mira quien los contiene.
    void Explain(string why, params Control[] all)
    {
        foreach (Control one in all)
        {
            Control c = one; bool shown = false;
            c.Parent.MouseMove += (s, e) =>
            {
                bool on = !c.Enabled && c.Visible && !busy && c.Bounds.Contains(e.Location);
                if (on == shown) return;
                shown = on; if (on) tip.Show(why, c.Parent, c.Left, c.Bottom + 4, 6000); else tip.Hide(c.Parent);
            };
            c.Parent.MouseLeave += (s, e) => { if (shown) { shown = false; tip.Hide(c.Parent); } };
        }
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
    /// Lo mismo, pero con un botón para volver atrás mientras siga a la vista.
    void Done(string s, Func<Task> back) { note = undoNote = s; undoWork = back; }
    string undoNote; Func<Task> undoWork;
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
        var door = !busy && party.Hosting && run ? party.Waiting : null; bool knock = door != null && door.Count > 0;
        if (waitingFor != "") { a = "Esperando a que " + waitingFor + " te deje entrar"; b = "Le ha salido un aviso con tu nombre: " + cfg.offlineName + "."; c = Theme.Amber; }
        else if (knock) { a = door[0].Name + " quiere entrar"; b = door.Count == 1 ? "Si le dejas, queda en tu lista de amigos." : "Y " + (door.Count - 1) + " más esperando."; c = Theme.Amber; }
        else if (busy)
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
            else if (!host && b == "" && cfg.partyAddress != cfg.address) b = "La primera vez, tu amigo tiene que dejarte entrar: le saldrá un aviso.";
        }
        bool back = !busy && !knock && undoWork != null && note != "" && note == undoNote && b.EndsWith(note);
        letIn.Visible = keepOut.Visible = knock; stop.Visible = (run && !knock) || waitingFor != ""; stop.Enabled = !busy || waitingFor != "";
        string end = waitingFor != "" ? "Cancelar" : "Parar servidor"; if (stop.Text != end) stop.Text = end;
        undo.Visible = back; state.Width = detail.Width = (knock ? keepOut.Left : back ? undo.Left : stop.Left) - detail.Left - strip.Height / 6;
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
        updateButton.Visible = update != null; number.Visible = update == null; updateButton.Enabled = !locked;
        if (update != null) updateButton.Text = "Actualizar a la " + update.Version;
        var runs = History(host);
        if (pastTab.Checked)
        {
            if (runs != null) past.Fill(runs, host ? ServerHost.PastWorlds : 0, findPast.Box.Text.Trim());
            past.Visible = runs != null && past.Items.Count > 0;
            noPast.Visible = runs == null || past.Items.Count == 0;
            noPast.Text = runs == null ? "Todavía no hay intentos. Aparecerán aquí en cuanto juguéis." : "Ningún intento coincide con la búsqueda.";
            copyRun.Enabled = runs != null && past.Details != "";
            summary.Text = runs == null ? "" : findPast.Box.Text.Trim() != "" ? "Resultados: " + past.Items.Count :
                "Intentos: " + runs.all.Count + "   ·   Victorias: " + runs.all.Count(r => r.won) + "   ·   " + Runs.Span(runs.all.Sum(r => r.played));
        }
        record.Show(runs != null && runs.all.Count > 1 ? runs.Best() : null);
        UpdateLogVisibility();
        bool home = homeTab.Checked, mine = runs != null && host && !Paths.Borrowed;
        wipe.Visible = mine; wipe.Enabled = !busy; record.Width = (mine ? wipe.Left - strip.Height * 22 / 58 : past.Right) - record.Left;
        strip.Top = home ? scene.Bottom : nav.Bottom; scene.Visible = home;
        hostPanel.Visible = host && home; joinPanel.Visible = !host && home; pastPanel.Visible = pastTab.Checked; logPanel.Visible = logTab.Checked;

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
        sodium.Enabled = fullbright.Enabled = !busy && !playing;
        version.Text = cfg.version == "" ? "Versión: la última" : "Versión: " + cfg.version; version.Enabled = !locked;
        // El mundo de un amigo no es de este PC: ni se cambia por otro ni se le tocan las reglas.
        newWorld.Enabled = !busy; newWorld.Visible = !Paths.Borrowed; newWorld.Text = ServerHost.HasWorld ? "Empezar otro mundo" : "Reglas";

        bool ready = !editAddress && cfg.embedded != "" && cfg.address == cfg.embedded;
        address.Visible = paste.Visible = !ready; changeAddress.Visible = given.Visible = ready;
        address.Enabled = paste.Enabled = changeAddress.Enabled = !busy && !playing;
        SetText(myName, me); myName.Visible = changeName.Visible = me != ""; setName.Visible = me == ""; changeName.Enabled = setName.Enabled = !locked;
        backup.Enabled = !locked && Party.EnoughMemory;
        backup.Text = Party.EnoughMemory ? "Seguir jugando si se cae el host" : "Seguir jugando si se cae el host (a este PC le falta memoria)";
        Describe();
    }
    string shownNames;
    /// Deja un botón de solo texto justo del ancho de lo que pone, sin mover su borde derecho.
    void Hug(BlockButton b) { int w = TextRenderer.MeasureText(b.Text, b.Font, Size.Empty, TextFormatFlags.NoPadding).Width + strip.Height * 12 / 58; b.SetBounds(b.Right - w + strip.Height * 6 / 58, b.Top, w, b.Height); }
    /// La línea de debajo de la casilla: para qué sirve la lista o qué ha fallado.
    void Hint(string t, bool wrong) { friendHint.ForeColor = wrong ? Theme.RedText : Theme.Dim; SetText(friendHint, t); }
    static void SetText(Label l, string t) { if (l.Text != t) l.Text = t; }

    void CopyAttempt()
    {
        if (past.Details != "") Clip(past.Details, "Intento copiado.");
    }

    void ClearLog()
    {
        messages.Clear(); messageLength = 0; log.Clear(); findLog.Box.Clear(); follow.Checked = true;
    }

    void RenderLog()
    {
        string query = findLog.Box.Text.Trim();
        var source = pausedMessages == null ? messages.AsEnumerable() : pausedMessages;
        log.Text = string.Concat(source.Where(m => query == "" || RunList.Matches(m, query)));
        if (follow.Checked) { log.SelectionStart = log.TextLength; log.ScrollToCaret(); }
        UpdateLogVisibility();
    }

    void UpdateLogVisibility()
    {
        log.Visible = copyLog.Visible = log.TextLength > 0;
        space.Visible = lostSize >= 50 << 20 && !Paths.Borrowed; space.Enabled = !busy;
        if (space.Visible) space.Text = "Liberar " + Disk.Text(lostSize);
        noLog.Visible = log.TextLength == 0;
        noLog.Text = pausedMessages != null && pausedMessages.Length == 0 ? "Registro en pausa. Activa «Seguir en directo» para ver los mensajes nuevos." :
            messages.Count == 0 ? "Aquí sale lo que dice el servidor cuando alojas la partida." : "Ningún mensaje coincide con la búsqueda.";
    }

    void AddLog(string line)
    {
#if TEST
        File.AppendAllText(Path.Combine(Paths.Dir(), "launcher.log"), DateTime.Now.ToString("HH:mm:ss ") + line + "\n");
#endif
        line = Regex.Replace(line, @"^\[[\d:]+\] \[[^\]]*\]: ", "");
        line += "\r\n";
        messages.Enqueue(line); messageLength += line.Length;
        bool trim = messageLength > 60000;
        if (trim) while (messageLength > 45000 && messages.Count > 1) messageLength -= messages.Dequeue().Length;
        if (!follow.Checked) return;
        if (trim) RenderLog();
        else if (findLog.Box.TextLength == 0 || RunList.Matches(line, findLog.Box.Text.Trim())) log.AppendText(line);
    }

    async Task Guard(Func<Task> work)
    {
        if (busy) return;
        busy = true; note = ""; Refresh_(); meter.Value = -1;
        try { await work(); }
        catch (Exception e)
        {
            note = "";
            if (!Faults.Expected(e)) Faults.Note("ventana", e);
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
        if (bad != null) { friend.Bad = true; Hint("«" + bad + "» no vale: de 3 a 16 letras, números o guiones bajos.", true); return; }
        var fresh = typed.Where(n => !now.Contains(n, StringComparer.OrdinalIgnoreCase) && !n.Equals(cfg.offlineName, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        friend.Box.Text = "";
        if (fresh.Count == 0) { Hint(typed.Length == 1 ? typed[0] + " ya está en la lista." : "Ya estaban todos en la lista.", true); return; }
        Allow = string.Join(", ", now.Concat(fresh));
        await WriteAllowed();
        foreach (string n in fresh) party.Pardon(n);
        Done(fresh.Count == 1 ? fresh[0] + " ya puede entrar con ese nombre." : fresh.Count + " amigos añadidos.");
    }

    async Task RemoveFriend(string name)
    {
        if (server.Online.Contains(name, StringComparer.OrdinalIgnoreCase) && !Dialog.Ask(this, "¿Quitar a " + name + "?", "Está jugando y saldrá de la partida.", "Quitar", "Cancelar", true)) return;
        string before = Allow;
        Allow = string.Join(", ", Friends().Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase)));
        await WriteAllowed();
        party.Forget(name); party.Refuse(name); // que no vuelva a pedirlo solo
        Done(name + " ya no puede entrar.", async () => { party.Pardon(name); Allow = before; await WriteAllowed(); Done(name + " puede entrar otra vez."); });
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
