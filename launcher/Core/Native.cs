using System;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;

/// Lo que .NET no trae para que un cierre brusco del launcher no deje nada a medias.
static class Native
{
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr h, uint mask, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int type, ref Limits info, int size);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION en 64 bits; solo interesa LimitFlags.
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    struct Limits { [FieldOffset(16)] public uint Flags; }

    static readonly IntPtr job = NewJob();
    static IntPtr NewJob()
    {
        IntPtr j = CreateJobObject(IntPtr.Zero, null);
        var l = new Limits { Flags = 0x2000 }; // KILL_ON_JOB_CLOSE
        SetInformationJobObject(j, 9, ref l, Marshal.SizeOf(l));
        return j;
    }

    [StructLayout(LayoutKind.Sequential)] struct Memory { public uint Size, Load; public ulong Total, Free, TotalPage, FreePage, TotalVirtual, FreeVirtual, Extended; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
    /// La memoria que Windows puede dar todavía, en bytes: con mucho abierto se acaba lo que puede prometer antes que la libre, y Java se cae.
    public static ulong FreeMemory { get { var m = new Memory(); m.Size = (uint)Marshal.SizeOf(m); return GlobalMemoryStatusEx(ref m) ? Math.Min(m.Free, m.FreePage) : ulong.MaxValue; } }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool CreateHardLink(string link, string file, IntPtr security);
    /// El mismo archivo con otro nombre, sin ocupar más. False si el disco no lo admite.
    public static bool HardLink(string file, string link) { return CreateHardLink(link, file, IntPtr.Zero); }

    /// Windows cierra ese proceso en cuanto desaparezca el launcher, sea como sea.
    public static void DieWithMe(Process p) { try { AssignProcessToJobObject(job, p.Handle); } catch (InvalidOperationException) { } }

    [StructLayout(LayoutKind.Sequential)] struct FlashInfo { public int Size; public IntPtr Window; public uint Flags, Count, Rate; }
    [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FlashInfo f);
    /// El botón de la barra de tareas parpadea hasta que se abra la ventana.
    public static void Flash(IntPtr window) { var f = new FlashInfo { Window = window, Flags = 2 | 12 }; f.Size = Marshal.SizeOf(f); FlashWindowEx(ref f); }

    /// Sin esto, los programas que abre el launcher heredan la conexión y mantienen ocupado el puerto.
    public static void Private(Socket s) { SetHandleInformation(s.Handle, 1, 0); }
}
