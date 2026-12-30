using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

/// <summary>
/// The first thing that runs at sign-in. It uses nothing but mscorlib, so it is ready long before the WPF app is, above all on
/// battery after a cold start. It hides the taskbar, starts GlassIsland.exe, then stays as its guard: if the app goes away for
/// any reason, the taskbar comes back.
/// </summary>
static class Starter
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cb; public IntPtr hWnd; public uint msg, edge; public RECT rc; public IntPtr lParam; }
    [StructLayout(LayoutKind.Sequential)]
    struct STARTUPINFO
    {
        public int cb; public IntPtr r1, desktop, title; public int x, y, cx, cy, ccx, ccy, fill, flags; public short show, r2; public IntPtr r3, i, o, e;
    }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr process, thread; public int pid, tid; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int code);

    [StructLayout(LayoutKind.Sequential)] struct THROTTLE { public int version, control, state; }
    [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr h, int c, ref THROTTLE t, int n);
    /// <summary>On battery Windows slows down programs that have no window yet. Not these two, for the few seconds of signing in.</summary>
    static void FullSpeed(IntPtr process) { try { var t = new THROTTLE { version = 1, control = 1, state = 0 }; SetProcessInformation(process, 4, ref t, 12); } catch (EntryPointNotFoundException) { } }

    const int AlreadyRunning = 7;
    static string dir; static volatile bool gone;

    static double SinceLaunch() { long c, x, k, u; GetProcessTimes(GetCurrentProcess(), out c, out x, out k, out u); return (DateTime.UtcNow.ToFileTimeUtc() - c) / 1e4; }
    static void Log(string s) { try { File.AppendAllText(dir + "log.txt", DateTime.Now.ToString("s") + "  " + s + "\r\n"); } catch (IOException) { } }

    static bool Each(int cmd)
    {
        // cmd 0 hides what is visible, 5 shows everything; true if anything was touched
        bool any = false; IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
        if (h != IntPtr.Zero && (cmd != 0 || IsWindowVisible(h))) { ShowWindow(h, cmd); any = true; }
        IntPtr s = IntPtr.Zero;
        while ((s = FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) if (cmd != 0 || IsWindowVisible(s)) { ShowWindow(s, cmd); any = true; }
        return any;
    }

    static int Main(string[] a)
    {
        dir = AppDomain.CurrentDomain.BaseDirectory;
        if (a.Length == 2 && a[0] == "--probe") { FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null); File.WriteAllText(a[1], ((int)SinceLaunch()).ToString()); return 0; }
        Mutex m; if (Mutex.TryOpenExisting("GlassIsland.Single", out m)) return 0;
        bool hide; try { hide = File.ReadAllText(dir + "settings.ini").Contains("HideTaskbar=1"); } catch (IOException) { hide = false; }
        if (!hide) { Launch(); return 0; }

        int first = Each(0) ? 1 : 0; double ready = SinceLaunch(); FullSpeed(GetCurrentProcess());
        // Starting a program can take a while on a cold disk, so that happens beside the hiding.
        var t = new Thread(Guard); t.Start();
        int from = Environment.TickCount, seen = -1, hid = first;
        while (!gone && Environment.TickCount - from < 90000 && (seen < 0 || Environment.TickCount - from - seen < 15000))
        {
            if (seen < 0 && FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null) != IntPtr.Zero) seen = Environment.TickCount - from;
            if (Each(0)) hid++;
            Thread.Sleep(8);
        }
        if (!gone) Log("starter: ready " + (int)ready + " ms after launch, taskbar found " + seen + " ms later, hidden " + hid + " times");
        t.Join(); return 0;
    }

    static IntPtr Launch()
    {
        var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(typeof(STARTUPINFO)); PROCESS_INFORMATION pi; var exe = dir + "GlassIsland.exe";
        return CreateProcess(exe, new StringBuilder("\"" + exe + "\" --started"), IntPtr.Zero, IntPtr.Zero, false, 0x8000, IntPtr.Zero, dir, ref si, out pi) ? Boost(pi.process) : IntPtr.Zero;
    }

    static IntPtr Boost(IntPtr p) { FullSpeed(p); return p; }      // above normal until GlassIsland has its windows up, then it steps back itself

    /// <summary>Crashes end with a system error code. Quitting (0), Task Manager (1) and Stop-Process (-1) are someone's decision and are respected.</summary>
    static bool Crashed(int code) { return code < -1; }
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    static void Guard()
    {
        int code = -1, falls = 0, since = Environment.TickCount;
        while (true)
        {
            var p = Launch(); if (p == IntPtr.Zero) { Log("starter: could not start GlassIsland.exe"); break; }
            WaitForSingleObject(p, 0xFFFFFFFF); GetExitCodeProcess(p, out code); CloseHandle(p);
            if (!Crashed(code) || GetSystemMetrics(0x2000) != 0) break;
            // Three falls within ten minutes mean something is really wrong: give Windows its taskbar back and stop trying.
            if (Environment.TickCount - since > 600000) { falls = 0; since = Environment.TickCount; }
            bool again = ++falls < 3; Log("starter: GlassIsland crashed (0x" + code.ToString("X8") + "), " + (again ? "starting it again" : "giving up")); if (!again) break;
            Thread.Sleep(400);
        }
        gone = true;
        if (code == AlreadyRunning) return;                        // another copy is in charge and has its own guard
        if (GetSystemMetrics(0x2000) != 0) Thread.Sleep(20000);    // shutting down or signing out: leave it hidden, unless that was cancelled
        Each(5);
        var f = dir + "taskbar.state"; if (!File.Exists(f)) return;
        long st; long.TryParse(File.ReadAllText(f), out st);
        var d = new APPBARDATA(); d.cb = Marshal.SizeOf(typeof(APPBARDATA)); d.hWnd = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null); d.lParam = new IntPtr(st);
        SHAppBarMessage(0xA, ref d); File.Delete(f);
    }
}
