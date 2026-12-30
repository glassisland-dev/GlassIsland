using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace GlassIsland
{
    class Notice { public uint Id; public string App = "", Aumid = "", Title = "", Body = ""; public BitmapSource Icon; }

    /// <summary>
    /// New Windows notifications. The change event does not exist for programs without a package, and a read costs about 60 ms of CPU,
    /// so a thread looks at the time stamp of Windows' notification store (0.05 ms) and reads only when it moved.
    /// The text stays in memory: nothing is logged or saved.
    /// </summary>
    class Notices
    {
        readonly Dispatcher ui; readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>(); UserNotificationListener from; HashSet<uint> known;
        public Action<Notice> Arrived;
        public Notices(Dispatcher d) { ui = d; }
        public void Start() { new Thread(Watch) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start(); }

        static readonly string Store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db");
        static long Stamp() { return File.GetLastWriteTimeUtc(Store + "-wal").Ticks ^ File.GetLastWriteTimeUtc(Store).Ticks; }

        void Watch()
        {
            long seen = 0; int fails = 0;
            while (true)
            {
                try
                {
                    long now = Stamp();      // taken before reading, so a change during the read is not missed
                    if (now != seen) { Read(); seen = now; fails = 0; }
                }
                catch (Exception e) { if (fails++ == 0) Log.Write("notices: " + e.Message.Trim()); Thread.Sleep(Math.Min(60000, 3000 * fails)); }
                Thread.Sleep(250);
            }
        }

        void Read()
        {
            if (from == null)
            {
                var l = UserNotificationListener.Current; var a = l.GetAccessStatus();
                if (a != UserNotificationListenerAccessStatus.Allowed) throw new InvalidOperationException("access is " + a);
                from = l;
            }
            var all = from.GetNotificationsAsync(NotificationKinds.Toast).ToTask().Result; var ids = new HashSet<uint>(all.Select(x => x.Id));
            if (known != null)
                foreach (var x in all.Where(x => !known.Contains(x.Id) && DateTimeOffset.Now - x.CreationTime < TimeSpan.FromMinutes(1)).OrderBy(x => x.CreationTime))
                {
                    var n = Convert(x); if (n != null) ui.BeginInvoke(new Action(() => { if (Arrived != null) Arrived(n); }));
                }
            known = ids;
        }

        Notice Convert(UserNotification x)
        {
            try
            {
                var n = new Notice { Id = x.Id, Aumid = x.AppInfo.AppUserModelId ?? "", App = x.AppInfo.DisplayInfo.DisplayName ?? "" };
                var b = x.Notification.Visual.GetBinding("ToastGeneric") ?? x.Notification.Visual.Bindings.FirstOrDefault(); if (b == null) return null;
                var t = b.GetTextElements().Select(e => (e.Text ?? "").Trim()).Where(s => s.Length > 0).ToList(); if (t.Count == 0) return null;
                Fill(n, t);
                BitmapSource i; if (!icons.TryGetValue(n.Aumid, out i)) { i = (BitmapSource)ui.Invoke(new Func<BitmapSource>(() => Native.Icon("shell:AppsFolder\\" + n.Aumid, 96))); if (i != null) icons[n.Aumid] = i; } n.Icon = i;
                return n;
            }
            catch (Exception e) { Log.Write("notice skipped: " + e.Message.Trim()); return null; }
        }
        /// <summary>The first line is the title. A single line goes under the app's name.</summary>
        public static void Fill(Notice n, IList<string> t)
        {
            n.Title = t.Count > 1 ? t[0] : n.App; n.Body = string.Join(" ", t.Skip(t.Count > 1 ? 1 : 0)).Replace("\r", "").Replace("\n", " ");
        }

        /// <summary>Opened from the island: gone from the notification centre too, as with a click on Windows' own banner.</summary>
        public void Remove(uint id) { ThreadPool.QueueUserWorkItem(_ => { try { if (from != null) from.RemoveNotification(id); } catch (Exception e) { Log.Write("notice remove: " + e.Message.Trim()); } }); }
    }
}
