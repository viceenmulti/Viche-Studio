using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.IO;

namespace VicheStudio;

/// <summary>
/// Captures Windows audio endpoints to temporary PCM WAV tracks.
/// FFmpeg can mux these tracks with the screen recording when capture ends.
/// </summary>
internal sealed class AudioCaptureSession : IAsyncDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly WasapiLoopbackCapture? _systemCapture;
    private readonly WasapiCapture? _microphoneCapture;
    private readonly WaveFileWriter? _systemWriter;
    private readonly WaveFileWriter? _microphoneWriter;
    private readonly TaskCompletionSource _systemStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _microphoneStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _started;
    private bool _stopped;

    public string? SystemTrackPath { get; }
    public string? MicrophoneTrackPath { get; }
    public bool HasTracks => SystemTrackPath is not null || MicrophoneTrackPath is not null;
    public string? CaptureError { get; private set; }

    public AudioCaptureSession(string directory, string fileStem, string? systemDeviceId, string? microphoneDeviceId)
    {
        Directory.CreateDirectory(directory);

        if (!string.IsNullOrWhiteSpace(systemDeviceId))
        {
            var device = _enumerator.GetDevice(systemDeviceId);
            _systemCapture = new WasapiLoopbackCapture(device);
            SystemTrackPath = Path.Combine(directory, fileStem + ".system.wav");
            _systemWriter = new WaveFileWriter(SystemTrackPath, _systemCapture.WaveFormat);
            _systemCapture.DataAvailable += (_, e) => _systemWriter.Write(e.Buffer, 0, e.BytesRecorded);
            _systemCapture.RecordingStopped += (_, e) =>
            {
                if (e.Exception is not null)
                    CaptureError ??= "Audio del sistema: " + e.Exception.Message;
                _systemStopped.TrySetResult();
            };
        }

        if (!string.IsNullOrWhiteSpace(microphoneDeviceId))
        {
            var device = _enumerator.GetDevice(microphoneDeviceId);
            _microphoneCapture = new WasapiCapture(device);
            MicrophoneTrackPath = Path.Combine(directory, fileStem + ".microphone.wav");
            _microphoneWriter = new WaveFileWriter(MicrophoneTrackPath, _microphoneCapture.WaveFormat);
            _microphoneCapture.DataAvailable += (_, e) => _microphoneWriter.Write(e.Buffer, 0, e.BytesRecorded);
            _microphoneCapture.RecordingStopped += (_, e) =>
            {
                if (e.Exception is not null)
                    CaptureError ??= "Micrófono: " + e.Exception.Message;
                _microphoneStopped.TrySetResult();
            };
        }
    }

    public void Start()
    {
        if (_started) throw new InvalidOperationException("La captura de audio ya fue iniciada.");
        _started = true;
        _systemCapture?.StartRecording();
        _microphoneCapture?.StartRecording();
    }

    public async Task StopAsync()
    {
        if (!_started || _stopped) return;
        _stopped = true;

        if (_systemCapture is not null) _systemCapture.StopRecording();
        else _systemStopped.TrySetResult();

        if (_microphoneCapture is not null) _microphoneCapture.StopRecording();
        else _microphoneStopped.TrySetResult();

        await Task.WhenAll(_systemStopped.Task, _microphoneStopped.Task);
        _systemWriter?.Dispose();
        _microphoneWriter?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_started && !_stopped)
            await StopAsync();

        _systemCapture?.Dispose();
        _microphoneCapture?.Dispose();
        _enumerator.Dispose();
    }
}
