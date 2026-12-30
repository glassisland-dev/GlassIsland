using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.SpeechSynthesis;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

namespace GlassIsland
{
    /// <summary>
    /// Makes the guide video out of the real interface with made-up content (Demo.cs). Time moves frame by frame, nothing is recorded from the screen.
    ///   Film --voice DIR      speaks the lines with the Vietnamese voice of Windows, writes DIR\voice\NN.wav and the timeline
    ///   Film --scene N DIR    draws scene N as pictures
    ///   Film --still N T FILE draws one moment of a scene
    ///   Film --mix DIR        voice and a quiet, computed background chord into DIR\sound.wav
    ///   Film --encode DIR OUT KBPS   pictures and sound into an mp4
    ///   Film --peek MP4 T FILE       takes one picture out of a finished mp4, to check it
    /// </summary>
    static class Film
    {
        const int FW = 1920, FH = 1080, Fps = 30, Rate = 48000; const double Lead = .55, Pause = .4, Tail = .75;
        class Scene { public string Name; public string[] Lines; public Rect Caption; public double Cx, Cy, Zoom = 1; }
        static readonly double SW = SystemParameters.PrimaryScreenWidth, SH = SystemParameters.PrimaryScreenHeight;
        static readonly Rect Bottom = new Rect(210, 880, 1500, 150);
        static readonly Scene[] Scenes = {
            new Scene { Name = "title", Caption = new Rect(210, 610, 1500, 130), Lines = new[] { "GlassIsland mang đảo và dock kiểu kính lên Windows 11.", "Miễn phí, mã nguồn mở, và điều khiển bằng vài cái vuốt." } },
            new Scene { Name = "install", Caption = Bottom, Lines = new[] { "Vào mục Releases trên GitHub, tải tệp zip về rồi giải nén.", "Sau đó bấm đúp vào tệp Cai dat. Không cần quyền quản trị.", "Windows có thể cảnh báo, vì chương trình chưa có chữ ký số.", "Chỉ chạy tiếp nếu bạn tải đúng từ trang GitHub của dự án." } },
            new Scene { Name = "island", Caption = Bottom, Cy = -1, Zoom = 1.9, Lines = new[] { "Đảo nằm ở mép trên màn hình và luôn hiện giờ.", "Vuốt ba ngón xuống để chỉnh âm lượng, độ sáng và hẹn giờ.", "Khi đang nghe nhạc, vuốt hai ngón sang ngang để lật trang.", "Vuốt ba ngón xuống lần nữa để mở Tìm kiếm của Windows." } },
            new Scene { Name = "notice", Caption = Bottom, Cy = -1, Zoom = 1.9, Lines = new[] { "Thông báo mới cũng hiện ngay trên đảo.", "Lúc đó, vuốt ba ngón xuống là mở luôn ứng dụng." } },
            new Scene { Name = "dock", Caption = new Rect(210, 60, 1500, 130), Cy = 1, Zoom = 1.9, Lines = new[] { "Vuốt ba ngón lên để gọi dock.", "Rê chuột vào ứng dụng đang mở để thấy nút đóng.", "Vuốt ba ngón sang trái hoặc phải để chuyển ứng dụng." } },
            new Scene { Name = "panel", Caption = new Rect(70, 800, 1000, 170), Cx = 1, Zoom = 1.5, Lines = new[] { "Vuốt hai ngón từ mép phải vào để mở bảng điều khiển.", "Ở đây có Wi-Fi, Bluetooth, CPU, RAM và các nút nguồn." } },
            new Scene { Name = "drives", Caption = new Rect(850, 800, 1000, 170), Cx = -1, Zoom = 1.5, Lines = new[] { "Vuốt hai ngón từ trái sang phải để xem các ổ đĩa và chỗ còn trống.", "Bấm vào một ổ là mở được ngay." } },
            new Scene { Name = "alttab", Caption = Bottom, Lines = new[] { "Giữ Alt rồi nhấn Tab, các cửa sổ xếp thành một vòng tròn xoay.", "Thả Alt để mở cửa sổ đang ở phía trước." } },
            new Scene { Name = "options", Caption = Bottom, Lines = new[] { "Bấm chuột phải vào đảo để bật tắt từng phần, kể cả ẩn taskbar.", "Muốn gỡ, mở thư mục GlassIsland và chạy tệp Go cai dat.", "Taskbar và cử chỉ của Windows sẽ trở lại như cũ." } },
            new Scene { Name = "end", Caption = new Rect(210, 610, 1500, 130), Lines = new[] { "Link tải và mã nguồn có ở phần mô tả. Cảm ơn bạn đã xem!" } } };
        /// <summary>English words as a Vietnamese voice should say them. The captions keep the real spelling.</summary>
        static readonly string[] Say = { "GlassIsland", "gờ lát ai lần", "Windows 11", "uyn đâu mười một", "Windows", "uyn đâu", "Releases", "ri lít", "GitHub", "ghít hắp", "tệp zip", "tệp díp", "Cai dat", "cài đặt", "Go cai dat", "gỡ cài đặt", "Wi-Fi", "oai phai", "Bluetooth", "blu tút", "CPU", "xê pê u", "RAM", "ram", "Alt", "an", "Tab", "táp", "taskbar", "thanh tác vụ", "Link", "đường dẫn", "dock", "đốc" };

