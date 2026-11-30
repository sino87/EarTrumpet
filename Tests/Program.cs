using EarTrumpet.Extensions;
using EarTrumpet.Interop.Helpers;
using EarTrumpet.UI.ViewModels;
using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;

namespace TaskbarMute.Tests
{
    static class Program
    {
        private static int _failed;

        static int Main(string[] args)
        {
            if (args.Contains("--inspect")) return Inspect();
            Run("Different applications never match by partial name", () =>
            {
                var vlc = App(1, @"C:\VLC\vlc.exe");
                var helper = App(2, @"C:\VLC\vlc-helper.exe");
                Require(Target(helper).Toggle(new[] { vlc, helper }));
                Require(helper.IsMuted && !vlc.IsMuted);
            });
            Run("Missing identities do not match unrelated sessions", () =>
            {
                var unnamed = App(0, null);
                var game = App(7, @"C:\games\gakumas.exe");
                Target(game).Toggle(new[] { unnamed, game });
                Require(!unnamed.IsMuted && game.IsMuted);
            });
            Run("Empty target cannot mute anything", () =>
            {
                var app = App(1, null);
                Require(!new TaskbarMuteTarget(new TaskbarAudioApp[0]).Toggle(new[] { app }));
            });
            Run("All outputs share the same mute state", () =>
            {
                var first = App(7, @"C:\games\gakumas.exe");
                var second = App(8, @"c:\GAMES\GAKUMAS.exe");
                var target = Target(first);
                target.Toggle(new[] { first, second });
                Require(first.IsMuted && second.IsMuted);
                target.Toggle(new[] { first, second });
                Require(!first.IsMuted && !second.IsMuted);
            });
            Run("Mixed output states converge to muted", () =>
            {
                var first = App(7, "game");
                var second = App(8, "game");
                first.IsMuted = true;
                Target(first).Toggle(new[] { first, second });
                Require(first.IsMuted && second.IsMuted);
            });
            Run("Grouped child sessions are all updated", () =>
            {
                var first = App(7, "game");
                var second = App(8, "game");
                var group = new TestApp { ChildApps = new ObservableCollection<IAppItemViewModel> { first, second } };
                Target(first).Toggle(new[] { group });
                Require(first.IsMuted && second.IsMuted);
            });
            Run("Reused PID with a different identity is rejected", () =>
            {
                var old = App(7, "game");
                var replacement = App(7, "other");
                Require(!Target(old).Toggle(new[] { replacement }));
                Require(!replacement.IsMuted);
            });
            Run("One click consumes both down and up", () =>
            {
                var click = new TaskbarMiddleClick();
                var button = Button(0, true);
                Require(click.Press(true, button));
                Require(click.Release(15, 15, out var released) && released == button);
                Require(!click.Release(15, 15, out _));
            });
            Run("Disabled feature preserves normal clicks", () =>
            {
                var click = new TaskbarMiddleClick();
                Require(!click.Press(false, Button(0, true)));
                Require(!click.Release(15, 15, out _));
            });
            Run("Pinned but closed apps preserve normal clicks", () =>
            {
                var click = new TaskbarMiddleClick();
                Require(!click.Press(true, Button(0, false)));
                Require(!click.Release(15, 15, out _));
            });
            Run("Outside the button preserves normal clicks", () =>
            {
                var click = new TaskbarMiddleClick();
                Require(!click.Press(true, null));
                Require(!click.Release(15, 15, out _));
            });
            Run("Moving away consumes release without muting", () =>
            {
                var click = new TaskbarMiddleClick();
                Require(click.Press(true, Button(0, true)));
                Require(click.Release(100, 100, out var released) && released == null);
            });
            Run("Negative monitor coordinates are supported", () =>
            {
                var click = new TaskbarMiddleClick();
                var button = Button(-1920, true);
                Require(click.Press(true, button));
                Require(click.Release(-1905, 15, out var released) && released == button);
            });
            Run("Changing settings cannot leak a captured release", () =>
            {
                var click = new TaskbarMiddleClick();
                Require(click.Press(true, Button(0, true)));
                Require(click.Release(15, 15, out _));
                Require(!click.Press(false, Button(0, true)));
                Require(!click.Release(15, 15, out _));
            });
            Run("Failed identity lookup preserves a known live window", () =>
            {
                var windows = new TaskbarWindowApps();
                windows.Update(new[] { new TaskbarWindowApp(new IntPtr(1), 7, "game") });
                windows.Update(new[] { new TaskbarWindowApp(new IntPtr(1), 7, null) });
                Require(windows.GetProcesses("game").SequenceEqual(new[] { 7 }));
            });
            Run("Closed windows do not count as running", () =>
            {
                var windows = new TaskbarWindowApps();
                windows.Update(new[] { new TaskbarWindowApp(new IntPtr(1), 7, "game") });
                windows.Update(new TaskbarWindowApp[0]);
                Require(windows.GetProcesses("game").Length == 0);
            });
            Run("Reused window handles do not inherit another process identity", () =>
            {
                var windows = new TaskbarWindowApps();
                windows.Update(new[] { new TaskbarWindowApp(new IntPtr(1), 7, "game") });
                windows.Update(new[] { new TaskbarWindowApp(new IntPtr(1), 8, null) });
                Require(windows.GetProcesses("game").Length == 0);
            });
            Run("Repeated down cannot replace an already captured click", () =>
            {
                var click = new TaskbarMiddleClick();
                var first = Button(0, true);
                Require(click.Press(true, first));
                Require(click.Press(false, null));
                Require(click.Release(15, 15, out var released) && released == first);
            });
            Run("Monitor disposal is safe and repeatable", () =>
            {
                for (var i = 0; i < 100; i++)
                {
                    var monitor = new TaskbarButtonMonitor(_ => { }, _ => { });
                    monitor.Dispose();
                    monitor.Dispose();
                }
            });
            Console.WriteLine("Failures: " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static TestApp App(int processId, string appId) => new TestApp { ProcessId = processId, AppId = appId };
        private static TaskbarMuteTarget Target(TestApp app) => new TaskbarMuteTarget(new[] { new TaskbarAudioApp(app.ProcessId, app.AppId) });
        private static TaskbarAppButton Button(int left, bool running) => new TaskbarAppButton("game", new Rectangle(left + 10, 10, 40, 40), running, new TaskbarMuteTarget(new TaskbarAudioApp[0]));
        private static void Require(bool condition) { if (!condition) throw new InvalidOperationException("Unexpected behavior"); }
        private static void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception ex) { _failed++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
        }

        private static int Inspect()
        {
            Trace.Listeners.Add(new ConsoleTraceListener());
            using (var ready = new ManualResetEvent(false))
            {
                var process = Process.GetProcessesByName("gakumas").SingleOrDefault();
                TestApp app = null;
                var captures = 0;
                TaskbarButtonMonitor monitor = null;
                using (monitor = new TaskbarButtonMonitor(buttons =>
                {
                    Interlocked.Increment(ref captures);
                    var game = buttons.FirstOrDefault(button => string.Equals(Path.GetFileName(button.AppId), "gakumas.exe", StringComparison.OrdinalIgnoreCase));
                    if (game == null || !game.IsRunning) return;
                    if (app == null)
                    {
                        app = App(process?.Id ?? 0, game.AppId);
                        monitor.Update(true, new[] { new TaskbarAudioApp(app.ProcessId, app.AppId) });
                    }
                    else if (game.Target.Toggle(new[] { app }))
                    {
                        Console.WriteLine("Gakumas: running=True; fake session matched=True");
                        ready.Set();
                    }
                }, _ => { throw new InvalidOperationException("Inspection must never request mute"); }))
                {
                    monitor.Update(true, new TaskbarAudioApp[0]);
                    if (!ready.WaitOne(10000)) return 1;
                    var cpu = Process.GetCurrentProcess().TotalProcessorTime;
                    var count = captures;
                    Thread.Sleep(3000);
                    Console.WriteLine("Three-second observation: snapshots=" + (captures - count) +
                        "; CPU milliseconds=" + (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds);
                    return 0;
                }
            }
        }
    }
}
