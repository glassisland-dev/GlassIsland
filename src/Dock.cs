using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace GlassIsland
{
    /// <summary>What a drag on the home bar means. Pure logic, checked by --check.</summary>
    enum Swipe { None, Tap, Dock, Home, Switcher, Older, Newer }
    static class Gesture
    {
        public static Swipe Read(double dx, double dy, double speedUp, bool held)
        {
            double up = -dy;
            if (Math.Abs(dx) < 6 && Math.Abs(dy) < 6) return Swipe.Tap;
            if (Math.Abs(dx) > 40 && Math.Abs(dx) > up * 1.2) return dx > 0 ? Swipe.Older : Swipe.Newer;
            if (up > 50 && held) return Swipe.Switcher;
            if (up > 110 || (up > 45 && speedUp > 700)) return Swipe.Home;
            if (up > 16) return Swipe.Dock;
            return Swipe.None;
        }
    }

    class Dock : Window
    {
        const double W = 940, H = 210, DockH = 72; readonly double gap; readonly Settings cfg;
        class Item { public string Key, Launch, Name; public BitmapSource Icon; public List<IntPtr> Wins = new List<IntPtr>(); }

        readonly Grid dock = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Height = DockH };
        readonly Border dockShadow = new Border { CornerRadius = new CornerRadius(27), Background = Ui.White(.25), IsHitTestVisible = false };
        readonly GlassPanel glass = new GlassPanel(false) { Radius = 27 };
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 11, 0) };
        readonly Grid barHit = new Grid { Width = 230, Height = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Background = Ui.White(.005) };
        readonly Border bar = new Border { Width = 136, Height = 5, CornerRadius = new CornerRadius(2.5), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6), Background = Brushes.White };
        readonly Border hint = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 30), CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.FromArgb(205, 18, 18, 22)), BorderBrush = Ui.White(.22), BorderThickness = new Thickness(1), Padding = new Thickness(15, 6, 15, 7), IsHitTestVisible = false, Opacity = 0 };
        readonly TextBlock hintText = Ui.Text("", 13, 1, true);
        readonly Spring sy, sx, so, bx, by, bw, sh;
        readonly DispatcherTimer hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) }, hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();
        List<Item> pinned; string signature = ""; bool shown, desktop, quiet; IntPtr lastFront;
        List<Native.AppWin> cycle; int cycleAt; DateTime cycleTime;
        public Action<Point> MenuRequested; public Action PanelRequested;

        public Dock(Settings cfg)
        {
            this.cfg = cfg;
            gap = cfg.HomeBar ? 20 : 10; dock.Margin = new Thickness(0, 0, 0, gap); barHit.Visibility = cfg.HomeBar ? Visibility.Visible : Visibility.Collapsed;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; Width = W; Height = H; Title = "GlassIsland Dock";
            dockShadow.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = .3, RenderingBias = RenderingBias.Performance };
            bar.Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = .55, RenderingBias = RenderingBias.Performance };
            var dt = new TranslateTransform(); dock.RenderTransform = dt;
            dock.Children.Add(dockShadow); dock.Children.Add(glass); dock.Children.Add(row); dock.Background = Ui.White(.005); dock.Visibility = Visibility.Hidden;
            hint.Child = hintText; barHit.Children.Add(bar);
            var root = new Grid { ClipToBounds = true }; root.Children.Add(dock); root.Children.Add(hint); root.Children.Add(barHit); Content = root;

            var bt = new TranslateTransform(); bar.RenderTransform = bt;
            sy = new Spring(DockH + 40, v => { dt.Y = v; if (!shown && v > DockH + 30) dock.Visibility = Visibility.Hidden; }, .45, .74, .1);
            sx = new Spring(0, v => dt.X = v, .4, .7, .1);
            so = new Spring(0, v => { dock.Opacity = Math.Max(0, Math.Min(1, v)); if (quiet && v < .02) { quiet = false; dock.Visibility = Visibility.Hidden; sy.Snap(DockH + 40); sx.Snap(0); } }, .22, 1, .005);
            bx = new Spring(0, v => bt.X = v, .4, .6); by = new Spring(0, v => bt.Y = v, .4, .6); bw = new Spring(136, v => bar.Width = Math.Max(20, v), .35, .7);
            sh = new Spring(0, v => hint.Opacity = Math.Max(0, Math.Min(1, v)), .25, 1, .005);

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle; Native.MakeOverlay(h); HwndSource.FromHwnd(h).AddHook(Hook); Place();
            };
            hide.Tick += (s, e) => { hide.Stop(); if (!desktop && !dock.IsMouseOver && !barHit.IsMouseOver) HideDock(); };
            dock.MouseEnter += (s, e) => hide.Stop(); dock.MouseLeave += (s, e) => Later(900);
            dock.MouseRightButtonUp += Menu; barHit.MouseRightButtonUp += Menu;
            BarInput();
        }
        void Menu(object s, MouseButtonEventArgs e) { if (MenuRequested != null) MenuRequested(PointToScreen(e.GetPosition(this))); }

        public void Place()
        {
            // Over a hidden taskbar the dock sits on the real screen edge, on top of the app; the work area can lag behind.
            var wa = cfg.HideTaskbar ? new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight) : SystemParameters.WorkArea; double l = wa.Left + (wa.Width - W) / 2, t = wa.Bottom - H;
            if (Math.Abs(Left - l) > .5 || double.IsNaN(Left)) Left = l; if (Math.Abs(Top - t) > .5 || double.IsNaN(Top)) Top = t;
        }

        /// <summary>Called whenever the front window may have changed. On the desktop the dock stays, inside apps it tucks away.</summary>
        public void Front(IntPtr h, bool isDesktop)
        {
            if (h != lastFront && shown && !isDesktop) Later(Math.Max(500, keep - Environment.TickCount));
            lastFront = h;
            if (isDesktop != desktop)
            {
                desktop = isDesktop;
                if (desktop) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; t.Tick += (s, e) => { t.Stop(); if (desktop) ShowDock(); }; t.Start(); }
                else Later(Math.Max(500, keep - Environment.TickCount));
            }
            if (shown) Rebuild();
        }

        void Later(int ms) { hide.Stop(); hide.Interval = Demo.Ms(ms); hide.Start(); }
        public bool Shown { get { return shown; } }
        public bool OnDesktop { get { return desktop; } }
        /// <summary>Opened by a swipe or the screen edge: closes by itself if the pointer never comes near.</summary>
        int keep = Environment.TickCount;      // a dock the user just asked for outlives a change of the front window
        public void Call(int ms) { keep = Environment.TickCount + ms; if (shown) { sy.V = -240; if (Math.Abs(sy.X) < .2) sy.X = -.2; sy.To(0); } else ShowDock(); if (!desktop && !dock.IsMouseOver) Later(ms); }

        public void ShowDock()
        {
            if (shown) return;
            Rebuild(); shown = true; quiet = false;
            if (dock.Visibility != Visibility.Visible)
            {
                dock.Visibility = Visibility.Hidden; UpdateLayout();
                double sc = VisualTreeHelper.GetDpi(this).DpiScaleX, dw = Math.Max(60, dock.ActualWidth);
                glass.SetBackdrop(Glass.Behind(new Rect(Left + (W - dw) / 2, Top + H - gap - DockH, dw, DockH), sc));
            }
            dock.Visibility = Visibility.Visible; Back();
        }
        void Back() { sx.Tune(.45, .62); sy.Tune(.45, .74); so.To(1); sx.To(0); sy.To(0); }

        /// <summary>Four-finger swipe in progress: the dock drifts along with the fingers and fades by how far they went.</summary>
        public void Lean(double dx, double dy)
        {
            if (!shown) return; hide.Stop(); Hint(null);
            bool side = Math.Abs(dx) > Math.Abs(dy); double p = Math.Min(1, (side ? Math.Abs(dx) : Math.Max(0, -dy)) / .35);
            sx.Tune(.16, 1); sy.Tune(.18, 1); sx.To(side ? Rubber(dx * 420, 130) : 0); sy.To(side ? 0 : p * 54); so.To(1 - .8 * p);
        }
        /// <summary>Fingers lifted: gone if Windows switched, otherwise it swings back.</summary>
        public void LetGo(bool switched) { if (!shown) return; if (switched) Quiet(); else { Back(); if (!desktop) Later(900); } }
        public void HideDock() { if (!shown) return; shown = false; sy.Tune(.45, .74); so.To(0); sy.To(DockH + 40); }

        /// <summary>Fades away in place while Windows animates Task View or a desktop switch. The next Front() decides again and takes a fresh backdrop.</summary>
        public void Quiet()
        {
            desktop = false; hide.Stop(); Hint(null); if (!shown) return;
            shown = false; quiet = true; so.To(0);
        }

        // ---------- items ----------
        BitmapSource IconFor(string key, string path)
        {
            BitmapSource b; if (!icons.TryGetValue(key, out b)) icons[key] = b = Native.Icon(path, 80); return b;
        }
        List<Item> Pinned()
        {
            if (Demo.On) return Demo.Pins.Select(x => new Item { Key = x[0], Launch = x[0], Name = x[1], Icon = Demo.Icon(x[0]) }).ToList();
            var l = new List<Item>(); var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var ex = Path.Combine(win, "explorer.exe"); l.Add(new Item { Key = ex.ToLowerInvariant(), Launch = ex, Name = "File Explorer", Icon = IconFor(ex, ex) });
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (Directory.Exists(dir))
                {
                    dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    foreach (var f in Directory.GetFiles(dir, "*.lnk"))
                    {
                        string target = sh.CreateShortcut(f).TargetPath; var key = (string.IsNullOrEmpty(target) ? f : target).ToLowerInvariant();
                        if (l.Any(i => i.Key == key)) continue;
                        l.Add(new Item { Key = key, Launch = f, Name = Path.GetFileNameWithoutExtension(f), Icon = IconFor(key, string.IsNullOrEmpty(target) || !File.Exists(target) ? f : target) });
                    }
                }
            }
            catch (Exception e) { Log.Write("pins: " + e.Message); }
            return l;
        }

        void Rebuild()
        {
            if (pinned == null) pinned = Pinned();
            var items = pinned.Select(p => new Item { Key = p.Key, Launch = p.Launch, Name = p.Name, Icon = p.Icon }).ToList(); int fixedCount = items.Count;
            foreach (var w in Native.AppWindows().AsEnumerable().Reverse())
            {
                var it = items.FirstOrDefault(i => i.Key == w.Key);
                if (it == null)
                {
                    if (items.Count >= 12) continue;
                    it = new Item { Key = w.Key, Name = w.Title, Icon = IconFor(w.Key, w.Aumid != null ? "shell:AppsFolder\\" + w.Aumid : w.Exe) }; items.Add(it);
                }
                it.Wins.Insert(0, w.H);
            }
            // Keep running apps in a stable order rather than in order of last use.
            var running = items.Skip(fixedCount).OrderBy(i => i.Key, StringComparer.Ordinal).ToList(); items = items.Take(fixedCount).Concat(running).ToList();
            var sig = string.Join("|", items.Select(i => i.Key + ":" + string.Join(",", i.Wins.OrderBy(x => x.ToInt64()))));
            if (sig == signature) return; signature = sig;
            row.Children.Clear(); badges.Clear();
            row.Children.Add(Tile(StartIcon(), "Tất cả ứng dụng", false, () => { Native.PressWinKey(); }));
            for (int i = 0; i < items.Count; i++)
            {
                if (i == fixedCount) row.Children.Add(new Border { Width = 1, Height = 38, Margin = new Thickness(5, 0, 5, 0), Background = new SolidColorBrush(Color.FromArgb(55, 0, 0, 0)) });
                var it = items[i];
                UIElement ic = it.Icon != null ? (UIElement)new Image { Source = it.Icon, Width = 34, Height = 34 } : new TextBlock { Text = it.Name.Substring(0, 1).ToUpper(), FontSize = 22, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (ic is Image) RenderOptions.SetBitmapScalingMode(ic, BitmapScalingMode.HighQuality);
                row.Children.Add(Tile(ic, it.Name, it.Wins.Count > 0, () => Open(it), p => AppMenu(it, p), it.Wins.Count == 0 ? (Action<Point>)null : p => CloseFrom(it, p)));
            }
            row.Children.Add(Tile(PanelIcon(), "Bảng điều khiển", false, () => { if (PanelRequested != null) PanelRequested(); }));
        }
        static UIElement PanelIcon() { var t = Ui.Glyph("\uE9E9", 23); t.Foreground = new SolidColorBrush(Color.FromRgb(60, 64, 72)); return t; }
        static UIElement StartIcon()
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 2, Width = 30, Height = 30 };
            var c = new[] { Color.FromRgb(255, 105, 97), Color.FromRgb(255, 179, 64), Color.FromRgb(72, 199, 116), Color.FromRgb(64, 145, 255) };
            foreach (var x in c) g.Children.Add(new Border { Margin = new Thickness(1.5), CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(x) });
            return g;
        }

        UIElement Tile(UIElement content, string name, bool running, Action click, Action<Point> menu = null, Action<Point> close = null)
        {
            var sc = new ScaleTransform(1, 1); var tr = new TranslateTransform(); var tg = new TransformGroup(); tg.Children.Add(sc); tg.Children.Add(tr);
            var b = new Border
            {
                Width = 48, Height = 48, CornerRadius = new CornerRadius(13), Child = content, RenderTransform = tg, RenderTransformOrigin = new Point(.5, .9),
                Background = new LinearGradientBrush(Color.FromArgb(225, 255, 255, 255), Color.FromArgb(150, 255, 255, 255), 90), BorderBrush = Ui.White(.75), BorderThickness = new Thickness(.8)
            };
            var g = new Grid { Width = 56, Height = DockH, Background = Ui.White(.005) }; g.Children.Add(b); b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(0, 0, 0, 2);
            if (running) g.Children.Add(new Border { Width = 4.5, Height = 4.5, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(190, 20, 20, 25)), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });
            var ss = new Spring(1, v => sc.ScaleX = sc.ScaleY = v, .32, .55, .001); var sp = new Spring(0, v => tr.Y = v, .34, .45);
            g.MouseEnter += (s, e) => { ss.To(1.13); Hint(name); };
            g.MouseLeave += (s, e) => { ss.To(1); Hint(null); };
            if (close != null)
            {
                // Shows up after a short rest on the tile, so a quick click on the icon never lands on it.
                var x = new Border { Width = 21, Height = 21, CornerRadius = new CornerRadius(10.5), Background = new SolidColorBrush(Color.FromRgb(44, 46, 54)), BorderBrush = Ui.White(.85), BorderThickness = new Thickness(1.2), Child = Ui.Glyph("\uE711", 8.5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0), Opacity = 0 };
                g.Children.Add(x); badges.Add(x);
                g.MouseEnter += (s, e) => Badge(x, true); g.MouseLeave += (s, e) => Badge(x, false);
                x.MouseEnter += (s, e) => { if (x.Opacity > .5) { x.Background = new SolidColorBrush(Color.FromRgb(255, 69, 58)); Hint("Đóng " + name); } }; x.MouseLeave += (s, e) => { x.Background = new SolidColorBrush(Color.FromRgb(44, 46, 54)); Hint(name); };
                x.MouseLeftButtonDown += (s, e) => { if (x.Opacity > .5) e.Handled = true; };
                x.MouseLeftButtonUp += (s, e) => { if (x.Opacity <= .5) return; e.Handled = true; Hint(null); close(g.PointToScreen(e.GetPosition(g))); };
            }
            // An app tile has its own menu; without this the click reached the dock and offered to quit GlassIsland itself.
            if (menu != null) g.MouseRightButtonUp += (s, e) => { e.Handled = true; Hint(null); menu(g.PointToScreen(e.GetPosition(g))); };
            g.MouseLeftButtonDown += (s, e) => { ss.To(.84); e.Handled = true; };
            g.MouseLeftButtonUp += (s, e) => { ss.To(1.05); sp.V = -260; sp.To(0); if (Math.Abs(sp.X) < .02) { sp.X = -.1; sp.V = -260; sp.To(0); } e.Handled = true; Hint(null); click(); };
            return g;
        }

        static void Badge(Border x, bool on) { x.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, Demo.Ms(130)) { BeginTime = Demo.Ms(on ? 280 : 0) }); }
        readonly List<Border> badges = new List<Border>(); public Action<string> CloseProbe;
        public List<Border> Badges { get { return badges; } }
        public void ShowBadges() { foreach (var b in badges) Badge(b, true); }
        void CloseFrom(Item it, Point p)
        {
            if (CloseProbe != null) { CloseProbe(it.Name); return; }
            if (it.Wins.Count == 1) { Log.Write("close from dock"); Native.CloseAndCheck(it.Wins[0]); } else AppMenu(it, p);
        }

        public Action<string> MenuProbe; WF.ContextMenuStrip appMenu;
        public IEnumerable<UIElement> Tiles { get { return row.Children.OfType<Grid>(); } }
        void AppMenu(Item it, Point p)
        {
            if (MenuProbe != null) { MenuProbe(it.Name); return; }
            string name = it.Launch != null || !it.Key.Contains(":\\") ? it.Name : AppName(it.Key, it.Name); if (name.Length > 40) name = name.Substring(0, 39) + "…";
            if (appMenu != null) appMenu.Dispose(); var m = appMenu = new WF.ContextMenuStrip(); Action<string, Action> add = (s, a) => m.Items.Add(s.Replace("&", "&&")).Click += (x, e) => a();
            m.Items.Add(new WF.ToolStripMenuItem(name.Replace("&", "&&")) { Enabled = false }); m.Items.Add(new WF.ToolStripSeparator());
            if (it.Wins.Count == 0) add("Mở", () => Open(it));
            else
            {
                add("Chuyển tới", () => Native.Activate(it.Wins[0])); add("Thu nhỏ", () => { foreach (var w in it.Wins) Native.ShowWindowAsync(w, 6); });
                m.Items.Add(new WF.ToolStripSeparator());
                if (it.Wins.Count == 1) add("Đóng cửa sổ", () => Native.CloseAndCheck(it.Wins[0]));
                else
                {
                    foreach (var w in it.Wins.Take(10)) { var h = w; var t = Native.TitleOf(h); add("✕  " + (t.Length > 48 ? t.Substring(0, 47) + "…" : t), () => Native.CloseAndCheck(h)); }
                    add("Đóng cả " + it.Wins.Count + " cửa sổ", () => { foreach (var w in it.Wins) Native.CloseWindow(w); }); m.Items.Add(new WF.ToolStripSeparator());
                }
            }
            if (Native.CanQuit(it.Key)) add("Thoát hẳn " + name, async () =>
            {
                if (!Native.Ask("Thoát hẳn " + name + "?\n\nỨng dụng sẽ ngừng chạy nền và không gửi thông báo nữa. Các ứng dụng khác không bị ảnh hưởng.")) return;
                bool ok = await Native.QuitApp(it.Key); Log.Write("quit " + System.IO.Path.GetFileName(it.Key) + ": " + (ok ? "done" : "a window stayed open"));
            });
            m.Show((int)p.X, (int)p.Y);
        }
        static string AppName(string exe, string fallback) { try { var d = FileVersionInfo.GetVersionInfo(exe).FileDescription; return string.IsNullOrWhiteSpace(d) ? fallback : d.Trim(); } catch (FileNotFoundException) { return fallback; } }

        void Open(Item it)
        {
            keep = Environment.TickCount; if (CloseProbe != null) { CloseProbe("opened " + it.Name); return; }      // tests never touch real windows
            try
            {
                if (it.Wins.Count == 0) { if (it.Launch != null) Process.Start(new ProcessStartInfo(it.Launch) { UseShellExecute = true }); }
                else
                {
                    int i = it.Wins.IndexOf(lastFront);
                    if (i >= 0 && it.Wins.Count == 1) Native.ShowWindowAsync(lastFront, 6);
                    else Native.Activate(it.Wins[i >= 0 ? (i + 1) % it.Wins.Count : 0]);
                }
            }
            catch (Exception e) { Log.Write("open: " + e.Message); }
        }

        void Hint(string s)
        {
            if (s == null) { sh.To(0); return; }
            hint.Margin = new Thickness(0, 0, 0, shown ? DockH + gap + 14 : 30); hintText.Text = s.Length > 48 ? s.Substring(0, 47) + "…" : s; sh.To(1);
        }

        // ---------- home bar ----------
        void BarInput()
        {
            bool down = false, held = false; Point start = new Point(), lp = new Point(); DateTime lt = DateTime.MinValue; double speed = 0, dx = 0, dy = 0;
            hold.Tick += (s, e) => { hold.Stop(); if (down) { held = true; Preview(dx, dy, speed, held); } };
            barHit.MouseEnter += (s, e) => { hide.Stop(); if (!down) bw.To(156); };
            barHit.MouseLeave += (s, e) => { if (!down) bw.To(136); if (shown) Later(900); };
            barHit.MouseLeftButtonDown += (s, e) => { down = true; held = false; speed = dx = dy = 0; start = lp = e.GetPosition(this); lt = DateTime.Now; barHit.CaptureMouse(); bw.To(124); hold.Stop(); hold.Start(); };
            barHit.MouseMove += (s, e) =>
            {
                if (!down) return;
                var p = e.GetPosition(this); var now = DateTime.Now; double t = (now - lt).TotalSeconds;
                if (t > .008) { speed = speed * .5 + (lp.Y - p.Y) / t * .5; if ((p - lp).Length > 3) { held = false; hold.Stop(); hold.Start(); } lp = p; lt = now; }
                dx = p.X - start.X; dy = p.Y - start.Y;
                bx.To(Rubber(dx, 150)); by.To(Math.Min(0, Rubber(dy, 90))); bw.To(136 - Math.Min(50, Math.Abs(dy) * .3) + Math.Min(30, Math.Abs(dx) * .15));
                Preview(dx, dy, speed, held);
            };
            barHit.MouseLeftButtonUp += (s, e) =>
            {
                if (!down) return; down = false; hold.Stop(); barHit.ReleaseMouseCapture();
                if ((DateTime.Now - lt).TotalMilliseconds > 90) speed = 0;
                Reset(); Do(Gesture.Read(dx, dy, speed, held));
            };
            barHit.LostMouseCapture += (s, e) => { if (down) { down = false; hold.Stop(); Reset(); } };
            barHit.MouseWheel += (s, e) => { if (e.Delta > 0) ShowDock(); else if (!desktop) HideDock(); };
        }
        void Reset() { bx.To(0); by.To(0); bw.To(136); Hint(null); }
        static double Rubber(double d, double max) { return Math.Sign(d) * max * (1 - 1 / (Math.Abs(d) * .55 / max + 1)); }

        void Preview(double dx, double dy, double speed, bool held)
        {
            switch (Gesture.Read(dx, dy, 0, held))
            {
                case Swipe.Home: Hint("Màn hình chính"); break;
                case Swipe.Switcher: Hint("Đa nhiệm"); break;
                case Swipe.Older: Hint(Peek(1)); break;
                case Swipe.Newer: Hint(Peek(-1)); break;
                default: Hint(null); break;
            }
        }

        // Order is frozen for a few seconds so repeated swipes walk through apps, as on iPhone.
        int Cycle(int step)
        {
            if (cycle == null || (DateTime.Now - cycleTime).TotalSeconds > 4 || cycle.Count == 0)
            {
                cycle = Native.AppWindows().Where(w => !Native.IsIconic(w.H)).ToList();
                cycleAt = desktop ? -1 : Math.Max(0, cycle.FindIndex(w => w.H == lastFront));
            }
            cycleTime = DateTime.Now; int n = cycleAt + step; return n >= 0 && n < cycle.Count ? n : -1;
        }
        string Peek(int step) { int n = Cycle(step); return n < 0 ? "Hết ứng dụng" : cycle[n].Title; }
        void Switch(int step) { int n = Cycle(step); if (n < 0) return; cycleAt = n; Native.Activate(cycle[n].H); }

        public void Do(Swipe g)
        {
            try
            {
                switch (g)
                {
                    case Swipe.Tap: if (shown && !desktop) HideDock(); else ShowDock(); hide.Stop(); break;
                    case Swipe.Dock: ShowDock(); break;
                    case Swipe.Home: { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); sh.ToggleDesktop(); break; }
                    case Swipe.Switcher: Native.PressWinTab(); break;
                    case Swipe.Older: Switch(1); break;
                    case Swipe.Newer: Switch(-1); break;
                }
            }
            catch (Exception e) { Log.Write("gesture " + g + ": " + e.Message); }
        }

        // Two-finger sideways swipe on the touchpad while over the home bar.
        double hw; DateTime hwAt, hwDone;
        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg != 0x020E || !barHit.IsMouseOver) return IntPtr.Zero;
            handled = true; var now = DateTime.Now; if ((now - hwAt).TotalMilliseconds > 250) hw = 0; hwAt = now;
            if ((now - hwDone).TotalMilliseconds < 600) return IntPtr.Zero;
            hw += (short)((wp.ToInt64() >> 16) & 0xffff);
            if (Math.Abs(hw) >= 120) { hwDone = now; Do(hw > 0 ? Swipe.Newer : Swipe.Older); bx.V = hw > 0 ? -500 : 500; bx.X += .1; bx.To(0); hw = 0; }
            return IntPtr.Zero;
        }
    }
}
