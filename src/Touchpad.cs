using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32;

namespace GlassIsland
{
    enum Flick { None, Up, Down, Left, Right, EdgeIn, EdgeOut, LeftIn, Four }

    /// <summary>Recognises one swipe per touch: three fingers anywhere, or two fingers coming in from the right or left edge. Pure logic, checked by --check.</summary>
    class ThreeFinger
    {
        class C { public double X, Y, X0, Y0, Land; public long T; }
        readonly Dictionary<int, C> on = new Dictionary<int, C>(); bool done; int peak;
        /// <summary>Pad width in pad heights.</summary>
        public double PadWidth = 1.7;
        const double EdgeZone = .35, EdgeThreshold = .11;   // right-hand 35 % of the pad, about 8 mm of travel
        const double MiddleFrom = .45, LeftZone = .3, LeftReach = .55, LightTouch = .07;   // to the right: 5 mm is enough
        /// <summary>True while the panel on the left is open: then any two-finger swipe to the left closes it.</summary>
        public Func<bool> AnyLeft;
        /// <summary>Receives the measurements of a leftward two-finger move (numbers only), for tuning.</summary>
        public Action<string> Trace; double tx, ty, tl;
        /// <summary>Four fingers: travel so far, and the final travel once when the gesture ends.</summary>
        public Action<double, double> Follow, Release; bool following; double fx, fy;
        void EndFollow() { if (!following) return; following = false; if (Release != null) Release(fx, fy); }
        /// <summary>Two fingers: travel so far, then sideways travel and speed (pad heights per second) once they lift.</summary>
        public Action<double, double> Pan, PanEnd; bool panning; double px, pv, pref; long pt;
        void EndPan(bool cancel) { if (!panning) return; panning = false; if (PanEnd != null) PanEnd(cancel ? 0 : px, cancel ? 0 : pv); }
        void MovePan(long t)
        {
            px = on.Values.Average(o => o.X - o.X0); double y = on.Values.Average(o => o.Y - o.Y0);
            if (!panning) { panning = true; pv = 0; pref = px; pt = t; }
            else if (t - pt >= 8) { pv = pv * .5 + (px - pref) / (t - pt) * 500; pref = px; pt = t; }
            if (Pan != null) Pan(px, y);
        }
        const double Threshold = .12;      // share of the pad height, about 9 mm here

        /// <summary>x and y are in pad heights, t in milliseconds.</summary>
        public Flick Feed(int id, bool tip, double x, double y, long t)
        {
            foreach (var k in on.Where(p => t - p.Value.T > 250).Select(p => p.Key).ToList()) on.Remove(k);
            if (on.Count < 4) EndFollow(); if (on.Count < 2) EndPan(false);
            if (on.Count == 0) { done = false; peak = 0; }
            if (!tip)
            {
                on.Remove(id); if (on.Count < 4) EndFollow(); if (on.Count < 2) EndPan(false);
                if (tx < -.05 && Trace != null) Trace(string.Format("2 fingers: start {0:0}% of width, moved {1:0.00} left, {2:0.00} vertical, opened={3}", tl / PadWidth * 100, -tx, ty, done));
                tx = 0; return Flick.None;
            }
            C c;
            if (!on.TryGetValue(id, out c))
            {
                on[id] = new C { X = x, Y = y, Land = x, T = t }; tx = 0;
                foreach (var o in on.Values) { o.X0 = o.X; o.Y0 = o.Y; }   // measure from the moment the last finger lands
                bool four = on.Count == 4 && peak < 4; peak = Math.Max(peak, on.Count); if (on.Count > 3) done = true; if (on.Count > 4) EndFollow(); if (on.Count > 2) EndPan(true);
                return four ? Flick.Four : Flick.None;      // four fingers stay with Windows; this only announces them
            }
            c.X = x; c.Y = y; c.T = t;
            if (on.Count == 4 && peak == 4)
            {
                following = true; fx = on.Values.Average(o => o.X - o.X0); fy = on.Values.Average(o => o.Y - o.Y0);
                if (Follow != null) Follow(fx, fy);
            }
            if (on.Count == 2 && peak == 2) MovePan(t);
            if (done) return Flick.None;
            if (on.Count == 2 && peak == 2) return Two();
            if (on.Count != 3) return Flick.None;
            double dx = on.Values.Average(o => o.X - o.X0), dy = on.Values.Average(o => o.Y - o.Y0);
            bool vert = Math.Abs(dy) > Math.Abs(dx); double d = vert ? dy : dx, other = vert ? dx : dy;
            if (Math.Abs(d) < Threshold || Math.Abs(other) > Math.Abs(d) * .7) return Flick.None;
            // Every finger has to travel along, so a resting palm or thumb does not trigger it.
            if (on.Values.Any(o => (vert ? o.Y - o.Y0 : o.X - o.X0) * Math.Sign(d) < Threshold * .4)) return Flick.None;
            done = true;
            return vert ? (d < 0 ? Flick.Up : Flick.Down) : (d < 0 ? Flick.Left : Flick.Right);
        }

