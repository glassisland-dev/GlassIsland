using System;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace GlassIsland
{
    /// <summary>What is playing right now, from the Windows media session (Spotify, browsers, ...).</summary>
    class Media
    {
        readonly Dispatcher ui; GlobalSystemMediaTransportControlsSessionManager mgr; GlobalSystemMediaTransportControlsSession ses;
        int version;
        public string Title = "", Artist = ""; public BitmapSource Art; public Color Accent = Colors.White;
        public bool Playing, Has; public TimeSpan Pos, Dur; DateTime posAt;
        public event Action Changed;

        public Media(Dispatcher d) { ui = d; }

        /// <summary>Right after sign-in the service may not be up yet, so it tries again a few times.</summary>
        public async void Start()
        {
            for (int i = 0; i < 8 && !await Connect(); i++) await Task.Delay(4000);
        }
        async Task<bool> Connect()
        {
            try
            {
                mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().ToTask();
                mgr.CurrentSessionChanged += (s, e) => ui.BeginInvoke(new Action(Attach));
                Attach(); return true;
            }
            catch (Exception ex) { Log.Write("media: " + ex.Message); return false; }
        }

        public void Raise() { if (Changed != null) Changed(); }

        void Attach()
        {
            try
            {
                var s = mgr.GetCurrentSession();
                if (ses != null) { ses.MediaPropertiesChanged -= OnProps; ses.PlaybackInfoChanged -= OnPlay; ses.TimelinePropertiesChanged -= OnTime; }
                ses = s;
                if (ses != null) { ses.MediaPropertiesChanged += OnProps; ses.PlaybackInfoChanged += OnPlay; ses.TimelinePropertiesChanged += OnTime; }
            }
            catch (Exception ex) { Log.Write("media attach: " + ex.Message); ses = null; }
            Refresh();
        }
        void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { ui.BeginInvoke(new Action(Refresh)); }
        void OnPlay(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) { ui.BeginInvoke(new Action(ReadState)); }
        void OnTime(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) { ui.BeginInvoke(new Action(ReadState)); }

        void ReadState()
        {
            try
            {
                Has = ses != null;
                Playing = Has && ses.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                if (Has) { var t = ses.GetTimelineProperties(); Pos = t.Position; Dur = t.EndTime - t.StartTime; posAt = t.LastUpdatedTime.Year < 2000 ? DateTime.UtcNow : t.LastUpdatedTime.UtcDateTime; }
            }
            catch { Has = Playing = false; }
            if (Changed != null) Changed();
        }

        async void Refresh()
        {
            int v = ++version;
            if (ses == null) { Title = Artist = ""; Art = null; ReadState(); return; }
            try
            {
                var p = await ses.TryGetMediaPropertiesAsync().ToTask();
                if (v != version) return;
                Title = p.Title ?? ""; Artist = p.Artist ?? "";
                BitmapSource art = null;
                if (p.Thumbnail != null)
                    using (var r = await p.Thumbnail.OpenReadAsync().ToTask())
                    using (var rd = new DataReader(r.GetInputStreamAt(0)))
                    {
                        uint n = await rd.LoadAsync((uint)Math.Min(r.Size, 8000000)).ToTask(); var raw = new byte[n]; rd.ReadBytes(raw); var ms = new MemoryStream(raw);
                        var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelHeight = 160; b.StreamSource = ms; b.EndInit(); b.Freeze(); art = b;
                    }
                if (v != version) return;
                Art = art; Accent = art == null ? Colors.White : Average(art);
            }
            catch (Exception ex) { Log.Write("media props: " + ex.Message); }
            ReadState();
        }

        static Color Average(BitmapSource src)
        {
            var s = new FormatConvertedBitmap(new TransformedBitmap(src, new ScaleTransform(8.0 / src.PixelWidth, 8.0 / src.PixelHeight)), PixelFormats.Bgr32, null, 0);
            var p = new byte[s.PixelWidth * s.PixelHeight * 4]; s.CopyPixels(p, s.PixelWidth * 4, 0);
            double b = 0, g = 0, r = 0; for (int i = 0; i < p.Length; i += 4) { b += p[i]; g += p[i + 1]; r += p[i + 2]; }
            double m = Math.Max(1, Math.Max(r, Math.Max(g, b))), k = 245 / m;   // brighten so it reads on black
            return Color.FromRgb((byte)(r * k), (byte)(g * k), (byte)(b * k));
        }

        public TimeSpan Now
        {
            get
            {
                var p = Playing ? Pos + (DateTime.UtcNow - posAt) : Pos;
                return p < TimeSpan.Zero ? TimeSpan.Zero : p > Dur ? Dur : p;
            }
        }
        async void Run(Func<GlobalSystemMediaTransportControlsSession, Task> f) { try { if (ses != null) await f(ses); } catch (Exception ex) { Log.Write("media cmd: " + ex.Message); } }
        public void Toggle() { Run(s => s.TryTogglePlayPauseAsync().ToTask()); }
        public void Next() { Run(s => s.TrySkipNextAsync().ToTask()); }
        public void Prev() { Run(s => s.TrySkipPreviousAsync().ToTask()); }
        public void Seek(TimeSpan t) { Pos = t; posAt = DateTime.UtcNow; Run(s => s.TryChangePlaybackPositionAsync(t.Ticks).ToTask()); }
    }

    /// <summary>Master volume of the default output device.</summary>
    class Volume : Volume.ICallback
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumerator { [PreserveSig] int EnumAudioEndpoints(int f, int m, out IntPtr c); [PreserveSig] int GetDefaultAudioEndpoint(int f, int r, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int a, out IntPtr s);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpoint
        {
            [PreserveSig] int RegisterControlChangeNotify(ICallback c);
            [PreserveSig] int UnregisterControlChangeNotify(ICallback c);
            [PreserveSig] int GetChannelCount(out int n);
            [PreserveSig] int SetMasterVolumeLevel(float v, ref Guid g);
            [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid g);
            [PreserveSig] int GetMasterVolumeLevel(out float v);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            [PreserveSig] int SetChannelVolumeLevel(uint c, float v, ref Guid g);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint c, float v, ref Guid g);
            [PreserveSig] int GetChannelVolumeLevel(uint c, out float v);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint c, out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ICallback { [PreserveSig] int OnNotify(IntPtr data); }

        static Guid Mine = Guid.NewGuid();
        readonly Dispatcher ui; IEndpoint ep; string id;
        public double Level; public bool Muted;
        /// <summary>Argument is true when the change came from outside this app.</summary>
        public event Action<bool> Changed;

        public Volume(Dispatcher d) { ui = d; }

        /// <summary>Re-binds when headphones or another device become the default.</summary>
        public void Bind()
        {
            try
            {
                if (Demo.On) { Level = .62; return; } var en = (IEnumerator)new Enumerator(); IDevice dev;
                if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0) return;
                string nid; dev.GetId(out nid);
                if (nid == id && ep != null) return;
                if (ep != null) ep.UnregisterControlChangeNotify(this);
                var iid = typeof(IEndpoint).GUID; object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return;
                ep = (IEndpoint)o; id = nid; ep.RegisterControlChangeNotify(this);
                float v; ep.GetMasterVolumeLevelScalar(out v); Level = v; ep.GetMute(out Muted);
                if (Changed != null) Changed(false);
            }
            catch (Exception ex) { Log.Write("volume: " + ex.Message); }
        }
        public int OnNotify(IntPtr p)
        {
            var g = (Guid)Marshal.PtrToStructure(p, typeof(Guid));
            bool m = Marshal.ReadInt32(p, 16) != 0; float v = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(p, 20)), 0);
            ui.BeginInvoke(new Action(() =>
            {
                bool same = Math.Abs(v - Level) < .001 && m == Muted;
                Level = v; Muted = m; if (!same && Changed != null) Changed(g != Mine);
            }));
            return 0;
        }
        public void Set(double v)
        {
            if (ep == null) return;
            Level = v; ep.SetMasterVolumeLevelScalar((float)v, ref Mine);
            if (Muted && v > 0) { Muted = false; ep.SetMute(false, ref Mine); }
        }
    }

    /// <summary>Laptop panel brightness through WMI, always off the UI thread.</summary>
    static class Brightness
    {
        static int want = -1; static bool busy; static readonly object gate = new object();
        public static Task<int> Get()
        {
            if (Demo.On) return Task.FromResult(74);
            return Task.Run(() =>
            {
                try
                {
                    using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                        foreach (ManagementObject o in s.Get()) return Convert.ToInt32(o["CurrentBrightness"]);
                }
                catch { }
                return -1;
            });
        }
        public static void Set(int v)
        {
            lock (gate) { want = v; if (busy) return; busy = true; }
            Task.Run(() =>
            {
                while (true)
                {
                    int t; lock (gate) { if (want < 0) { busy = false; return; } t = want; want = -1; }
                    try
                    {
                        using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                            foreach (ManagementObject o in s.Get()) o.InvokeMethod("WmiSetBrightness", new object[] { (uint)0, (byte)t });
                    }
                    catch (Exception ex) { Log.Write("brightness: " + ex.Message); }
                }
            });
        }
    }

    /// <summary>Awaits WinRT operations without needing the Windows SDK metadata.</summary>
    static class WinRt
    {
        public static Task<T> ToTask<T>(this IAsyncOperation<T> op)
        {
            var t = new TaskCompletionSource<T>();
            op.Completed = (o, s) =>
            {
                try { if (s == AsyncStatus.Completed) t.SetResult(o.GetResults()); else if (s == AsyncStatus.Canceled) t.SetCanceled(); else t.SetException(o.ErrorCode); }
                catch (Exception e) { t.TrySetException(e); }
            };
            return t.Task;
        }
    }

    static class Log
    {
        static readonly object gate = new object();
        public static void Write(string s)
        {
            try
            {
                lock (gate)
                {
                    var p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log.txt");
                    if (File.Exists(p) && new FileInfo(p).Length > 200000) File.Delete(p);
                    File.AppendAllText(p, DateTime.Now.ToString("s") + "  " + s + "\r\n");
                }
            }
            catch { }
        }
    }
}
