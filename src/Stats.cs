using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

namespace GlassIsland
{
    /// <summary>CPU and memory from two cheap system calls. Nothing runs unless someone is looking.</summary>
    static class Stats
    {
        [StructLayout(LayoutKind.Sequential)]
        class MEM { public uint Len = 64, Load; public ulong Total, Avail, PTotal, PAvail, VTotal, VAvail, X; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MEM m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int c, IntPtr p, int n, out int need);

        static long li, lt;
        /// <summary>Share of all cores in use since the previous call, 0..1.</summary>
        public static double Cpu()
        {
            if (Demo.On) return .23; long i, k, u; if (!GetSystemTimes(out i, out k, out u)) return 0;
            long t = k + u, di = i - li, dt = t - lt; bool first = lt == 0; li = i; lt = t;
            return first || dt <= 0 ? 0 : Math.Max(0, Math.Min(1, 1 - (double)di / dt));
        }
        public static double Ram(out double usedGb, out double totalGb)
        {
            if (Demo.On) { usedGb = 7.4; totalGb = 15.8; return .47; }
            var m = new MEM(); GlobalMemoryStatusEx(m); totalGb = m.Total / 1073741824.0; usedGb = (m.Total - m.Avail) / 1073741824.0; return m.Load / 100.0;
        }

        public class AppUse { public string Name, Exe; public long Bytes; public List<IntPtr> Wins; public BitmapSource Icon; }
        static readonly Dictionary<string, string> names = new Dictionary<string, string>(), paths = new Dictionary<string, string>();
        static readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();

        /// <summary>Apps by private working set, the figure Task Manager shows. Windows' own processes are left out.</summary>
        public static List<AppUse> Top(int count)
        {
            if (Demo.On) return Demo.Uses.Take(count).ToList();
            var sum = new Dictionary<string, long>(); var pid = new Dictionary<string, uint>(); int size = 1 << 20, need; var p = Marshal.AllocHGlobal(size);
            try
            {
                while (NtQuerySystemInformation(5, p, size, out need) != 0) { if (size > 1 << 25) return new List<AppUse>(); size = Math.Max(size * 2, need); p = Marshal.ReAllocHGlobal(p, new IntPtr(size)); }
                for (var q = p; ;)
                {
                    int len = (ushort)Marshal.ReadInt16(q, 56); var sp = Marshal.ReadIntPtr(q, 64);
                    if (len > 0 && sp != IntPtr.Zero)
                    {
                        var n = Marshal.PtrToStringUni(sp, len / 2).ToLowerInvariant(); long v; sum.TryGetValue(n, out v); sum[n] = v + Marshal.ReadInt64(q, 8); pid[n] = (uint)Marshal.ReadIntPtr(q, 80).ToInt64();
                    }
                    int next = Marshal.ReadInt32(q); if (next == 0) break; q = IntPtr.Add(q, next);
                }
            }
            finally { Marshal.FreeHGlobal(p); }
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant(); var wins = Native.AppWindows(); var r = new List<AppUse>();
            foreach (var s in sum.OrderByDescending(x => x.Value))
            {
                string path; if (!paths.TryGetValue(s.Key, out path)) paths[s.Key] = path = Native.ExeOf(pid[s.Key]);
                if (path == null || path.ToLowerInvariant().StartsWith(win) || s.Key == "glassisland.exe") continue;
                string name; if (!names.TryGetValue(path, out name))
                {
                    try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
                    names[path] = name = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(path) : name.Trim();
                }
                BitmapSource ic; if (!icons.TryGetValue(path, out ic)) icons[path] = ic = Native.Icon(path, 40);
                r.Add(new AppUse { Name = name, Exe = path, Bytes = s.Value, Icon = ic, Wins = wins.Where(w => string.Equals(w.Exe, path, StringComparison.OrdinalIgnoreCase)).Select(w => w.H).ToList() });
                if (r.Count == count) break;
            }
            return r;
        }
    }

    /// <summary>Wi-Fi and Bluetooth switches through the Windows radio API.</summary>
    class Radios
    {
        readonly Dispatcher ui; Radio wifi, bt;
        public bool HasWifi, HasBt, WifiOn, BtOn; public string Network = "", Devices = "";
        public event Action Changed;
        public Radios(Dispatcher d) { ui = d; }

        bool net;
        /// <summary>Right after sign-in Windows may not list the radios yet, so a missing one is looked for again.</summary>
        public async Task Start()
        {
            if (Demo.On) { await Read(); return; } await Find(); Again();
        }
        async void Again() { for (int i = 0; i < 6 && (wifi == null || bt == null); i++) { await Task.Delay(5000); await Find(); } }
        async Task Find()
        {
            try
            {
                await Radio.RequestAccessAsync().ToTask();
                foreach (var r in await Radio.GetRadiosAsync().ToTask())
                {
                    if (r.Kind == RadioKind.WiFi && wifi == null) wifi = r; else if (r.Kind == RadioKind.Bluetooth && bt == null) bt = r; else continue;
                    r.StateChanged += (s, e) => ui.BeginInvoke(new Action(() => { var _ = Read(); }));
                }
                if (net) { await Read(); return; } net = true;
                NetworkInformation.NetworkStatusChanged += s => ui.BeginInvoke(new Action(() => { var _ = Read(); }));
            }
            catch (Exception e) { Log.Write("radios: " + e.Message); }
            await Read();
        }

        public async Task Read()
        {
            if (Demo.On) { HasWifi = HasBt = WifiOn = BtOn = true; Network = "Wi-Fi nhà"; Devices = "Tai nghe"; if (Changed != null) Changed(); return; }
            try
            {
                HasWifi = wifi != null; HasBt = bt != null; WifiOn = HasWifi && wifi.State == RadioState.On; BtOn = HasBt && bt.State == RadioState.On;
                Network = await Task.Run(() => { try { var p = NetworkInformation.GetInternetConnectionProfile(); return p == null ? "" : p.ProfileName; } catch { return ""; } });
                Devices = "";
                if (BtOn)
                {
                    var l = new List<string>();
                    foreach (var q in new[] { BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected), BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected) })
                        l.AddRange((await DeviceInformation.FindAllAsync(q).ToTask()).Select(d => d.Name).Where(n => !string.IsNullOrEmpty(n)));
                    Devices = string.Join(", ", l.Distinct());
                }
            }
            catch (Exception e) { Log.Write("radio state: " + e.Message); }
            if (Changed != null) Changed();
        }

        public void ToggleWifi() { Toggle(wifi); }
        public void ToggleBt() { Toggle(bt); }
        async void Toggle(Radio r)
        {
            if (r == null) return;
            try
            {
                var a = await r.SetStateAsync(r.State == RadioState.On ? RadioState.Off : RadioState.On).ToTask();
                if (a != RadioAccessStatus.Allowed) Log.Write("radio refused: " + a);
            }
            catch (Exception e) { Log.Write("radio: " + e.Message); }
            await Read();
        }
    }
}
