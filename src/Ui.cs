using System;
using System.Collections.Generic;

using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using GDI = System.Drawing;

namespace GlassIsland
{
    /// <summary>Interruptible spring, like iOS. The render callback is attached only while something moves, so idle CPU is zero.</summary>
    class Spring
    {
        static readonly List<Spring> Active = new List<Spring>();
        static TimeSpan last; static bool hooked;
        public static Action<double> FrameProbe; public static bool Manual = false;      // Manual: the video moves time forward itself

        public double X, V, T;
        double k, c; readonly double eps; readonly Action<double> apply;

        public Spring(double x, Action<double> apply, double response = 0.42, double damping = 0.76, double eps = 0.02)
        {
            X = T = x; this.apply = apply; this.eps = eps;
            Tune(response, damping);
            apply(x);
        }
        /// <summary>Stiff while following a finger, bouncy once it lets go.</summary>
        public void Tune(double response, double damping) { double w = 2 * Math.PI / response; k = w * w; c = 2 * damping * w; }
        public void To(double t)
        {
            T = t;
            if (Math.Abs(X - T) < eps && Math.Abs(V) < eps) { Snap(t); return; }
            if (!Active.Contains(this)) Active.Add(this);
            if (!hooked && !Manual) { hooked = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Tick; }
        }
        public void Snap(double x) { X = T = x; V = 0; Active.Remove(this); apply(x); }

