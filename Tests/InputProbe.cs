using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TaskbarMute.Probe
{
    static class InputProbe
    {
        [STAThread]
        static void Main()
        {
            var log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "launches.log");
            using (var fileLock = new Mutex(false, "EarTrumpet.TaskbarMute.Probe.Log"))
            {
                fileLock.WaitOne();
                try { File.AppendAllText(log, DateTimeOffset.Now.ToString("O") + Environment.NewLine); }
                finally { fileLock.ReleaseMutex(); }
            }
            using (var instance = new Mutex(true, "EarTrumpet.TaskbarMute.Probe", out var first))
            {
                if (!first) return;
                Application.EnableVisualStyles();
                using (var window = new Form { Text = "EarTrumpet ミドルクリック検証", Width = 480, Height = 160 })
                using (var count = new Label { Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleCenter })
                using (var timer = new System.Windows.Forms.Timer { Interval = 250 })
                {
                    var initial = ReadCount(log);
                    Action update = () => count.Text = "追加起動回数: " + (ReadCount(log) - initial);
                    timer.Tick += (_, __) => update();
                    window.Controls.Add(count);
                    update();
                    timer.Start();
                    Application.Run(window);
                }
            }
        }

        private static int ReadCount(string log)
        {
            using (var fileLock = new Mutex(false, "EarTrumpet.TaskbarMute.Probe.Log"))
            {
                fileLock.WaitOne();
                try { return File.ReadAllLines(log).Length; }
                finally { fileLock.ReleaseMutex(); }
            }
        }
    }
}
