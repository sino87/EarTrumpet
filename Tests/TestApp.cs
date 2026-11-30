using EarTrumpet.UI.ViewModels;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;

namespace TaskbarMute.Tests
{
    sealed class TestApp : IAppItemViewModel
    {
        public string Id { get; set; }
        public bool IsMuted { get; set; }
        public int Volume { get; set; }
        public Color Background => default(Color);
        public ObservableCollection<IAppItemViewModel> ChildApps { get; set; }
        public string DisplayName { get; set; }
        public string ExeName { get; set; }
        public string AppId { get; set; }
        public int ProcessId { get; set; }
        public char IconText => '?';
        public bool IsExpanded => false;
        public bool IsMovable => false;
        public float PeakValue1 => 0;
        public float PeakValue2 => 0;
        public string PersistedOutputDevice => null;
        public IDeviceViewModel Parent => null;
        public bool IsDesktopApp => true;
        public string IconPath => null;
        public event PropertyChangedEventHandler PropertyChanged { add { } remove { } }
        public bool DoesGroupWith(IAppItemViewModel app) => AppId == app.AppId;
        public void MoveToDevice(string id, bool hide) { }
        public void UpdatePeakValueForeground() { }
        public void UpdatePeakValueBackground() { }
    }
}