        static void Tick(object s, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == last) return;
            double real = last == TimeSpan.Zero ? 1 / 60.0 : (now - last).TotalSeconds;
            if (last != TimeSpan.Zero && FrameProbe != null) FrameProbe(real * 1000);
            last = now;
            Advance(Math.Min(real, 0.05));
            if (Active.Count == 0) { CompositionTarget.Rendering -= Tick; hooked = false; }
        }
        public static void Advance(double dt)
        {
            foreach (var p in Active.ToArray())
            {
                for (double left = dt; left > 0; left -= 0.004)
                {
                    double h = Math.Min(left, 0.004);
                    p.V += (-p.k * (p.X - p.T) - p.c * p.V) * h; p.X += p.V * h;
                }
                if (Math.Abs(p.X - p.T) < p.eps && Math.Abs(p.V) < p.eps * 12) { p.X = p.T; p.V = 0; Active.Remove(p); }
                p.apply(p.X);
            }
        }
    }

    /// <summary>Glass backdrop: one snapshot of what is behind the panel, blurred in memory. Nothing is saved.</summary>
    static class Glass
    {
        public static BitmapSource TestWallpaper;   // --shots mode uses the wallpaper instead of the screen

        /// <summary>False while the bottom of the screen is still one flat colour, i.e. the wallpaper has not been drawn yet.</summary>
        public static bool ScreenDrawn()
        {
            try
            {
                var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds; const int N = 24;
                using (var bmp = new GDI.Bitmap(N * 8, 40)) using (var g = GDI.Graphics.FromImage(bmp))
                {
                    int first = 0;
                    for (int i = 0; i < N; i++) g.CopyFromScreen(b.Left + b.Width * i / N, b.Bottom - 120, i * 8, 0, new GDI.Size(8, 40));
                    for (int i = 0; i < N; i++) { int c = bmp.GetPixel(i * 8 + 4, 20).ToArgb(); if (i == 0) first = c; else if (c != first) return true; }
                }
                return false;
            }
            catch { return false; }      // the secure screen is still in front
        }

        /// <summary>hole: where our own island sits in the picture (logical, relative). It is painted over from its left and right, or it would show as a dark smear.</summary>
        public static ImageSource Behind(Rect logical, double scale, Rect? hole = null)
        {
            try
            {
                int w = Math.Max(4, (int)(logical.Width / 4)), h = Math.Max(4, (int)(logical.Height / 4));
                using (var small = new GDI.Bitmap(w, h, GDI.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var g = GDI.Graphics.FromImage(small))
                    {
                        g.InterpolationMode = GDI.Drawing2D.InterpolationMode.HighQualityBilinear;
                        int pw = (int)(logical.Width * scale), ph = (int)(logical.Height * scale);
                        using (var full = new GDI.Bitmap(pw, ph, GDI.Imaging.PixelFormat.Format32bppRgb))
                        {
                            using (var gf = GDI.Graphics.FromImage(full))
                            {
                                if (TestWallpaper != null) DrawTest(gf, logical, scale);
                                else gf.CopyFromScreen((int)(logical.X * scale), (int)(logical.Y * scale), 0, 0, new GDI.Size(pw, ph));
                            }
                            g.DrawImage(full, new GDI.Rectangle(0, 0, w, h));
                        }
                    }
                    var d = small.LockBits(new GDI.Rectangle(0, 0, w, h), GDI.Imaging.ImageLockMode.ReadOnly, small.PixelFormat);
                    var px = new byte[d.Stride * h];
                    System.Runtime.InteropServices.Marshal.Copy(d.Scan0, px, 0, px.Length);
                    small.UnlockBits(d);
                    if (hole.HasValue) Patch(px, w, h, d.Stride, hole.Value);
                    for (int i = 0; i < 3; i++) { Box(px, w, h, 4, d.Stride, 4); Box(px, h, w, d.Stride, 4, 4); }
                    Saturate(px, 1.45);
                    var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, d.Stride);
                    b.Freeze(); return b;
                }
            }
            catch { return null; }   // e.g. secure desktop: the panel falls back to its tint
        }

        static void Patch(byte[] p, int w, int h, int stride, Rect r)
        {
            int a = Math.Max(1, (int)(r.Left / 4)), b = Math.Min(w - 2, (int)Math.Ceiling(r.Right / 4)), y1 = Math.Min(h, (int)Math.Ceiling(r.Bottom / 4));
            for (int y = Math.Max(0, (int)(r.Top / 4)); y < y1; y++) for (int x = a; x <= b; x++) for (int c = 0; c < 3; c++)
            {
                int l = p[y * stride + (a - 1) * 4 + c], q = p[y * stride + (b + 1) * 4 + c]; p[y * stride + x * 4 + c] = (byte)(l + (q - l) * (x - a + 1) / (b - a + 2));
            }
        }

        static void DrawTest(GDI.Graphics g, Rect r, double scale)
        {
            var enc = new BmpBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(TestWallpaper));
            using (var ms = new System.IO.MemoryStream())
            {
                enc.Save(ms); ms.Position = 0;
                using (var img = GDI.Image.FromStream(ms))
                    g.DrawImage(img, new GDI.RectangleF((float)(-r.X * scale), (float)(-r.Y * scale),
                        (float)(SystemParameters.PrimaryScreenWidth * scale), (float)(SystemParameters.PrimaryScreenHeight * scale)));
            }
        }

        // Box blur along one axis; three passes approximate a gaussian.
        static void Box(byte[] p, int n, int lines, int step, int lineStep, int r)
        {
            var tmp = new byte[n];
            for (int l = 0; l < lines; l++)
                for (int ch = 0; ch < 3; ch++)
                {
                    int o = l * lineStep + ch, sum = 0;
                    for (int i = -r; i <= r; i++) sum += p[o + Math.Min(n - 1, Math.Max(0, i)) * step];
                    for (int i = 0; i < n; i++)
                    {
                        tmp[i] = (byte)(sum / (2 * r + 1));
                        sum += p[o + Math.Min(n - 1, i + r + 1) * step] - p[o + Math.Max(0, i - r) * step];
                    }
                    for (int i = 0; i < n; i++) p[o + i * step] = tmp[i];
                }
        }
        static void Saturate(byte[] p, double s)
        {
            for (int i = 0; i + 2 < p.Length; i += 4)
            {
                double y = p[i] * .11 + p[i + 1] * .59 + p[i + 2] * .3;
                for (int c = 0; c < 3; c++) p[i + c] = (byte)Math.Max(0, Math.Min(255, y + (p[i + c] - y) * s));
            }
        }
    }

    /// <summary>Rounded glass slab: blurred backdrop, tint, lens-like edge and a specular rim.</summary>
    class GlassPanel : Grid
    {
        readonly Border back = new Border(), lens = new Border(), tint = new Border(), rim = new Border();
        public double Radius
        {
            set
            {
                foreach (var b in new[] { back, lens, tint, rim }) b.CornerRadius = new CornerRadius(value);
            }
        }
        public double TintOpacity { set { tint.Opacity = value; } }

        public GlassPanel(bool dark)
        {
            IsHitTestVisible = false;
            back.Background = new SolidColorBrush(dark ? Color.FromRgb(20, 20, 24) : Color.FromArgb(200, 225, 235, 245));
            lens.BorderThickness = new Thickness(5); lens.Opacity = .85;
            lens.Effect = null;
            tint.Background = dark
                ? (Brush)Brushes.Black
                : new LinearGradientBrush(Color.FromArgb(120, 255, 255, 255), Color.FromArgb(50, 255, 255, 255), 90);
            rim.BorderThickness = new Thickness(1.1);
            byte hi = (byte)(dark ? 90 : 235), lo = (byte)(dark ? 18 : 60);
            rim.BorderBrush = new LinearGradientBrush(new GradientStopCollection {
                new GradientStop(Color.FromArgb(hi,255,255,255),0), new GradientStop(Color.FromArgb(lo,255,255,255),.45),
                new GradientStop(Color.FromArgb(lo,255,255,255),.6), new GradientStop(Color.FromArgb((byte)(hi*.7),255,255,255),1) },
                new Point(0, 0), new Point(1, 1));
            Children.Add(back); Children.Add(lens); Children.Add(tint); Children.Add(rim);
        }

        public void SetBackdrop(ImageSource img)
        {
            if (img == null) return;
            back.Background = new ImageBrush(img) { Stretch = Stretch.Fill };
            // The edge shows a mirrored, enlarged piece of the backdrop: reads as refraction.
            lens.BorderBrush = new ImageBrush(img)
            {
                Stretch = Stretch.Fill,
                Viewbox = new Rect(.12, .12, .76, .76),
                RelativeTransform = new ScaleTransform(-1, -1, .5, .5)
            };
        }
    }

    static class Ui
    {
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static Brush White(double a) { var b = new SolidColorBrush(Color.FromArgb((byte)(a * 255), 255, 255, 255)); b.Freeze(); return b; }

        public static TextBlock Text(string t, double size, double alpha = 1, bool bold = false)
        {
            return new TextBlock
            {
                Text = t, FontSize = size, Foreground = White(alpha), FontFamily = Font, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            };
        }
        public static TextBlock Glyph(string g, double size, double alpha = 1)
        {
            return new TextBlock { Text = g, FontFamily = Icons, FontSize = size, Foreground = White(alpha), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        }

        /// <summary>Press-to-shrink button with a spring release.</summary>
        public static Border Button(UIElement child, double w, double h, double radius, double fill, Action click)
        {
            var sc = new ScaleTransform(1, 1);
            var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(radius), Background = White(Math.Max(.005, fill)), Child = child, RenderTransform = sc, RenderTransformOrigin = new Point(.5, .5) };
            var sp = new Spring(1, v => sc.ScaleX = sc.ScaleY = v, .3, .6, .001);
            b.MouseEnter += (s, e) => { if (e.LeftButton == MouseButtonState.Released) { b.Background = White(fill + .1); sp.To(1.05); } };
            b.MouseLeave += (s, e) => { b.Background = White(Math.Max(.005, fill)); sp.To(1); };
            b.MouseLeftButtonDown += (s, e) => { sp.To(.86); e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { sp.To(1); e.Handled = true; click(); };
            return b;
        }
    }

    /// <summary>Thick iOS Control Center style slider.</summary>
    class PillSlider : Grid
    {
        readonly Border fill = new Border { Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        readonly TextBlock icon; readonly Spring sp, press; double val; bool drag;
        public event Action<double> Changed;

        public PillSlider(string glyph, double w, double h)
        {
            Width = w; Height = h; Background = Ui.White(.2);
            Clip = new RectangleGeometry(new Rect(0, 0, w, h), h / 2, h / 2);
            icon = Ui.Glyph(glyph, 13); icon.HorizontalAlignment = HorizontalAlignment.Left; icon.Margin = new Thickness(10, 0, 0, 0);
            Children.Add(fill); Children.Add(icon);
            var st = new ScaleTransform(1, 1); RenderTransform = st; RenderTransformOrigin = new Point(.5, .5);
            sp = new Spring(0, v => { fill.Width = Math.Max(0, v * w); icon.Foreground = v * w > 20 ? Brushes.Black : Brushes.White; }, .25, .95, .002);
            press = new Spring(1, v => { st.ScaleX = 1 + (v - 1) * .3; st.ScaleY = v; }, .3, .6, .001);
            MouseLeftButtonDown += (s, e) => { drag = true; CaptureMouse(); press.To(1.12); Move(e); e.Handled = true; };
            MouseMove += (s, e) => { if (drag) { Move(e); e.Handled = true; } };
            MouseLeftButtonUp += (s, e) => { drag = false; ReleaseMouseCapture(); press.To(1); e.Handled = true; };
            LostMouseCapture += (s, e) => { drag = false; press.To(1); };
            MouseWheel += (s, e) => { Set(val + Math.Sign(e.Delta) * .04); e.Handled = true; };
        }
        void Move(MouseEventArgs e) { Set(e.GetPosition(this).X / Width); }
        void Set(double v) { v = Math.Max(0, Math.Min(1, v)); val = v; sp.To(v); if (Changed != null) Changed(v); }
        public string Icon { set { icon.Text = value; } }
        public double Value { set { if (drag) return; val = value; sp.To(value); } }
    }
}
