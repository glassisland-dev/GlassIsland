using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GDI = System.Drawing;
using WF = System.Windows.Forms;

namespace GlassIsland
{
    class Settings
    {
        static string File_ { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini"); } }
        public bool AlwaysIsland = true, HideTaskbar, HomeBar, ThreeFinger = true, Notices = true, Switcher = true;
        public static Settings Load()
        {
            var s = new Settings(); if (!File.Exists(File_)) return s; var t = File.ReadAllLines(File_);
            s.AlwaysIsland = !t.Contains("AlwaysIsland=0"); s.HideTaskbar = t.Contains("HideTaskbar=1"); s.HomeBar = t.Contains("HomeBar=1"); s.ThreeFinger = !t.Contains("ThreeFinger=0"); s.Notices = !t.Contains("Notices=0"); s.Switcher = !t.Contains("Switcher=0"); return s;
        }
        public void Save() { File.WriteAllLines(File_, new[] { "AlwaysIsland=" + (AlwaysIsland ? 1 : 0), "HideTaskbar=" + (HideTaskbar ? 1 : 0), "HomeBar=" + (HomeBar ? 1 : 0), "ThreeFinger=" + (ThreeFinger ? 1 : 0), "Notices=" + (Notices ? 1 : 0), "Switcher=" + (Switcher ? 1 : 0) }); }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length == 2 && a[0] == "--guard") return Guard(int.Parse(a[1]));
            if (a.Length == 1 && a[0] == "--restore") { Native.RestoreTaskbar(); WindowsSwipe.GiveBack(); return 0; }
            if (a.Length == 1 && a[0] == "--check") return Check();
            if (a.Length == 3 && a[0] == "--perf") return Shots.Perf(a[1], a[2] == "1");
            if (a.Length == 2 && a[0] == "--shots") return Shots.Run(a[1]);
            if (a.Length == 2 && a[0] == "--probe") { Settings.Load(); Native.HasTaskbar(); File.WriteAllText(a[1], ((int)(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds).ToString()); return 0; }
            if (a.Length == 3 && a[0] == "--open") { File.WriteAllText(a[2], Native.OpenApp(a[1])); return 0; }
            bool first, started = a.Length == 1 && a[0] == "--started"; using (var mx = new Mutex(true, "GlassIsland.Single", out first))
            {
                if (!first) return 7;      // tells GlassStart that another copy is in charge
                // A leftover hidden state is only undone if hiding is switched off; undoing it first would flash the taskbar.
                var cfg = Settings.Load(); if (cfg.HideTaskbar) HideEarly(started); else Native.RestoreTaskbar();
                new Shell(cfg).Run(); return 0;
            }
        }

        public static void HideBar()
        {
            // The guard starts first, so there is never a hidden taskbar without someone to restore it.
            Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
            Native.HideTaskbar();
        }

        public static volatile bool KeepHiding = true;
        /// <summary>At sign-in this runs before Explorer has built its taskbar. A thread of its own hides the taskbar the moment it appears, while the interface is still loading.</summary>
        static void HideEarly(bool guarded)
        {
            if (guarded) Native.HideTaskbar(); else HideBar();      // GlassStart is already the guard
            double up = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
            new Thread(() =>
            {
                var w = Stopwatch.StartNew(); long seen = -1; int hid = 0;
                while (KeepHiding && w.ElapsedMilliseconds < 90000 && (seen < 0 || w.ElapsedMilliseconds - seen < 6000))
                {
                    try { if (Native.HasTaskbar() && seen < 0) seen = w.ElapsedMilliseconds; if (Native.TaskbarShown()) hid++; if (seen >= 0) Native.KeepTaskbarHidden(true); } catch (Exception e) { Log.Write("early hide: " + e.Message); }
                    Thread.Sleep(8);
                }
                Log.Write(string.Format("start: ready to hide {0:0} ms after launch, taskbar found {1} ms later, hidden {2} times", up, seen, hid));
            }) { IsBackground = true }.Start();
        }

        /// <summary>Waits for the main process and puts the taskbar back even if that process is killed.</summary>
        static int Guard(int pid)
        {
            try { Process.GetProcessById(pid).WaitForExit(); } catch (ArgumentException) { }
            // Signing out or shutting down: leave it hidden, so it does not flash now or at the next start. If the shutdown was cancelled we are still here later.
            if (Native.SessionEnding()) Thread.Sleep(20000);
            Native.RestoreTaskbar(); return 0;
        }

