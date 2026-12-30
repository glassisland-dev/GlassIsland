using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GlassIsland
{
    /// <summary>Glass panel that slides in from the left edge: every drive with its free space. A tap opens it in File Explorer.</summary>
    class DrivePanel : Window
    {
        public class Drive { public string Root = "", Name = ""; public long Free, Total; public BitmapSource Icon; }
        class Row { public Border Box, Fill; public TextBlock Free; public Spring Bar; }
        const double PW = 330, Pad = 24, RowH = 76, Gap = 9, Head = 52, BarW = PW - 32 - 62 - 16;
        readonly GlassPanel glass = new GlassPanel(true) { Radius = 34, TintOpacity = .6 };
        readonly Grid card = new Grid { Width = PW, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Pad) };
        readonly TranslateTransform tr = new TranslateTransform(); readonly Spring sx, so; readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }, leave = new DispatcherTimer();
        readonly StackPanel list = new StackPanel(); readonly TextBlock sum; readonly List<Row> rows = new List<Row>(); string shown = ""; bool busy;
        public bool IsOpen { get; private set; } public Action<string> Probe;

        public DrivePanel()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; Width = PW + Pad * 2; Title = "GlassIsland Drives"; Size(4);
            SourceInitialized += (s, e) => Native.MakeOverlay(new WindowInteropHelper(this).Handle);
            card.RenderTransform = tr; card.Background = Ui.White(.005);
            for (int i = 1; i <= 7; i++) card.Children.Add(new Border { Margin = new Thickness(-i * 1.7, -i * 1.7 + 4, -i * 1.7, -i * 1.7 - 4), CornerRadius = new CornerRadius(34 + i * 1.7), Background = new SolidColorBrush(Color.FromArgb((byte)(17 - i * 1.6), 0, 0, 0)), IsHitTestVisible = false });
            card.Children.Add(glass); var st = new StackPanel { Margin = new Thickness(16) }; card.Children.Add(st); Content = new Grid { Children = { card } };
            var h = new DockPanel { Height = Head - 16, Margin = new Thickness(8, 0, 8, 0) }; sum = Ui.Text("", 12, .62); DockPanel.SetDock(sum, System.Windows.Controls.Dock.Right); h.Children.Add(sum); h.Children.Add(Ui.Text("Ổ đĩa", 17, 1, true)); st.Children.Add(h); st.Children.Add(list);

            sx = new Spring(-PW - Pad * 2, v => tr.X = v, .42, .82, .1);
            so = new Spring(0, v => { card.Opacity = Math.Max(0, Math.Min(1, v)); if (!IsOpen && v < .02) Hide(); }, .22, 1, .005);
            tick.Tick += (s, e) => Refresh(); leave.Tick += (s, e) => { leave.Stop(); if (!card.IsMouseOver) Shut(); };
            card.MouseEnter += (s, e) => leave.Stop(); card.MouseLeave += (s, e) => Later(900); Closed += (s, e) => tick.Stop();
        }

        void Size(int n) { card.Height = Head + 16 + n * RowH + Math.Max(0, n - 1) * Gap; Height = card.Height + Pad * 2; }

        static readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();
        /// <summary>Drives that can be read right now, as File Explorer names them. An empty card reader or a sleeping network drive is left out.</summary>
        public static List<Drive> Read()
        {
            if (Demo.On) return new List<Drive>(Demo.Drives);
            var l = new List<Drive>();
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    if (!d.IsReady || d.TotalSize == 0) continue; var letter = d.Name.TrimEnd('\\'); var label = d.VolumeLabel;
                    if (string.IsNullOrEmpty(label)) label = d.DriveType == DriveType.Removable ? "USB" : d.DriveType == DriveType.CDRom ? "Ổ đĩa quang" : d.DriveType == DriveType.Network ? "Ổ mạng" : "Ổ đĩa cục bộ";
                    BitmapSource i; lock (icons) if (!icons.TryGetValue(d.Name + label, out i)) icons[d.Name + label] = i = Native.Icon(d.Name, 96);
                    l.Add(new Drive { Root = d.Name, Name = label + " (" + letter + ")", Free = d.AvailableFreeSpace, Total = d.TotalSize, Icon = i });
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }      // pulled out while being read
            return l;
        }
        public static string Size(long b)
        {
            double g = b / 1073741824.0; if (g >= 1000) return (g / 1024).ToString("0.0").Replace(".", ",") + " TB"; if (g >= 10) return Math.Round(g) + " GB"; if (g >= 1) return g.ToString("0.0").Replace(".", ",") + " GB"; return Math.Round(b / 1048576.0) + " MB";
        }

        Row Make(Drive d)
        {
            var r = new Row(); var icon = new Image { Width = 38, Height = 38, Source = d.Icon, Margin = new Thickness(12, 0, 12, 0) }; RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            var name = Ui.Text(d.Name, 13.5, 1, true); r.Free = Ui.Text("", 11.5, .68); r.Free.Margin = new Thickness(0, 5, 0, 0);
            r.Fill = new Border { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Width = 0 }; var bar = new Grid { Width = BarW, Height = 6, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Ui.White(.2) }); bar.Children.Add(r.Fill); r.Bar = new Spring(0, v => r.Fill.Width = Math.Max(0, Math.Min(1, v)) * BarW, .6, 1, .002);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; t.Children.Add(name); t.Children.Add(bar); t.Children.Add(r.Free);
            var p = new DockPanel(); DockPanel.SetDock(icon, System.Windows.Controls.Dock.Left); p.Children.Add(icon); p.Children.Add(t);
            r.Box = Ui.Button(p, PW - 32, RowH, 20, .1, () => Go(d.Root)); return r;
        }
        public void Go(string root)
        {
            Shut(); if (Probe != null) { Probe(root); return; }
            try { Process.Start(new ProcessStartInfo(root) { UseShellExecute = true }); Log.Write("drive opened"); } catch (Exception e) { Log.Write("drive: " + e.Message); }
        }
        public IEnumerable<Border> Boxes { get { return rows.Select(r => r.Box); } }

        void Fill(List<Drive> l)
        {
            var key = string.Join("|", l.Select(d => d.Root + d.Name));
            if (key != shown)
            {
                shown = key; rows.Clear(); list.Children.Clear(); foreach (var d in l) { var r = Make(d); r.Box.Margin = new Thickness(0, 0, 0, Gap); rows.Add(r); list.Children.Add(r.Box); }
                Size(Math.Max(1, l.Count)); if (IsVisible) Place();
            }
            for (int i = 0; i < l.Count; i++)
            {
                var d = l[i]; double used = 1 - (double)d.Free / d.Total; rows[i].Free.Text = "Còn trống " + Size(d.Free) + " / " + Size(d.Total);
                rows[i].Fill.Background = new SolidColorBrush(used < .75 ? Color.FromRgb(10, 132, 255) : used < .9 ? Color.FromRgb(255, 149, 0) : Color.FromRgb(255, 69, 58)); rows[i].Bar.To(used);
            }
            sum.Text = "Còn trống " + Size(l.Sum(d => d.Free));
        }

        async void Refresh()
        {
            if (busy) return; busy = true;      // a sleeping disk may take seconds to answer, so never on the interface thread
            try { Fill(await Task.Run(() => Read())); } catch (Exception e) { Log.Write("drives: " + e.Message); } finally { busy = false; }
        }

        void Place() { var wa = SystemParameters.WorkArea; Left = wa.Left - Pad + 12; Top = wa.Top + (wa.Height - Height) / 2; }
        void Later(int ms) { leave.Stop(); leave.Interval = Demo.Ms(ms); leave.Start(); }

        /// <summary>Reads the drives first, but never waits longer than a blink for them. Closes by itself if the pointer never comes near.</summary>
        public async void Open()
        {
            if (IsOpen) return; IsOpen = true; Later(7000);
            var get = Task.Run(() => Read()); await Task.WhenAny(get, Task.Delay(120)); if (!IsOpen) return;
            if (get.Status == TaskStatus.RanToCompletion) Fill(get.Result); else Refresh();
            Place(); if (!IsVisible) glass.SetBackdrop(Glass.Behind(new Rect(Left + Pad, Top + Pad, PW, card.Height), PresentationSource.FromVisual(this) == null ? Native.Scale() : VisualTreeHelper.GetDpi(this).DpiScaleX));
            Show(); foreach (var r in rows) { double to = r.Bar.T; r.Bar.Snap(0); r.Bar.To(to); } tick.Start(); so.To(1); sx.To(0);
        }
        public void Shut() { if (!IsOpen) return; IsOpen = false; tick.Stop(); leave.Stop(); so.To(0); sx.To(-PW - Pad * 2); if (!IsVisible) so.Snap(0); }
    }
}
