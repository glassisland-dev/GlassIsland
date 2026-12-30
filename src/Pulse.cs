using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;

namespace GlassIsland
{
    /// <summary>
    /// Notes in the log when something stood still, and who: this program, Windows' Explorer or the keyboard. Together with the free memory
    /// that tells a fault here from a computer that is short of memory. One look per second, times only.
    /// </summary>
    static class Pulse
    {
        const int Slow = 700; static int quietUntil = Environment.TickCount;
        public static void Start(Dispatcher ui) { new Thread(() => Run(ui)) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start(); }

        static void Run(Dispatcher ui)
        {
            while (!ui.HasShutdownStarted)
            {
                Thread.Sleep(1000);
                try
                {
                    // Both are asked at the same moment, so one that waits for the other shows up as such.
                    var w = Stopwatch.StartNew(); long mine = -1; ui.BeginInvoke(DispatcherPriority.Send, new Action(() => Interlocked.Exchange(ref mine, w.ElapsedMilliseconds)));
                    while (!Native.ExplorerAnswers(500) && w.ElapsedMilliseconds < 30000) { } long shell = w.ElapsedMilliseconds;
                    while (Interlocked.Read(ref mine) < 0 && w.ElapsedMilliseconds < 30000 && !ui.HasShutdownStarted) Thread.Sleep(15);
                    long me = Interlocked.Read(ref mine); if (me < 0) me = w.ElapsedMilliseconds; int keys = AltTab.Late();
                    if (me < Slow && shell < Slow && keys < Slow || Environment.TickCount - quietUntil < 0) continue;
                    double used, total; Stats.Ram(out used, out total); quietUntil = Environment.TickCount + 5000;
                    Log.Write(string.Format("slow: GlassIsland {0} ms, Explorer {1} ms, keys {2} ms, free memory {3:0} MB of {4:0}", me, shell, keys, (total - used) * 1024, total * 1024));
                }
                catch (Exception e) { Log.Write("pulse: " + e.Message); return; }
            }
        }
    }
}