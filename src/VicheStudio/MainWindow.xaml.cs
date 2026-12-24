using System.IO;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.CoreAudioApi;

namespace VicheStudio;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<string> _sources = new();
    private readonly List<MonitorInfo> _monitors = new();
    private readonly DispatcherTimer _previewTimer;
    private readonly DispatcherTimer _recordingTimer;
    private Rect? _selectedMonitor;
    private Process? _recordingProcess;
    private bool _isPaused;
    private DateTime _recordingStarted;
    private TimeSpan _pausedDuration;
    private DateTime? _pauseStarted;
    private string? _outputPath;
    private string? _videoOnlyPath;
    private string? _audioTempDirectory;
    private AudioCaptureSession? _audioCapture;
    private bool _finalizing;

    public MainWindow()
    {
        InitializeComponent();
        SourcesList.ItemsSource = _sources;
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(66) };
        _previewTimer.Tick += (_, _) => UpdatePreview();
        _recordingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _recordingTimer.Tick += (_, _) => UpdateRecordingTime();
        Loaded += MainWindow_Loaded;
        Closed += (_, _) =>
        {
            _previewTimer.Stop();
            _recordingTimer.Stop();
            try { if (_recordingProcess is { HasExited: false }) _recordingProcess.Kill(true); }
            catch { }
        };
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        DetectMonitors();
        DetectAudioDevices();
        var ffmpeg = GetFfmpegPath();
        EngineStatusText.Text = File.Exists(ffmpeg) ? "Motor FFmpeg integrado" : "FFmpeg no encontrado";
    }

    private static string GetFfmpegPath() =>
        Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe");

    private void DetectMonitors()
    {
        _monitors.Clear();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info)) _monitors.Add(info);
            return true;
        }, IntPtr.Zero);

        EngineStatusText.Text = $"Monitores detectados: {_monitors.Count}";
        if (_monitors.Count == 0) StatusText.Text = "No se pudieron detectar monitores";
    }

    private void DetectAudioDevices()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var microphones = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            foreach (var device in microphones)
                MicrophoneCombo.Items.Add(new AudioDeviceItem(device.ID, device.FriendlyName));
            if (MicrophoneCombo.Items.Count > 0) MicrophoneCombo.SelectedIndex = 0;

            var outputs = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            foreach (var device in outputs)
                SystemAudioCombo.Items.Add(new AudioDeviceItem(device.ID, device.FriendlyName));
            if (SystemAudioCombo.Items.Count > 0) SystemAudioCombo.SelectedIndex = 0;

            MicrophoneStatus.Text = MicrophoneCombo.Items.Count > 0
                ? $"{MicrophoneCombo.Items.Count} dispositivo(s) encontrado(s)" : "No se encontraron micrófonos activos";
            SystemAudioStatus.Text = SystemAudioCombo.Items.Count > 0
                ? $"{SystemAudioCombo.Items.Count} salida(s) encontrada(s)" : "No se encontraron salidas de audio";
        }
        catch (Exception ex)
        {
            MicrophoneStatus.Text = "Error al detectar audio";
            SystemAudioStatus.Text = ex.Message;
        }
    }

    private void AddSourceButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recordingProcess is { HasExited: false })
        {
            MessageBox.Show("No se pueden cambiar las fuentes durante una grabación.", "Viche Studio");
            return;
        }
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
                if (!_sources.Contains(sourceName)) _sources.Add(sourceName);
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
        if (_selectedMonitor is not Rect bounds || _recordingProcess is { HasExited: false }) return;
        var width = bounds.Width;
        var height = bounds.Height;
        if (width <= 0 || height <= 0) return;

        IntPtr screenDc = IntPtr.Zero, memoryDc = IntPtr.Zero, bitmap = IntPtr.Zero, oldBitmap = IntPtr.Zero;
        try
        {
            screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;
            memoryDc = CreateCompatibleDC(screenDc);
            bitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (memoryDc == IntPtr.Zero || bitmap == IntPtr.Zero) return;
            oldBitmap = SelectObject(memoryDc, bitmap);
            if (!BitBlt(memoryDc, 0, 0, width, height, screenDc, bounds.Left, bounds.Top, 0x00CC0020)) return;
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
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
            if (oldBitmap != IntPtr.Zero && memoryDc != IntPtr.Zero) SelectObject(memoryDc, oldBitmap);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memoryDc != IntPtr.Zero) DeleteDC(memoryDc);
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private async void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recordingProcess is { HasExited: false })
        {
            StopButton_Click(sender, e);
            return;
        }
        if (_selectedMonitor is not Rect monitor)
        {
            MessageBox.Show("Primero agregá un monitor desde «Añadir fuente».", "Viche Studio",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var ffmpeg = GetFfmpegPath();
        if (!File.Exists(ffmpeg))
        {
            MessageBox.Show("No se encontró el FFmpeg integrado. Volvé a compilar el proyecto para descargarlo automáticamente.",
                "Viche Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var (width, height) = ResolutionCombo.SelectedIndex switch
        {
            0 => (1280, 720), 2 => (2560, 1440), 3 => (3840, 2160), _ => (1920, 1080)
        };
        var fps = FpsCombo.SelectedIndex switch { 0 => 30, 1 => 60, _ => 90 };
        var format = FormatCombo.SelectedIndex == 1 ? "mp4" : "mkv";
        var extension = format == "mp4" ? ".mp4" : ".mkv";
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Viche Studio");
        Directory.CreateDirectory(folder);

        var dialog = new SaveFileDialog
        {
            Title = "Guardar grabación",
            Filter = format == "mp4" ? "Video MP4|*.mp4" : "Video MKV|*.mkv",
            InitialDirectory = folder,
            FileName = $"VicheStudio_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}{extension}",
            DefaultExt = extension,
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != true) return;
        _outputPath = dialog.FileName;

        var systemDeviceId = SystemAudioCombo.SelectedItem is AudioDeviceItem systemDevice
            ? systemDevice.Id : null;
        var microphoneDeviceId = MicrophoneToggle.IsChecked == true && MicrophoneCombo.SelectedItem is AudioDeviceItem microphoneDevice
            ? microphoneDevice.Id : null;
        var captureAudio = systemDeviceId is not null || microphoneDeviceId is not null;
        _videoOnlyPath = captureAudio ? Path.Combine(folder, Path.GetFileNameWithoutExtension(_outputPath) + ".video-only.mkv") : _outputPath;
        _audioTempDirectory = captureAudio ? Path.Combine(folder, ".viche-audio", Guid.NewGuid().ToString("N")) : null;

        var encoder = EncoderCombo.SelectedIndex switch
        {
            1 => "h264_nvenc", 2 => "h264_qsv", 3 => "libx264", _ => "h264_amf"
        };

        var startInfo = new ProcessStartInfo
        {
            FileName = ffmpeg,
            WorkingDirectory = Path.GetDirectoryName(ffmpeg)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true
        };
        string[] args =
        {
            "-hide_banner", "-loglevel", "warning", "-y",
            "-f", "gdigrab", "-draw_mouse", "1", "-framerate", fps.ToString(CultureInfo.InvariantCulture),
            "-offset_x", monitor.Left.ToString(CultureInfo.InvariantCulture),
            "-offset_y", monitor.Top.ToString(CultureInfo.InvariantCulture),
            "-video_size", $"{monitor.Width}x{monitor.Height}", "-i", "desktop",
            "-vf", $"scale={width}:{height}:flags=bicubic",
            "-an", "-c:v", encoder, "-pix_fmt", "yuv420p"
        };
        if (encoder == "h264_amf")
        {
            args = args.Concat(new[] { "-quality", "balanced", "-rc", "cqp", "-qp_i", "22", "-qp_p", "24" }).ToArray();
        }
        else if (encoder == "libx264")
        {
            args = args.Concat(new[] { "-preset", "veryfast", "-crf", "22" }).ToArray();
        }
        else
        {
            args = args.Concat(new[] { "-b:v", "12M" }).ToArray();
        }
        if (format == "mp4") args = args.Concat(new[] { "-movflags", "+faststart" }).ToArray();
        args = args.Concat(new[] { _videoOnlyPath! }).ToArray();
        foreach (var arg in args) startInfo.ArgumentList.Add(arg);

        try
        {
            if (captureAudio)
            {
                _audioCapture = new AudioCaptureSession(_audioTempDirectory!, Path.GetFileNameWithoutExtension(_outputPath),
                    systemDeviceId, microphoneDeviceId);
                _audioCapture.LevelChanged += (isMicrophone, level) => Dispatcher.BeginInvoke(() =>
                {
                    var meter = isMicrophone ? MicrophoneLevel : SystemAudioLevel;
                    var meterText = isMicrophone ? MicrophoneLevelText : SystemAudioLevelText;
                    meter.Value = Math.Clamp(level * 100.0, 0, 100);
                    meterText.Text = level > 0.001 ? $"{meter.Value:0}%" : "—";
                });
                _audioCapture.Start();
            }

            _recordingProcess = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            _recordingProcess.ErrorDataReceived += (_, ev) =>
            {
                if (!string.IsNullOrWhiteSpace(ev.Data))
                    Dispatcher.InvokeAsync(() => EngineStatusText.Text = ev.Data);
            };
            _recordingProcess.Exited += (_, _) => Dispatcher.InvokeAsync(OnRecordingExited);
            if (!_recordingProcess.Start()) throw new InvalidOperationException("No se pudo iniciar FFmpeg.");
            _recordingProcess.BeginErrorReadLine();

            _isPaused = false;
            _pausedDuration = TimeSpan.Zero;
            _pauseStarted = null;
            _recordingStarted = DateTime.Now;
            _previewTimer.Stop();
            _recordingTimer.Start();
            RecordButton.IsEnabled = true;
            RecordButton.Content = "■  Detener";
            RecordButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(190, 42, 54));
            RecordButton.BorderBrush = RecordButton.Background;
            PauseButton.IsEnabled = true;
            PauseButton.Content = "Ⅱ  Pausar";
            StatusText.Text = "Grabando";
            PreviewStatusText.Text = "GRABANDO";
            EngineStatusText.Text = $"Codificando con {encoder}";
            RecordingTimeText.Text = "00:00:00";
        }
        catch (Exception ex)
        {
            _recordingProcess?.Dispose();
            _recordingProcess = null;
            if (_audioCapture is not null)
            {
                await _audioCapture.DisposeAsync();
                _audioCapture = null;
            }
            MessageBox.Show("No se pudo iniciar la grabación:\n" + ex.Message, "Viche Studio",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        await Task.CompletedTask;
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recordingProcess is not { HasExited: false }) return;
        try
        {
            if (!_isPaused)
            {
                var result = NtSuspendProcess(_recordingProcess.Handle);
                if (result != 0) throw new InvalidOperationException($"Windows no pudo pausar el motor (código {result}).");
                _isPaused = true;
                _pauseStarted = DateTime.Now;
                PauseButton.Content = "▶  Reanudar";
                StatusText.Text = "Grabación pausada";
            }
            else
            {
                var result = NtResumeProcess(_recordingProcess.Handle);
                if (result != 0) throw new InvalidOperationException($"Windows no pudo reanudar el motor (código {result}).");
                if (_pauseStarted.HasValue) _pausedDuration += DateTime.Now - _pauseStarted.Value;
                _pauseStarted = null;
                _isPaused = false;
                PauseButton.Content = "Ⅱ  Pausar";
                StatusText.Text = "Grabando";
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Viche Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recordingProcess is not { HasExited: false } process) return;

        try
        {
            if (_isPaused)
            {
                NtResumeProcess(process.Handle);
                if (_pauseStarted.HasValue) _pausedDuration += DateTime.Now - _pauseStarted.Value;
                _isPaused = false;
                _pauseStarted = null;
            }
            await process.StandardInput.WriteLineAsync("q");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(true); }
        }
        catch (Exception ex)
        {
            EngineStatusText.Text = "Error al detener: " + ex.Message;
            try { process.Kill(true); } catch { }
        }
        OnRecordingExited();
    }

    private void UpdateRecordingTime()
    {
        var elapsed = DateTime.Now - _recordingStarted - _pausedDuration;
        if (_isPaused && _pauseStarted.HasValue) elapsed -= DateTime.Now - _pauseStarted.Value;
        RecordingTimeText.Text = elapsed.ToString(@"hh\:mm\:ss");
    }

    private async void OnRecordingExited()
    {
        if (_recordingProcess is null || _finalizing) return;
        _finalizing = true;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(OnRecordingExited);
            return;
        }
        _recordingTimer.Stop();
        var process = _recordingProcess;
        _recordingProcess = null;
        _isPaused = false;
        RecordButton.IsEnabled = true;
        RecordButton.Content = "●  Iniciar grabación";
        RecordButton.Background = (System.Windows.Media.Brush)FindResource("AccentBrush");
        RecordButton.BorderBrush = RecordButton.Background;
        PauseButton.IsEnabled = false;
        PauseButton.Content = "Ⅱ  Pausar";
        SystemAudioLevel.Value = 0;
        MicrophoneLevel.Value = 0;
        SystemAudioLevelText.Text = "—";
        MicrophoneLevelText.Text = "—";
        StatusText.Text = "Grabación finalizada";
        PreviewStatusText.Text = "CAPTURA EN VIVO";
        var recordingSucceeded = process is not null && process.ExitCode == 0;
        process?.Dispose();

        var preserveVideoOnly = false;
        try
        {
            if (_audioCapture is not null)
            {
                await _audioCapture.StopAsync();
                var systemTrack = _audioCapture.SystemTrackPath;
                var microphoneTrack = _audioCapture.MicrophoneTrackPath;
                var captureError = _audioCapture.CaptureError;
                await _audioCapture.DisposeAsync();
                _audioCapture = null;

                if (recordingSucceeded && (systemTrack is not null || microphoneTrack is not null))
                {
                    EngineStatusText.Text = "Mezclando audio con el video…";
                    await MuxAudioIntoVideoAsync(systemTrack, microphoneTrack, SystemVolumeSlider.Value / 100.0, MicrophoneVolumeSlider.Value / 100.0);
                    EngineStatusText.Text = captureError is null
                        ? $"Archivo guardado: {_outputPath}" : "Video guardado. Aviso de audio: " + captureError;
                }
                else if (captureError is not null)
                    EngineStatusText.Text = "Error de captura de audio: " + captureError;
            }
            else
            {
                EngineStatusText.Text = recordingSucceeded
                    ? $"Archivo guardado: {_outputPath}" : "FFmpeg terminó; revisá el archivo y el registro.";
            }
        }
        catch (Exception ex)
        {
            preserveVideoOnly = _videoOnlyPath is not null && File.Exists(_videoOnlyPath);
            EngineStatusText.Text = preserveVideoOnly
                ? "No se pudo mezclar el audio. Se conservó el video sin audio en: " + _videoOnlyPath + " — " + ex.Message
                : "No se pudo incorporar el audio: " + ex.Message;
        }
        finally
        {
            if (!preserveVideoOnly && _videoOnlyPath is not null && _videoOnlyPath != _outputPath && File.Exists(_videoOnlyPath))
                File.Delete(_videoOnlyPath);
            if (_audioTempDirectory is not null && Directory.Exists(_audioTempDirectory))
                Directory.Delete(_audioTempDirectory, true);
            _videoOnlyPath = null;
            _audioTempDirectory = null;
            _finalizing = false;
            if (_selectedMonitor.HasValue) { _previewTimer.Start(); UpdatePreview(); }
        }
    }

    private async Task MuxAudioIntoVideoAsync(string? systemTrack, string? microphoneTrack, double systemVolume, double microphoneVolume)
    {
        var ffmpeg = GetFfmpegPath();
        var startInfo = new ProcessStartInfo
        {
            FileName = ffmpeg,
            WorkingDirectory = Path.GetDirectoryName(ffmpeg)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        var args = new List<string> { "-hide_banner", "-loglevel", "error", "-y", "-i", _videoOnlyPath! };
        if (systemTrack is not null) { args.AddRange(new[] { "-i", systemTrack }); }
        if (microphoneTrack is not null) { args.AddRange(new[] { "-i", microphoneTrack }); }

        var audioInputs = (systemTrack is not null ? 1 : 0) + (microphoneTrack is not null ? 1 : 0);
        args.AddRange(new[] { "-map", "0:v:0" });
        var systemIndex = systemTrack is not null ? 1 : -1;
        var microphoneIndex = microphoneTrack is not null ? (systemTrack is not null ? 2 : 1) : -1;
        var filters = new List<string>();
        if (systemIndex >= 0) filters.Add($"[{systemIndex}:a:0]volume={systemVolume.ToString(CultureInfo.InvariantCulture)}[sys]");
        if (microphoneIndex >= 0) filters.Add($"[{microphoneIndex}:a:0]volume={microphoneVolume.ToString(CultureInfo.InvariantCulture)}[mic]");
        if (audioInputs == 1)
        {
            args.AddRange(new[] { "-filter_complex", filters[0], "-map", systemIndex >= 0 ? "[sys]" : "[mic]" });
        }
        else
        {
            args.AddRange(new[] { "-filter_complex", string.Join(";", filters) + ";[sys][mic]amix=inputs=2:duration=longest:dropout_transition=2[aout]", "-map", "[aout]" });
        }
        args.AddRange(new[] { "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", _outputPath! });
        foreach (var arg in args) startInfo.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = startInfo };
        process.Start();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var error = await errorTask;
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? "FFmpeg no pudo mezclar las pistas." : error.Trim());
    }

    private sealed record AudioDeviceItem(string Id, string Name)
    {
        public override string ToString() => Name;
    }

    [Flags]
    private enum MonitorFlags : uint { Primary = 1 }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo { public int Size; public Rect Monitor; public Rect Work; public MonitorFlags Flags; }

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
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr destDc, int x, int y, int width, int height, IntPtr sourceDc, int sourceX, int sourceY, uint rasterOperation);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr processHandle);
    [DllImport("ntdll.dll")] private static extern int NtResumeProcess(IntPtr processHandle);
}
