using EarTrumpet.UI.ViewModels;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace EarTrumpet.Extensions
{
    public sealed class TaskbarAudioApp
    {
        public int ProcessId { get; }
        public string AppId { get; }

        public TaskbarAudioApp(int processId, string appId)
        {
            ProcessId = processId;
            AppId = appId;
        }

        public static IEnumerable<IAppItemViewModel> Sessions(IAppItemViewModel app)
        {
            if (app.ChildApps == null || app.ChildApps.Count == 0)
            {
                yield return app;
            }
            else
            {
                foreach (var child in app.ChildApps.SelectMany(Sessions)) yield return child;
            }
        }
    }

    public sealed class TaskbarMuteTarget
    {
        private readonly TaskbarAudioApp[] _apps;

        public TaskbarMuteTarget(IEnumerable<TaskbarAudioApp> apps)
        {
            _apps = apps.ToArray();
        }

        public bool Toggle(IEnumerable<IAppItemViewModel> apps)
        {
            var matches = apps.SelectMany(TaskbarAudioApp.Sessions).Distinct().Where(Matches).ToArray();
            var mute = matches.Any(app => !app.IsMuted);
            foreach (var app in matches) app.IsMuted = mute;
            return matches.Length != 0;
        }

        private bool Matches(IAppItemViewModel app)
        {
            return _apps.Any(target =>
                (!string.IsNullOrWhiteSpace(target.AppId) &&
                 string.Equals(target.AppId, app.AppId, StringComparison.OrdinalIgnoreCase)) ||
                (target.ProcessId > 0 && target.ProcessId == app.ProcessId &&
                 string.Equals(target.AppId, app.AppId, StringComparison.OrdinalIgnoreCase)));
        }
    }

    public sealed class TaskbarAppButton
    {
        public string AppId { get; }
        public Rectangle Bounds { get; }
        public bool IsRunning { get; }
        public TaskbarMuteTarget Target { get; }

        public TaskbarAppButton(string appId, Rectangle bounds, bool isRunning, TaskbarMuteTarget target)
        {
            AppId = appId;
            Bounds = bounds;
            IsRunning = isRunning;
            Target = target;
        }
    }

    public sealed class TaskbarWindowApp
    {
        public IntPtr Window { get; }
        public int ProcessId { get; }
        public string AppId { get; }

        public TaskbarWindowApp(IntPtr window, int processId, string appId)
        {
            Window = window;
            ProcessId = processId;
            AppId = appId;
        }
    }

    public sealed class TaskbarWindowApps
    {
        private TaskbarWindowApp[] _windows = new TaskbarWindowApp[0];

        public void Update(IEnumerable<TaskbarWindowApp> windows)
        {
            _windows = windows.Select(window => !string.IsNullOrWhiteSpace(window.AppId) ? window :
                _windows.FirstOrDefault(previous => previous.Window == window.Window && previous.ProcessId == window.ProcessId))
                .Where(window => window != null).ToArray();
        }

        public int[] GetProcesses(string appId) => _windows.Where(window =>
            string.Equals(window.AppId, appId, StringComparison.OrdinalIgnoreCase)).Select(window => window.ProcessId).Distinct().ToArray();
    }

    public sealed class TaskbarMiddleClick
    {
        private TaskbarAppButton _pressed;

        public bool Press(bool enabled, TaskbarAppButton button)
        {
            if (_pressed != null) return true;
            _pressed = enabled && button?.IsRunning == true ? button : null;
            return _pressed != null;
        }

        public bool Release(int x, int y, out TaskbarAppButton button)
        {
            var pressed = _pressed;
            _pressed = null;
            button = pressed != null && pressed.Bounds.Contains(x, y) ? pressed : null;
            return pressed != null;
        }
    }
}
