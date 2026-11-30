using EarTrumpet.Interop.Helpers;
using EarTrumpet.UI.ViewModels;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Threading;

namespace EarTrumpet.Extensions
{
    public sealed class TaskbarMiddleClickMuteService : IDisposable
    {
        private readonly DeviceCollectionViewModel _collection;
        private readonly AppSettings _settings;
        private readonly Dispatcher _ui;
        private readonly TaskbarButtonMonitor _monitor;
        private readonly TaskbarMiddleClick _click = new TaskbarMiddleClick();
        private volatile TaskbarAppButton[] _buttons = new TaskbarAppButton[0];
        private volatile Dispatcher _hookDispatcher;
        private volatile bool _enabled;
        private volatile bool _disposed;

        public TaskbarMiddleClickMuteService(DeviceCollectionViewModel collection, AppSettings settings)
        {
            _collection = collection;
            _settings = settings;
            _ui = Dispatcher.CurrentDispatcher;
            _monitor = new TaskbarButtonMonitor(buttons => _buttons = buttons, QueueMute);
            _settings.UseTaskbarMiddleClickMuteChanged += OnEnabledChanged;
            OnEnabledChanged(_settings.UseTaskbarMiddleClickMute);
            var hookThread = new Thread(RunHook) { IsBackground = true, Name = "Taskbar middle click" };
            hookThread.SetApartmentState(ApartmentState.STA);
            hookThread.Start();
        }

        private void RunHook()
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            _hookDispatcher = dispatcher;
            if (_disposed) return;
            var hook = new MouseHook();
            hook.MiddleClickEvent += OnPress;
            hook.MiddleClickUpEvent += OnRelease;
            try
            {
                hook.SetHook();
                Dispatcher.Run();
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"TaskbarMiddleClickMuteService hook failed: {ex}");
            }
            finally
            {
                hook.UnHook();
            }
        }

        private int OnPress(object sender, MouseEventArgs args)
        {
            var button = _enabled && !_disposed ? _buttons.FirstOrDefault(item => item.Bounds.Contains(args.X, args.Y)) : null;
            return _click.Press(_enabled && !_disposed, button) ? 1 : 0;
        }

        private int OnRelease(object sender, MouseEventArgs args)
        {
            var consumed = _click.Release(args.X, args.Y, out var button);
            if (button != null && _enabled && !_disposed)
            {
                _ui.BeginInvoke((Action)(() =>
                {
                    if (!_enabled || _disposed) return;
                    UpdateAudioApps();
                    _monitor.Toggle(button, args.X, args.Y);
                }));
            }
            return consumed ? 1 : 0;
        }

        private void OnEnabledChanged(bool enabled)
        {
            _enabled = enabled;
            _buttons = new TaskbarAppButton[0];
            UpdateAudioApps();
        }

        private void UpdateAudioApps()
        {
            var apps = _enabled ? _collection.AllDevices.SelectMany(device => device.Apps)
                .SelectMany(TaskbarAudioApp.Sessions).Select(app => new TaskbarAudioApp(app.ProcessId, app.AppId)).ToArray()
                : new TaskbarAudioApp[0];
            _monitor.Update(_enabled, apps);
        }

        private void QueueMute(TaskbarMuteTarget target)
        {
            _ui.BeginInvoke((Action)(() =>
            {
                if (!_enabled || _disposed) return;
                try
                {
                    target.Toggle(_collection.AllDevices.SelectMany(device => device.Apps));
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"TaskbarMiddleClickMuteService mute failed: {ex}");
                }
            }));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _enabled = false;
            _settings.UseTaskbarMiddleClickMuteChanged -= OnEnabledChanged;
            _monitor.Dispose();
            _hookDispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
        }
    }
}