        static int Check()
        {
            var t = new[] {
                Tuple.Create(Gesture.Read(1, -2, 0, false), Swipe.Tap), Tuple.Create(Gesture.Read(0, -30, 100, false), Swipe.Dock),
                Tuple.Create(Gesture.Read(5, -60, 1200, false), Swipe.Home), Tuple.Create(Gesture.Read(0, -140, 0, false), Swipe.Home),
                Tuple.Create(Gesture.Read(0, -90, 0, true), Swipe.Switcher), Tuple.Create(Gesture.Read(80, -10, 0, false), Swipe.Older),
                Tuple.Create(Gesture.Read(-80, -10, 0, false), Swipe.Newer), Tuple.Create(Gesture.Read(0, 40, 0, false), Swipe.None) };
            // fingers: number of contacts, (dx, dy) in pad heights, optional lag of the last finger
            Func<int, double, double, bool, int, string> sim = (n, dx, dy, still, reps) =>
            {
                var r = new ThreeFinger(); long ms = 1000; var o = "";
                for (int k = 0; k < reps; k++)
                {
                    for (int s = 0; s <= 20; s++, ms += 8) for (int i = 0; i < n; i++) { double m = still && i == n - 1 ? 0 : s / 20.0; var f = r.Feed(i, true, .3 + i * .2 + dx * m, .5 + dy * m, ms); if (f != Flick.None) o += f; }
                    for (int i = 0; i < n; i++) r.Feed(i, false, 0, 0, ms);
                }
                return o;
            };
            var u = new[] { Tuple.Create(sim(3, 0, -.3, false, 1), "Up"), Tuple.Create(sim(3, .02, .3, false, 1), "Down"), Tuple.Create(sim(3, -.3, 0, false, 1), "Left"), Tuple.Create(sim(3, .3, .05, false, 1), "Right"),
                Tuple.Create(sim(2, 0, -.4, false, 1), ""), Tuple.Create(sim(4, 0, -.4, false, 1), "Four"), Tuple.Create(sim(3, 0, -.05, false, 1), ""), Tuple.Create(sim(3, 0, -.3, true, 1), ""), Tuple.Create(sim(3, 0, -.3, false, 3), "UpUpUp") };
            // two fingers: start of the right-hand finger, travel, and a third finger that lifts midway
            Func<double, double, double, bool, string> two = (x0, dx, dy, third) =>
            {
                var r = new ThreeFinger(); long ms = 1000; var o = "";
                if (third) { for (int i = 0; i < 3; i++) r.Feed(i, true, x0 - i * .25, .5, ms); r.Feed(2, false, 0, 0, ms += 8); }
                for (int s = 0; s <= 25; s++, ms += 8) for (int i = 0; i < 2; i++) { var f = r.Feed(i, true, x0 - i * .25 + dx * s / 25, .5 + dy * s / 25, ms); if (f != Flick.None) o += f; }
                return o;
            };
            // first finger lands on the edge and is already moving when the second one arrives
            Func<string> late = () =>
            {
                var r = new ThreeFinger(); long ms = 1000; var o = "";
                for (int s = 0; s <= 40; s++, ms += 8) { var f = r.Feed(0, true, 1.65 - s * .015, .5, ms); if (f != Flick.None) o += f; if (s >= 25) { f = r.Feed(1, true, 1.3 - (s - 25) * .015, .5, ms); if (f != Flick.None) o += f; } }
                return o;
            };
            Func<double, double, string> four = (dx, dy) =>
            {
                var r = new ThreeFinger(); long ms = 1000; int ends = 0; double x = 0, y = 0, ex = 0, ey = 0; r.Follow = (a, b) => { x = a; y = b; }; r.Release = (a, b) => { ends++; ex = a; ey = b; };
                for (int s = 0; s <= 20; s++, ms += 8) for (int i = 0; i < 4; i++) r.Feed(i, true, .3 + i * .2 + dx * s / 20, .7 + dy * s / 20, ms);
                for (int i = 0; i < 4; i++) r.Feed(i, false, 0, 0, ms);
                return Math.Round(x * 100) + "," + Math.Round(y * 100) + " end " + Math.Round(ex * 100) + "," + Math.Round(ey * 100) + " x" + ends;
            };
            // slow sideways scrolling from the middle: 0.4 pad heights in two seconds
            Func<string> slow = () =>
            {
                var r = new ThreeFinger(); long ms = 1000; var o = "";
                for (int s = 0; s <= 120; s++, ms += 16) for (int i = 0; i < 2; i++) { var f = r.Feed(i, true, 1.0 - i * .25 - s * .0033, .5, ms); if (f != Flick.None) o += f; }
                return o;
            };
            u = u.Concat(new[] { Tuple.Create(Shell.CheckJudge(), "Moving Moving Stuck Stuck None Wait Moving") }).ToArray();
            u = u.Concat(new[] { Tuple.Create(string.Join(" ", Shell.Down(false, false, true, false, false), Shell.Down(false, true, true, false, false), Shell.Down(false, true, true, true, false), Shell.Down(false, false, false, true, false), Shell.Down(false, true, false, false, false), Shell.Down(true, false, false, false, false)), "Island Island Search Search HideDock CloseSearch"),
                Tuple.Create(string.Join(" ", Shell.Down(false, false, true, false, true), Shell.Down(false, false, false, false, true), Shell.Down(false, true, false, false, true), Shell.Down(true, false, false, false, true)), "OpenApp OpenApp OpenApp OpenApp") }).ToArray();
            // two-finger pan: end travel, sign of the speed, number of ends; a third finger cancels it
            Func<double, bool, string> pan2 = (dx, third) =>
            {
                var r = new ThreeFinger(); long ms = 1000; int ends = 0, moves = 0; double ex = 0, ev = 0; r.Pan = (a, b) => moves++; r.PanEnd = (a, b) => { ends++; ex = a; ev = b; };
                for (int s = 0; s <= 20; s++, ms += 8) for (int i = 0; i < 2; i++) r.Feed(i, true, .5 + i * .25 + dx * s / 20, .5, ms);
                if (third) r.Feed(2, true, 1.2, .5, ms); for (int i = 0; i < 2; i++) r.Feed(i, false, 0, 0, ms);
                return (moves > 20) + " " + Math.Round(ex * 100) + " " + Math.Sign(ev) + " x" + ends;
            };
            u = u.Concat(new[] { Tuple.Create(pan2(-.3, false), "True -30 -1 x1"), Tuple.Create(pan2(.2, false), "True 20 1 x1"), Tuple.Create(pan2(-.3, true), "True 0 0 x1") }).ToArray();
            u = u.Concat(new[] { Tuple.Create(four(0, -.4), "0,-40 end 0,-40 x1"), Tuple.Create(four(-.3, 0), "-30,0 end -30,0 x1") }).ToArray();
            u = u.Concat(new[] { Tuple.Create(two(1.6, -.5, .02, false), "EdgeIn"), Tuple.Create(two(1.0, -.35, .06, false), "EdgeIn"), Tuple.Create(two(.88, -.32, .07, false), "EdgeIn"), Tuple.Create(two(.7, -.4, 0, false), ""), Tuple.Create(two(1.0, -.15, 0, false), ""), Tuple.Create(slow(), ""), Tuple.Create(two(1.3, -.15, .05, false), "EdgeIn"), Tuple.Create(late(), "EdgeIn"), Tuple.Create(two(1.6, 0, -.4, false), ""), Tuple.Create(two(1.6, -.08, 0, false), ""),
                Tuple.Create(two(1.6, -.3, .3, false), ""), Tuple.Create(two(.8, .5, 0, false), "LeftIn"), Tuple.Create(two(1.6, -.5, 0, true), "") }).ToArray();
            // slow sideways scrolling to the right near the middle must not bring the drives
            Func<string> slowRight = () => { var r = new ThreeFinger(); long ms = 1000; var o = ""; for (int s = 0; s <= 120; s++, ms += 16) for (int i = 0; i < 2; i++) { var f = r.Feed(i, true, 1.0 - i * .25 + s * .0033, .5, ms); if (f != Flick.None) o += f; } return o; };
            u = u.Concat(new[] { Tuple.Create(two(.6, .3, .02, false), "LeftIn"), Tuple.Create(two(.7, .15, 0, false), "LeftIn"), Tuple.Create(two(1.3, .4, 0, false), "EdgeOut"), Tuple.Create(two(.95, .4, 0, false), "LeftIn"), Tuple.Create(two(1.1, .1, .01, false), "LeftIn"), Tuple.Create(two(.6, .08, 0, false), "LeftIn"), Tuple.Create(slowRight(), "EdgeOut"), Tuple.Create(two(.6, .02, .4, false), ""), Tuple.Create(two(.6, .06, 0, false), ""),
                Tuple.Create(string.Join(" ", Shell.Sideways(Flick.LeftIn, false, false, false), Shell.Sideways(Flick.EdgeOut, false, false, false), Shell.Sideways(Flick.EdgeOut, false, false, true), Shell.Sideways(Flick.LeftIn, true, false, true), Shell.Sideways(Flick.LeftIn, false, true, true), Shell.Sideways(Flick.EdgeIn, false, true, false)), "LeftIn None LeftIn EdgeOut None EdgeIn") }).ToArray();
            // Alt+Tab: + key down, - key up; capitals are swallowed, the action follows
            Func<string, bool, string> tab = (keys, allowed) =>
            {
                var k = new TabKeys(); var o = ""; bool alt = false, shift = false, ctrl = false;
                foreach (var x in keys.Split(' '))
                {
                    bool dn = x[0] == '+'; var n = x.Substring(1); int vk = n == "alt" ? 0xA4 : n == "tab" ? 9 : n == "esc" ? 27 : n == "left" ? 37 : n == "right" ? 39 : n == "shift" ? 0xA0 : n == "ctrl" ? 0xA2 : 65;
                    TabDo d; bool mine = k.Feed(vk, dn, alt || n == "alt", shift, ctrl, allowed, out d); if (n == "alt") alt = dn; if (n == "shift") shift = dn; if (n == "ctrl") ctrl = dn;
                    o += (mine ? "S" : "p") + (d == TabDo.None ? "" : d.ToString()) + " ";
                }
                return o.Trim();
            };
            u = u.Concat(new[] {
                Tuple.Create(tab("+alt +tab -tab -alt", true), "p SNext S pCommit"), Tuple.Create(tab("+alt +tab +tab -tab +shift +tab -tab -shift -alt", true), "p SNext SNext S p SBack S p pCommit"),
                Tuple.Create(tab("+alt +tab -tab +esc -esc -alt", true), "p SNext S SCancel S p"), Tuple.Create(tab("+alt +tab -tab +right -right +left -left -alt", true), "p SNext S SNext S SBack S pCommit"),
                Tuple.Create(tab("+alt +tab -tab -alt", false), "p p p p"), Tuple.Create(tab("+tab -tab +a -a +esc -esc", true), "p p p p p p"), Tuple.Create(tab("+ctrl +alt +tab -tab -alt -ctrl", true), "p p p p p p"),
                Tuple.Create(tab("+alt +a -a +esc -esc -alt", true), "p p p p p p"), Tuple.Create(tab("+alt +tab -alt -tab +tab -tab", true), "p SNext pCommit p p p") }).ToArray();
            // the ring closes: one full turn in small steps, no card may jump, and after n steps all is where it was
            u = u.Concat(new[] { Tuple.Create(string.Join(" ", Enumerable.Range(2, 13).Where(n =>
            {
                double most = 0; for (double d = -n; d < n; d += .01) { var p = Switcher.Place(d, n); var q = Switcher.Place(d + .01, n); most = Math.Max(most, Math.Abs(p.X - q.X) + Math.Abs(p.Y - q.Y) + 200 * Math.Abs(p.S - q.S)); }
                var a0 = Switcher.Place(.3, n); var a1 = Switcher.Place(.3 + n, n); return most > 16 || Math.Abs(a0.X - a1.X) > .001 || Math.Abs(Switcher.Place(0, n).X) > .001;
            })), "") }).ToArray();
            int bad = t.Count(x => x.Item1 != x.Item2) + u.Count(x => x.Item1 != x.Item2); File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "check.txt"), (t.Length + u.Length - bad) + "/" + (t.Length + u.Length) + " gestures ok"); return bad;
        }
    }

    class Shell
    {
        readonly Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        readonly Settings cfg; public Shell(Settings c) { cfg = c; } bool ending, ready; Island island; Dock dock; WF.NotifyIcon tray; WF.ContextMenuStrip menu; Touchpad pad; int edge, calm; string vd; readonly Microsoft.Win32.RegistryKey vdKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops"); SysPanel panel; IntPtr hi, hd, lastFront = new IntPtr(-1); bool full;

        public void Run()
        {
            app.DispatcherUnhandledException += (s, e) => { Log.Write("ui: " + e.Exception); e.Handled = true; };
            app.Startup += (s, e) => Start(); app.SessionEnding += (s, e) => { ending = true; Program.KeepHiding = false; };
            try { app.Run(); } finally { if (tray != null) tray.Dispose(); Program.KeepHiding = false; if (!ending) Native.RestoreTaskbar(); }
        }

        void Start()
        {
            var media = new Media(app.Dispatcher); var vol = new Volume(app.Dispatcher);
            island = new Island(media, vol, cfg); dock = new Dock(cfg); island.Show(); dock.Show(); Log.Write(string.Format("start: island up {0:0} ms after launch, {1}", (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds, WF.SystemInformation.PowerStatus.PowerLineStatus == WF.PowerLineStatus.Online ? "plugged in" : "on battery"));
            hi = new WindowInteropHelper(island).Handle; hd = new WindowInteropHelper(dock).Handle;
            notices = new Notices(app.Dispatcher) { Arrived = Arrived }; notices.Start(); island.NoticeOpened = Opened;
            switcher = new Switcher(); altTab = new AltTab(app.Dispatcher, Keys); switcher.Closed_ = altTab.Forget; if (cfg.Switcher) altTab.Start();
            var radios = new Radios(app.Dispatcher); panel = new SysPanel(radios); drives = new DrivePanel(); var _ = radios.Start(); dock.PanelRequested = () => { if (panel.IsOpen) panel.Shut(); else panel.Open(); };
            media.Start(); BuildMenu(); island.MenuRequested = dock.MenuRequested = p => menu.Show((int)p.X, (int)p.Y);
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => app.Dispatcher.BeginInvoke(new Action(() => { island.Place(); dock.Place(); }));
            Microsoft.Win32.SystemEvents.SessionSwitch += (s, e) => app.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) Locked(); else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) Unlocked();
            }));
            Microsoft.Win32.SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == Microsoft.Win32.PowerModes.Resume) app.Dispatcher.BeginInvoke(new Action(() => { if (!locked) Settle("resume"); })); };
            pad = new Touchpad(); pad.Swiped += Swiped; pad.Follow = Follow; pad.Release = Release; pad.Pan = Pan; pad.PanEnd = PanEnd; pad.AnyLeft = () => drives.IsOpen; if (!pad.Attach(hi)) Log.Write("no raw touchpad input");
            if (cfg.ThreeFinger) WindowsSwipe.Take(); else WindowsSwipe.GiveBack();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; t.Tick += (s, e) => Watch(); t.Start(); WaitForDesktop(); Pulse.Start(app.Dispatcher);
        }

        /// <summary>The dock takes a picture of the wallpaper for its glass, so it waits until there is one. Afterwards the desktop counts as in front if no app is.</summary>
        void WaitForDesktop()
        {
            var w = Stopwatch.StartNew(); long up = -1; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            Action look = () =>
            {
                if (up < 0 && Native.DesktopUp()) up = w.ElapsedMilliseconds;
                if (w.ElapsedMilliseconds < 60000 && (up < 0 || !Glass.ScreenDrawn() && w.ElapsedMilliseconds - up < 3000)) return;
                t.Stop(); ready = true; tray.Visible = true; Log.Write("start: desktop after " + up + " ms, dock after " + w.ElapsedMilliseconds + " ms");
                if (!Native.AppWindows().Any(x => !Native.IsIconic(x.H))) { island.SetInApp(false); dock.Front(IntPtr.Zero, true); }
                Watch();
                var later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; later.Tick += (s, e) => { later.Stop(); Native.StepBack(); }; later.Start();
            };
            t.Tick += (s, e) => look(); t.Start(); look();
        }

        DrivePanel drives; Switcher switcher; AltTab altTab; int renewed = Environment.TickCount;
        void Keys(TabDo d) { if (d == TabDo.Next || d == TabDo.Back) if (!switcher.Active) { Side(); if (island.IsOpen) island.Collapse(); } switcher.Do(d); }
        /// <summary>Puts both side panels away.</summary>
        void Side() { panel.Shut(); drives.Shut(); }
        Notices notices;
        /// <summary>Not over a film or game and not behind the lock screen; those stay in the notification centre.</summary>
        void Arrived(Notice n) { bool show = cfg.Notices && ready && !locked && !full; Log.Write("notice from " + n.App + (show ? "" : " (not shown)")); if (show) island.Notify(n); }
        void Opened(Notice n)
        {
            try { Log.Write("notice opened: " + n.App + ", " + Native.OpenApp(n.Aumid)); notices.Remove(n.Id); } catch (Exception e) { Log.Write("notice open: " + n.App + ", " + e.Message); }
        }

        public enum DownStep { Island, Search, HideDock, CloseSearch, OpenApp }
        /// <summary>First swipe down opens the island, a second one while it is open goes on to search. In an app a visible dock is put away first. While a notification shows, down opens its app.</summary>
        public static DownStep Down(bool search, bool dockShown, bool onDesktop, bool islandOpen, bool notice)
        {
            return notice ? DownStep.OpenApp : search ? DownStep.CloseSearch : islandOpen ? DownStep.Search : dockShown && !onDesktop ? DownStep.HideDock : DownStep.Island;
        }
        void Search() { island.Collapse(); Side(); Native.PressSearch(); Settle("search"); }

        /// <summary>Up: dock only. Down: island, then search. Sideways: switch apps. Two fingers from the right edge: control panel, two fingers right closes it.</summary>
        void Swiped(Flick f)
        {
            if (f == Flick.Four) { calm = Environment.TickCount + 450; Side(); if (island.IsOpen) island.Collapse(); return; }
            if (!cfg.ThreeFinger || full) return;
            if (panMine && (f == Flick.EdgeIn || f == Flick.EdgeOut || f == Flick.LeftIn)) return;      // this swipe is turning a page on the island
            f = Sideways(f, panel.IsOpen, drives.IsOpen, dock.OnDesktop); if (f == Flick.None) return;
            Log.Write("swipe " + f); asked = Environment.TickCount;
            switch (f)
            {
                case Flick.Up: if (Native.SearchOpen()) Native.CloseSearch(); else if (island.IsOpen) island.Collapse(); else dock.Call(4000); break;      // Task View belongs to four fingers
                case Flick.Down:
                    switch (Down(Native.SearchOpen(), dock.Shown, dock.OnDesktop, island.IsOpen, island.NoticeUp))
                    {
                        case DownStep.OpenApp: island.OpenNotice(); break;
                        case DownStep.CloseSearch: Native.CloseSearch(); break;
                        case DownStep.Search: Search(); break;
                        case DownStep.HideDock: dock.HideDock(); break;
                        default: island.Call(); break;
                    }
                    break;
                case Flick.Right: dock.Do(Swipe.Older); break;
                case Flick.Left: dock.Do(Swipe.Newer); break;
                case Flick.EdgeIn: if (drives.IsOpen) drives.Shut(); else panel.Open(); break;
                case Flick.LeftIn: drives.Open(); break;
                case Flick.EdgeOut: panel.Shut(); break;
            }
        }

        /// <summary>Two fingers to the right: closes the right panel if it is open, else brings the drives. From the middle of the pad that only counts on the desktop, because in an app it means "back".</summary>
        public static Flick Sideways(Flick f, bool right, bool left, bool desktop)
        {
            if (f != Flick.EdgeOut && f != Flick.LeftIn) return f;
            return right ? Flick.EdgeOut : left || f == Flick.EdgeOut && !desktop ? Flick.None : Flick.LeftIn;
        }

        bool panMine, panDecided;
        void Pan(double dx, double dy)
        {
            if (!panDecided)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < .02) return;
                panDecided = true; panMine = cfg.ThreeFinger && !full && island.IsOpen && island.PointerOn && Math.Abs(dx) > Math.Abs(dy);
            }
            if (panMine) island.Pan(dx);
        }
        void PanEnd(double dx, double speed)
        {
            if (panMine) { island.PanEnd(dx, speed); Log.Write(string.Format("island page {0}: moved {1:0.00}, speed {2:0.0}", island.Page + 1, dx, speed)); }
            panMine = panDecided = false;
        }

        bool following; int letGo = Environment.TickCount - 10000, asked = Environment.TickCount - 10000, stagingAt; bool staging, handed;
        /// <summary>Four fingers belong to Windows; the island and dock only move along with them.</summary>
        void Follow(double dx, double dy)
        {
            calm = Environment.TickCount + 450; if (full) return;
            following = true; island.Lean(dx, dy); dock.Lean(dx, dy);
        }
        void Release(double dx, double dy)
        {
            if (!following) return; following = false; letGo = Environment.TickCount; calm = letGo + 450;
            double far = Math.Max(Math.Abs(dx), Math.Abs(dy)); island.LetGo(); dock.LetGo(far > .08);
            Log.Write(string.Format("4 fingers: moved {0:0.00} sideways, {1:0.00} vertical", dx, dy));
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(465) }; t.Tick += (s, e) => { t.Stop(); Watch(); }; t.Start();
        }

        /// <summary>Keeps our own animations and screen reads out of the way of a Windows transition.</summary>
        void Calm(int ms) { calm = Environment.TickCount + ms; dock.Quiet(); Side(); }
        bool DesktopChanged()
        {
            var id = vdKey == null ? null : vdKey.GetValue("CurrentVirtualDesktop") as byte[]; if (id == null) return false;
            var s = BitConverter.ToString(id); bool c = vd != null && s != vd; vd = s; return c;
        }

        /// <summary>For an external mouse: resting on the middle of the bottom edge also opens the dock.</summary>
        void Edge()
        {
            var b = WF.Screen.PrimaryScreen.Bounds; var p = WF.Cursor.Position;
            edge = p.Y >= b.Bottom - 1 && Math.Abs(p.X - (b.Left + b.Width / 2)) < b.Width / 4 && WF.Control.MouseButtons == WF.MouseButtons.None ? edge + 1 : 0;
            if (edge == 2) dock.Call(1500);
        }

        // ---------- lock screen ----------
        bool locked; int unlockSeen; DispatcherTimer settle;
        /// <summary>Nothing moves behind the lock screen, so everything is where it was when the user comes back.</summary>
        void Locked() { if (locked) return; locked = true; unlockSeen = 0; altTab.Allowed = false; altTab.Forget(); switcher.Cancel(); Side(); if (island.IsOpen) island.Collapse(); island.Rest(true); Log.Write("locked"); }
        void Unlocked() { if (!locked) return; locked = false; island.Rest(false); altTab.Renew(); Settle("unlock"); }
        /// <summary>Holds still while Windows rebuilds the screen, and catches the taskbar within a frame or two if Explorer brings it back. Logs what changed, for tuning.</summary>
        void Settle(string why)
        {
            calm = Environment.TickCount + 900; if (settle != null) settle.Stop();
            var w = Stopwatch.StartNew(); string last = ""; settle = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) }; var t = settle;
            Action look = () =>
            {
                bool bar = Native.TaskbarShown(); if (bar && cfg.HideTaskbar) Native.KeepTaskbarHidden(); var h = Native.GetForegroundWindow();
                var s = (bar ? "taskbar came back, " : "") + "front " + (h == IntPtr.Zero ? "none" : Native.ClassOf(h)) + ", island " + island.Visibility + ", dock " + (dock.Shown ? "shown" : "hidden");
                if (s != last) { last = s; Log.Write(why + " +" + w.ElapsedMilliseconds + " ms: " + s); }
                if (w.ElapsedMilliseconds > 2500) t.Stop();
            };
            t.Tick += (s, e) => look(); look(); t.Start();
        }
        /// <summary>In case Windows never reports the unlock: a normal window in front for a while says the same.</summary>
        bool StillLocked(IntPtr h, string cls)
        {
            if (!locked) return false; unlockSeen = h == IntPtr.Zero || cls == "Windows.UI.Core.CoreWindow" || cls == "LockScreenInputOcclusionFrame" ? 0 : unlockSeen + 1;
            if (unlockSeen < 10) return true; Unlocked(); return false;
        }

        enum Phase { None, Moving, Wait, Stuck }
        Phase Transition(string cls, bool taskView) { return Judge(cls, taskView, Environment.TickCount, ref staging, ref stagingAt, ref handed, asked); }
        /// <summary>Task View counts as moving while it shows. The staging window only for a moment, and never against a swipe the user just made.</summary>
        static Phase Judge(string cls, bool taskView, int now, ref bool staging, ref int since, ref bool handed, int asked)
        {
            bool s = cls == "ForegroundStaging" || cls == "VirtualDesktopHotkeySwitcher";
            if (!s) { staging = handed = false; return taskView ? Phase.Moving : Phase.None; }
            if (!staging) { staging = true; since = now; }
            return now - since >= 450 ? Phase.Stuck : now - asked < 4000 ? Phase.Wait : Phase.Moving;
        }
        /// <summary>Polls every 300 ms: a staging window that stays, with and without a swipe just before, then Task View.</summary>
        public static string CheckJudge()
        {
            bool s = false, h = false; int at = 0; var o = ""; for (int t = 0; t <= 900; t += 300) o += Judge("ForegroundStaging", false, 100000 + t, ref s, ref at, ref h, 0) + " ";
            o += Judge("Chrome_WidgetWin_1", false, 101200, ref s, ref at, ref h, 0) + " "; o += Judge("ForegroundStaging", false, 101500, ref s, ref at, ref h, 101400) + " ";
            return o + Judge("XamlExplorerHostIslandWindow", true, 101800, ref s, ref at, ref h, 0);
        }

        /// <summary>Light poll of the front window: full screen hides everything, maximized tucks the island away.</summary>
        void Watch()
        {
            if (locked) { var l = Native.GetForegroundWindow(); if (StillLocked(l, l == IntPtr.Zero ? "" : Native.ClassOf(l))) return; }
            if (cfg.HideTaskbar) Native.KeepTaskbarHidden(); if (!ready) return;
            if (following) { if (Environment.TickCount - calm < 0) return; Release(0, 0); return; }   // contacts vanished without a lift
            var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero) return;      // between two windows or a secure screen, not the desktop
            var cls = Native.ClassOf(h);
            switch (Transition(cls, cls == "XamlExplorerHostIslandWindow" && Native.Showing(h)))
            {
                case Phase.Moving: Calm(250); return;
                case Phase.Wait: return;
                case Phase.Stuck:
                    // Windows left the focus on its invisible staging window; hand it to the app the user is looking at.
                    var top = Native.AppWindows().FirstOrDefault(w => !Native.IsIconic(w.H));
                    if (!handed) { handed = true; if (top != null) Native.Activate(top.H); Log.Write("focus was stuck after a Windows transition, " + (top == null ? "desktop in front" : "given to the front app")); }
                    h = top == null ? IntPtr.Zero : top.H; cls = top == null ? "" : Native.ClassOf(h); break;
            }
            if (DesktopChanged() && Environment.TickCount - letGo > 1200) { Calm(350); return; }   // by keyboard; a swipe has already been handled
            if (Environment.TickCount - calm < 0) return;
            if (!full) Edge();
            if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow") return;
            bool desk = h == IntPtr.Zero || cls == "Progman" || cls == "WorkerW"; bool fs = false;
            if (!desk) { Native.RECT r; if (Native.GetWindowRect(h, out r)) { var b = WF.Screen.PrimaryScreen.Bounds; fs = r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom && !(Native.IsZoomed(h) && cfg.HideTaskbar); } }
            if (fs != full) { full = fs; if (fs) Side(); island.Visibility = dock.Visibility = fs ? Visibility.Hidden : Visibility.Visible; }
            altTab.Allowed = cfg.Switcher && !full; if (Environment.TickCount - renewed > 300000 && !switcher.Active) { renewed = Environment.TickCount; altTab.Renew(); }
            if (full) return;
            if (h != lastFront) { lastFront = h; if (!desk && cfg.Switcher) switcher.Seen(h); Native.KeepOnTop(hd); Native.KeepOnTop(hi); }
            island.SetInApp(!desk); dock.Front(h, desk); dock.Place();
        }

        void BuildMenu()
        {
            menu = new WF.ContextMenuStrip();
            var a = new WF.ToolStripMenuItem("Luôn hiện đảo") { CheckOnClick = true, Checked = cfg.AlwaysIsland }; a.CheckedChanged += (s, e) => { cfg.AlwaysIsland = a.Checked; cfg.Save(); island.Refresh(); };
            var b = new WF.ToolStripMenuItem("Ẩn taskbar Windows") { CheckOnClick = true, Checked = cfg.HideTaskbar }; b.CheckedChanged += (s, e) => { cfg.HideTaskbar = b.Checked; cfg.Save(); if (b.Checked) Program.HideBar(); else { Program.KeepHiding = false; Native.RestoreTaskbar(); } };
            var c = new WF.ToolStripMenuItem("Dùng cử chỉ vuốt trên touchpad") { CheckOnClick = true, Checked = cfg.ThreeFinger }; c.CheckedChanged += (s, e) => { cfg.ThreeFinger = c.Checked; cfg.Save(); if (c.Checked) WindowsSwipe.Take(); else WindowsSwipe.GiveBack(); };
            var d = new WF.ToolStripMenuItem("Hiện thông báo trên đảo") { CheckOnClick = true, Checked = cfg.Notices }; d.CheckedChanged += (s, e) => { cfg.Notices = d.Checked; cfg.Save(); if (!d.Checked) island.DropNotice(); };
            var sw = new WF.ToolStripMenuItem("Alt + Tab kiểu kính") { CheckOnClick = true, Checked = cfg.Switcher }; bool hooked = cfg.Switcher;
            sw.CheckedChanged += (s, e) => { cfg.Switcher = sw.Checked; cfg.Save(); if (!sw.Checked) { altTab.Allowed = false; switcher.Cancel(); } else if (!hooked) { hooked = true; altTab.Start(); } };
            // Quitting on purpose hands the gesture back to Windows; signing out keeps it, so it is ready at the next sign-in.
            var q = new WF.ToolStripMenuItem("Thoát GlassIsland"); q.Click += (s, e) => { if (!Native.Ask("Thoát GlassIsland?\n\nĐảo và dock sẽ tắt, taskbar Windows hiện trở lại.")) return; Log.Write("quit from the menu"); WindowsSwipe.GiveBack(); app.Shutdown(); };
            menu.Items.AddRange(new WF.ToolStripItem[] { c, b, a, d, sw, new WF.ToolStripSeparator(), q });
            using (var bmp = new GDI.Bitmap(32, 32))
            {
                using (var g = GDI.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = GDI.Drawing2D.SmoothingMode.AntiAlias;
                    using (var p = new GDI.Drawing2D.GraphicsPath()) { p.AddArc(1, 9, 14, 14, 90, 180); p.AddArc(17, 9, 14, 14, 270, 180); p.CloseFigure(); g.FillPath(GDI.Brushes.Black, p); g.DrawPath(GDI.Pens.White, p); }
                }
                tray = new WF.NotifyIcon { Icon = GDI.Icon.FromHandle(bmp.GetHicon()), Text = "GlassIsland", ContextMenuStrip = menu };
            }
        }
    }

    /// <summary>Renders each state with made-up content to PNG and logs frame times. Never captures the screen, and shows no apps, drives or networks of this computer.</summary>
    static class Shots
    {
        public static bool NoShadow;
        /// <summary>Frame times only: opens and closes the island six times.</summary>
        public static int Perf(string file, bool noShadow)
        {
            NoShadow = noShadow; var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async (s, e) =>
            {
                Glass.TestWallpaper = new WriteableBitmap(64, 36, 96, 96, PixelFormats.Bgr32, null); Glass.TestWallpaper.Freeze();
                var isl = new Island(new Media(app.Dispatcher), new Volume(app.Dispatcher), new Settings()); isl.Show(); await Task.Delay(1200);
                isl.Expand(); await Task.Delay(800); isl.Collapse(); await Task.Delay(800);
                var f = new List<double>(); Spring.FrameProbe = f.Add;
                for (int i = 0; i < 6; i++) { isl.Expand(); await Task.Delay(700); isl.Collapse(); await Task.Delay(700); }
                var o = f.OrderBy(x => x).ToList();
                File.WriteAllText(file, "noShadow=" + noShadow + " frames=" + o.Count + " median=" + o[o.Count / 2].ToString("0.0") + " p95=" + o[(int)(o.Count * .95)].ToString("0.0") + " max=" + o.Last().ToString("0.0") + " late>25ms=" + o.Count(x => x > 25)); app.Shutdown();
            };
            app.Run(); return 0;
        }

        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            string error = null; app.DispatcherUnhandledException += (s, e) => { error = e.Exception.ToString(); e.Handled = true; app.Shutdown(); };
            app.Startup += async (s, e) =>
            {
                // The readings of the real computer are only counted; from here on everything shown is made up.
                var live = new List<string>(); var sl = Stopwatch.StartNew(); double gu, gt, gr = Stats.Ram(out gu, out gt); live.Add("live: " + Native.AppWindows().Count + " windows, " + DrivePanel.Read().Count + " drives, " + Stats.Top(4).Count + " top apps, memory " + (gr > 0 && gu < gt ? "ok" : "WRONG") + ", icon " + (Native.Icon(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), 48) != null ? "ok" : "MISSING") + ", in " + sl.ElapsedMilliseconds + " ms");
                var lr = new Radios(app.Dispatcher); await lr.Start(); live.Add("live: wifi " + lr.HasWifi + "/" + lr.WifiOn + ", bluetooth " + lr.HasBt + "/" + lr.BtOn);
                Demo.Start(); var wp = Demo.Wallpaper(); Glass.TestWallpaper = wp;
                var media = new Media(app.Dispatcher); var isl = new Island(media, new Volume(app.Dispatcher), new Settings()); isl.Show();
                var frames = new List<double>(); Spring.FrameProbe = frames.Add; var rep = live;
                Action<string> stat = n => { if (frames.Count > 0) { var o = frames.OrderBy(x => x).ToList(); rep.Add(n + ": " + o.Count + " frames, median " + o[o.Count / 2].ToString("0.0") + " ms, p95 " + o[(int)(o.Count * .95)].ToString("0.0") + " ms, max " + o.Last().ToString("0.0") + " ms"); } frames.Clear(); };
                await Task.Delay(900); frames.Clear(); Save(isl, wp, dir, "1-idle");
                for (int i = 1; i <= 25; i++) { isl.Lean(-.012 * i, 0); await Task.Delay(16); } Save(isl, wp, dir, "B-side"); isl.LetGo(); await Task.Delay(700); stat("island follow");
                isl.Lean(0, -.3); await Task.Delay(350); Save(isl, wp, dir, "C-up"); isl.LetGo(); await Task.Delay(700); frames.Clear();
                isl.Expand(); await Task.Delay(1200); stat("expand (first)");
                var pg = new List<string>(); isl.ShowPage(1); await Task.Delay(500); frames.Clear();
                for (int i = 1; i <= 15; i++) { isl.Pan(.013 * i); await Task.Delay(12); } double mid = isl.PageX; isl.PanEnd(.195, 1); await Task.Delay(600); pg.Add("drag to " + (isl.Page + 1) + " (followed to " + Math.Round(mid) + ", rests at " + Math.Round(isl.PageX) + ")");
                isl.Pan(-.05); isl.PanEnd(-.05, -.9); await Task.Delay(500); pg.Add("flick to " + (isl.Page + 1)); isl.Pan(.05); await Task.Delay(100); isl.PanEnd(.05, 0); await Task.Delay(500); pg.Add("small move stays on " + (isl.Page + 1) + " at " + Math.Round(isl.PageX)); rep.Add("island pages: " + string.Join("; ", pg)); stat("island pages"); isl.ShowPage(1); await Task.Delay(700); Save(isl, wp, dir, "2-control"); frames.Clear();
                isl.Collapse(); await Task.Delay(900); stat("collapse"); isl.Expand(); await Task.Delay(1000); stat("expand (again)"); isl.Collapse(); await Task.Delay(700);
                media.Has = media.Playing = true; media.Title = "Bài hát mẫu"; media.Artist = "Nghệ sĩ mẫu"; media.Dur = TimeSpan.FromSeconds(214); media.Seek(TimeSpan.FromSeconds(80)); media.Accent = Color.FromRgb(120, 190, 255);
                media.Raise(); await Task.Delay(900); Save(isl, wp, dir, "3-media"); isl.Expand(); await Task.Delay(1000); Save(isl, wp, dir, "4-media-open"); isl.Collapse(); await Task.Delay(600);
                isl.Hud("\uE995", Brushes.White, "64%", .64, 1.2); await Task.Delay(800); Save(isl, wp, dir, "5-volume"); await Task.Delay(1000);
                isl.StartTimer(TimeSpan.FromMinutes(10)); await Task.Delay(900); Save(isl, wp, dir, "6-timer");
                var sample = new Notice { App = "Tin nhắn", Aumid = "chat", Icon = Demo.Icon("chat") }; Notices.Fill(sample, new[] { "Bạn mẫu", "Tối nay đi học nhóm không?" });
                Notice got = null; isl.NoticeOpened = x => got = x; frames.Clear(); isl.Notify(sample); await Task.Delay(1000); stat("notice"); Save(isl, wp, dir, "G-notice"); bool up = isl.NoticeUp;
                var longer = new Notice { App = "Trình duyệt", Aumid = "web", Icon = Demo.Icon("web") }; Notices.Fill(longer, new[] { "Một tiêu đề khá là dài để xem có bị tràn ra ngoài khung hay không", "Nội dung dài hai dòng để xem chữ xuống hàng có gọn không,", "phần dư thì phải được cắt bằng dấu ba chấm ở cuối chứ không tràn ra ngoài" });
                isl.Notify(longer); await Task.Delay(900); Save(isl, wp, dir, "H-notice-long"); isl.OpenNotice(); await Task.Delay(700); string after = isl.NoticeUp ? "still up" : "gone";
                var one = new Notice { App = "Ứng dụng lạ" }; Notices.Fill(one, new[] { "Chỉ có một dòng" }); isl.Notify(one); await Task.Delay(900); Save(isl, wp, dir, "I-notice-one"); await Task.Delay(5300);
                rep.Add("notice: up " + up + ", opened " + (got == null ? "nothing" : got.App) + " then " + after + ", by itself " + (isl.NoticeUp ? "still up" : "gone"));
                isl.Expand(); isl.Notify(sample); rep.Add("notice on an open island: " + (isl.IsOpen && !isl.NoticeUp ? "not interrupted" : "INTERRUPTED")); isl.Collapse(); await Task.Delay(700); frames.Clear(); isl.SetInApp(true); await Task.Delay(900); Save(isl, wp, dir, "7-tucked"); isl.Close();
                var dock = new Dock(new Settings()); dock.Show(); await Task.Delay(500); Save(dock, wp, dir, "8-homebar"); frames.Clear(); dock.ShowDock(); await Task.Delay(1200); stat("dock"); Save(dock, wp, dir, "9-dock");
                int own = 0; var hit = new List<string>(); dock.MenuRequested = p => own++; dock.MenuProbe = hit.Add; int tiles = 0;
                foreach (var t in dock.Tiles) { tiles++; t.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Right) { RoutedEvent = System.Windows.Input.Mouse.MouseUpEvent }); }
                var shut = new List<string>(); dock.CloseProbe = shut.Add; Action<Border> tap = x => x.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseUpEvent });
                foreach (var x in dock.Badges.ToArray()) tap(x); string hidden = string.Join(",", shut.Select(x => x.StartsWith("opened ") ? "open" : "CLOSE")); shut.Clear();
                dock.ShowBadges(); await Task.Delay(700); Save(dock, wp, dir, "F-close"); foreach (var x in dock.Badges.ToArray()) tap(x);
                rep.Add("close badge: " + dock.Badges.Count + " running apps, hidden badge -> " + hidden + ", visible badge -> " + string.Join(",", shut.Select(x => x.StartsWith("opened ") ? "OPEN" : "close")));
                rep.Add("right click: " + tiles + " tiles, own menu for " + hit.Count + " apps (" + string.Join(", ", hit.Select(x => x.Length > 18 ? x.Substring(0, 18) : x)) + "), GlassIsland menu for " + own + " (start and panel)"); await Task.Delay(300);
                frames.Clear(); for (int i = 1; i <= 12; i++) { dock.Lean(-.012 * i, 0); await Task.Delay(16); } Save(dock, wp, dir, "D-dock-side"); dock.LetGo(false); await Task.Delay(700); stat("dock follow"); dock.Close();
                var rad = new Radios(app.Dispatcher); await rad.Start(); rep.Add("wifi " + rad.HasWifi + "/" + rad.WifiOn + (rad.Network.Length > 0 ? " named" : " unnamed") + ", bt " + rad.HasBt + "/" + rad.BtOn);
                var sw = Stopwatch.StartNew(); int n = Stats.Top(4).Count; rep.Add("top apps: " + n + " in " + sw.ElapsedMilliseconds + " ms"); sw.Restart(); Stats.Top(4); rep.Add("again: " + sw.ElapsedMilliseconds + " ms");
                var pan = new SysPanel(rad); frames.Clear(); pan.Open(); await Task.Delay(2400); stat("panel"); Save(pan, wp, dir, "A-panel");
                var done = new List<string>(); Power.Probe = done.Add; pan.Pick("off"); await Task.Delay(250); Save(pan, wp, dir, "E-power"); pan.Ask(null); pan.Pick("restart"); pan.Shut(); pan.Confirm(); string before = done.Count.ToString();
                pan.Open(); pan.Pick("off"); pan.Confirm(); pan.Open(); pan.Pick("restart"); pan.Confirm(); pan.Open(); pan.Pick("sleep"); pan.Open(); pan.Pick("lock"); rep.Add("power: ran without a yes " + before + ", then " + string.Join(",", done)); await Task.Delay(300); pan.Close();
                var sws = new Switcher(); var chosen = new List<string>(); sws.Probe = x => chosen.Add(x.Title); var made = new List<Native.AppWin>(); int no = 0;
                foreach (var x in new[] { "Bài tập nhóm - Ghi chú|notes|1.78", "Chi tiêu tháng 12 - Bảng tính|sheet|1.78", "Lịch học - Trình duyệt|web|1.78", "Nhóm học tập - Tin nhắn|chat|0.7", "Hộp thư đến - Thư|mail|1.2", "Cửa sổ đang thu nhỏ - Nhạc|music|0", "Tài liệu - Tệp|files|1.5" })
                {
                    var q = x.Split((char)124); var aw = new Native.AppWin { H = new IntPtr(++no), Title = q[0], Exe = q[1], Key = q[1].ToLowerInvariant() }; made.Add(aw); double ar = double.Parse(q[2], System.Globalization.CultureInfo.InvariantCulture);
                    Switcher.Give(aw, ar == 0 ? null : Demo.Page(ar, no), Demo.Icon(q[1]));
                }
                frames.Clear(); sws.Begin(made, 1, false); await Task.Delay(900); stat("alt+tab open"); Save(sws, wp, dir, "K-stack"); sws.Do(TabDo.Next); await Task.Delay(90); Save(sws, wp, dir, "L-stack-moving"); frames.Clear(); await Task.Delay(400);
                for (int i = 0; i < 3; i++) { sws.Do(TabDo.Next); await Task.Delay(260); } stat("alt+tab slide"); await Task.Delay(400); Save(sws, wp, dir, "M-stack-later"); sws.Do(TabDo.Next); sws.Do(TabDo.Next); sws.Do(TabDo.Back); await Task.Delay(500); sws.Do(TabDo.Commit); await Task.Delay(500);
                chosen.Add(""); sws.Begin(made, 1, false); await Task.Delay(500); for (int i = 0; i < 9; i++) { sws.Do(TabDo.Next); await Task.Delay(120); } int looped = sws.Selected; sws.Cancel(); await Task.Delay(400); rep.Add("alt+tab ring: from 1, nine on of seven -> " + looped + (looped == 3 ? " ok" : " WRONG")); chosen.RemoveAt(chosen.Count - 1);
                foreach (int few in new[] { 2, 3 }) { sws.Begin(made.Take(few).ToList(), 1, false); await Task.Delay(900); Save(sws, wp, dir, "N-ring" + few); sws.Cancel(); await Task.Delay(400); }
                rep.Add("alt+tab: chose " + chosen.Last() + ", tray " + (sws.IsVisible ? "STILL THERE" : "gone")); sws.Begin(made, 1, false); await Task.Delay(20); sws.Do(TabDo.Commit); await Task.Delay(150); rep.Add("alt+tab quick tap: " + chosen.Last() + ", tray " + (sws.IsVisible ? "SHOWN" : "not shown"));
                var full_ = Demo.Page(1.78, 3); var bare = new RenderTargetBitmap(520, 292, 96, 96, PixelFormats.Pbgra32); int r1 = Switcher.Detail(full_), r0 = Switcher.Detail(bare); rep.Add("alt+tab pictures: detail " + r1 + " against " + r0 + " when empty, " + (Switcher.Emptied(r1, r0) && !Switcher.Emptied(r1, r1) ? "old one kept" : "WRONG"));
                sws.Begin(made, 1, true); await Task.Delay(300); int sofar = chosen.Count; sws.Do(TabDo.Cancel); await Task.Delay(500); rep.Add("alt+tab esc: " + (chosen.Count == sofar ? "nothing chosen" : "CHOSE") + ", tray " + (sws.IsVisible ? "STILL THERE" : "gone")); sws.Close(); frames.Clear();
                var dr = new DrivePanel(); var went = new List<string>(); dr.Probe = went.Add; frames.Clear(); dr.Open(); await Task.Delay(1600); stat("drives"); Save(dr, wp, dir, "J-drives");
                var had = DrivePanel.Read(); foreach (var b in dr.Boxes.ToArray()) { b.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseUpEvent }); }
                rep.Add("drives: " + had.Count + " read, taps open " + string.Join(" ", went) + ", then " + (dr.IsOpen ? "OPEN" : "closed")); await Task.Delay(500); rep.Add("drives hidden again: " + !dr.IsVisible); dr.Close();
                File.WriteAllLines(Path.Combine(dir, "frames.txt"), rep); app.Shutdown();
            };
            app.Run(); if (error != null) File.WriteAllText(Path.Combine(dir, "error.txt"), error); return error == null ? 0 : 1;
        }

        static void Save(Window w, BitmapSource wp, string dir, string name)
        {
            const double S = 1.25; var v = new DrawingVisual(); var c = (FrameworkElement)w.Content;
            using (var d = v.RenderOpen())
            {
                d.PushClip(new RectangleGeometry(new Rect(0, 0, w.Width, w.Height)));
                d.DrawImage(wp, new Rect(-w.Left, -w.Top, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight));
                var r = new RenderTargetBitmap((int)(w.Width * S), (int)(w.Height * S), 96 * S, 96 * S, PixelFormats.Pbgra32); r.Render(c); d.DrawImage(r, new Rect(0, 0, w.Width, w.Height));
            }
            var o = new RenderTargetBitmap((int)(w.Width * S), (int)(w.Height * S), 96 * S, 96 * S, PixelFormats.Pbgra32); o.Render(v);
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(o)); using (var f = File.Create(Path.Combine(dir, name + ".png"))) e.Save(f);
        }
    }
}
