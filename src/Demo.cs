using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassIsland
{
    /// <summary>
    /// Made-up apps, drives, Wi-Fi name and wallpaper for the pictures and the guide video (--shots and tools\video), so that nothing of the
    /// computer they are made on ends up in them. In normal use On stays false and none of this runs.
    /// </summary>
    static class Demo
    {
        public static bool On;
        /// <summary>Below 1 the timed animations run slower, so the video can be drawn frame by frame.</summary>
        public static double Pace = 1;
        public static TimeSpan Ms(double ms) { return TimeSpan.FromMilliseconds(ms / Pace); }
        public static DateTime? Clock = null; public static DateTime Now { get { return Clock ?? DateTime.Now; } }

        public static readonly List<Native.AppWin> Windows = new List<Native.AppWin>();
        public static readonly List<string[]> Pins = new List<string[]>();      // key, name
        public static readonly List<Stats.AppUse> Uses = new List<Stats.AppUse>();
        public static readonly List<DrivePanel.Drive> Drives = new List<DrivePanel.Drive>();
        static readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();
        static BitmapSource other;
        public static BitmapSource Icon(string path) { BitmapSource b; return icons.TryGetValue(path, out b) ? b : other; }

        public static void Start()
        {
            On = true; other = Draw("\uE8A5", Color.FromRgb(120, 130, 146), Color.FromRgb(80, 88, 102));
            Add("files", "Tệp", "\uE8B7", Color.FromRgb(255, 200, 87), Color.FromRgb(240, 150, 40)); Add("web", "Trình duyệt", "\uE774", Color.FromRgb(74, 178, 255), Color.FromRgb(20, 98, 230));
            Add("mail", "Thư", "\uE715", Color.FromRgb(98, 210, 255), Color.FromRgb(30, 140, 240)); Add("notes", "Ghi chú", "\uE70B", Color.FromRgb(255, 224, 110), Color.FromRgb(236, 180, 30));
            Add("music", "Nhạc", "\uE8D6", Color.FromRgb(255, 110, 150), Color.FromRgb(230, 40, 90)); Add("photos", "Ảnh", "\uE91B", Color.FromRgb(180, 140, 255), Color.FromRgb(110, 80, 230));
            Add("chat", "Tin nhắn", "\uE8BD", Color.FromRgb(110, 225, 140), Color.FromRgb(30, 170, 80)); Add("sheet", "Bảng tính", "\uE80A", Color.FromRgb(90, 205, 160), Color.FromRgb(20, 130, 95));
            foreach (var k in new[] { "files", "web", "mail", "notes", "music", "photos" }) Pins.Add(new[] { k, names[k] });
            Open(1, "web", "Lịch học tuần này - Trình duyệt"); Open(2, "notes", "Việc cần làm - Ghi chú"); Open(3, "sheet", "Chi tiêu tháng 12 - Bảng tính"); Open(4, "chat", "Nhóm học tập - Tin nhắn"); Open(5, "photos", "Ảnh Đà Lạt - Ảnh");
            Use("web", 1180); Use("chat", 420); Use("photos", 310); Use("notes", 95);
            var disk = Draw("\uEDA2", Color.FromRgb(150, 164, 184), Color.FromRgb(92, 104, 124)); var usb = Draw("\uE88E", Color.FromRgb(255, 170, 90), Color.FromRgb(235, 110, 40));
            Disk("C:\\", "Hệ thống (C:)", 92, 238, disk); Disk("D:\\", "Dữ liệu (D:)", 318, 512, disk); Disk("E:\\", "Ảnh và video (E:)", 41, 512, disk); Disk("F:\\", "USB (F:)", 9, 29, usb);
        }
        static readonly Dictionary<string, string> names = new Dictionary<string, string>();
        static void Add(string key, string name, string glyph, Color a, Color b) { names[key] = name; icons[key] = Draw(glyph, a, b); }
        static void Open(int h, string key, string title) { Windows.Add(new Native.AppWin { H = new IntPtr(h), Key = key, Exe = key, Title = title }); }
        static void Use(string key, long mb) { Uses.Add(new Stats.AppUse { Name = names[key], Exe = key, Bytes = mb << 20, Icon = icons[key], Wins = new List<IntPtr> { new IntPtr(1) } }); }
        static void Disk(string root, string name, long free, long total, BitmapSource icon) { Drives.Add(new DrivePanel.Drive { Root = root, Name = name, Free = free << 30, Total = total << 30, Icon = icon }); }

        static BitmapSource Draw(string glyph, Color a, Color b)
        {
            const int N = 96; var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.DrawRoundedRectangle(new LinearGradientBrush(a, b, 70), null, new Rect(4, 4, N - 8, N - 8), 22, 22);
                var t = new FormattedText(glyph, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 46, Brushes.White, 1);
                d.DrawText(t, new Point((N - t.Width) / 2, (N - t.Height) / 2));
            }
            var r = new RenderTargetBitmap(N, N, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }

        public static BitmapSource Wallpaper()
        {
            const int W = 1920, H = 1080; var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(18, 24, 66), Color.FromRgb(62, 30, 96), 35), null, new Rect(0, 0, W, H));
                Glow(d, 380, 260, 760, Color.FromRgb(38, 120, 255)); Glow(d, 1560, 180, 700, Color.FromRgb(255, 92, 142)); Glow(d, 1240, 980, 820, Color.FromRgb(255, 158, 74)); Glow(d, 300, 1010, 640, Color.FromRgb(36, 206, 190)); Glow(d, 940, 520, 520, Color.FromRgb(150, 92, 255));
                for (int i = 0; i < 5; i++)
                {
                    var g = new StreamGeometry(); double y = 420 + i * 130;
                    using (var c = g.Open()) { c.BeginFigure(new Point(-20, y + 180), true, true); c.BezierTo(new Point(480, y - 260), new Point(1180, y + 420), new Point(W + 20, y - 140), false, true); c.LineTo(new Point(W + 20, H + 20), false, false); c.LineTo(new Point(-20, H + 20), false, false); }
                    d.DrawGeometry(new LinearGradientBrush(Color.FromArgb(34, 255, 255, 255), Color.FromArgb(4, 255, 255, 255), 90), null, g);
                }
            }
            var r = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }
        static void Glow(DrawingContext d, double x, double y, double r, Color c)
        {
            var b = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(210, c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb(90, c.R, c.G, c.B), .5), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1) });
            d.DrawEllipse(b, null, new Point(x, y), r, r);
        }

        /// <summary>Made-up window content for the Alt+Tab pictures.</summary>
        public static BitmapSource Page(double ratio, int seed)
        {
            int h = 292, w = (int)(h * ratio); var v = new DrawingVisual(); var rnd = new Random(seed); var c = new[] { Colors.SteelBlue, Colors.SeaGreen, Colors.OrangeRed, Colors.MediumPurple, Colors.Goldenrod, Colors.Teal, Colors.IndianRed }[seed % 7];
            using (var d = v.RenderOpen()) { d.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h)); d.DrawRectangle(new SolidColorBrush(c), null, new Rect(0, 0, w, 34)); for (int y = 56; y < h - 20; y += 16) d.DrawRectangle(Brushes.LightGray, null, new Rect(24, y, (w - 48) * (.5 + rnd.NextDouble() * .5), 7)); }
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }
    }
}