        [STAThread]
        static int Main(string[] a)
        {
            try
            {
                if (a[0] == "--voice") return Voice(a[1]).GetAwaiter().GetResult();
                if (a[0] == "--mix") return Mix(a[1]);
                if (a[0] == "--encode") return Encode(a[1], a[2], uint.Parse(a[3])).GetAwaiter().GetResult();
                if (a[0] == "--scene") return new Stage(int.Parse(a[1]), a[2], null, 0).Run();
                if (a[0] == "--still") return new Stage(int.Parse(a[1]), a[4], a[3], double.Parse(a[2], CultureInfo.InvariantCulture)).Run();
                if (a[0] == "--peek") return Peek(a[1], double.Parse(a[2], CultureInfo.InvariantCulture), a[3]).GetAwaiter().GetResult();
                return 2;
            }
            catch (Exception e) { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "film-error-" + (a.Length > 0 ? a[0].Trim('-') : "") + ".txt"), e.ToString()); return 1; }
        }

        // ---------- timeline ----------
        static double[][] starts; static double[] lengths;
        static void Timeline(string dir)
        {
            var d = File.ReadAllLines(Path.Combine(dir, "voice.txt")).Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray(); int k = 0; starts = new double[Scenes.Length][]; lengths = new double[Scenes.Length];
            for (int i = 0; i < Scenes.Length; i++)
            {
                double t = Lead; starts[i] = new double[Scenes[i].Lines.Length + 1];
                for (int j = 0; j < Scenes[i].Lines.Length; j++) { starts[i][j] = t; t += d[k++] + Pause; }
                starts[i][Scenes[i].Lines.Length] = t; lengths[i] = Math.Ceiling((t - Pause + Tail) * Fps) / Fps;
            }
        }

        // ---------- voice and music ----------
        static async Task<int> Voice(string dir)
        {
            Directory.CreateDirectory(Path.Combine(dir, "voice")); var v = SpeechSynthesizer.AllVoices.FirstOrDefault(x => x.Language == "vi-VN"); if (v == null) throw new Exception("no Vietnamese voice"); var l = new List<string>(); int n = 0;
            using (var s = new SpeechSynthesizer { Voice = v })
            {
                s.Options.SpeakingRate = 1.08;
                foreach (var line in Scenes.SelectMany(x => x.Lines))
                {
                    var t = line.Replace("Go cai dat", "gỡ cài đặt"); for (int i = 0; i < Say.Length; i += 2) t = System.Text.RegularExpressions.Regex.Replace(t, @"(?<!\w)" + System.Text.RegularExpressions.Regex.Escape(Say[i]) + @"(?!\w)", Say[i + 1]);
                    using (var st = await s.SynthesizeTextToStreamAsync(t).ToTask().ConfigureAwait(false)) using (var r = new DataReader(st.GetInputStreamAt(0)))
                    {
                        await r.LoadAsync((uint)st.Size).ToTask().ConfigureAwait(false); var b = new byte[st.Size]; r.ReadBytes(b); File.WriteAllBytes(Path.Combine(dir, "voice", (n++).ToString("00") + ".wav"), b);
                        l.Add((Read(b).Length / (double)Rate).ToString("0.000", CultureInfo.InvariantCulture));
                    }
                }
            }
            File.WriteAllLines(Path.Combine(dir, "voice.txt"), l); Timeline(dir); File.WriteAllLines(Path.Combine(dir, "timeline.txt"), Scenes.Select((x, i) => x.Name + " " + lengths[i].ToString("0.00", CultureInfo.InvariantCulture))); return 0;
        }
        /// <summary>Mono samples at 48 kHz, without the silence before and after.</summary>
        static float[] Read(byte[] b)
        {
            int p = 12, rate = 0, ch = 1, at = 0, len = 0; while (p + 8 <= b.Length) { var id = System.Text.Encoding.ASCII.GetString(b, p, 4); int n = BitConverter.ToInt32(b, p + 4); if (id == "fmt ") { ch = BitConverter.ToInt16(b, p + 10); rate = BitConverter.ToInt32(b, p + 12); } if (id == "data") { at = p + 8; len = Math.Min(n, b.Length - at); break; } p += 8 + n + n % 2; }
            var s = new float[len / 2 / ch]; for (int i = 0; i < s.Length; i++) s[i] = BitConverter.ToInt16(b, at + i * 2 * ch) / 32768f;
            int x0 = 0, x1 = s.Length - 1; while (x0 < x1 && Math.Abs(s[x0]) < .008) x0++; while (x1 > x0 && Math.Abs(s[x1]) < .008) x1--; x0 = Math.Max(0, x0 - rate / 50); x1 = Math.Min(s.Length - 1, x1 + rate / 16);
            var o = new float[(int)((x1 - x0) * (double)Rate / rate)]; for (int i = 0; i < o.Length; i++) { double q = x0 + i * (double)rate / Rate; int k = (int)q; double f = q - k; o[i] = (float)(s[k] * (1 - f) + s[Math.Min(s.Length - 1, k + 1)] * f); } return o;
        }
        static int Mix(string dir)
        {
            Timeline(dir); int total = (int)(lengths.Sum() * Rate); var m = new float[total]; int k = 0; double t0 = 0; float peak = .01f;
            var voice = new float[total];
            for (int i = 0; i < Scenes.Length; i++) { for (int j = 0; j < Scenes[i].Lines.Length; j++) { var s = Read(File.ReadAllBytes(Path.Combine(dir, "voice", (k++).ToString("00") + ".wav"))); int at = (int)((t0 + starts[i][j]) * Rate); for (int q = 0; q < s.Length && at + q < total; q++) { voice[at + q] += s[q]; peak = Math.Max(peak, Math.Abs(voice[at + q])); } } t0 += lengths[i]; }
            // Four soft chords going round, quieter while someone speaks.
            var chords = new[] { new[] { 130.81, 196.0, 261.63, 329.63 }, new[] { 98.0, 196.0, 246.94, 293.66 }, new[] { 110.0, 164.81, 261.63, 329.63 }, new[] { 87.31, 174.61, 220.0, 261.63 } }; const double Bar = 4.8; double duck = 1;
            for (int i = 0; i < total; i++)
            {
                double t = i / (double)Rate, x = 0;
                for (int c = 0; c < 2; c++)      // the chord that rings now and the one fading out under it
                {
                    int bar = (int)(t / Bar) - c; if (bar < 0) continue; double u = t - bar * Bar, env = Math.Min(1, u / 1.3) * Math.Max(0, Math.Min(1, (Bar + 1.6 - u) / 1.6)); if (env <= 0) continue; var ch = chords[bar % 4];
                    for (int q = 0; q < 4; q++) { double w = 2 * Math.PI * ch[q] * t; x += env * (Math.Sin(w) + .3 * Math.Sin(2.003 * w) + .5 * Math.Sin(1.0025 * w)) * (q == 0 ? .5 : .34); }
                    int step = (int)(u / .6); if (step < 8 && c == 0) { double z = u - step * .6; x += .5 * Math.Sin(2 * Math.PI * ch[1 + step * 2 % 3] * 2 * t) * Math.Exp(-z * 5) * Math.Min(1, z * 200); }
                }
                double want = Speaking(voice, i) ? .45 : 1; duck += (want - duck) * .00006; double edge = Math.Min(1, Math.Min(t / 1.5, (total - i) / (double)Rate / 2)); m[i] = (float)(voice[i] / peak * .82 + x * .042 * duck * Math.Max(0, edge));
            }
            using (var w = new BinaryWriter(File.Create(Path.Combine(dir, "sound.wav"))))
            {
                Action<string> tag = s => w.Write(System.Text.Encoding.ASCII.GetBytes(s)); tag("RIFF"); w.Write(36 + total * 4); tag("WAVEfmt "); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16); tag("data"); w.Write(total * 4);
                foreach (var s in m) { short v = (short)(Math.Max(-1, Math.Min(1, s)) * 32000); w.Write(v); w.Write(v); }
            }
            return 0;
        }
        static bool Speaking(float[] v, int i) { for (int q = -4800; q <= 14400; q += 480) if (i + q >= 0 && i + q < v.Length && Math.Abs(v[i + q]) > .01) return true; return false; }

        // ---------- mp4 ----------
        static async Task<int> Encode(string dir, string file, uint kbps)
        {
            Timeline(dir); var pics = Enumerable.Range(0, Scenes.Length).SelectMany(i => Enumerable.Range(0, (int)Math.Round(lengths[i] * Fps)).Select(f => Path.Combine(dir, "scene" + i, f.ToString("00000") + ".jpg"))).ToArray(); var gone = pics.FirstOrDefault(p => !File.Exists(p)); if (gone != null) throw new Exception("missing " + gone);
            var wav = File.ReadAllBytes(Path.Combine(dir, "sound.wav")); int at = 44, frame = 0;
            var vp = VideoEncodingProperties.CreateUncompressed("BGRA8", FW, FH); vp.FrameRate.Numerator = Fps; vp.FrameRate.Denominator = 1;
            var vd = new VideoStreamDescriptor(vp); var ad = new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(Rate, 2, 16)); var src = new MediaStreamSource(vd, ad) { BufferTime = TimeSpan.Zero, CanSeek = false, Duration = TimeSpan.FromSeconds(pics.Length / (double)Fps) };
            object gate = new object(); string bad = null; src.Starting += (s, e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
            src.SampleRequested += (s, e) =>
            {
                try
                {
                    if (e.Request.StreamDescriptor is VideoStreamDescriptor)
                    {
                        int f; lock (gate) f = frame++; if (f >= pics.Length) return;
                        var b = new FormatConvertedBitmap(new JpegBitmapDecoder(new MemoryStream(File.ReadAllBytes(pics[f])), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgr32, null, 0); var top = new byte[FW * FH * 4]; b.CopyPixels(top, FW * 4, 0); var px = new byte[top.Length]; for (int y = 0; y < FH; y++) System.Buffer.BlockCopy(top, y * FW * 4, px, (FH - 1 - y) * FW * 4, FW * 4);      // uncompressed RGB goes in bottom row first
                        var x = MediaStreamSample.CreateFromBuffer(Buffer_(px), TimeSpan.FromTicks(f * 10000000L / Fps)); x.Duration = TimeSpan.FromTicks(10000000L / Fps); e.Request.Sample = x;
                    }
                    else
                    {
                        int from; lock (gate) { from = at; at += 19200; } if (from >= wav.Length) return; int n = Math.Min(19200, wav.Length - from); var part = new byte[n]; System.Buffer.BlockCopy(wav, from, part, 0, n);
                        var x = MediaStreamSample.CreateFromBuffer(Buffer_(part), TimeSpan.FromTicks((from - 44) * 10000000L / (Rate * 4))); x.Duration = TimeSpan.FromTicks(n * 10000000L / (Rate * 4)); e.Request.Sample = x;
                    }
                }
                catch (Exception x) { bad = x.ToString(); }
            };
            var pro = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p); pro.Video.Bitrate = kbps * 1000; pro.Video.FrameRate.Numerator = Fps; pro.Video.FrameRate.Denominator = 1; pro.Audio.Bitrate = 128000;
            var dirOut = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(file)).ToTask().ConfigureAwait(false); var o = await dirOut.CreateFileAsync(Path.GetFileName(file), CreationCollisionOption.ReplaceExisting).ToTask().ConfigureAwait(false);
            using (var stream = await o.OpenAsync(FileAccessMode.ReadWrite).ToTask().ConfigureAwait(false))
            {
                var r = await new MediaTranscoder { HardwareAccelerationEnabled = false }.PrepareMediaStreamSourceTranscodeAsync(src, stream, pro).ToTask().ConfigureAwait(false); if (!r.CanTranscode) throw new Exception("transcode: " + r.FailureReason);
                var done = new TaskCompletionSource<bool>(); r.TranscodeAsync().Completed = (op, st) => { if (st == global::Windows.Foundation.AsyncStatus.Completed) done.SetResult(true); else done.SetException(op.ErrorCode ?? new Exception("stopped")); }; await done.Task.ConfigureAwait(false);
            }
            if (bad != null) throw new Exception(bad); return 0;
        }
        static IBuffer Buffer_(byte[] b) { var w = new DataWriter(); w.WriteBytes(b); return w.DetachBuffer(); }

        static async Task<int> Peek(string file, double t, string picture)
        {
            var c = new global::Windows.Media.Editing.MediaComposition(); c.Clips.Add(await global::Windows.Media.Editing.MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(file).ToTask().ConfigureAwait(false)).ToTask().ConfigureAwait(false));
            using (var s = await c.GetThumbnailAsync(TimeSpan.FromSeconds(t), FW, FH, global::Windows.Media.Editing.VideoFramePrecision.NearestFrame).ToTask().ConfigureAwait(false)) using (var r = new DataReader(s.GetInputStreamAt(0))) { await r.LoadAsync((uint)s.Size).ToTask().ConfigureAwait(false); var b = new byte[s.Size]; r.ReadBytes(b); File.WriteAllBytes(picture, b); } return 0;
        }

        // ---------- pictures ----------
        class Stage
        {
            readonly int no; readonly Scene sc; readonly double[] L; readonly double len; readonly string dir, still; readonly double stillAt; double S, cx, cy, t; BitmapSource wall, back;
            readonly Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; string error;
            Island island; Dock dock; SysPanel panel; DrivePanel drives; Switcher tabs; Media media; readonly List<Tuple<double, Action>> todo = new List<Tuple<double, Action>>();
            class Move { public double At; public int Fingers; public double Dx, Dy, X0 = double.NaN; public string Label; }
            readonly List<Move> moves = new List<Move>(); readonly RenderTargetBitmap page = new RenderTargetBitmap(FW, FH, 96, 96, PixelFormats.Pbgra32);

            public Stage(int n, string d, string stillFile, double at) { no = n; sc = Scenes[n]; dir = d; still = stillFile; stillAt = at; Timeline(dir); L = starts[n]; len = lengths[n]; }
            public int Run()
            {
                app.DispatcherUnhandledException += (s, e) => { error = e.Exception.ToString(); e.Handled = true; app.Shutdown(); }; app.Startup += async (s, e) => { try { await Film_(); } catch (Exception x) { error = x.ToString(); } app.Shutdown(); }; app.Run(); if (error != null) throw new Exception(error); return 0;
            }
            T Quiet<T>(T w) where T : Window { w.Opacity = 0; return w; }      // drawn from memory, never seen on the real screen
            void At(double when, Action a) { todo.Add(Tuple.Create(when, a)); }
            void Swipe(double when, int fingers, double dx, double dy, string label, double x0 = double.NaN) { moves.Add(new Move { At = when, Fingers = fingers, Dx = dx, Dy = dy, Label = label, X0 = x0 }); }

            async Task Film_()
            {
                Demo.Start(); Demo.Pace = .2; Demo.Clock = new DateTime(2026, 1, 15, 9, 41, 0); Spring.Manual = true; wall = Demo.Wallpaper(); Glass.TestWallpaper = wall;
                var cfg = new Settings { HideTaskbar = true }; media = new Media(app.Dispatcher); island = Quiet(new Island(media, new Volume(app.Dispatcher), cfg)); island.Show(); dock = Quiet(new Dock(cfg)); dock.CloseProbe = x => { }; dock.MenuProbe = x => { }; dock.Show();
                var rad = new Radios(app.Dispatcher); await rad.Start(); panel = Quiet(new SysPanel(rad)); drives = Quiet(new DrivePanel()); drives.Probe = x => { }; tabs = Quiet(new Switcher()); tabs.Probe = x => { };
                S = 1.25 * sc.Zoom * (1536 / SW); double hw = FW / 2.0 / S, hh = FH / 2.0 / S; cx = sc.Cx < 0 ? hw : sc.Cx > 0 ? SW - hw : SW / 2; cy = sc.Cy < 0 ? hh : sc.Cy > 0 ? SH - hh : SH / 2;
                Script(); todo.Sort((a, b) => a.Item1.CompareTo(b.Item1)); Background();
                await Task.Delay(700); for (int i = 0; i < 60; i++) Spring.Advance(1.0 / Fps);
                var od = Path.Combine(dir, "scene" + no); if (still == null) Directory.CreateDirectory(od); var clock = System.Diagnostics.Stopwatch.StartNew(); var tasks = new List<Task>(); double second = 0; int n = (int)Math.Round(len * Fps);
                for (int f = 0; f < n; f++)
                {
                    t = f / (double)Fps; while (todo.Count > 0 && todo[0].Item1 <= t) { var a = todo[0].Item2; todo.RemoveAt(0); a(); }
                    Demo.Clock = Demo.Clock.Value.AddSeconds(1.0 / Fps); if (t >= second) { second += 1; island.Tick(); }
                    Spring.Advance(1.0 / Fps); double wait = (f + 1) * 1000.0 / Fps / Demo.Pace - clock.ElapsedMilliseconds; await Task.Delay((int)Math.Max(1, wait));
                    if (still != null && t < stillAt) continue;
                    var name = still ?? Path.Combine(od, f.ToString("00000") + ".jpg"); var px = new byte[FW * FH * 4]; Compose(); page.CopyPixels(px, FW * 4, 0);
                    tasks.Add(Task.Run(() => { var e = new JpegBitmapEncoder { QualityLevel = 94 }; e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(FW, FH, 96, 96, PixelFormats.Bgr32, null, px, FW * 4))); using (var o = File.Create(name)) e.Save(o); }));
                    if (still != null) break; if (tasks.Count > 6) { await Task.WhenAny(tasks); tasks.RemoveAll(x => x.IsCompleted); }
                }
                await Task.WhenAll(tasks);
            }

            void Music(bool on) { media.Has = media.Playing = on; media.Title = "Giai điệu buổi sáng"; media.Artist = "Bản nhạc minh họa"; media.Dur = TimeSpan.FromSeconds(214); media.Seek(TimeSpan.FromSeconds(82)); media.Accent = Color.FromRgb(140, 205, 255); media.Raise(); }
            double hover = -1, appIn = -1, appSlide = -1, searchAt = -1, tapAt = -1; UIElement tile;

            void Script()
            {
                switch (sc.Name)
                {
                    case "title": At(L[0] + .2, dock.ShowDock); At(L[1] - .1, () => Music(true)); break;
                    case "island":
                        Swipe(L[1] + .1, 3, 0, 1, "3 ngón vuốt xuống"); At(L[1] + .55, island.Expand);
                        At(L[2] - .35, () => { Music(true); }); Swipe(L[2] + .7, 2, 1, 0, "2 ngón vuốt ngang"); Follow(L[2] + .7, 1, 0); Swipe(L[2] + 2.3, 2, -1, 0, "2 ngón vuốt ngang"); Follow(L[2] + 2.3, -1, 1);
                        Swipe(L[3] + .1, 3, 0, 1, "3 ngón vuốt xuống"); At(L[3] + .55, () => { island.Collapse(); searchAt = t; }); break;
                    case "notice":
                        At(L[0] + .3, () => { var n = new Notice { App = "Tin nhắn", Aumid = "chat", Icon = Demo.Icon("chat") }; Notices.Fill(n, new[] { "Lan", "Tối nay đi học nhóm không?" }); island.Notify(n); });
                        Swipe(L[1] + .5, 3, 0, 1, "3 ngón vuốt xuống"); At(L[1] + .95, () => { island.OpenNotice(); appIn = t; }); break;
                    case "dock":
                        Swipe(L[0] + .1, 3, 0, -1, "3 ngón vuốt lên"); At(L[0] + .55, dock.ShowDock);
                        At(L[1] + .2, () => { tile = dock.Tiles.ElementAt(4); hover = t; }); At(L[1] + .8, () => Mouse_(tile, Mouse.MouseEnterEvent)); At(L[2] - .3, () => { Mouse_(tile, Mouse.MouseLeaveEvent); hover = -1; });
                        Swipe(L[2] + .1, 3, -1, 0, "3 ngón vuốt ngang"); At(L[2] + .5, () => appSlide = t); break;
                    case "panel": Swipe(L[0] + .1, 2, -1, 0, "2 ngón từ mép phải vào", 1); At(L[0] + .55, panel.Open); break;
                    case "drives": Swipe(L[0] + .1, 2, 1, 0, "2 ngón từ trái sang phải", 0); At(L[0] + .55, drives.Open); At(L[1] + .5, () => tapAt = t); break;
                    case "alttab":
                        var l = Demo.Windows.ToList(); for (int i = 0; i < l.Count; i++) Switcher.Give(l[i], Demo.Page(i == 1 ? 1.25 : 1.78, i + 1), Demo.Icon(l[i].Key));
                        At(L[0] + .5, () => tabs.Begin(l, 1, false)); for (int i = 0; i < 5; i++) { At(TabAt(i), () => tabs.Do(TabDo.Next)); } At(L[1] + .7, () => { tabs.Do(TabDo.Commit); appIn = t; }); break;
                }
            }
            /// <summary>Five more presses, once round the ring, all of them before Alt is let go: a later one would open the ring again.</summary>
            double TabAt(int i) { return L[0] + 1.4 + i * (L[1] + .2 - L[0] - 1.4) / 4; }
            /// <summary>The page sticks to the fingers for as long as they move.</summary>
            void Follow(double at, int dir, int land) { for (int i = 0; i <= 14; i++) { double k = i / 14.0; At(at + .2 + k * .5, () => island.Pan(dir * .26 * k)); } At(at + .74, () => island.PanEnd(dir * .26, dir)); }
            static void Mouse_(UIElement e, RoutedEvent r) { e.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = r }); }

            static double Ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
            static Brush Fade(double a) { return Ui.White(Math.Max(0, Math.Min(1, a))); }
            static FormattedText Say_(string s, double size, bool bold, Brush b, double w = 0, TextAlignment al = TextAlignment.Left) { var f = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b, 1) { TextAlignment = al }; if (w > 0) f.MaxTextWidth = w; return f; }
            static void Glyph(DrawingContext d, string g, double size, double x, double y, Brush b) { var f = new FormattedText(g, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, b, 1); d.DrawText(f, new Point(x - f.Width / 2, y - f.Height / 2)); }
            Rect Map(double x, double y, double w, double h) { return new Rect((x - cx) * S + FW / 2.0, (y - cy) * S + FH / 2.0, w * S, h * S); }

            void Background()
            {
                var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
                using (var d = v.RenderOpen()) { d.DrawImage(wall, Map(0, 0, SW, SH)); if (sc.Name == "install" || sc.Name == "options" || sc.Name == "end") d.DrawRectangle(new SolidColorBrush(Color.FromArgb(120, 8, 10, 24)), null, new Rect(0, 0, FW, FH)); }
                var r = new RenderTargetBitmap(FW, FH, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); back = r;
            }
            void Put(DrawingContext d, Window w)
            {
                if (!w.IsVisible) return; var r = new RenderTargetBitmap((int)Math.Ceiling(w.Width * S), (int)Math.Ceiling(w.Height * S), 96 * S, 96 * S, PixelFormats.Pbgra32); r.Render((Visual)w.Content); d.DrawImage(r, Map(w.Left, w.Top, r.PixelWidth / S, r.PixelHeight / S));
            }

            void Compose()
            {
                var v = new DrawingVisual();
                using (var d = v.RenderOpen())
                {
                    d.DrawImage(back, new Rect(0, 0, FW, FH)); Extra(d);
                    if (sc.Name != "install" && sc.Name != "options") { if (sc.Name == "title" || sc.Name == "dock") Put(d, dock); Put(d, panel); Put(d, drives); Put(d, tabs); if (sc.Name != "end") Put(d, island); }
                    Front(d); Pad(d); Caption(d);
                    double dark = 1 - Math.Min(Ease(t / .3), Ease((len - t) / .3)); if (dark > .004) d.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(dark * 255), 6, 7, 16)), null, new Rect(0, 0, FW, FH));
                }
                page.Clear(); page.Render(v);
            }

            void Caption(DrawingContext d)
            {
                int k = -1; for (int i = 0; i < sc.Lines.Length; i++) if (t >= L[i] - .15) k = i; if (k < 0) return; double a = Ease((t - L[k] + .15) / .22); if (k == sc.Lines.Length - 1) a = Math.Min(a, Ease((len - t) / .35));
                var f = Say_(sc.Lines[k], 43, true, Brushes.White, sc.Caption.Width - 90, TextAlignment.Center); f.LineHeight = 56; double h = f.Height + 40, w = f.WidthIncludingTrailingWhitespace + 84, x = sc.Caption.X + (sc.Caption.Width - w) / 2, y = sc.Caption.Y + (sc.Caption.Height - h) / 2 + (1 - a) * 14;
                d.PushOpacity(a); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(178, 12, 14, 26)), new Pen(Ui.White(.2), 1.5), new Rect(x, y, w, h), 34, 34); d.DrawText(f, new Point(sc.Caption.X + 45, y + 18)); d.Pop();
            }

            /// <summary>The touchpad with the fingers on it.</summary>
            void Pad(DrawingContext d)
            {
                if (moves.Count == 0) return; double w = 440, h = 268, x = sc.Cx > 0 ? 350 : sc.Cx < 0 ? 1130 : 740, y = sc.Cy < 0 ? 560 : sc.Cy > 0 ? 300 : 400;
                var m = moves.LastOrDefault(q => t >= q.At - .35); double a = m == null ? 0 : Math.Min(Ease((t - m.At + .35) / .25), Ease((m.At + 1.75 - t) / .3)); var next = moves.FirstOrDefault(q => q.At > t); if (a <= .003) return;
                d.PushOpacity(a); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(200, 22, 25, 42)), new Pen(Ui.White(.32), 2.5), new Rect(x, y, w, h), 30, 30);
                double k = Ease((t - m.At) / .7), gap = 62, dx = m.Dx * 190, dy = m.Dy * 130, sx = double.IsNaN(m.X0) ? x + w / 2 - dx / 2 : m.X0 > .5 ? x + w - 62 : x + 62 + gap, sy = y + h / 2 - 16 - dy / 2, px = sx + dx * k, py = sy + dy * k;
                for (int i = 0; i < m.Fingers; i++)
                {
                    double ox = (double.IsNaN(m.X0) ? i - (m.Fingers - 1) / 2.0 : -i) * gap, oy = m.Fingers == 3 && i != 1 ? 12 : 0; var p = new Point(px + ox, py + oy);
                    if (k > .02) d.DrawLine(new Pen(new LinearGradientBrush(Color.FromArgb(0, 120, 190, 255), Color.FromArgb(150, 120, 190, 255), Math.Atan2(dy, dx) * 180 / Math.PI) { MappingMode = BrushMappingMode.RelativeToBoundingBox }, 26) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(sx + ox, sy + oy), p);
                    d.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, 120, 190, 255)), null, p, 31, 31); d.DrawEllipse(Brushes.White, null, p, 20, 20);
                }
                var f = Say_(m.Label, 26, true, Ui.White(.92), w, TextAlignment.Center); d.DrawText(f, new Point(x, y + h - 46)); d.Pop();
            }

            void Window_(DrawingContext d, Rect r, string icon, string name, int seed, double a, bool chat)
            {
                d.PushOpacity(a); for (int i = 1; i < 6; i++) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(16, 0, 0, 0)), null, Rect.Inflate(r, i * 5, i * 5), 22 + i * 5, 22 + i * 5);
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(248, 249, 252)), null, r, 20, 20); d.DrawImage(Demo.Icon(icon), new Rect(r.X + 24, r.Y + 16, 40, 40)); d.DrawText(Say_(name, 26, true, new SolidColorBrush(Color.FromRgb(40, 44, 58))), new Point(r.X + 78, r.Y + 18)); d.DrawRectangle(new SolidColorBrush(Color.FromRgb(226, 229, 236)), null, new Rect(r.X, r.Y + 72, r.Width, 1.5)); var rnd = new Random(seed);
                for (int i = 0; r.Y + 104 + i * 58 < r.Bottom - 44; i++)
                {
                    double w = (r.Width - 120) * (.28 + rnd.NextDouble() * .32), y = r.Y + 104 + i * 58; bool mine = i % 3 == 1;
                    if (chat) d.DrawRoundedRectangle(new SolidColorBrush(mine ? Color.FromRgb(52, 199, 100) : Color.FromRgb(224, 228, 236)), null, new Rect(mine ? r.Right - 40 - w : r.X + 40, y, w, 42), 21, 21); else d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(222, 226, 234)), null, new Rect(r.X + 40, y, (r.Width - 80) * (.55 + rnd.NextDouble() * .45), 18), 9, 9);
                }
                d.Pop();
            }
            /// <summary>Drawn behind our own windows.</summary>
            void Extra(DrawingContext d)
            {
                if (sc.Name == "notice" && appIn >= 0) { double a = Ease((t - appIn) / .4); Window_(d, new Rect(560, 250 + (1 - a) * 60, 800, 600), "chat", "Tin nhắn - Lan", 5, a, true); }
                if (sc.Name == "alttab" && appIn >= 0) { double a = Ease((t - appIn - .1) / .35); Window_(d, new Rect(410, 150 + (1 - a) * 40, 1100, 680), "notes", "Việc cần làm - Ghi chú", 8, a, false); }
                if (sc.Name == "dock" && t > L[2] - .25)
                {
                    double a = Ease((t - L[2] + .25) / .3), k = appSlide < 0 ? 0 : Ease((t - appSlide) / .55), w = 860; Window_(d, new Rect(960 - w / 2 - k * 1500, 610 - 400 + 10, w, 560), "photos", "Ảnh Đà Lạt - Ảnh", 3, a * (1 - k * .5), false); Window_(d, new Rect(960 - w / 2 + (1 - k) * 1500, 220, w, 560), "web", "Lịch học tuần này - Trình duyệt", 9, a, false);
                }
            }
            /// <summary>Drawn over our own windows.</summary>
            void Front(DrawingContext d)
            {
                if (sc.Name == "title" || sc.Name == "end")
                {
                    double a = Ease((t - .1) / .5); d.PushOpacity(a); var f = Say_("GlassIsland", 150, true, Brushes.White, FW, TextAlignment.Center); d.DrawText(f, new Point(0, 330 + (1 - a) * 20)); var s = Say_(sc.Name == "title" ? "Đảo, dock và Alt + Tab kiểu kính cho Windows 11" : "Miễn phí · Mã nguồn mở · Giấy phép MIT", 40, false, Ui.White(.86), FW, TextAlignment.Center); d.DrawText(s, new Point(0, 520)); d.Pop();
                }
                if (sc.Name == "install") Install(d);
                if (sc.Name == "options") Options(d);
                if (sc.Name == "island" && searchAt >= 0)
                {
                    double a = Ease((t - searchAt - .1) / .35); d.PushOpacity(a); var r = new Rect(510, 190 + (1 - a) * 30, 900, 92); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(235, 245, 247, 252)), null, r, 46, 46); Glyph(d, "\uE721", 34, r.X + 56, r.Y + 46, new SolidColorBrush(Color.FromRgb(60, 90, 200)));
                    d.DrawText(Say_("Nhập vào đây để tìm kiếm", 32, false, new SolidColorBrush(Color.FromRgb(90, 96, 112))), new Point(r.X + 100, r.Y + 24)); if ((int)(t * 2) % 2 == 0) d.DrawRectangle(new SolidColorBrush(Color.FromRgb(60, 90, 200)), null, new Rect(r.X + 92, r.Y + 26, 3, 40)); d.Pop();
                }
                if (sc.Name == "dock" && hover >= 0 && tile != null) { var p = tile.TransformToAncestor((Visual)dock.Content).Transform(new Point(28, 40)); var m = Map(dock.Left + p.X, dock.Top + p.Y, 0, 0); double k = Ease((t - hover) / .6); Cursor(d, m.X + (1 - k) * 260, m.Y - (1 - k) * 330, Math.Min(1, k * 3)); }
                if (sc.Name == "drives" && tapAt >= 0) { var b = drives.Boxes.ElementAt(1); if (b.IsVisible) { var p = b.TransformToAncestor((Visual)drives.Content).Transform(new Point(210, 44)); var m = Map(drives.Left + p.X, drives.Top + p.Y, 0, 0); double k = Ease((t - tapAt) / .6); Cursor(d, m.X + (1 - k) * 420, m.Y + (1 - k) * 200, Math.Min(1, k * 3)); double q = (t - tapAt - .75) / .5; if (q > 0 && q < 1) d.DrawEllipse(null, new Pen(Fade(1 - q), 5), m.TopLeft, 16 + q * 50, 16 + q * 50); } }
                if (sc.Name == "alttab")
                {
                    bool alt = t > L[0] + .3 && t < L[1] + .7, tab = false; for (int i = -1; i < 5; i++) { double at = i < 0 ? L[0] + .45 : TabAt(i); tab |= t >= at - .06 && t < at + .16; } Key(d, 770, 60, 180, "Alt", alt); Key(d, 970, 60, 180, "Tab", tab);
                }
            }
            static void Cursor(DrawingContext d, double x, double y, double a)
            {
                var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(x, y), true, true); foreach (var p in new[] { new Point(0, 44), new Point(11, 34), new Point(19, 52), new Point(28, 48), new Point(20, 31), new Point(35, 31) }) c.LineTo(new Point(x + p.X, y + p.Y), true, true); } d.PushOpacity(a); d.DrawGeometry(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(20, 22, 34)), 3) { LineJoin = PenLineJoin.Round }, g); d.Pop();
            }
            static void Key(DrawingContext d, double x, double y, double w, string s, bool on)
            {
                double o = on ? 7 : 0; d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(200, 10, 12, 24)), null, new Rect(x, y + 10, w, 110), 22, 22); d.DrawRoundedRectangle(new SolidColorBrush(on ? Color.FromRgb(10, 132, 255) : Color.FromRgb(58, 64, 88)), new Pen(Ui.White(.35), 2), new Rect(x, y + o, w, 106), 22, 22); d.DrawText(Say_(s, 44, true, Brushes.White, w, TextAlignment.Center), new Point(x, y + o + 22));
            }

            void Card(DrawingContext d, Rect r, double a, string glyph, Color c, string head, string text)
            {
                if (a <= .003) return; d.PushOpacity(a); r.Y += (1 - a) * 26; d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(150, 34, 38, 62)), new Pen(Ui.White(.28), 2), r, 40, 40); d.DrawEllipse(new SolidColorBrush(c), null, new Point(r.X + r.Width / 2, r.Y + 118), 66, 66); Glyph(d, glyph, 58, r.X + r.Width / 2, r.Y + 118, Brushes.White);
                d.DrawText(Say_(head, 38, true, Brushes.White, r.Width - 40, TextAlignment.Center), new Point(r.X + 20, r.Y + 212)); d.DrawText(Say_(text, 28, false, Ui.White(.8), r.Width - 60, TextAlignment.Center), new Point(r.X + 30, r.Y + 272)); d.Pop();
            }
            void Install(DrawingContext d)
            {
                double gone = 1 - Ease((t - L[2] + .3) / .3); var blue = Color.FromRgb(10, 132, 255); d.DrawText(Say_("Tải về và cài", 72, true, Brushes.White, FW, TextAlignment.Center), new Point(0, 90));
                Card(d, new Rect(180, 300, 480, 400), Ease((t - L[0]) / .4) * gone, "\uE896", blue, "1. Tải tệp zip", "Mục Releases trên trang GitHub của dự án"); Card(d, new Rect(720, 300, 480, 400), Ease((t - L[0] - 1.9) / .4) * gone, "\uE8B7", Color.FromRgb(255, 159, 10), "2. Giải nén", "Bấm chuột phải, chọn Extract All"); Card(d, new Rect(1260, 300, 480, 400), Ease((t - L[1] - .2) / .4) * gone, "\uE73E", Color.FromRgb(48, 199, 90), "3. Bấm đúp", "Tệp Cai dat.cmd. Xong!");
                Card(d, new Rect(560, 270, 800, 440), Ease((t - L[2]) / .4), "\uE7BA", Color.FromRgb(255, 105, 60), "Cảnh báo của Windows", "Chương trình miễn phí này chưa có chữ ký số trả phí.\nHãy kiểm tra bạn đã tải đúng từ trang GitHub của dự án.");
            }
            static readonly string[] Items = { "Dùng cử chỉ vuốt trên touchpad", "Ẩn taskbar Windows", "Luôn hiện đảo", "Hiện thông báo trên đảo", "Alt + Tab kiểu kính" };
            void Options(DrawingContext d)
            {
                d.DrawText(Say_(t < L[1] - .2 ? "Tùy chọn" : "Gỡ cài đặt", 72, true, Brushes.White, FW, TextAlignment.Center), new Point(0, 90)); double a = Ease((t - L[0] + .1) / .4) * (1 - Ease((t - L[1] + .3) / .3));
                if (a > .003)
                {
                    d.PushOpacity(a); var r = new Rect(560, 230, 800, 560); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(244, 248, 249, 252)), null, r, 28, 28); var ink = new SolidColorBrush(Color.FromRgb(34, 38, 52));
                    for (int i = 0; i < 5; i++) { bool on = i != 1 || t > L[0] + 3; double y = r.Y + 30 + i * 82; if (i == 1) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(222, 234, 252)), null, new Rect(r.X + 14, y - 4, r.Width - 28, 72), 16, 16); if (on) Glyph(d, "\uE73E", 32, r.X + 58, y + 33, new SolidColorBrush(Color.FromRgb(10, 132, 255))); d.DrawText(Say_(Items[i], 35, false, ink), new Point(r.X + 104, y + 8)); }
                    d.DrawRectangle(new SolidColorBrush(Color.FromRgb(216, 220, 230)), null, new Rect(r.X + 24, r.Y + 448, r.Width - 48, 2)); d.DrawText(Say_("Thoát GlassIsland", 35, false, ink), new Point(r.X + 104, r.Y + 472)); d.Pop();
                }
                double late = Ease((t - L[2]) / .4); Card(d, new Rect(560 - 290 * late, 290, 800 - 200 * late, 420), Ease((t - L[1]) / .4), "\uE8B7", Color.FromRgb(255, 159, 10), "Go cai dat.cmd", "Nằm trong thư mục GlassIsland của bạn"); Card(d, new Rect(1050, 290, 600, 420), late, "\uE7A7", Color.FromRgb(48, 199, 90), "Trở lại như cũ", "Taskbar và cử chỉ touchpad của Windows");
            }
        }
    }
}
