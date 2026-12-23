using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using NAudio.CoreAudioApi;

namespace VicheStudio;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<string> _sources = new();
    private readonly List<MonitorInfo> _monitors = new();

    public MainWindow()
    {
        InitializeComponent();
        SourcesList.ItemsSource = _sources;
        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        DetectMonitors();
        DetectAudioDevices();
    }

    private void DetectMonitors()
    {
        _monitors.Clear();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
                _monitors.Add(info);
            return true;
        }, IntPtr.Zero);

        EngineStatusText.Text = $"Monitores detectados: {_monitors.Count}";
        if (_monitors.Count == 0)
            StatusText.Text = "No se pudieron detectar monitores";
    }

    private void DetectAudioDevices()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var microphones = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            foreach (var device in microphones)
                MicrophoneCombo.Items.Add(new AudioDeviceItem(device.ID, device.FriendlyName));
            if (MicrophoneCombo.Items.Count > 0)
                MicrophoneCombo.SelectedIndex = 0;

            var outputs = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            foreach (var device in outputs)
                SystemAudioCombo.Items.Add(new AudioDeviceItem(device.ID, device.FriendlyName));
            if (SystemAudioCombo.Items.Count > 0)
                SystemAudioCombo.SelectedIndex = 0;

            MicrophoneStatus.Text = MicrophoneCombo.Items.Count > 0
                ? $"{MicrophoneCombo.Items.Count} dispositivo(s) encontrado(s)"
                : "No se encontraron micrófonos activos";
            SystemAudioStatus.Text = SystemAudioCombo.Items.Count > 0
                ? $"{SystemAudioCombo.Items.Count} salida(s) encontrada(s)"
                : "No se encontraron salidas de audio";
        }
        catch (Exception ex)
        {
            MicrophoneStatus.Text = "Error al detectar audio";
            SystemAudioStatus.Text = ex.Message;
        }
    }

    private void AddSourceButton_Click(object sender, RoutedEventArgs e)
    {
        if (_monitors.Count == 0)
        {
            MessageBox.Show("No se detectaron monitores disponibles.", "Viche Studio",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var menu = new ContextMenu();
        foreach (var monitor in _monitors.Select((info, index) => new { info, index }))
        {
            var bounds = monitor.info.Monitor;
            var item = new MenuItem
            {
                Header = $"Monitor {monitor.index + 1} — {bounds.Width} × {bounds.Height}" +
                         (monitor.info.Flags.HasFlag(MonitorFlags.Primary) ? " (Principal)" : "")
            };
            item.Click += (_, _) =>
            {
                var sourceName = $"Captura de monitor {monitor.index + 1} ({bounds.Width} × {bounds.Height})";
                if (!_sources.Contains(sourceName))
                    _sources.Add(sourceName);
                SourcesEmptyText.Visibility = Visibility.Collapsed;
                PreviewStatusText.Text = "MONITOR SELECCIONADO";
                StatusText.Text = "Fuente agregada; captura en desarrollo";
            };
            menu.Items.Add(item);
        }
        menu.PlacementTarget = sender as UIElement;
        menu.IsOpen = true;
    }

    private void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show("El motor de captura y grabación todavía no está conectado. Ya podés comprobar que Viche Studio detecta tus dispositivos.",
            "Viche Studio — En desarrollo", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private sealed record AudioDeviceItem(string Id, string Name)
    {
        public override string ToString() => Name;
    }

    [Flags]
    private enum MonitorFlags : uint { Primary = 1 }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public MonitorFlags Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
