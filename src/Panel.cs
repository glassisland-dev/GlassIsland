using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassIsland
{
    /// <summary>Activity ring that turns orange and red as the load rises.</summary>
    class Ring : FrameworkElement
    {
        readonly bool dark; readonly double thick; double v; readonly Spring sp;
        public Ring(double size, double thickness, bool onDark)
        {
            Width = Height = size; thick = thickness; dark = onDark; sp = new Spring(0, x => { v = Math.Max(0, Math.Min(1, x)); InvalidateVisual(); }, .6, 1, .002);
        }
        /// <summary>Animates only while someone can see it.</summary>
        public void Set(double x, bool animate) { if (Math.Abs(x - sp.T) < .005) return; if (animate) sp.To(x); else sp.Snap(x); }
        protected override void OnRender(DrawingContext d)
        {
            double r = (Width - thick) / 2; var c = new Point(Width / 2, Width / 2);
            var track = new SolidColorBrush(dark ? Color.FromArgb(48, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0)); d.DrawEllipse(null, new Pen(track, thick), c, r, r);
            if (v < .01) return;
            var col = v < .65 ? Color.FromRgb(48, 199, 90) : v < .85 ? Color.FromRgb(255, 149, 0) : Color.FromRgb(255, 69, 58);
            var pen = new Pen(new SolidColorBrush(col), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (v > .995) { d.DrawEllipse(null, pen, c, r, r); return; }
            double a = v * 2 * Math.PI; var g = new StreamGeometry();
            using (var x = g.Open()) { x.BeginFigure(new Point(c.X, c.Y - r), false, false); x.ArcTo(new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a)), new Size(r, r), 0, v > .5, SweepDirection.Clockwise, true, false); }
            d.DrawGeometry(null, pen, g);
        }
    }

    /// <summary>Control panel that slides in from the right edge: radios, load, the hungriest apps and shortcuts to Settings.</summary>
    class SysPanel : Window
    {
        const double PW = 372, PH = 492, Pad = 24; public const int Rows = 4;
        class Row { public Grid G; public Image Icon; public TextBlock Name, Mb; public UIElement X; public Stats.AppUse Use; }
        readonly Radios radios; readonly GlassPanel glass = new GlassPanel(true) { Radius = 34, TintOpacity = .6 };
        readonly Grid card = new Grid { Width = PW, Height = PH, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Pad) };
        readonly TranslateTransform tr = new TranslateTransform(); readonly Spring sx, so; readonly DispatcherTimer tick = new DispatcherTimer(), leave = new DispatcherTimer();
        readonly Ring cpu = new Ring(46, 5.5, true), ram = new Ring(46, 5.5, true); TextBlock cpuT, ramT, ramSub, wifiSub, btSub; Border wifiDot, btDot; readonly List<Row> rows = new List<Row>(); bool busy; int beat;
        public bool IsOpen { get; private set; }

        public SysPanel(Radios r)
        {
            radios = r; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; Width = PW + Pad * 2; Height = PH + Pad * 2; Title = "GlassIsland Panel";
            SourceInitialized += (s, e) => Native.MakeOverlay(new WindowInteropHelper(this).Handle);
            card.RenderTransform = tr; card.Background = Ui.White(.005);
            for (int i = 1; i <= 7; i++) card.Children.Add(new Border { Margin = new Thickness(-i * 1.7, -i * 1.7 + 4, -i * 1.7, -i * 1.7 - 4), CornerRadius = new CornerRadius(34 + i * 1.7), Background = new SolidColorBrush(Color.FromArgb((byte)(17 - i * 1.6), 0, 0, 0)), IsHitTestVisible = false });
            card.Children.Add(glass); var st = new StackPanel { Margin = new Thickness(16) }; card.Children.Add(st); Content = new Grid { Children = { card } };

            var a = Pair(); a.Children.Add(Toggle("\uE701", "Wi-Fi", radios.ToggleWifi, "ms-settings:network-wifi", out wifiDot, out wifiSub)); a.Children.Add(Toggle("\uE702", "Bluetooth", radios.ToggleBt, "ms-settings:bluetooth", out btDot, out btSub)); st.Children.Add(a);
            TextBlock dummy; var b = Pair(); b.Children.Add(Gauge(cpu, "CPU", out cpuT, out dummy)); dummy.Text = Environment.ProcessorCount + " luồng"; b.Children.Add(Gauge(ram, "RAM", out ramT, out ramSub)); st.Children.Add(b);

            var list = new StackPanel { Margin = new Thickness(12, 8, 8, 8) }; var h = Ui.Text("Ứng dụng dùng nhiều RAM", 11.5, .6); h.Margin = new Thickness(0, 0, 0, 4); list.Children.Add(h);
            for (int i = 0; i < Rows; i++) { var w = MakeRow(); rows.Add(w); list.Children.Add(w.G); }
            st.Children.Add(new Border { CornerRadius = new CornerRadius(20), Background = Ui.White(.1), Child = list, Margin = new Thickness(0, 0, 0, 10) });

            var c = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5 };
            c.Children.Add(Shortcut("\uE7F4", "Màn hình", "ms-settings:display")); c.Children.Add(Shortcut("\uE767", "Âm thanh", "ms-settings:sound")); c.Children.Add(Shortcut("\uE83F", "Pin", "ms-settings:powersleep"));
            c.Children.Add(Shortcut("\uE9D9", "Tác vụ", "taskmgr.exe")); c.Children.Add(Shortcut("\uE713", "Cài đặt", "ms-settings:")); st.Children.Add(c);
            st.Children.Add(PowerRow());

            sx = new Spring(PW + Pad * 2, v => tr.X = v, .42, .82, .1);
            so = new Spring(0, v => { card.Opacity = Math.Max(0, Math.Min(1, v)); if (!IsOpen && v < .02) Hide(); }, .22, 1, .005);
            tick.Tick += (s, e) => { tick.Interval = TimeSpan.FromSeconds(1.5); Load(); Refresh(); };
            leave.Tick += (s, e) => { leave.Stop(); if (!card.IsMouseOver) Shut(); };
            card.MouseEnter += (s, e) => leave.Stop(); card.MouseLeave += (s, e) => Later(900); radios.Changed += Sync; Closed += (s, e) => { tick.Stop(); radios.Changed -= Sync; };
        }

        static System.Windows.Controls.Primitives.UniformGrid Pair() { return new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-5, 0, -5, 10) }; }
        static StackPanel Two(TextBlock a, TextBlock b) { var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 0, 0) }; s.Children.Add(a); s.Children.Add(b); return s; }

        // Tap the round icon to switch, tap the rest to open the Settings page: the iOS convention.
        UIElement Toggle(string glyph, string name, Action click, string page, out Border dot, out TextBlock sub)
        {
            sub = Ui.Text("", 11.5, .62); sub.MaxWidth = 92; sub.HorizontalAlignment = HorizontalAlignment.Left;
            dot = Ui.Button(Ui.Glyph(glyph, 17), 40, 40, 20, .18, click); var p = new DockPanel { Margin = new Thickness(11, 0, 6, 0) }; DockPanel.SetDock(dot, System.Windows.Controls.Dock.Left); p.Children.Add(dot); p.Children.Add(Two(Ui.Text(name, 13.5, 1, true), sub));
            var b = new Border { Height = 64, CornerRadius = new CornerRadius(20), Background = Ui.White(.1), Child = p, Margin = new Thickness(5, 0, 5, 0) };
            b.MouseLeftButtonUp += (s, e) => Run(page); return b;
        }
        static UIElement Gauge(Ring ring, string name, out TextBlock val, out TextBlock sub)
        {
            val = Ui.Text("", 12.5, 1, true); val.HorizontalAlignment = HorizontalAlignment.Center; var g = new Grid { Width = 46, Height = 46 }; g.Children.Add(ring); g.Children.Add(val); sub = Ui.Text("", 11.5, .62);
            var p = new DockPanel { Margin = new Thickness(10, 0, 6, 0) }; DockPanel.SetDock(g, System.Windows.Controls.Dock.Left); p.Children.Add(g); p.Children.Add(Two(Ui.Text(name, 13.5, 1, true), sub));
            return new Border { Height = 64, CornerRadius = new CornerRadius(20), Background = Ui.White(.1), Child = p, Margin = new Thickness(5, 0, 5, 0) };
        }
        Row MakeRow()
        {
            var r = new Row { G = new Grid { Height = 28, Opacity = 0 }, Icon = new Image { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Left }, Name = Ui.Text("", 12.5, .95), Mb = Ui.Text("", 12, .7) };
            RenderOptions.SetBitmapScalingMode(r.Icon, BitmapScalingMode.HighQuality); r.Name.Margin = new Thickness(28, 0, 104, 0); r.Mb.HorizontalAlignment = HorizontalAlignment.Right; r.Mb.Margin = new Thickness(0, 0, 32, 0);
            // Asks the app to close, like its own X button, so unsaved work still gets its prompt.
            var x = Ui.Button(Ui.Glyph("\uE711", 9, .9), 22, 22, 11, .14, () => { if (r.Use != null) foreach (var w in r.Use.Wins) Native.CloseWindow(w); }); x.HorizontalAlignment = HorizontalAlignment.Right; r.X = x;
            r.G.Children.Add(r.Icon); r.G.Children.Add(r.Name); r.G.Children.Add(r.Mb); r.G.Children.Add(x); return r;
        }
        UIElement Shortcut(string glyph, string name, string target)
        {
            var s = new StackPanel(); s.Children.Add(Ui.Button(Ui.Glyph(glyph, glyph == "\uE83F" ? 23 : 17), 44, 44, 22, .16, () => Run(target))); var t = Ui.Text(name, 11, .75); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 5, 0, 0); s.Children.Add(t); return s;
        }
        // ---------- power ----------
        readonly System.Windows.Controls.Primitives.UniformGrid powerRow = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, VerticalAlignment = VerticalAlignment.Center };
        readonly DockPanel sure = new DockPanel { Margin = new Thickness(14, 0, 10, 0), Visibility = Visibility.Collapsed }; TextBlock sureText, yesText; string pending;
        UIElement PowerRow()
        {
            powerRow.Children.Add(PowerKey("\uE72E", "Khóa", "lock", Colors.White)); powerRow.Children.Add(PowerKey("\uE708", "Ngủ", "sleep", Color.FromRgb(150, 170, 255)));
            powerRow.Children.Add(PowerKey("\uE777", "Khởi động lại", "restart", Color.FromRgb(255, 179, 64))); powerRow.Children.Add(PowerKey("\uE7E8", "Tắt máy", "off", Color.FromRgb(255, 105, 97)));
            yesText = Ui.Text("", 13, 1, true); yesText.HorizontalAlignment = HorizontalAlignment.Center; var yes = Ui.Button(yesText, 104, 40, 20, .16, Confirm); yes.Background = new SolidColorBrush(Color.FromRgb(255, 69, 58));
            var noText = Ui.Text("Hủy", 13, 1, true); noText.HorizontalAlignment = HorizontalAlignment.Center; var no = Ui.Button(noText, 62, 40, 20, .18, () => Ask(null)); no.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(yes, System.Windows.Controls.Dock.Right); DockPanel.SetDock(no, System.Windows.Controls.Dock.Right); sure.Children.Add(yes); sure.Children.Add(no);
            sureText = Ui.Text("", 13.5, 1, true); var sub = Ui.Text("Nhớ lưu việc đang làm", 11.5, .62); var s = Two(sureText, sub); s.Margin = new Thickness(0); sure.Children.Add(s);
            var g = new Grid(); g.Children.Add(powerRow); g.Children.Add(sure);
            return new Border { Height = 80, CornerRadius = new CornerRadius(20), Background = Ui.White(.1), Child = g, Margin = new Thickness(0, 11, 0, 0) };
        }
        UIElement PowerKey(string glyph, string name, string what, Color c)
        {
            var i = Ui.Glyph(glyph, 17); i.Foreground = new SolidColorBrush(c); var s = new StackPanel(); s.Children.Add(Ui.Button(i, 42, 42, 21, .16, () => Pick(what)));
            var t = Ui.Text(name, 11, .75); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 4, 0, 0); s.Children.Add(t); return s;
        }
        /// <summary>Lock and sleep act at once, the other two ask first.</summary>
        public void Pick(string what) { if (what == "lock" || what == "sleep") { Shut(); Power.Run(what); } else Ask(what); }
        public void Confirm() { var p = pending; Ask(null); if (p != null) { Shut(); Power.Run(p); } }
        public void Ask(string what)
        {
            pending = what; sure.Visibility = what == null ? Visibility.Collapsed : Visibility.Visible; powerRow.Visibility = what == null ? Visibility.Visible : Visibility.Hidden;
            if (what == null) return; sureText.Text = what == "off" ? "Tắt máy ngay?" : "Khởi động lại?"; yesText.Text = what == "off" ? "Tắt máy" : "Khởi động lại";
        }

        void Run(string t) { Shut(); try { Process.Start(new ProcessStartInfo(t) { UseShellExecute = true }); } catch (Exception e) { Log.Write("run " + t + ": " + e.Message); } }

        void Later(int ms) { leave.Stop(); leave.Interval = Demo.Ms(ms); leave.Start(); }

        /// <summary>Closes by itself if the pointer never comes near.</summary>
        public void Open()
        {
            if (IsOpen) return; IsOpen = true; var wa = SystemParameters.WorkArea;
            Left = wa.Right - Width + Pad - 12; Top = wa.Top + (wa.Height - Height) / 2;
            if (!IsVisible) glass.SetBackdrop(Glass.Behind(new Rect(Left + Pad, Top + Pad, PW, PH), PresentationSource.FromVisual(this) == null ? Native.Scale() : VisualTreeHelper.GetDpi(this).DpiScaleX));
            Show(); beat = 0; Sync(); Load(); Refresh(); var _ = radios.Read(); tick.Interval = TimeSpan.FromMilliseconds(450); tick.Start(); so.To(1); sx.To(0); Later(7000);
        }
        public void Shut() { if (!IsOpen) return; IsOpen = false; Ask(null); tick.Stop(); leave.Stop(); so.To(0); sx.To(PW + Pad * 2); }

        void Sync()
        {
            wifiDot.Background = Fill(radios.WifiOn); btDot.Background = Fill(radios.BtOn);
            wifiSub.Text = !radios.HasWifi ? "Không có" : !radios.WifiOn ? "Đang tắt" : radios.Network.Length > 0 ? radios.Network : "Chưa kết nối";
            btSub.Text = !radios.HasBt ? "Không có" : !radios.BtOn ? "Đang tắt" : radios.Devices.Length > 0 ? radios.Devices : "Đang bật";
        }
        static Brush Fill(bool on) { return on ? new SolidColorBrush(Color.FromRgb(10, 132, 255)) : Ui.White(.18); }

        void Load()
        {
            double used, total, c = Stats.Cpu(), r = Stats.Ram(out used, out total);
            cpu.Set(c, IsOpen); ram.Set(r, IsOpen); cpuT.Text = Math.Round(c * 100) + "%"; ramT.Text = Math.Round(r * 100) + "%"; ramSub.Text = (used.ToString("0.0") + " / " + total.ToString("0.0") + " GB").Replace(".", ",");
        }

        async void Refresh()
        {
            if (busy || beat++ % 2 != 0) return; busy = true;      // the app list every three seconds is plenty
            try
            {
                var l = await Task.Run(() => Stats.Top(Rows));
                for (int i = 0; i < Rows; i++)
                {
                    var r = rows[i]; r.Use = i < l.Count ? l[i] : null; r.G.Opacity = r.Use == null ? 0 : 1; if (r.Use == null) continue;
                    r.Icon.Source = r.Use.Icon; r.Name.Text = r.Use.Name; double mb = r.Use.Bytes / 1048576.0; r.Mb.Text = mb >= 1000 ? (mb / 1024).ToString("0.0").Replace(".", ",") + " GB" : Math.Round(mb) + " MB";
                    r.X.Visibility = r.Use.Wins.Count > 0 ? Visibility.Visible : Visibility.Hidden;
                }
            }
            catch (Exception e) { Log.Write("top: " + e.Message); }
            finally { busy = false; }
        }
    }
}
