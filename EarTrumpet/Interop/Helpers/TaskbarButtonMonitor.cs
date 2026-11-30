using EarTrumpet.Extensions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace EarTrumpet.Interop.Helpers
{
    public sealed class TaskbarButtonMonitor : IDisposable
    {
        private readonly Action<TaskbarAppButton[]> _publish;
        private readonly Action<TaskbarMuteTarget> _toggle;
        private readonly AutoResetEvent _refresh = new AutoResetEvent(false);
        private readonly ConcurrentQueue<Action> _requests = new ConcurrentQueue<Action>();
        private readonly Dictionary<IntPtr, AutomationElement> _roots = new Dictionary<IntPtr, AutomationElement>();
        private readonly TaskbarWindowApps _windowApps = new TaskbarWindowApps();
        private readonly StructureChangedEventHandler _structureChanged;
        private readonly AutomationPropertyChangedEventHandler _propertyChanged;
        private volatile TaskbarAudioApp[] _audioApps = new TaskbarAudioApp[0];
        private volatile bool _enabled;
        private volatile bool _disposed;

        public TaskbarButtonMonitor(Action<TaskbarAppButton[]> publish, Action<TaskbarMuteTarget> toggle)
        {
            _publish = publish;
            _toggle = toggle;
            _structureChanged = (_, __) => SignalRefresh();
            _propertyChanged = (_, __) => SignalRefresh();
            var thread = new Thread(Run) { IsBackground = true, Name = "Taskbar app detection" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Update(bool enabled, TaskbarAudioApp[] audioApps)
        {
            _audioApps = audioApps;
            if (_enabled != enabled)
            {
                _enabled = enabled;
                SignalRefresh();
            }
        }

        public void Toggle(TaskbarAppButton pressed, int x, int y)
        {
            if (_disposed) return;
            _requests.Enqueue(() =>
            {
                var button = ReadButtons().FirstOrDefault(item => item.IsRunning &&
                    item.Bounds.Contains(x, y) && string.Equals(item.AppId, pressed.AppId, StringComparison.OrdinalIgnoreCase));
                if (button != null && _enabled && !_disposed) _toggle(button.Target);
            });
            SignalRefresh();
        }

        private void Run()
        {
            try
            {
                while (!_disposed)
                {
                    _refresh.WaitOne(1000);
                    if (_disposed) break;
                    if (!_enabled)
                    {
                        _publish(new TaskbarAppButton[0]);
                        RemoveRoots();
                        _windowApps.Update(new TaskbarWindowApp[0]);
                        while (_requests.TryDequeue(out var ignored)) { }
                        continue;
                    }
                    try
                    {
                        var buttons = ReadButtons();
                        if (!_disposed) _publish(buttons);
                        while (_requests.TryDequeue(out var request)) request();
                    }
                    catch (Exception ex)
                    {
                        Trace.WriteLine($"TaskbarButtonMonitor refresh failed: {ex}");
                    }
                }
            }
            finally
            {
                RemoveRoots();
                _refresh.Dispose();
            }
        }

        private TaskbarAppButton[] ReadButtons()
        {
            var taskbars = new List<IntPtr>();
            EnumWindows((window, _) =>
            {
                var className = new System.Text.StringBuilder(256);
                User32.GetClassName(window, className, className.Capacity);
                if (className.ToString() == "Shell_TrayWnd" || className.ToString() == "Shell_SecondaryTrayWnd") taskbars.Add(window);
                return true;
            }, IntPtr.Zero);
            foreach (var removed in _roots.Keys.Except(taskbars).ToArray()) RemoveRoot(removed);
            var resolver = (IApplicationResolver)new ApplicationResolver();
            try
            {
                var windows = new List<TaskbarWindowApp>();
                var processApps = new Dictionary<int, string>();
                Func<int, string> processApp = pid =>
                {
                    if (!processApps.TryGetValue(pid, out var id))
                    {
                        try { resolver.GetAppIDForProcess((uint)pid, out id, out _, out _, out _); }
                        catch (COMException) { id = null; }
                        processApps[pid] = id;
                    }
                    return id;
                };
                EnumWindows((window, _) =>
                {
                    if (!IsWindowVisible(window)) return true;
                    User32.GetWindowThreadProcessId(window, out var pid);
                    string id = null;
                    try
                    {
                        resolver.GetAppIDForWindow(window, out id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch (COMException) { }
                    windows.Add(new TaskbarWindowApp(window, (int)pid, id));
                    return true;
                }, IntPtr.Zero);
                _windowApps.Update(windows);

                var audioApps = _audioApps;
                foreach (var app in audioApps.Where(app => app.ProcessId > 0)) processApp(app.ProcessId);
                var buttons = new List<TaskbarAppButton>();
                foreach (var window in taskbars)
                {
                    var root = GetRoot(window);
                    var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
                    cache.Add(AutomationElement.AutomationIdProperty);
                    cache.Add(AutomationElement.BoundingRectangleProperty);
                    cache.Add(AutomationElement.IsOffscreenProperty);
                    using (cache.Activate())
                    {
                        var elements = root.FindAll(TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                        foreach (AutomationElement element in elements)
                        {
                            var info = element.Cached;
                            if (info.IsOffscreen || !info.AutomationId.StartsWith("Appid: ", StringComparison.Ordinal)) continue;
                            var id = info.AutomationId.Substring("Appid: ".Length);
                            var rect = info.BoundingRectangle;
                            if (string.IsNullOrWhiteSpace(id) || rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0) continue;
                            var windowProcesses = _windowApps.GetProcesses(id);
                            var relatedAppIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { id };
                            if (windowProcesses.Length != 0)
                            {
                                foreach (var pid in windowProcesses)
                                {
                                    var processId = processApp(pid);
                                    if (!string.IsNullOrWhiteSpace(processId)) relatedAppIds.Add(processId);
                                }
                            }
                            var matches = audioApps.Where(app =>
                                (!string.IsNullOrWhiteSpace(app.AppId) && string.Equals(app.AppId, id, StringComparison.OrdinalIgnoreCase)) ||
                                windowProcesses.Contains(app.ProcessId) ||
                                (processApps.TryGetValue(app.ProcessId, out var shellId) && shellId != null && relatedAppIds.Contains(shellId))).ToArray();
                            var bounds = Rectangle.FromLTRB((int)Math.Floor(rect.Left), (int)Math.Floor(rect.Top),
                                (int)Math.Ceiling(rect.Right), (int)Math.Ceiling(rect.Bottom));
                            buttons.Add(new TaskbarAppButton(id, bounds, windowProcesses.Length != 0, new TaskbarMuteTarget(matches)));
                        }
                    }
                }
                return buttons.ToArray();
            }
            finally
            {
                Marshal.ReleaseComObject(resolver);
            }
        }

        private AutomationElement GetRoot(IntPtr window)
        {
            if (!_roots.TryGetValue(window, out var root))
            {
                root = AutomationElement.FromHandle(window);
                _roots.Add(window, root);
                Automation.AddStructureChangedEventHandler(root, TreeScope.Subtree, _structureChanged);
                Automation.AddAutomationPropertyChangedEventHandler(root, TreeScope.Subtree, _propertyChanged,
                    AutomationElement.BoundingRectangleProperty, AutomationElement.AutomationIdProperty, AutomationElement.IsOffscreenProperty);
            }
            return root;
        }

        private void RemoveRoot(IntPtr window)
        {
            var root = _roots[window];
            _roots.Remove(window);
            RemoveHandler(() => Automation.RemoveStructureChangedEventHandler(root, _structureChanged));
            RemoveHandler(() => Automation.RemoveAutomationPropertyChangedEventHandler(root, _propertyChanged));
        }

        private static void RemoveHandler(Action remove)
        {
            try { remove(); }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
            catch (COMException ex) { Trace.WriteLine($"TaskbarButtonMonitor event cleanup failed: {ex}"); }
        }

        private void RemoveRoots()
        {
            foreach (var window in _roots.Keys.ToArray()) RemoveRoot(window);
        }

        private void SignalRefresh()
        {
            if (_disposed) return;
            try { _refresh.Set(); }
            catch (ObjectDisposedException) { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _refresh.Set(); }
            catch (ObjectDisposedException) { }
        }

        private delegate bool EnumWindowCallback(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
    }
}
