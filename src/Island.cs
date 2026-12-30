using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace GlassIsland
{
    class Island : Window
    {
        const double W = 480, H = 280, EW = 392, EH = 200;
        static readonly CultureInfo Vi = new CultureInfo("vi-VN");

        readonly Media media; readonly Volume vol; readonly Settings cfg;
        readonly Grid shell = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        // Stacked translucent outlines instead of DropShadowEffect: re-blurring at every size dropped frames.
        readonly Grid shadow = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        readonly GlassPanel glass = new GlassPanel(true);
        readonly Grid host = new Grid();
        readonly RectangleGeometry clip = new RectangleGeometry();
        readonly Spring sw, sh, stop, stint, spress, spage, slean, slift; double lean, lift;
        readonly ScaleTransform leanS = new ScaleTransform(1, 1); readonly TranslateTransform leanT = new TranslateTransform();
        double w = 100, h = 32, press = 1;

        enum Mode { None, Tucked, Idle, Media, Timer, Hud, Notice, Expanded }
        Mode mode = Mode.None; bool expanded, hover, inApp; int page;
        readonly Dictionary<Mode, FrameworkElement> views = new Dictionary<Mode, FrameworkElement>();
        readonly DispatcherTimer leave = new DispatcherTimer(), hudEnd = new DispatcherTimer(), slow = new DispatcherTimer(), fast = new DispatcherTimer(), noticeEnd = new DispatcherTimer();
        public Action<Point> MenuRequested; public Action<Notice> NoticeOpened;
        const double NW = 384; double nh = 68; Notice notice; TextBlock nTitle, nBody, nApp, nGlyph; Image nIcon; Grid nView;

        // widgets
        TextBlock idleTime, mediaTime, clockLeft, bigTime, bigDate, batText, title, artist, tPos, tDur, playGlyph, hudIcon, hudText, timerText, timerBig;
        Border hudFill; Grid hudBar; ImageBrush art1 = new ImageBrush { Stretch = Stretch.UniformToFill }, art2 = new ImageBrush { Stretch = Stretch.UniformToFill };
        Border artBox1, artBox2; TextBlock artGlyph1, artGlyph2; Border progFill; Grid prog;
        PillSlider volS, briS; StackPanel chips; Ellipse[] dots; TranslateTransform pages = new TranslateTransform();
        readonly List<ScaleTransform> bars = new List<ScaleTransform>(); readonly List<Rectangle> barRects = new List<Rectangle>(); bool waving;
        DateTime timerEnd; bool timerOn; bool? plugged; bool lowWarned;

        public Island(Media m, Volume v, Settings s)
        {
            media = m; vol = v; cfg = s;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
            ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Width = W; Height = H; Title = "GlassIsland";
            UseLayoutRounding = false;
            for (int i = 1; i <= 7; i++) shadow.Children.Add(new Border { Margin = new Thickness(-i * 1.7, -i * 1.7 + 4, -i * 1.7, -i * 1.7 - 4), Background = new SolidColorBrush(Color.FromArgb((byte)(17 - i * 1.6), 0, 0, 0)) });

            if (Shots.NoShadow) shadow.Children.Clear();
            var root = new Grid(); root.Children.Add(shadow); root.Children.Add(shell); Content = root;
            var lt = new TransformGroup(); lt.Children.Add(leanS); lt.Children.Add(leanT); root.RenderTransformOrigin = new Point(.5, 0); root.RenderTransform = lt;
            shell.Children.Add(glass); host.Clip = clip; shell.Children.Add(host); shell.Background = Ui.White(.005);
            var hc = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            Build();
            foreach (var f in views.Values) { f.Opacity = 0; f.Visibility = Visibility.Collapsed; host.Children.Add(f); }

            sw = new Spring(w, x => { w = x; Shape(); }); sh = new Spring(h, x => { h = x; Shape(); }, .42, .74);
            stop = new Spring(7, x => shell.Margin = shadow.Margin = new Thickness(0, x, 0, 0));
            stint = new Spring(1, x => glass.TintOpacity = Math.Max(0, Math.Min(1, x)), .35, 1, .005);
            spress = new Spring(1, x => { press = x; Shape(); }, .3, .55, .001);
            spage = new Spring(0, x => pages.X = x, .4, .86);
            slean = new Spring(0, x => { lean = x; Bend(); }); slift = new Spring(0, x => { lift = x; Bend(); }, .4, .7, .002);

            SourceInitialized += (a, b) => { Native.MakeOverlay(new WindowInteropHelper(this).Handle); Place(); };
            Input();
            leave.Tick += (a, b) => { leave.Stop(); hover = false; expanded = false; Update(); };
            hudEnd.Tick += (a, b) => { hudEnd.Stop(); Update(); };
            noticeEnd.Tick += (a, b) => DropNotice();
            slow.Interval = TimeSpan.FromSeconds(5); slow.Tick += (a, b) => Slow(); slow.Start();
            fast.Interval = TimeSpan.FromMilliseconds(500); fast.Tick += (a, b) => Fast();
            media.Changed += MediaChanged; vol.Changed += VolChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged += Power;
            Closed += (a, b) => Microsoft.Win32.SystemEvents.PowerModeChanged -= Power;
            Slow(); Update();
        }

        void Power(object s, Microsoft.Win32.PowerModeChangedEventArgs e) { Dispatcher.BeginInvoke(new Action(Slow)); }
        public void Place() { Left = (SystemParameters.PrimaryScreenWidth - W) / 2; Top = 0; }

        // Only a transform changes here, so following the fingers costs no layout work.
        void Bend()
        {
            double s = Math.Min(1, Math.Abs(lean) / LeanMax);
            leanS.ScaleX = 1 + .1 * s - .16 * lift; leanS.ScaleY = 1 - .07 * s - .16 * lift; leanT.X = lean; leanT.Y = -3 * lift;
        }
        const double LeanMax = 46;
        /// <summary>Four-finger swipe in progress (travel in pad heights): the island leans and stretches along, or recedes when Task View opens.</summary>
        public void Lean(double dx, double dy)
        {
            bool side = Math.Abs(dx) > Math.Abs(dy); slean.Tune(.16, 1); slift.Tune(.18, 1);
            slean.To(side ? Math.Sign(dx) * LeanMax * (1 - 1 / (Math.Abs(dx) * 5 + 1)) * 1.3 : 0); slift.To(side ? 0 : Math.Min(1, Math.Max(0, -dy) / .3));
        }
        /// <summary>Fingers lifted: swings back with a soft bounce.</summary>
        public void LetGo() { slean.Tune(.5, .52); slift.Tune(.46, .6); slean.To(0); slift.To(0); }

        void Shape()
        {
            double ww = Math.Max(8, w * press), hh = Math.Max(4, h * press), r = Math.Min(hh / 2, 38);
            shell.Width = shadow.Width = ww; shell.Height = shadow.Height = hh;
            glass.Radius = r;
            for (int i = 0; i < shadow.Children.Count; i++) ((Border)shadow.Children[i]).CornerRadius = new CornerRadius(r + (i + 1) * 1.7);
            clip.Rect = new Rect(0, 0, ww, hh); clip.RadiusX = clip.RadiusY = r;
        }

        // ---------- views ----------
        static Grid View(double vw, double vh)
        {
            return new Grid { Width = vw, Height = vh, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(1, 1) };
        }
        static void At(FrameworkElement e, HorizontalAlignment a, double l = 0, double t = 0, double r = 0, double b = 0) { e.HorizontalAlignment = a; e.Margin = new Thickness(l, t, r, b); }

        Border ArtBox(double size, double radius, ImageBrush br, out TextBlock glyph)
        {
            glyph = Ui.Glyph("\uE8D6", size * .45, .9);
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), Background = Ui.White(.16), Child = glyph, Tag = br };
        }
        StackPanel Wave(double height)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Height = height };
            for (int i = 0; i < 5; i++)
            {
                var st = new ScaleTransform(1, .22); bars.Add(st);
                var r = new Rectangle { Width = 2.6, Height = height, RadiusX = 1.3, RadiusY = 1.3, Fill = Brushes.White, Margin = new Thickness(1.1, 0, 1.1, 0), RenderTransform = st, RenderTransformOrigin = new Point(.5, .5) };
                barRects.Add(r); p.Children.Add(r);
            }
            return p;
        }

        void Build()
        {
            views[Mode.Tucked] = View(10, 4);

            var idle = View(100, 32); idleTime = Ui.Text("", 17, 1, true); At(idleTime, HorizontalAlignment.Center, 0, 0, 0, 1); idle.Children.Add(idleTime); views[Mode.Idle] = idle;

            var md = View(206, 34); artBox1 = ArtBox(24, 7, art1, out artGlyph1); At(artBox1, HorizontalAlignment.Left, 7); md.Children.Add(artBox1);
            mediaTime = Ui.Text("", 16, 1, true); At(mediaTime, HorizontalAlignment.Center, 0, 0, 0, 1); md.Children.Add(mediaTime);
            var wv = Wave(15); At(wv, HorizontalAlignment.Right, 0, 0, 13); md.Children.Add(wv); views[Mode.Media] = md;

            var tm = View(184, 34); clockLeft = Ui.Text("", 16, 1, true); At(clockLeft, HorizontalAlignment.Left, 17, 0, 0, 1); tm.Children.Add(clockLeft);
            var tg = Ui.Glyph("\uE916", 14); tg.Foreground = Brushes.Orange; At(tg, HorizontalAlignment.Right, 0, 0, 62); tm.Children.Add(tg);
            timerText = Ui.Text("", 13.5, 1, true); timerText.Foreground = Brushes.Orange; At(timerText, HorizontalAlignment.Right, 0, 0, 14); tm.Children.Add(timerText); views[Mode.Timer] = tm;

            var hud = View(280, 40); hudIcon = Ui.Glyph("", 16); At(hudIcon, HorizontalAlignment.Left, 17); hud.Children.Add(hudIcon);
            hudText = Ui.Text("", 13, 1, true); hudText.MaxWidth = 215; At(hudText, HorizontalAlignment.Right, 0, 0, 18); hud.Children.Add(hudText);
            hudBar = new Grid { Width = 165, Height = 7, VerticalAlignment = VerticalAlignment.Center, Background = Ui.White(.2), Clip = new RectangleGeometry(new Rect(0, 0, 165, 7), 3.5, 3.5) };
            At(hudBar, HorizontalAlignment.Left, 46); hudFill = new Border { Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3.5) }; hudBar.Children.Add(hudFill); hud.Children.Add(hudBar);
            views[Mode.Hud] = hud;

            nView = View(NW, nh); var ib = new Grid { Width = 42, Height = 42, VerticalAlignment = VerticalAlignment.Center }; At(ib, HorizontalAlignment.Left, 17); nView.Children.Add(ib);
            nGlyph = Ui.Glyph("\uEA8F", 24, .9); ib.Children.Add(nGlyph); nIcon = new Image { Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(nIcon, BitmapScalingMode.HighQuality); ib.Children.Add(nIcon);
            var nt = new StackPanel { Width = NW - 72 - 22, VerticalAlignment = VerticalAlignment.Center }; At(nt, HorizontalAlignment.Left, 72, 0, 0, 1); nView.Children.Add(nt);
            var nl = new DockPanel(); nApp = Ui.Text("", 11.5, .6); nApp.MaxWidth = 110; nApp.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(nApp, System.Windows.Controls.Dock.Right); nl.Children.Add(nApp);
            nTitle = Ui.Text("", 14.5, 1, true); nl.Children.Add(nTitle); nt.Children.Add(nl);
            nBody = Ui.Text("", 13, .86); nBody.TextWrapping = TextWrapping.Wrap; nBody.LineHeight = 17; nBody.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; nBody.MaxHeight = 34; nBody.Margin = new Thickness(0, 1, 0, 0); nt.Children.Add(nBody);
            views[Mode.Notice] = nView;

            var ex = View(EW, EH);
            var strip2 = new Grid { Width = EW * 2, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = pages };
            var p1 = MediaPage(); p1.HorizontalAlignment = HorizontalAlignment.Left; var p2 = ControlPage(); p2.HorizontalAlignment = HorizontalAlignment.Left; p2.Margin = new Thickness(EW, 0, 0, 0);
            strip2.Children.Add(p1); strip2.Children.Add(p2);
            // A canvas does not clip or squeeze the two-page strip to the island's width.
            var cv = new Canvas(); cv.Children.Add(strip2); strip2.Height = EH; ex.Children.Add(cv);
            var dp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 8) };
            dots = new Ellipse[2]; for (int i = 0; i < 2; i++) { dots[i] = new Ellipse { Width = 5, Height = 5, Margin = new Thickness(3, 0, 3, 0), Fill = Ui.White(.35) }; dp.Children.Add(dots[i]); }
            ex.Children.Add(dp); views[Mode.Expanded] = ex;
        }

        Grid MediaPage()
        {
            var g = new Grid { Width = EW, Height = EH };
            artBox2 = ArtBox(62, 15, art2, out artGlyph2); artBox2.VerticalAlignment = VerticalAlignment.Top; At(artBox2, HorizontalAlignment.Left, 22, 20); g.Children.Add(artBox2);
            title = Ui.Text("", 16, 1, true); title.Width = 212; title.VerticalAlignment = VerticalAlignment.Top; At(title, HorizontalAlignment.Left, 98, 28); g.Children.Add(title);
            artist = Ui.Text("", 13.5, .62); artist.Width = 212; artist.VerticalAlignment = VerticalAlignment.Top; At(artist, HorizontalAlignment.Left, 98, 52); g.Children.Add(artist);
            var wv = Wave(20); wv.VerticalAlignment = VerticalAlignment.Top; At(wv, HorizontalAlignment.Right, 0, 40, 26); g.Children.Add(wv);

            prog = new Grid { Width = 256, Height = 18, VerticalAlignment = VerticalAlignment.Top, Background = Ui.White(.005) }; At(prog, HorizontalAlignment.Center, 0, 98);
            prog.Children.Add(new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = Ui.White(.22) });
            progFill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = Ui.White(.9), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }; prog.Children.Add(progFill);
            prog.MouseLeftButtonDown += (s, e) => { e.Handled = true; if (media.Dur > TimeSpan.Zero) { media.Seek(TimeSpan.FromSeconds(media.Dur.TotalSeconds * e.GetPosition(prog).X / 256)); Fast(); } };
            g.Children.Add(prog);
            tPos = Ui.Text("", 11, .55); tPos.VerticalAlignment = VerticalAlignment.Top; At(tPos, HorizontalAlignment.Left, 24, 99); g.Children.Add(tPos);
            tDur = Ui.Text("", 11, .55); tDur.VerticalAlignment = VerticalAlignment.Top; At(tDur, HorizontalAlignment.Right, 0, 99, 24); g.Children.Add(tDur);

            var c = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top }; At(c, HorizontalAlignment.Center, 0, 126);
            playGlyph = Ui.Glyph("\uE768", 25);
            c.Children.Add(Ui.Button(Ui.Glyph("\uE892", 20), 50, 46, 23, 0, media.Prev));
            var pb = Ui.Button(playGlyph, 50, 46, 23, 0, media.Toggle); pb.Margin = new Thickness(24, 0, 24, 0); c.Children.Add(pb);
            c.Children.Add(Ui.Button(Ui.Glyph("\uE893", 20), 50, 46, 23, 0, media.Next));
            g.Children.Add(c); return g;
        }

        Grid ControlPage()
        {
            var g = new Grid { Width = EW, Height = EH };
            bigTime = Ui.Text("", 32, 1, true); bigTime.VerticalAlignment = VerticalAlignment.Top; At(bigTime, HorizontalAlignment.Left, 24, 12); g.Children.Add(bigTime);
            bigDate = Ui.Text("", 13, .65); bigDate.VerticalAlignment = VerticalAlignment.Top; At(bigDate, HorizontalAlignment.Right, 0, 18, 24); g.Children.Add(bigDate);
            batText = Ui.Text("", 13, .65); batText.VerticalAlignment = VerticalAlignment.Top; At(batText, HorizontalAlignment.Right, 0, 37, 24); g.Children.Add(batText);
            volS = new PillSlider("\uE767", 166, 34) { VerticalAlignment = VerticalAlignment.Top }; At(volS, HorizontalAlignment.Left, 22, 70); volS.Changed += v => { vol.Set(v); }; g.Children.Add(volS);
            briS = new PillSlider("\uE706", 166, 34) { VerticalAlignment = VerticalAlignment.Top }; At(briS, HorizontalAlignment.Right, 0, 70, 22); briS.Changed += v => Brightness.Set((int)Math.Round(5 + v * 95)); g.Children.Add(briS);

            chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top }; At(chips, HorizontalAlignment.Center, 0, 122);
            g.Children.Add(chips); Chips(); return g;
        }

        void Chips()
        {
            chips.Children.Clear();
            if (timerOn)
            {
                timerBig = Ui.Text("", 26, 1, true); timerBig.Foreground = Brushes.Orange; timerBig.Width = 110; chips.Children.Add(timerBig);
                chips.Children.Add(Ui.Button(Center("Dừng hẹn giờ", Brushes.White), 130, 40, 20, .16, () => { timerOn = false; Chips(); Update(); }));
                TimerTick(); return;
            }
            var ic = Ui.Glyph("\uE916", 18, .7); ic.Margin = new Thickness(0, 0, 10, 0); chips.Children.Add(ic);
            foreach (var min in new[] { 5, 10, 25, 45 })
            {
                int mm = min; var b = Ui.Button(Center(mm + " phút", Brushes.White), 70, 40, 20, .16, () => StartTimer(TimeSpan.FromMinutes(mm)));
                b.Margin = new Thickness(3.5, 0, 3.5, 0); chips.Children.Add(b);
            }
        }
        static TextBlock Center(string s, Brush b) { var t = Ui.Text(s, 13, 1, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.Foreground = b; return t; }

        // ---------- state ----------
        /// <summary>On the desktop the island is visible; inside apps it waits off-screen until it is called or has news.</summary>
        public void SetInApp(bool v) { if (v != inApp) { inApp = v; Update(); } }
        void Leave(int ms) { leave.Stop(); leave.Interval = Demo.Ms(ms); leave.Start(); }
        public bool IsOpen { get { return expanded; } }
        /// <summary>Opened by a swipe: closes by itself if the pointer never comes near.</summary>
        public void Call() { Expand(); if (!shell.IsMouseOver) Leave(5000); }
        public void Refresh() { Update(); }

        /// <summary>Two-finger swipe with the pointer on the open island: the pages stick to the fingers, dx in pad heights.</summary>
        public bool PointerOn { get { return shell.IsMouseOver; } }
        public int Page { get { return page; } }
        public double PageX { get { return spage.X; } }
        public void Pan(double dx)
        {
            double x = -page * EW + dx * 1000; if (x > 0) x *= .3; if (x < -EW) x = -EW + (x + EW) * .3;
            spage.Tune(.1, 1); spage.To(x);
        }
        /// <summary>A quick flick is enough; the page carries on with the speed it already has.</summary>
        public void PanEnd(double dx, double speed) { spage.Tune(.36, .84); double p = dx + speed * .12; SetPage(p < -.1 ? 1 : p > .1 ? 0 : page); }

        void Update()
        {
            Mode m = expanded ? Mode.Expanded : hudEnd.IsEnabled ? Mode.Hud : notice != null ? Mode.Notice
                : inApp && !hover && !cfg.AlwaysIsland ? Mode.Tucked
                : timerOn ? Mode.Timer : media.Playing ? Mode.Media : Mode.Idle;
            if (m == mode) return;
            var old = mode; mode = m;
            double tw, th;
            switch (m)
            {
                case Mode.Tucked: tw = 100; th = 32; break;
                case Mode.Media: tw = 206; th = 34; break;
                case Mode.Timer: tw = 184; th = 34; break;
                case Mode.Hud: tw = 280; th = 40; break;
                case Mode.Notice: tw = NW; th = nh; break;
                case Mode.Expanded: tw = EW; th = EH; break;
                default: tw = 100; th = 32; break;
            }
            if (m == Mode.Notice) Snapshot(NW, nh);
            if (m == Mode.Expanded)
            {
                Snapshot(EW, EH);
                SetPage(media.Has ? 0 : 1, true); vol.Bind(); volS.Value = vol.Level; Fast(); ReadBrightness();
            }
            stint.To(m == Mode.Expanded || m == Mode.Notice ? .6 : 1);
            sw.To(tw); sh.To(th); stop.To(m == Mode.Tucked ? -56 : 7);
            Swap(old, m);
            fast.IsEnabled = m == Mode.Expanded || timerOn;
            SetWave(Waves);
        }

        /// <summary>Taken before growing, so the glass shows what is really behind it.</summary>
        void Snapshot(double gw, double gh)
        {
            double sc = PresentationSource.FromVisual(this) == null ? 1 : VisualTreeHelper.GetDpi(this).DpiScaleX;
            glass.SetBackdrop(Glass.Behind(new Rect(Left + (W - gw) / 2, 7, gw, gh), sc, mode == Mode.None ? (Rect?)null : new Rect((gw - w) / 2 - 16, 0, w + 32, h + 18)));
        }

        // ---------- notifications ----------
        const int NoticeMs = 5500;
        public bool NoticeUp { get { return mode == Mode.Notice; } }
        /// <summary>The island grows into the notification and shrinks back by itself. A newer one takes its place. An open island is not interrupted.</summary>
        public void Notify(Notice n)
        {
            if (expanded) return;
            nTitle.Text = n.Title; nBody.Text = n.Body; nApp.Text = n.App == n.Title ? "" : n.App; nIcon.Source = n.Icon; nGlyph.Visibility = n.Icon == null ? Visibility.Visible : Visibility.Collapsed;
            nBody.Measure(new Size(NW - 72 - 22, double.PositiveInfinity)); nh = nBody.DesiredSize.Height > 24 ? 86 : 68; nView.Height = nh; notice = n;
            NoticeFor(NoticeMs); if (mode == Mode.Notice) { sh.To(nh); spress.V += .9; spress.To(1); } else Update();
        }
        void NoticeFor(int ms) { noticeEnd.Stop(); noticeEnd.Interval = Demo.Ms(ms); noticeEnd.Start(); }
        public void DropNotice() { noticeEnd.Stop(); if (notice == null) return; notice = null; Update(); }
        public void OpenNotice() { var n = notice; DropNotice(); if (n != null && NoticeOpened != null) NoticeOpened(n); }

        async void ReadBrightness() { int b = await Brightness.Get(); if (b >= 0) briS.Value = Math.Max(0, (b - 5) / 95.0); else { briS.Opacity = .35; briS.IsHitTestVisible = false; } }

        void Swap(Mode a, Mode b)
        {
            FrameworkElement f;
            if (a != Mode.None)
            {
                f = views[a]; var fo = f; f.IsHitTestVisible = false;
                var an = new DoubleAnimation(0, Demo.Ms(110)); an.Completed += (s, e) => { if (mode != a) fo.Visibility = Visibility.Collapsed; }; f.BeginAnimation(OpacityProperty, an);
            }
            f = views[b]; f.Visibility = Visibility.Visible; f.IsHitTestVisible = true;
            f.BeginAnimation(OpacityProperty, new DoubleAnimation(1, Demo.Ms(220)) { BeginTime = Demo.Ms(b == Mode.Expanded ? 90 : 60) });
            var st = (ScaleTransform)f.RenderTransform;
            var g = new DoubleAnimation(.82, 1, Demo.Ms(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, g); st.BeginAnimation(ScaleTransform.ScaleYProperty, g);
        }

        void SetPage(int p, bool now = false)
        {
            page = p; if (now) spage.Snap(-p * EW); else spage.To(-p * EW);
            for (int i = 0; i < 2; i++) dots[i].Fill = Ui.White(i == p ? .95 : .35);
        }

        bool resting; bool Waves { get { return !resting && media.Playing && (mode == Mode.Media || mode == Mode.Expanded); } }
        /// <summary>Behind the lock screen nobody sees the music bars, so they stand still.</summary>
        public void Rest(bool on) { resting = on; SetWave(Waves); }
        void SetWave(bool on)
        {
            if (on == waving) return; waving = on;
            var rnd = new Random(7);
            foreach (var b in bars)
            {
                if (!on) { b.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.22, TimeSpan.FromMilliseconds(250))); continue; }
                var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = true, Duration = Demo.Ms(1300) };
                for (int i = 0; i <= 5; i++) a.KeyFrames.Add(new SplineDoubleKeyFrame(.25 + rnd.NextDouble() * .75, KeyTime.FromPercent(i / 5.0), new KeySpline(.4, 0, .6, 1)));
                Timeline.SetDesiredFrameRate(a, 24); b.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            }
        }

        void MediaChanged()
        {
            title.Text = media.Title.Length > 0 ? media.Title : "Không phát nội dung nào"; artist.Text = media.Artist;
            art1.ImageSource = art2.ImageSource = media.Art;
            artBox1.Background = media.Art != null ? art1 : Ui.White(.16); artBox2.Background = media.Art != null ? art2 : Ui.White(.16);
            artGlyph1.Visibility = artGlyph2.Visibility = media.Art != null ? Visibility.Collapsed : Visibility.Visible;
            var br = new SolidColorBrush(media.Accent); foreach (var r in barRects) r.Fill = br;
            playGlyph.Text = media.Playing ? "\uE769" : "\uE768";
            Update(); SetWave(Waves); if (expanded) Fast();
        }

        void VolChanged(bool outside)
        {
            string g = vol.Muted || vol.Level < .005 ? "\uE74F" : vol.Level < .34 ? "\uE993" : vol.Level < .67 ? "\uE994" : "\uE995";
            volS.Icon = g; volS.Value = vol.Muted ? 0 : vol.Level;
            if (outside && !expanded) Hud(g, Brushes.White, Math.Round(vol.Level * 100) + "%", vol.Muted ? 0 : vol.Level, 1.6);
        }

        public void Hud(string icon, Brush color, string text, double? value, double seconds)
        {
            hudIcon.Text = icon; hudIcon.Foreground = color; hudText.Text = text; hudText.Foreground = color;
            hudBar.Visibility = value.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (value.HasValue) hudFill.Width = Math.Max(0, Math.Min(1, value.Value)) * 165;
            hudEnd.Stop(); hudEnd.Interval = Demo.Ms(seconds * 1000); hudEnd.Start(); Update();
        }

        void Slow()
        {
            var now = Demo.Now; idleTime.Text = mediaTime.Text = clockLeft.Text = bigTime.Text = now.ToString("HH:mm");
            var d = now.ToString("dddd, d 'tháng' M", Vi); bigDate.Text = char.ToUpper(d[0]) + d.Substring(1);
            if (Demo.On) { batText.Text = "Pin 82%"; vol.Bind(); return; }
            var p = WF.SystemInformation.PowerStatus; int pc = (int)Math.Round(p.BatteryLifePercent * 100); bool on = p.PowerLineStatus == WF.PowerLineStatus.Online;
            bool has = (p.BatteryChargeStatus & WF.BatteryChargeStatus.NoSystemBattery) == 0 && pc <= 100;
            batText.Text = has ? "Pin " + pc + "%" + (on ? " · đang sạc" : "") : "";
            if (has)
            {
                if (plugged.HasValue && on && !plugged.Value) Hud("\uE945", Brushes.LightGreen, "Đang sạc   " + pc + "%", null, 2.6);
                if (!on && pc <= 20 && !lowWarned) { lowWarned = true; Hud("\uEBA1", Brushes.Tomato, "Pin yếu, còn " + pc + "%", null, 4); }
                if (on || pc > 25) lowWarned = false;
                plugged = on;
            }
            vol.Bind();
        }

        public void StartTimer(TimeSpan t) { timerEnd = Demo.Now + t; timerOn = true; Chips(); fast.Start(); expanded = false; Update(); }
        void TimerTick()
        {
            if (!timerOn) return;
            var left = timerEnd - Demo.Now;
            if (left <= TimeSpan.Zero)
            {
                timerOn = false; Chips(); System.Media.SystemSounds.Exclamation.Play();
                Hud("\uE916", Brushes.Orange, "Hết giờ!", null, 8); return;
            }
            left += TimeSpan.FromMilliseconds(999);
            var s = left.TotalHours >= 1 ? left.ToString(@"h\:mm\:ss") : left.ToString(@"mm\:ss");
            timerText.Text = s; if (timerBig != null) timerBig.Text = s;
        }
        static string Fmt(TimeSpan t) { return (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }
        void Fast()
        {
            TimerTick(); if (!expanded) return;
            var n = media.Now; bool ok = media.Dur > TimeSpan.Zero;
            tPos.Text = ok ? Fmt(n) : ""; tDur.Text = ok ? Fmt(media.Dur) : ""; progFill.Width = ok ? 256 * n.TotalSeconds / media.Dur.TotalSeconds : 0;
        }

        // ---------- touch-like input ----------
        void Input()
        {
            bool down = false, moved = false; Point start = new Point(); DateTime at = DateTime.MinValue;
            shell.MouseEnter += (s, e) => { hover = true; leave.Stop(); noticeEnd.Stop(); if (!expanded) spress.To(1.045); Update(); };
            shell.MouseLeave += (s, e) => { if (notice != null) NoticeFor(1800); if (!down) { spress.To(1); Leave(700); } };
            shell.MouseLeftButtonDown += (s, e) => { down = true; moved = false; start = e.GetPosition(this); at = DateTime.Now; shell.CaptureMouse(); spress.To(expanded ? .98 : .93); };
            shell.MouseMove += (s, e) =>
            {
                if (!down) return; var d = e.GetPosition(this) - start;
                if (Math.Abs(d.X) > 6 || Math.Abs(d.Y) > 6) moved = true;
                if (expanded && moved && Math.Abs(d.X) > Math.Abs(d.Y))
                {
                    double x = -page * EW + d.X; if (x > 0) x *= .3; if (x < -EW) x = -EW + (x + EW) * .3; spage.Snap(x);
                }
            };
            shell.MouseLeftButtonUp += (s, e) =>
            {
                if (!down) return; down = false; shell.ReleaseMouseCapture(); spress.To(1);
                var d = e.GetPosition(this) - start;
                if (mode == Mode.Notice) { if (!moved || d.Y > 12) OpenNotice(); else if (d.Y < -8) DropNotice(); }
                else if (!expanded) { if (!moved || d.Y > 12) Expand(); }
                else if (moved && d.Y < -28 && Math.Abs(d.Y) > Math.Abs(d.X)) Collapse();
                else if (moved) SetPage(d.X < -45 ? 1 : d.X > 45 ? 0 : page);
                if (!shell.IsMouseOver) Leave(700);
            };
            shell.LostMouseCapture += (s, e) => { if (down) { down = false; spress.To(1); if (expanded) SetPage(page); } };
            shell.MouseWheel += (s, e) => { if (!expanded) { vol.Set(Math.Max(0, Math.Min(1, vol.Level + e.Delta / 120.0 * .05))); VolChanged(true); } };
            shell.MouseRightButtonUp += (s, e) => { if (MenuRequested != null) MenuRequested(PointToScreen(e.GetPosition(this))); };
        }
        public void Expand() { hudEnd.Stop(); noticeEnd.Stop(); notice = null; expanded = true; Update(); }
        public void Collapse() { expanded = false; Update(); }
        public void ShowPage(int p) { SetPage(p); }
        public void Tick() { Slow(); Fast(); }
    }
}
