using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace GlassIsland
{
    /// <summary>Lock, sleep, restart, shut down. Restart and shut down never force: an app with unsaved work can still hold them up, as from the Start menu.</summary>
    static class Power
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
        [DllImport("powrprof.dll", SetLastError = true)] static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint a, out IntPtr t);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupPrivilegeValue(string s, string n, out long luid);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TP { public int Count; public long Luid; public int Attr; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr t, bool off, ref TP n, int len, IntPtr prev, IntPtr ret);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        /// <summary>Tests set this, and then nothing is ever carried out.</summary>
        public static Action<string> Probe;

        public static void Run(string what)
        {
            if (Probe != null) { Probe(what); return; }
            Log.Write("power: " + what);
            try
            {
                switch (what)
                {
                    case "lock": if (!LockWorkStation()) Log.Write("lock failed " + Marshal.GetLastWin32Error()); break;
                    case "sleep": Sleep(); break;
                    case "restart": Shutdown("/r /t 0"); break;
                    case "off": Shutdown("/s /hybrid /t 0"); break;
                }
            }
            catch (Exception e) { Log.Write("power: " + e.Message); }
        }
        static void Shutdown(string a) { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), a) { UseShellExecute = false, CreateNoWindow = true }); }
        static void Sleep()
        {
            Privilege(); if (SetSuspendState(false, false, false)) return;
            // Modern Standby machines may refuse the classic call; for them turning the screen off is what starts sleep.
            Log.Write("sleep: classic call refused (" + Marshal.GetLastWin32Error() + "), screen off instead"); LockWorkStation();
            PostMessage(FindWindow("Shell_TrayWnd", null), 0x112, new IntPtr(0xF170), new IntPtr(2));
        }
        static void Privilege()
        {
            IntPtr t; if (!OpenProcessToken(GetCurrentProcess(), 0x28, out t)) return;
            try { var p = new TP { Count = 1, Attr = 2 }; if (LookupPrivilegeValue(null, "SeShutdownPrivilege", out p.Luid)) AdjustTokenPrivileges(t, false, ref p, 0, IntPtr.Zero, IntPtr.Zero); } finally { CloseHandle(t); }
        }
    }
}