        Flick Two()
        {
            double dx = on.Values.Average(o => o.X - o.X0), dy = on.Values.Average(o => o.Y - o.Y0);
            // Where the finger first touched counts, not where it was once the second finger arrived.
            double land = on.Values.Max(o => o.Land); tx = dx; ty = dy; tl = land;
            double need = dx > 0 ? LightTouch : EdgeThreshold; if (Math.Abs(dx) < need || Math.Abs(dy) > Math.Abs(dx) * .65) return Flick.None;
            if (on.Values.Any(o => (o.X - o.X0) * Math.Sign(dx) < need * .25)) return Flick.None;
            // Near the right side a short swipe will do. From the middle it has to be longer and quick, which slow sideways scrolling is not.
            if (dx < 0 && !(AnyLeft != null && AnyLeft()) && land < PadWidth * (1 - EdgeZone) && (land < PadWidth * MiddleFrom || -dx < .2 || pv > -.6)) return Flick.None;
            // To the right: anything that starts on the left counts, up to just past the middle if it is a flick and not slow sideways scrolling.
            double left = on.Values.Min(o => o.Land) / PadWidth; bool lead = left < LeftZone || left < LeftReach && pv > .35;
            if (dx > 0 && !lead && dx < EdgeThreshold) return Flick.None;
            done = true; if (dx < 0) return Flick.EdgeIn;
            return lead ? Flick.LeftIn : Flick.EdgeOut;      // from the middle it is also how browsers go back
        }
    }

