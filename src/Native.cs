using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace GlassIsland
{
    /// <summary>Win32 calls. No injection, no elevation; the only hook is the one for Alt+Tab in Switcher.cs.</summary>
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cb; public IntPtr hWnd; public uint msg, edge; public RECT rc; public IntPtr lParam; }
        [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmt; public int pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte sc, uint f, UIntPtr x);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool b, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT p);
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore s);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, out IShellItemImageFactory f);

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint c);
            [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
            [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
        }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE s, int flags, out IntPtr hbm); }

        const int GWL_EXSTYLE = -20;
        const long WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_APPWINDOW = 0x40000;

        /// <summary>Overlay windows never take keyboard focus and stay out of Alt+Tab.</summary>
        public static void MakeOverlay(IntPtr h)
        {
            SetLong(h, GWL_EXSTYLE, new IntPtr(GetLong(h, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
        }
        public static void KeepOnTop(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10); }

        public static string ClassOf(IntPtr h) { var s = new StringBuilder(128); GetClassName(h, s, 128); return s.ToString(); }
        public static string TitleOf(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }

        public static string ExeOf(uint pid)
        {
            var p = OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return null;
            try { var s = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : null; }
            finally { CloseHandle(p); }
        }

        static string AumidOf(IntPtr h)
        {
            var iid = typeof(IPropertyStore).GUID; IPropertyStore st;
            if (SHGetPropertyStoreForWindow(h, ref iid, out st) != 0 || st == null) return null;
            try
            {
                var k = new PROPERTYKEY { fmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                PROPVARIANT v;
                if (st.GetValue(ref k, out v) != 0) return null;
                var r = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null;
                PropVariantClear(ref v);
                return r;
            }
            finally { Marshal.ReleaseComObject(st); }
        }

        /// <summary>On screen for real, not just an existing window that Windows keeps cloaked.</summary>
        public static bool Showing(IntPtr h) { int c; return IsWindowVisible(h) && !(DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0); }

        public class AppWin { public IntPtr H; public string Title, Exe, Aumid, Key; }

        /// <summary>Windows that Alt+Tab would show, most recently used first.</summary>
        public static List<AppWin> AppWindows()
        {
            if (Demo.On) return new List<AppWin>(Demo.Windows);
            var list = new List<AppWin>(); var me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h)) return true;
                long ex = GetLong(h, GWL_EXSTYLE).ToInt64();
                if ((ex & WS_EX_TOOLWINDOW) != 0 || (ex & WS_EX_NOACTIVATE) != 0) return true;
                if (GetWindow(h, 4) != IntPtr.Zero && (ex & WS_EX_APPWINDOW) == 0) return true;
                int cloaked; if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                var title = TitleOf(h); if (title.Length == 0) return true;
                var cls = ClassOf(h); if (cls == "Progman" || cls == "WorkerW") return true;
                uint pid; GetWindowThreadProcessId(h, out pid); if (pid == me) return true;
                var exe = ExeOf(pid); if (exe == null) return true;
                var w = new AppWin { H = h, Title = title, Exe = exe };
                if (cls == "ApplicationFrameWindow") w.Aumid = AumidOf(h);
                w.Key = (w.Aumid ?? exe).ToLowerInvariant();
                list.Add(w);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static void Activate(IntPtr h)
        {
            if (IsIconic(h)) ShowWindowAsync(h, 9);
            // Swipes arrive as raw input, which does not count as "our" input. An empty mouse event lifts the foreground lock.
            mouse_event(1, 0, 0, 0, UIntPtr.Zero);
            if (!SetForegroundWindow(h)) Log.Write("activate refused");
        }
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetRect(IntPtr h, int a, out RECT r, int n);
        /// <summary>Small picture of a window, also if others cover it. Null if it is minimized, hangs or shows nothing. Never written to disk.</summary>
        public static BitmapSource Snapshot(IntPtr h, int maxW, int maxH)
        {
            RECT r, v; if (IsIconic(h) || !IsWindowVisible(h) || IsHungAppWindow(h) || !GetWindowRect(h, out r)) return null; if (DwmGetRect(h, 9, out v, 16) != 0) v = r;
            // A maximized window reaches a few pixels past the screen; that rim is not part of the picture.
            if (IsZoomed(h)) { var s = System.Windows.Forms.Screen.FromHandle(h).Bounds; v.L = Math.Max(v.L, s.Left); v.T = Math.Max(v.T, s.Top); v.R = Math.Min(v.R, s.Right); v.B = Math.Min(v.B, s.Bottom); }
            int w = r.R - r.L, hh = r.B - r.T, vw = v.R - v.L, vh = v.B - v.T; if (vw < 40 || vh < 40 || (long)w * hh > 40000000) return null;
            try
            {
                using (var full = new System.Drawing.Bitmap(w, hh, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var g = System.Drawing.Graphics.FromImage(full)) { var dc = g.GetHdc(); bool ok; try { ok = PrintWindow(h, dc, 2); } finally { g.ReleaseHdc(dc); } if (!ok) return null; }
                    bool any = false; for (int i = 0; i < 144 && !any; i++) any = (full.GetPixel(v.L - r.L + vw * (i % 12 * 2 + 1) / 24, v.T - r.T + vh * (i / 12 * 2 + 1) / 24).ToArgb() & 0xFFFFFF) != 0; if (!any) return null;
                    double k = Math.Min(1, Math.Min((double)maxW / vw, (double)maxH / vh)); int sw = Math.Max(1, (int)(vw * k)), sh = Math.Max(1, (int)(vh * k));
                    using (var small = new System.Drawing.Bitmap(sw, sh, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(small)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half; g.DrawImage(full, new System.Drawing.Rectangle(0, 0, sw, sh), v.L - r.L, v.T - r.T, vw, vh, System.Drawing.GraphicsUnit.Pixel); }
                        var d = small.LockBits(new System.Drawing.Rectangle(0, 0, sw, sh), System.Drawing.Imaging.ImageLockMode.ReadOnly, small.PixelFormat);
                        try { var b = BitmapSource.Create(sw, sh, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, d.Scan0, d.Stride * sh, d.Stride); b.Freeze(); return b; } finally { small.UnlockBits(d); }
                    }
                }
            }
            catch (Exception e) { Log.Write("snapshot: " + e.Message); return null; }
        }
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref int n, StringBuilder s);
        static string AumidOf(uint pid)
        {
            var p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
            try { int n = 256; var s = new StringBuilder(n); return GetApplicationUserModelId(p, ref n, s) == 0 ? s.ToString() : null; } finally { CloseHandle(p); }
        }
        /// <summary>The program an app in the Start menu points to; null for packaged apps.</summary>
        static string TargetOf(string aumid)
        {
            try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic i = sh.NameSpace("shell:AppsFolder").ParseName(aumid); return i == null ? null : i.ExtendedProperty("System.Link.TargetParsingPath") as string; }
            catch (Exception e) { Log.Write("target: " + e.Message); return null; }
        }
        /// <summary>The window of the app that sent a notification, most recently used first; null if it has none.</summary>
        public static AppWin WindowOf(string aumid)
        {
            var all = AppWindows(); Predicate<string> same = s => string.Equals(s, aumid, StringComparison.OrdinalIgnoreCase);
            var w = all.Find(x => { uint pid; GetWindowThreadProcessId(x.H, out pid); return same(x.Aumid) || same(AumidOf(x.H)) || same(AumidOf(pid)); }); if (w != null) return w;
            var t = TargetOf(aumid); if (string.IsNullOrEmpty(t)) return null; var name = Path.GetFileName(t);
            return all.Find(x => string.Equals(Path.GetFileName(x.Exe), name, StringComparison.OrdinalIgnoreCase));
        }
        /// <summary>Brings the app forward, or starts it. A program that only sits in the tray shows its window when it is started again.</summary>
        public static string OpenApp(string aumid)
        {
            var w = WindowOf(aumid); if (w != null) { Activate(w.H); return "window"; }
            mouse_event(1, 0, 0, 0, UIntPtr.Zero); AllowSetForegroundWindow(-1);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shell:AppsFolder\\" + aumid) { UseShellExecute = true }); return "started";
        }
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        public static void CloseWindow(IntPtr h) { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
        /// <summary>Closes a window from outside. If it stays open it is probably asking to save, so it is brought forward.</summary>
        public static async void CloseAndCheck(IntPtr h)
        {
            CloseWindow(h); await System.Threading.Tasks.Task.Delay(900);
            if (AppWindows().Exists(w => w.H == h)) Activate(h);
        }
        static List<System.Diagnostics.Process> Running(string exe)
        {
            var r = new List<System.Diagnostics.Process>(); int me = System.Diagnostics.Process.GetCurrentProcess().SessionId;
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                if (p.SessionId == me && string.Equals(ExeOf((uint)p.Id), exe, StringComparison.OrdinalIgnoreCase)) r.Add(p);
            return r;
        }
        /// <summary>Quits one app and nothing else: closes its windows first, then ends what stays behind in the background. Left alone if a window remains, since it may be asking to save.</summary>
        public static async System.Threading.Tasks.Task<bool> QuitApp(string exe)
        {
            var key = exe.ToLowerInvariant(); foreach (var w in AppWindows()) if (w.Key == key) CloseWindow(w.H);
            for (int i = 0; i < 12; i++) { await System.Threading.Tasks.Task.Delay(250); if (!AppWindows().Exists(w => w.Key == key)) break; }
            if (AppWindows().Exists(w => w.Key == key)) return false;
            await System.Threading.Tasks.Task.Delay(600);
            foreach (var p in Running(exe)) try { p.Kill(); } catch (Exception e) { Log.Write("quit: " + e.Message); }
            return true;
        }
        /// <summary>Windows' own programs and packaged apps are only ever closed, never ended.</summary>
        public static bool CanQuit(string key)
        {
            return key.Contains(":\\") && File.Exists(key) && !key.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) && Running(key).Count > 0;
        }
        public static bool Ask(string text) { return System.Windows.Forms.MessageBox.Show(text, "GlassIsland", System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question, System.Windows.Forms.MessageBoxDefaultButton.Button2, (System.Windows.Forms.MessageBoxOptions)0x40000) == System.Windows.Forms.DialogResult.Yes; }
        public static double Scale() { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96.0; }
        [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
        public static void PressWinTab() { keybd_event(0x5B, 0, 0, UIntPtr.Zero); keybd_event(0x09, 0, 0, UIntPtr.Zero); keybd_event(0x09, 0, 2, UIntPtr.Zero); keybd_event(0x5B, 0, 2, UIntPtr.Zero); }

        public static void PressWinKey() { keybd_event(0x5B, 0, 0, UIntPtr.Zero); keybd_event(0x5B, 0, 2, UIntPtr.Zero); }

        /// <summary>Win+S: opens Windows Search with the cursor in the box. Pressing it again would not close it, Esc does.</summary>
        public static void PressSearch() { keybd_event(0x5B, 0, 0, UIntPtr.Zero); keybd_event(0x53, 0, 0, UIntPtr.Zero); keybd_event(0x53, 0, 2, UIntPtr.Zero); keybd_event(0x5B, 0, 2, UIntPtr.Zero); }
        public static void CloseSearch() { keybd_event(0x1B, 0, 0, UIntPtr.Zero); keybd_event(0x1B, 0, 2, UIntPtr.Zero); }
        public static bool SearchOpen()
        {
            var h = GetForegroundWindow(); if (h == IntPtr.Zero || ClassOf(h) != "Windows.UI.Core.CoreWindow") return false;
            uint pid; GetWindowThreadProcessId(h, out pid); var e = ExeOf(pid); return e != null && Path.GetFileName(e).Equals("SearchHost.exe", StringComparison.OrdinalIgnoreCase);
        }
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [StructLayout(LayoutKind.Sequential)] struct THROTTLE { public int version, control, state; }
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr h, int c, ref THROTTLE t, int n);
        /// <summary>Ends the head start GlassStart gave at sign-in: normal priority, and Windows may save power again.</summary>
        public static void StepBack()
        {
            using (var p = System.Diagnostics.Process.GetCurrentProcess()) { p.PriorityClass = System.Diagnostics.ProcessPriorityClass.Normal; var t = new THROTTLE { version = 1 }; SetProcessInformation(p.Handle, 4, ref t, 12); }
        }
        public static bool SessionEnding() { return GetSystemMetrics(0x2000) != 0; }
        public static bool DesktopUp() { var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null); return h != IntPtr.Zero && IsWindowVisible(h); }

        /// <summary>Icon for a file path or shell:AppsFolder\AUMID.</summary>
        public static BitmapSource Icon(string path, int px)
        {
            if (Demo.On) return Demo.Icon(path);
            try
            {
                var iid = typeof(IShellItemImageFactory).GUID; IShellItemImageFactory f;
                SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out f);
                IntPtr hbm; if (f.GetImage(new SIZE { W = px, H = px }, 0x4, out hbm) != 0) return null;
                try
                {
                    var b = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    b.Freeze(); return b;
                }
                finally { DeleteObject(hbm); }
            }
            catch { return null; }
        }

        // ---- Windows taskbar: optional hide, always reversible ----
        static string Marker { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "taskbar.state"); } }

        static IEnumerable<IntPtr> Trays()
        {
            var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            if (h != IntPtr.Zero) yield return h;
            var s = IntPtr.Zero;
            while ((s = FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) yield return s;
        }
        static APPBARDATA Abd() { return new APPBARDATA { cb = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null) }; }

        public static void HideTaskbar()
        {
            if (!File.Exists(Marker))
            {
                var q = Abd(); File.WriteAllText(Marker, SHAppBarMessage(4, ref q).ToInt64().ToString());
            }
            var d = Abd(); d.lParam = new IntPtr(1); SHAppBarMessage(0xA, ref d);
            foreach (var t in Trays()) ShowWindow(t, 0);
        }
        public static bool HasTaskbar() { return FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null) != IntPtr.Zero; }
        public static bool TaskbarShown() { foreach (var t in Trays()) if (IsWindowVisible(t)) return true; return false; }
        static IntPtr tray; static int beat, asking; static readonly object bar = new object();
        /// <summary>
        /// Called on every poll. A restarted Explorer forgets auto-hide and then reserves the strip of a taskbar nobody can see, so that is checked too.
        /// Both ShowWindow and SHAppBarMessage wait for Explorer to answer. The interface must never do that: while Explorer is busy, the island and
        /// all swipes would stand still with it. So the request is only posted, and the question is asked on another thread, one at a time.
        /// </summary>
        public static void KeepTaskbarHidden(bool wait = false)
        {
            foreach (var t in Trays()) if (IsWindowVisible(t)) { if (wait) ShowWindow(t, 0); else ShowWindowAsync(t, 0); }
            var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null); if (h == IntPtr.Zero || h == tray && ++beat % 10 != 0) return;
            if (System.Threading.Interlocked.CompareExchange(ref asking, 1, 0) != 0) return; tray = h;
            if (wait) CheckAutoHide(); else System.Threading.ThreadPool.QueueUserWorkItem(_ => CheckAutoHide());
        }
        static void CheckAutoHide()
        {
            try
            {
                lock (bar)
                {
                    if (!File.Exists(Marker)) return;      // the taskbar has been given back in the meantime
                    var d = Abd(); if ((SHAppBarMessage(4, ref d).ToInt64() & 1) != 0) return;
                    d = Abd(); d.lParam = new IntPtr(1); SHAppBarMessage(0xA, ref d); Log.Write("taskbar: auto-hide was off, turned on again");
                    foreach (var t in Trays()) ShowWindow(t, 0);
                }
            }
            catch (Exception e) { Log.Write("taskbar: " + e.Message); }
            finally { System.Threading.Interlocked.Exchange(ref asking, 0); }
        }
        public static void RestoreTaskbar()
        {
            lock (bar)
            {
                if (!File.Exists(Marker)) return;
                long st = 0; long.TryParse(File.ReadAllText(Marker), out st);
                foreach (var t in Trays()) ShowWindow(t, 5);
                var d = Abd(); d.lParam = new IntPtr(st); SHAppBarMessage(0xA, ref d);
                File.Delete(Marker);
            }
        }
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
        /// <summary>Asks Explorer's taskbar window for an empty answer. False if none came in time.</summary>
        public static bool ExplorerAnswers(uint ms)
        {
            var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null); IntPtr r; return h == IntPtr.Zero || SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0, ms, out r) != IntPtr.Zero || !IsWindow(h);
        }
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    }
}
