using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GlassIsland
{
    enum TabDo { None, Next, Back, Commit, Cancel }

    /// <summary>Decides which keys belong to the switcher. Pure logic, checked by --check.</summary>
    class TabKeys
    {
        public bool Open; bool esc;
        const int Tab = 9, Esc = 27, Left = 37, Right = 39;
        /// <summary>True if the key must not reach the app in front.</summary>
        public bool Feed(int vk, bool down, bool alt, bool shift, bool other, bool allowed, out TabDo d)
        {
            d = TabDo.None;
            if (vk == 0x12 || vk == 0xA4 || vk == 0xA5) { if (!down && Open) { Open = false; d = TabDo.Commit; } return false; }      // the app has seen Alt go down, so it must see it come up
            if (vk == Tab && down && (Open || alt && !other && allowed)) { Open = true; d = shift ? TabDo.Back : TabDo.Next; return true; }
            if (vk == Esc && !down && esc) { esc = false; return true; }
            if (!Open) return false;
            if (vk == Tab) return true;
            if (vk == Esc) { if (down) { Open = false; esc = true; d = TabDo.Cancel; } return true; }
            if (vk == Left || vk == Right) { if (down) d = vk == Left ? TabDo.Back : TabDo.Next; return true; }
            return false;
        }
    }

    /// <summary>
    /// Takes over Alt+Tab. Windows offers no other way than a keyboard hook, so it runs on a thread of its own, looks only at Alt, Tab, Esc and
    /// the arrows, and keeps or passes on nothing else. Without this program running, Alt+Tab is Windows' own again.
    /// </summary>
    class AltTab
    {
        [StructLayout(LayoutKind.Sequential)] struct KEY { public int vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }
        delegate IntPtr Proc(int code, IntPtr w, ref KEY k);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, ref KEY k);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint m, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte sc, uint f, UIntPtr x);

        readonly TabKeys keys = new TabKeys(); readonly Dispatcher ui; readonly Action<TabDo> act; Proc proc; IntPtr hook; uint thread;
        /// <summary>Off in full-screen games and behind the lock screen: there Alt+Tab stays with Windows.</summary>
        public volatile bool Allowed;
        public AltTab(Dispatcher d, Action<TabDo> a) { ui = d; act = a; }
        public void Start() { new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest }.Start(); }
        /// <summary>Windows drops a hook without a word if it was ever slow to answer, so it is set again now and then.</summary>
        public void Renew() { if (thread != 0) PostThreadMessage(thread, 0x400, IntPtr.Zero, IntPtr.Zero); }
        public void Forget() { keys.Open = false; }
        public static bool AltHeld { get { return Down(0x12); } }
        /// <summary>A key without meaning between Alt down and up, so the app does not take the lone Alt as "open the menu".</summary>
        public static void Mask() { keybd_event(0xE8, 0, 0, UIntPtr.Zero); keybd_event(0xE8, 0, 2, UIntPtr.Zero); }
        static bool Down(int vk) { return GetAsyncKeyState(vk) < 0; }

        void Run()
        {
            thread = GetCurrentThreadId(); proc = Key; Set(); MSG m;
            while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) if (m.m == 0x400) Set();
        }
        void Set() { var n = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0); if (n == IntPtr.Zero) { Log.Write("alt+tab: no hook, " + Marshal.GetLastWin32Error()); return; } if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = n; }
        static int late;
        /// <summary>The longest a key press had to wait for this hook since the last call, in ms. Only the time, not which key.</summary>
        public static int Late() { return Interlocked.Exchange(ref late, 0); }
        IntPtr Key(int code, IntPtr w, ref KEY k)
        {
            if (k.time != 0) { int ms = Environment.TickCount - k.time; if (ms > late && ms < 60000) late = ms; }
            if (code == 0 && (keys.Open || k.vk == 9 || k.vk == 27))
            {
                TabDo d; bool down = (k.flags & 0x80) == 0, mine = keys.Feed(k.vk, down, (k.flags & 0x20) != 0, Down(0x10), Down(0x11) || Down(0x5B) || Down(0x5C), Allowed, out d);
                if (d != TabDo.None) ui.BeginInvoke(DispatcherPriority.Send, act, d);
                if (mine) return new IntPtr(1);
            }
            return CallNextHookEx(hook, code, w, ref k);
        }
    }

    /// <summary>Alt+Tab as a glass tray: the windows are cards on a ring, the chosen one in front, the others behind it. The ring turns without end.</summary>
    class Switcher : Window
    {
        const double H = 430, CardH = 236, CardW = 404, CardTop = 64, Pad = 24; const int Most = 14;
        class Card { public Native.AppWin Win; public Grid Root; public ScaleTransform S = new ScaleTransform(1, 1); public TranslateTransform T = new TranslateTransform(); public Border Shot, Dim, Chip; public Image Big; public int Z = -1; }
        readonly GlassPanel glass = new GlassPanel(true) { Radius = 40, TintOpacity = .5 };
        readonly Grid card = new Grid { Height = H, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Pad, 0, 0), RenderTransformOrigin = new Point(.5, .5) }, stage = new Grid();
        readonly RectangleGeometry clip = new RectangleGeometry { RadiusX = 40, RadiusY = 40 }; readonly ScaleTransform pop = new ScaleTransform(1, 1);
        readonly TextBlock title = Ui.Text("", 15, 1, true); readonly StackPanel chips = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 16) };
        readonly Spring pos, fade, grow; readonly DispatcherTimer wait = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(70) }, guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        readonly List<Card> cards = new List<Card>(); List<Native.AppWin> wins = new List<Native.AppWin>(); int sel, turn, round; bool active, shown;
        static readonly Dictionary<IntPtr, BitmapSource> shots = new Dictionary<IntPtr, BitmapSource>(); static readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();
        public Action<Native.AppWin> Probe; public Action Closed_; public int Selected { get { return sel; } } public bool Active { get { return active; } }

        public Switcher()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Title = "GlassIsland Switcher"; Width = 700; Height = H + Pad * 2;
            SourceInitialized += (s, e) => Native.MakeOverlay(new WindowInteropHelper(this).Handle);
            for (int i = 1; i <= 7; i++) card.Children.Add(new Border { Margin = new Thickness(-i * 1.7, -i * 1.7 + 4, -i * 1.7, -i * 1.7 - 4), CornerRadius = new CornerRadius(40 + i * 1.7), Background = new SolidColorBrush(Color.FromArgb((byte)(17 - i * 1.6), 0, 0, 0)), IsHitTestVisible = false });
            card.Children.Add(glass); stage.Clip = clip; stage.Background = Ui.White(.005); card.Children.Add(stage); card.RenderTransform = pop;
            title.HorizontalAlignment = HorizontalAlignment.Center; title.VerticalAlignment = VerticalAlignment.Bottom; title.Margin = new Thickness(40, 0, 40, 74); card.Children.Add(title); card.Children.Add(chips); Content = new Grid { Children = { card } };
            pos = new Spring(0, x => Arrange(x), .36, .84, .002); grow = new Spring(1, x => pop.ScaleX = pop.ScaleY = x, .34, .72, .001);
            fade = new Spring(0, x => { card.Opacity = Math.Max(0, Math.Min(1, x)); if (!shown && x < .02 && IsVisible) { Hide(); Clear(); } }, .16, 1, .005);
            wait.Tick += (s, e) => { wait.Stop(); if (active) Reveal(); };
            guard.Tick += (s, e) => { if (Probe == null && active && !AltTab.AltHeld) { if (Closed_ != null) Closed_(); Commit(); } };      // Alt was let go where we could not see it
            MouseWheel += (s, e) => { if (active) Step(e.Delta < 0 ? 1 : -1); };
        }

        // ---------- keys ----------
        public void Do(TabDo d)
        {
            if (d == TabDo.Commit) Commit(); else if (d == TabDo.Cancel) Cancel(); else if (active) Step(d == TabDo.Next ? 1 : -1); else Begin(d == TabDo.Back);
        }
        void Begin(bool back) { AltTab.Mask(); var f = Native.GetForegroundWindow(); var l = Native.AppWindows(); if (l.Count > Most) l.RemoveRange(Most, l.Count - Most); Begin(l, l.Count > 0 && l[0].H == f ? 1 : 0, back); }
        /// <summary>A quick tap switches at once. Only if Alt stays down does the tray appear.</summary>
        public void Begin(List<Native.AppWin> l, int first, bool back)
        {
            if (l.Count == 0) return; wins = l; active = true; round++; sel = back ? l.Count - 1 : Math.Min(first, l.Count - 1); wait.Start(); guard.Start();
            foreach (var h in shots.Keys.Where(h => !l.Any(w => w.H == h)).ToList()) { shots.Remove(h); richness.Remove(h); }
            if (Probe != null) return; Shoot(round, l); foreach (var w in l) IconOf(w);      // icons on this thread: the shell sometimes returns none on others
        }
        void Step(int by)
        {
            int n = wins.Count; if (n < 2) return; turn += by; sel = (turn % n + n) % n; if (shown) { pos.To(turn); Label(); }
        }
        void Commit() { if (!active) return; var w = wins[sel]; End(); if (shown) { shown = false; grow.To(1.05); fade.To(0); } if (Probe != null) Probe(w); else Native.Activate(w.H); }
        public void Cancel() { if (!active) return; End(); if (shown) { shown = false; grow.To(.96); fade.To(0); } }
        void End() { active = false; wait.Stop(); guard.Stop(); }

        // ---------- pictures ----------
        /// <summary>Pictures come in from the front of the stack to the back, two at a time. They stay in memory and go when their window does.</summary>
        void Shoot(int r, List<Native.AppWin> l)
        {
            var q = new Queue<Native.AppWin>(l.OrderBy(w => l.IndexOf(w) == sel ? -1 : l.IndexOf(w)));
            for (int i = 0; i < 2; i++) Task.Run(() =>
            {
                while (r == round)
                {
                    Native.AppWin w; lock (q) { if (q.Count == 0) return; w = q.Dequeue(); }
                    var p = Native.Snapshot(w.H, 520, 300); if (p == null) continue; int rich = Detail(p);
                    Dispatcher.BeginInvoke(new Action(() => { if (!Keep(w.H, p, rich)) return; var c = cards.Find(x => x.Win.H == w.H); if (c != null) Paint(c, p, true); }));
                }
            });
        }
        static BitmapSource IconOf(Native.AppWin w)
        {
            BitmapSource i; lock (icons) if (icons.TryGetValue(w.Key, out i)) return i;
            i = Native.Icon(w.Aumid != null ? "shell:AppsFolder\\" + w.Aumid : w.Exe, 96); if (i != null) lock (icons) icons[w.Key] = i; return i;
        }
        static readonly Dictionary<IntPtr, int> richness = new Dictionary<IntPtr, int>();
        /// <summary>Browsers stop drawing a page nobody can see and then hand out an empty one. The earlier picture stays if the new one has lost most of its content.</summary>
        static bool Keep(IntPtr h, BitmapSource p, int rich)
        {
            int had; if (shots.ContainsKey(h) && richness.TryGetValue(h, out had) && h != Native.GetForegroundWindow() && Emptied(had, rich)) return false;
            shots[h] = p; richness[h] = rich; return true;
        }
        public static bool Emptied(int had, int now) { return had > 15 && now < had * .55; }
        /// <summary>How much there is to see: neighbouring points that differ, on a coarse grid.</summary>
        public static int Detail(BitmapSource p)
        {
            int w = p.PixelWidth, h = p.PixelHeight, s = w * 4, n = 0; var b = new byte[s * h]; p.CopyPixels(b, s, 0);
            for (int y = 2; y < h - 2; y += 5) for (int x = 2; x < w - 6; x += 5) { int i = y * s + x * 4; if (Math.Abs(b[i] - b[i + 8]) + Math.Abs(b[i + 1] - b[i + 9]) + Math.Abs(b[i + 2] - b[i + 10]) > 36) n++; }
            return n;
        }
        static BitmapSource KnownIcon(Native.AppWin w) { BitmapSource i; lock (icons) return icons.TryGetValue(w.Key, out i) ? i : null; }
        IntPtr seen; readonly DispatcherTimer later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) }; bool hooked;
        /// <summary>A window that has settled in front gets its picture taken, so there is one to show if it is minimized later.</summary>
        public void Seen(IntPtr h)
        {
            if (!hooked) { hooked = true; later.Tick += async (s, e) => { later.Stop(); var w = seen; if (active || Native.GetForegroundWindow() != w) return; var p = await Task.Run(() => Native.Snapshot(w, 520, 300)); if (p != null) Keep(w, p, Detail(p)); }; }
            seen = h; later.Stop(); later.Start();
        }
        public static void Give(Native.AppWin w, BitmapSource p, BitmapSource icon) { if (p != null) shots[w.H] = p; lock (icons) icons[w.Key] = icon; }

        // ---------- cards ----------
        void Clear() { cards.Clear(); stage.Children.Clear(); chips.Children.Clear(); }
        public struct Spot { public double X, Y, S, Near, Off; }
        static double Radius(int n) { return Math.Min(400, 250 + 30 * n); }
        /// <summary>Place on the ring for a card d steps from the front, n cards in all. Repeats every n steps without a jump.</summary>
        public static Spot Place(double d, int n)
        {
            if (n < 2) return new Spot { S = 1, Near = 1 }; d -= n * Math.Round(d / n); double t = 2 * Math.PI * d / n, near = (1 + Math.Cos(t)) / 2, off = Math.Min(1, Math.Abs(d));
            // With an even number the far end leans to the right, or the last window would hide exactly behind the first.
            return new Spot { X = Radius(n) * Math.Sin(t - (1 - near) * (n % 2 == 0 ? 2.0 / n : 0)), Y = -100 * (1 - near), S = (.58 + .42 * Math.Pow(near, 1.6)) * (1 - .12 * off), Near = near, Off = off };
        }

        void Reveal()
        {
            Clear(); var screen = new Size(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight); int n = wins.Count;
            double w = Math.Min(Math.Min(1180, screen.Width - 80), n < 2 ? 560 : 2 * (Radius(n) + 160)); card.Width = w; clip.Rect = new Rect(0, 0, w, H);
            Width = w + Pad * 2; Left = (screen.Width - Width) / 2; Top = (screen.Height - Height) / 2;
            if (!IsVisible) glass.SetBackdrop(Glass.Behind(new Rect(Left + Pad, Top + Pad, w, H), PresentationSource.FromVisual(this) == null ? Native.Scale() : VisualTreeHelper.GetDpi(this).DpiScaleX));
            foreach (var x in wins) Add(x);
            shown = true; turn = sel; pos.Snap(sel == 0 || n < 2 ? sel : sel - .55); Label(); grow.Snap(.94); fade.Snap(Math.Max(.03, fade.X)); Show();
            // Only once everything is drawn: building the cards must not eat the first frames of the movement.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (!shown) return; pos.To(turn); grow.To(1); fade.To(1); }));
        }

        void Add(Native.AppWin w)
        {
            int at = cards.Count; var c = new Card { Win = w }; BitmapSource shot; shots.TryGetValue(w.H, out shot); double cw = CardW, ch = CardH;
            if (shot != null) { double r = (double)shot.PixelWidth / shot.PixelHeight; cw = Math.Max(150, Math.Min(CardW, CardH * r)); ch = Math.Max(120, Math.Min(CardH, cw / r)); }
            // Everything that stands still is one cached picture, so sliding and scaling cost next to nothing.
            var still = new Grid(); for (int i = 1; i <= 4; i++) still.Children.Add(new Border { Margin = new Thickness(-i * 2.6, -i * 2.6 + 5, -i * 2.6, -i * 2.6 - 5), CornerRadius = new CornerRadius(16 + i * 2.6), Background = new SolidColorBrush(Color.FromArgb((byte)(34 - i * 6), 0, 0, 0)) });
            still.Children.Add(new Border { CornerRadius = new CornerRadius(16), Background = new LinearGradientBrush(Color.FromRgb(96, 108, 124), Color.FromRgb(58, 66, 78), 90) });
            c.Big = new Image { Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(c.Big, BitmapScalingMode.HighQuality); still.Children.Add(c.Big);
            c.Shot = new Border { CornerRadius = new CornerRadius(16), Opacity = 0 }; still.Children.Add(c.Shot); still.Children.Add(new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1.2), BorderBrush = Ui.White(.34) });
            still.CacheMode = new BitmapCache(1.25) { EnableClearType = false };
            c.Dim = new Border { CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.FromRgb(16, 20, 28)), Opacity = 0, IsHitTestVisible = false };
            var t = new TransformGroup(); t.Children.Add(c.S); t.Children.Add(c.T); c.Root = new Grid { Width = cw, Height = ch, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, CardTop + (CardH - ch) / 2, 0, 0), RenderTransformOrigin = new Point(.5, .5), RenderTransform = t };
            c.Root.Children.Add(still); c.Root.Children.Add(c.Dim); c.Root.MouseLeftButtonUp += (s, e) => Pick(at); stage.Children.Add(c.Root);
            var ci = new Image { Width = 28, Height = 28 }; RenderOptions.SetBitmapScalingMode(ci, BitmapScalingMode.HighQuality);
            c.Chip = Ui.Button(ci, 44, 44, 14, 0, () => Pick(at)); c.Chip.Margin = new Thickness(3, 0, 3, 0); chips.Children.Add(c.Chip);
            cards.Add(c); Face(c, KnownIcon(w)); if (shot != null) Paint(c, shot, false);
        }
        static void Face(Card c, BitmapSource i) { if (i != null) c.Big.Source = ((Image)c.Chip.Child).Source = i; }
        static void Paint(Card c, BitmapSource p, bool soft)
        {
            c.Shot.Background = new ImageBrush(p) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
            if (soft && c.Shot.Opacity < .5) c.Shot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(130))); else if (!soft) c.Shot.Opacity = 1;
        }
        void Pick(int i) { if (!active) return; int n = wins.Count, by = i - sel; by -= n * (int)Math.Round((double)by / n); turn += by; sel = i; if (Closed_ != null) Closed_(); pos.To(turn); Commit(); }

        /// <summary>x is where the front of the stack is; between two whole numbers one card is just passing the other.</summary>
        void Arrange(double x)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i]; var p = Place(i - x, cards.Count); c.T.X = p.X; c.T.Y = p.Y; c.S.ScaleX = c.S.ScaleY = p.S; c.Dim.Opacity = .14 * p.Off + .44 * (1 - p.Near);
                int z = (int)Math.Round(p.Near * 1000); if (z != c.Z) System.Windows.Controls.Panel.SetZIndex(c.Root, c.Z = z);
            }
        }
        void Label()
        {
            title.Text = wins[sel].Title; for (int i = 0; i < cards.Count; i++) cards[i].Chip.Background = Ui.White(i == sel ? .26 : .005);
        }
    }
}
