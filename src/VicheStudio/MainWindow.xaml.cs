using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.CoreAudioApi;

namespace VicheStudio;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<string> _sources = new();
    private readonly List<MonitorInfo> _monitors = new();
    private readonly DispatcherTimer _previewTimer;
    private Rect? _selectedMonitor;

    public MainWindow()
    {
        InitializeComponent();
        SourcesList.ItemsSource = _sources;
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(66) };
        _previewTimer.Tick += (_, _) => UpdatePreview();
        Loaded += MainWindow_Loaded;
        Closed += (_, _) => _previewTimer.Stop();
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
                _selectedMonitor = bounds;
                var sourceName = $"Captura de monitor {monitor.index + 1} ({bounds.Width} × {bounds.Height})";
                if (!_sources.Contains(sourceName))
                    _sources.Add(sourceName);
                SourcesEmptyText.Visibility = Visibility.Collapsed;
                PreviewPlaceholder.Visibility = Visibility.Collapsed;
                PreviewImage.Visibility = Visibility.Visible;
                PreviewStatusText.Text = "CAPTURA EN VIVO";
                StatusText.Text = "Vista previa activa";
                _previewTimer.Start();
                UpdatePreview();
            };
            menu.Items.Add(item);
        }
        menu.PlacementTarget = sender as UIElement;
        menu.IsOpen = true;
    }

    private void UpdatePreview()
    {
        if (_selectedMonitor is not Rect bounds)
            return;

        var width = bounds.Width;
        var height = bounds.Height;
        if (width <= 0 || height <= 0)
            return;

        IntPtr screenDc = IntPtr.Zero;
        IntPtr memoryDc = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;

            memoryDc = CreateCompatibleDC(screenDc);
            bitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (memoryDc == IntPtr.Zero || bitmap == IntPtr.Zero) return;

            oldBitmap = SelectObject(memoryDc, bitmap);
            const uint SRCCOPY = 0x00CC0020;
            if (!BitBlt(memoryDc, 0, 0, width, height, screenDc,
                    bounds.Left, bounds.Top, SRCCOPY))
                return;

            var source = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            PreviewImage.Source = source;
        }
        catch (Exception ex)
        {
            EngineStatusText.Text = "Error en vista previa: " + ex.Message;
            _previewTimer.Stop();
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero && memoryDc != IntPtr.Zero)
                SelectObject(memoryDc, oldBitmap);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memoryDc != IntPtr.Zero) DeleteDC(memoryDc);
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show("La vista previa ya funciona, pero el motor de grabación todavía no está conectado.",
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

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr destDc, int x, int y, int width, int height,
        IntPtr sourceDc, int sourceX, int sourceY, uint rasterOperation);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
}
