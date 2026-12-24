using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace VicheStudio;

/// <summary>Captures system loopback and microphone audio to temporary PCM WAV tracks.</summary>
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
    public string? CaptureError { get; private set; }
    public event Action<bool, double>? LevelChanged;

    public AudioCaptureSession(string directory, string fileStem, string? systemDeviceId, string? microphoneDeviceId)
    {
        Directory.CreateDirectory(directory);
        if (!string.IsNullOrWhiteSpace(systemDeviceId))
        {
            var device = _enumerator.GetDevice(systemDeviceId);
            _systemCapture = new WasapiLoopbackCapture(device);
            SystemTrackPath = Path.Combine(directory, fileStem + ".system.wav");
            _systemWriter = new WaveFileWriter(SystemTrackPath, _systemCapture.WaveFormat);
            _systemCapture.DataAvailable += (_, e) =>
            {
                _systemWriter.Write(e.Buffer, 0, e.BytesRecorded);
                LevelChanged?.Invoke(false, CalculateRms(e.Buffer, e.BytesRecorded, _systemCapture.WaveFormat));
            };
            _systemCapture.RecordingStopped += (_, e) =>
            {
                if (e.Exception is not null) CaptureError ??= "Audio del sistema: " + e.Exception.Message;
                _systemStopped.TrySetResult();
            };
        }
        if (!string.IsNullOrWhiteSpace(microphoneDeviceId))
        {
            var device = _enumerator.GetDevice(microphoneDeviceId);
            _microphoneCapture = new WasapiCapture(device);
            MicrophoneTrackPath = Path.Combine(directory, fileStem + ".microphone.wav");
            _microphoneWriter = new WaveFileWriter(MicrophoneTrackPath, _microphoneCapture.WaveFormat);
            _microphoneCapture.DataAvailable += (_, e) =>
            {
                _microphoneWriter.Write(e.Buffer, 0, e.BytesRecorded);
                LevelChanged?.Invoke(true, CalculateRms(e.Buffer, e.BytesRecorded, _microphoneCapture.WaveFormat));
            };
            _microphoneCapture.RecordingStopped += (_, e) =>
            {
                if (e.Exception is not null) CaptureError ??= "Micrófono: " + e.Exception.Message;
                _microphoneStopped.TrySetResult();
            };
        }
    }

    private static double CalculateRms(byte[] buffer, int bytesRecorded, WaveFormat format)
    {
        if (bytesRecorded <= 0) return 0;
        double sum = 0;
        long count = 0;
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            for (var i = 0; i + 3 < bytesRecorded; i += 4)
            {
                var sample = BitConverter.ToSingle(buffer, i);
                if (!float.IsFinite(sample)) continue;
                sum += sample * sample;
                count++;
            }
        }
        else if (format.BitsPerSample == 16)
        {
            for (var i = 0; i + 1 < bytesRecorded; i += 2)
            {
                var sample = BitConverter.ToInt16(buffer, i) / 32768.0;
                sum += sample * sample;
                count++;
            }
        }
        else if (format.BitsPerSample == 24)
        {
            for (var i = 0; i + 2 < bytesRecorded; i += 3)
            {
                var value = buffer[i] | (buffer[i + 1] << 8) | (buffer[i + 2] << 16);
                if ((value & 0x800000) != 0) value |= unchecked((int)0xFF000000);
                var sample = value / 8388608.0;
                sum += sample * sample;
                count++;
            }
        }
        else if (format.BitsPerSample == 32)
        {
            for (var i = 0; i + 3 < bytesRecorded; i += 4)
            {
                var sample = BitConverter.ToInt32(buffer, i) / 2147483648.0;
                sum += sample * sample;
                count++;
            }
        }
        else if (format.BitsPerSample == 8)
        {
            for (var i = 0; i < bytesRecorded; i++)
            {
                var sample = (buffer[i] - 128) / 128.0;
                sum += sample * sample;
                count++;
            }
        }
        return count == 0 ? 0 : Math.Sqrt(sum / count);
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
        if (_systemCapture is not null) _systemCapture.StopRecording(); else _systemStopped.TrySetResult();
        if (_microphoneCapture is not null) _microphoneCapture.StopRecording(); else _microphoneStopped.TrySetResult();
        await Task.WhenAll(_systemStopped.Task, _microphoneStopped.Task);
        _systemWriter?.Dispose();
        _microphoneWriter?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_started && !_stopped) await StopAsync();
        _systemCapture?.Dispose();
        _microphoneCapture?.Dispose();
        _enumerator.Dispose();
    }
}
