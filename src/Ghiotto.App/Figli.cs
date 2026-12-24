using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Ghiotto.App;

/// <summary>
/// I motori voce (python) muoiono SEMPRE insieme a Ghiotto: un "job" di Windows li chiude anche se Ghiotto
/// si chiude male (crash, Gestione attivita', aggiornamento). All'avvio chiude quelli rimasti da prima.
/// </summary>
static class Figli
{
    static readonly IntPtr job = Crea();

    static IntPtr Crea()
    {
        try
        {
            var h = CreateJobObject(IntPtr.Zero, null);
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = 0x2000;   // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            int n = Marshal.SizeOf(info);
            var p = Marshal.AllocHGlobal(n);
            Marshal.StructureToPtr(info, p, false);
            SetInformationJobObject(h, 9, p, (uint)n);       // JobObjectExtendedLimitInformation
            Marshal.FreeHGlobal(p);
            return h;
        }
        catch (Exception e) { Percorsi.Scrivi("job motori voce: " + e.Message); return IntPtr.Zero; }
    }

    public static void Aggiungi(Process p)
    {
        try { if (job != IntPtr.Zero && !AssignProcessToJobObject(job, p.Handle)) Percorsi.Scrivi("job: aggancio fallito " + Marshal.GetLastWin32Error()); }
        catch (Exception e) { Percorsi.Scrivi("job: " + e.Message); }
    }

    /// <summary>Chiude i python di Ghiotto rimasti accesi da una sessione precedente.</summary>
    public static void ChiudiRimasti()
    {
        var cartella = Path.GetFullPath(Percorsi.Voce).TrimEnd('\\') + "\\";
        foreach (var p in Process.GetProcessesByName("python").Concat(Process.GetProcessesByName("pythonw")))
        {
            try
            {
                var exe = p.MainModule?.FileName;
                if (exe != null && exe.StartsWith(cartella, StringComparison.OrdinalIgnoreCase))
                {
                    p.Kill(true);
                    Percorsi.Scrivi($"chiuso motore voce rimasto acceso (pid {p.Id})");
                }
            }
            catch { }
            finally { p.Dispose(); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct IO_COUNTERS { public ulong a, b, c, d, e, f; }
    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int cls, IntPtr info, uint len);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);
}
