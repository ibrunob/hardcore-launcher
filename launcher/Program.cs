using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Hardcore Launcher")]
[assembly: AssemblyProduct("Hardcore Launcher")]
[assembly: AssemblyVersion("1.2.0.0")]

static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    [STAThread]
    static void Main(string[] args)
    {
        bool first = true;
#if !TEST
        var mutex = new Mutex(true, "HardcoreLauncher-single", out first);
        // Recién actualizado: la versión anterior todavía se está cerrando.
        if (!first && Array.IndexOf(args, Updater.After) >= 0) try { first = mutex.WaitOne(30000); } catch (AbandonedMutexException) { first = true; }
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
