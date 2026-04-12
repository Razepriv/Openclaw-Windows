using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NAudio.Wave;
using OpenClaw.Core.Voice;

namespace OpenClaw.Node.Voice;

/// <summary>
/// NAudio-backed <see cref="IMicCapture"/> implementation. Opens the requested
/// Windows capture endpoint at 16 kHz / 16-bit / mono and yields fixed-size
/// PCM frames at the caller-requested length. Defaults to 1280 samples to
/// match OpenWakeWord's native frame size; callers running a different wake
/// engine can pass a smaller frame length and the engine will re-buffer.
/// If the hardware does not support 16 kHz natively, the Windows Multimedia
/// layer performs the conversion.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NAudioMicCapture : IMicCapture
{
    /// <summary>Default frame length — matches <see cref="OpenWakeWordEngine.FrameSamples"/>.</summary>
    public const int DefaultFrameLength = OpenWakeWordEngine.FrameSamples;

    /// <summary>16 kHz mono 16-bit is the only sample rate the wake pipeline uses.</summary>
    public const int CaptureSampleRate = 16000;

    private readonly int _deviceNumber;
    private readonly int _frameLength;
    private readonly ILogger<NAudioMicCapture> _logger;

    public NAudioMicCapture(
        string? deviceId = null,
        int frameLength = DefaultFrameLength,
        ILogger<NAudioMicCapture>? logger = null)
    {
        if (frameLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frameLength), "must be positive");
        }
        _deviceNumber = MicDeviceEnumerator.ResolveDeviceNumber(deviceId);
        _frameLength = frameLength;
        _logger = logger ?? NullLogger<NAudioMicCapture>.Instance;
        DeviceName = _deviceNumber >= 0 && _deviceNumber < WaveInEvent.DeviceCount
            ? WaveInEvent.GetCapabilities(_deviceNumber).ProductName
            : "Default Windows capture device";
    }

    public string DeviceName { get; }

    public int FrameLength => _frameLength;

    public int SampleRate => CaptureSampleRate;

    public async IAsyncEnumerable<short[]> ReadFramesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<short[]>(new BoundedChannelOptions(64)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = true,
        });

        var waveIn = new WaveInEvent
        {
            DeviceNumber = _deviceNumber,
            WaveFormat = new WaveFormat(CaptureSampleRate, 16, 1),
            BufferMilliseconds = 50,
        };

        var pending = new List<short>(_frameLength * 2);
        int frameLength = _frameLength;

        void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            int sampleCount = e.BytesRecorded / 2;
            for (int i = 0; i < sampleCount; i++)
            {
                short sample = (short)(e.Buffer[i * 2] | (e.Buffer[(i * 2) + 1] << 8));
                pending.Add(sample);
                if (pending.Count >= frameLength)
                {
                    var frame = new short[frameLength];
                    pending.CopyTo(0, frame, 0, frameLength);
                    pending.RemoveRange(0, frameLength);
                    channel.Writer.TryWrite(frame);
                }
            }
        }

        void OnRecordingStopped(object? sender, StoppedEventArgs e)
        {
            channel.Writer.TryComplete(e.Exception);
        }

        waveIn.DataAvailable += OnDataAvailable;
        waveIn.RecordingStopped += OnRecordingStopped;

        bool started = false;
        try
        {
            waveIn.StartRecording();
            started = true;
            _logger.LogInformation("Mic capture started on '{Device}' @ {Sr} Hz, frame {Frame}",
                DeviceName, CaptureSampleRate, frameLength);

            await foreach (var frame in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return frame;
            }
        }
        finally
        {
            if (started)
            {
                try { waveIn.StopRecording(); } catch { }
            }
            waveIn.DataAvailable -= OnDataAvailable;
            waveIn.RecordingStopped -= OnRecordingStopped;
            waveIn.Dispose();
            _logger.LogInformation("Mic capture stopped on '{Device}'", DeviceName);
        }
    }

    public ValueTask DisposeAsync() => default;
}
