#if TEST
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

/// Solo en las compilaciones de prueba: maneja el launcher sin ratón y saca capturas.
partial class MainForm
{
    async void TestHook()
    {
        string shot = Environment.GetEnvironmentVariable("HCL_SHOT");
        if (shot != null)
        {
            string what = Environment.GetEnvironmentVariable("HCL_VIEW") ?? "";
            if (what == "name") { new NameDialog("") { StartPosition = FormStartPosition.CenterScreen }.Show(); await Task.Delay(400); Snap(shot, Application.OpenForms[1]); closing = true; Environment.Exit(0); }
            if (what == "busy") { busy = true; Progress("Descargando Minecraft 26.4.1…", 0.43); }
            if (what == "past") pastTab.Checked = true;
            if (what == "log") { logTab.Checked = true; AddLog("Prueba joined the game"); AddLog("Prueba was slain by Zombie"); }
            if (what == "ask") { UI(() => Dialog.Ask(this, "¿Empezar otro mundo?", "El mundo actual no se borra: se guarda en la carpeta «mundos_anteriores».", "Empezar otro", "Seguir en este", true)); await Task.Delay(600); Snap(shot, Application.OpenForms.OfType<Dialog>().First()); Environment.Exit(0); }
            if (what == "tell") { UI(() => Dialog.Tell(this, "El servidor de tu amigo no responde.", "Comprueba que lo tiene encendido y que la dirección es la que te ha pasado.")); await Task.Delay(600); Snap(shot, Application.OpenForms.OfType<Dialog>().First()); Environment.Exit(0); }
            if (what == "error") Hint("«a b» no vale: de 3 a 16 letras, números o guiones bajos.", true);
            await Task.Delay(1500); Refresh_(); await Task.Delay(200);
            Snap(shot); Close(); return;
        }
        if (Environment.GetEnvironmentVariable("HCL_AUTOPLAY") != "1") return;
        Task.Run(() => { for (string f = Path.Combine(Paths.Dir(), "cmd.txt"); ; Thread.Sleep(300)) try { if (File.Exists(f)) { string c = File.ReadAllText(f).Trim(); File.Delete(f); if (c.StartsWith("@")) UI(() => Drive(c.Substring(1).Split(new[] { ' ' }, 2))); else server.Command(c); } } catch { } });
        await Guard(Play);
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
        if (c[0] == "letin") letIn.PerformClick();
        if (c[0] == "keepout") keepOut.PerformClick();
        if (c[0] == "undo") undo.PerformClick();
        if (c[0] == "stop") stop.PerformClick();
        if (c[0] == "close") Close();
        if (c[0] == "play") play.PerformClick();
        if (c[0] == "cut") Tunnel.SetCut(true);
        if (c[0] == "uncut") Tunnel.SetCut(false);
        if (c[0] == "host") hostTab.Checked = true;
        if (c[0] == "log") logTab.Checked = true;
        if (c[0] == "past") pastTab.Checked = true;
        if (c[0] == "home") homeTab.Checked = true;
        if (c[0] == "space") space.PerformClick();
        if (c[0] == "no" && d != null) d.Controls.OfType<BlockButton>().First(x => x.DialogResult != DialogResult.OK).PerformClick();
        if (c[0] == "free") Native.Pretend = ulong.Parse(c[1]); // «@free megas»: la memoria libre que parece haber; 0 es la de verdad
        if (c[0] == "seed") { var r = server.Runs.next.Clone(); r.seed = c[1]; server.Runs.next = r; server.SaveRuns(); }
        if (c[0] == "killgame") try { client.Kill(); } catch { }
        if (c[0] == "snap") { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Refresh_(); Snap(c[1], d ?? (Form)this); }
    }
    void Snap(string f, Form w = null) { w = w ?? this; using (var b = new Bitmap(w.Width, w.Height)) { w.DrawToBitmap(b, new Rectangle(0, 0, w.Width, w.Height)); b.Save(f); } }
}
#endif