    /// <summary>Reads precision touchpad contacts through Raw Input (no hook).</summary>
    class Touchpad
    {
        [StructLayout(LayoutKind.Sequential)] struct RID { public ushort Page, Usage; public uint Flags; public IntPtr H; }
        [StructLayout(LayoutKind.Sequential)]
        struct Caps { public ushort U, UP, In, Out, Feat; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] R; public ushort Link, IBC, IVC, IDI, OBC, OVC, ODI, FBC, FVC, FDI; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RID[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr p, ref uint size, uint header);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr h, uint c, IntPtr p, ref uint n);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out Caps c);
        [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int t, [Out] byte[] v, ref ushort n, IntPtr p);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int t, ushort page, ushort link, ushort usage, out uint v, IntPtr pp, IntPtr rep, uint len);
        [DllImport("hid.dll")] static extern int HidP_GetUsages(int t, ushort page, ushort link, [In, Out] ushort[] u, ref uint n, IntPtr pp, IntPtr rep, uint len);
        const int Ok = 0x00110000;

        class Pad { public IntPtr Pp; public List<ushort> Links = new List<ushort>(); public double Height = 1, Width = 1.7; }
        readonly Dictionary<IntPtr, Pad> pads = new Dictionary<IntPtr, Pad>(); readonly ThreeFinger rec = new ThreeFinger { Trace = Log.Write };
        IntPtr buf = Marshal.AllocHGlobal(1024); uint bufSize = 1024; readonly ushort[] usages = new ushort[32];
        public event Action<Flick> Swiped; public int Reports;
        public Action<double, double> Follow { set { rec.Follow = value; } }
        public Action<double, double> Release { set { rec.Release = value; } }
        public Func<bool> AnyLeft { set { rec.AnyLeft = value; } }
        public Action<double, double> Pan { set { rec.Pan = value; } }
        public Action<double, double> PanEnd { set { rec.PanEnd = value; } }

        public bool Attach(IntPtr hwnd)
        {
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
            return RegisterRawInputDevices(new[] { new RID { Page = 0x0D, Usage = 0x05, Flags = 0x100, H = hwnd } }, 1, (uint)Marshal.SizeOf(typeof(RID)));
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x00FF) { try { Read(lp); } catch (Exception e) { Log.Write("touchpad: " + e.Message); } }
            return IntPtr.Zero;
        }

        Pad PadOf(IntPtr dev)
        {
            Pad p; if (pads.TryGetValue(dev, out p)) return p;
            p = pads[dev] = new Pad(); uint n = 0; GetRawInputDeviceInfo(dev, 0x20000005, IntPtr.Zero, ref n); if (n == 0) return p;
            p.Pp = Marshal.AllocHGlobal((int)n); GetRawInputDeviceInfo(dev, 0x20000005, p.Pp, ref n);
            Caps c; HidP_GetCaps(p.Pp, out c); ushort m = c.IVC; var b = new byte[72 * Math.Max(1, (int)m)]; HidP_GetValueCaps(0, b, ref m, p.Pp);
            for (int i = 0; i < m; i++)
            {
                int page = BitConverter.ToUInt16(b, i * 72), usage = BitConverter.ToUInt16(b, i * 72 + 56); ushort link = BitConverter.ToUInt16(b, i * 72 + 6);
                if (page == 0x0D && usage == 0x51) p.Links.Add(link);                                   // one collection per finger slot
                if (page == 1 && usage == 0x31) p.Height = Math.Max(1, BitConverter.ToInt32(b, i * 72 + 44));
            }
            for (int i = 0; i < m; i++) if (BitConverter.ToUInt16(b, i * 72) == 1 && BitConverter.ToUInt16(b, i * 72 + 56) == 0x30) p.Width = BitConverter.ToInt32(b, i * 72 + 44) / p.Height;
            return p;
        }

        void Read(IntPtr lp)
        {
            uint size = 0, head = 24; GetRawInputData(lp, 0x10000003, IntPtr.Zero, ref size, head); if (size == 0) return;
            if (size > bufSize) { Marshal.FreeHGlobal(buf); buf = Marshal.AllocHGlobal((int)size); bufSize = size; }
            if (GetRawInputData(lp, 0x10000003, buf, ref size, head) != size || Marshal.ReadInt32(buf) != 2) return;
            var pad = PadOf(Marshal.ReadIntPtr(buf, 8)); if (pad.Links.Count == 0) return;
            int len = Marshal.ReadInt32(buf, 24), count = Marshal.ReadInt32(buf, 28); long t = Environment.TickCount & int.MaxValue; Reports++;
            for (int r = 0; r < count; r++)
            {
                var rep = IntPtr.Add(buf, 32 + r * len);
                foreach (var l in pad.Links)
                {
                    uint id, x, y;
                    if (HidP_GetUsageValue(0, 0x0D, l, 0x51, out id, pad.Pp, rep, (uint)len) != Ok || HidP_GetUsageValue(0, 1, l, 0x30, out x, pad.Pp, rep, (uint)len) != Ok || HidP_GetUsageValue(0, 1, l, 0x31, out y, pad.Pp, rep, (uint)len) != Ok) continue;
                    uint n = (uint)usages.Length; bool tip = false;
                    if (HidP_GetUsages(0, 0x0D, l, usages, ref n, pad.Pp, rep, (uint)len) == Ok) for (int i = 0; i < n; i++) tip |= usages[i] == 0x42;
                    rec.PadWidth = pad.Width; var f = rec.Feed((int)id, tip, x / pad.Height, y / pad.Height, t);
                    if (f != Flick.None && Swiped != null) Swiped(f);
                }
            }
        }
    }

    /// <summary>Turns Windows' own three-finger swipe off while this app handles it, and gives four fingers to Task View and desktops. Old values are kept for undo.</summary>
    static class WindowsSwipe
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad", Three = "ThreeFingerSlideEnabled", Four = "FourFingerSlideEnabled";
        static string Backup(string name) { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name == Three ? "swipe.state" : "swipe4.state"); }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint t, out IntPtr r);

        public static void Take()
        {
            // 0 = nothing, 2 = desktops and Task View, 3 = volume. Four fingers are set once, so a later choice in Windows Settings stays.
            bool a = Set(Three, 0, true), b = Set(Four, 2, false); if (a || b) Notify();
        }
        static bool Set(string name, int want, bool always)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                var v = k.GetValue(name); bool first = !File.Exists(Backup(name));
                if (first) File.WriteAllText(Backup(name), v == null ? "absent" : Convert.ToInt32(v).ToString());
                if (!first && !always || v is int && (int)v == want) return false;
                k.SetValue(name, want, RegistryValueKind.DWord); return true;
            }
        }
        public static void GiveBack() { bool a = Undo(Three), b = Undo(Four); if (a || b) Notify(); }
        static bool Undo(string name)
        {
            if (!File.Exists(Backup(name))) return false; var s = File.ReadAllText(Backup(name)).Trim(); int v;
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
                if (int.TryParse(s, out v)) k.SetValue(name, v, RegistryValueKind.DWord); else k.DeleteValue(name, false);
            File.Delete(Backup(name)); return true;
        }
        static void Notify() { IntPtr r; SendMessageTimeout(new IntPtr(0xffff), 0x1A, IntPtr.Zero, Key, 2, 500, out r); }
    }
}