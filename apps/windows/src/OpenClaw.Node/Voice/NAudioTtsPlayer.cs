using System.IO;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NAudio.Wave;
using OpenClaw.Core.Voice;

namespace OpenClaw.Node.Voice;

/// <summary>
/// <see cref="ITtsPlayer"/> implementation backed by NAudio. Accepts a raw
/// audio buffer (typically MP3 or WAV) returned from <c>talk.speak</c> and
/// plays it through the default Windows output device using WaveOutEvent
/// (simple, reliable, supported everywhere).
///
/// The player decodes based on the mime type or falls back to sniffing the
/// leading bytes:
/// <list type="bullet">
///   <item>MP3 / <c>audio/mpeg</c> / <c>0xFF 0xFB</c> header → <see cref="Mp3FileReader"/></item>
///   <item>WAV / <c>audio/wav</c> / <c>RIFF</c> header → <see cref="WaveFileReader"/></item>
///   <item>raw PCM with leading <c>data</c> chunk absent → best-effort <see cref="RawSourceWaveStream"/></item>
/// </list>
///
/// Cancellation stops playback cleanly. <see cref="Stop"/> is safe to call
/// from any thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NAudioTtsPlayer : ITtsPlayer
{
    private readonly ILogger<NAudioTtsPlayer> _logger;
    private readonly object _gate = new();
    private WaveOutEvent? _currentOutput;
    private int _disposed;

    public NAudioTtsPlayer(ILogger<NAudioTtsPlayer>? logger = null)
    {
        _logger = logger ?? NullLogger<NAudioTtsPlayer>.Instance;
    }

    public bool IsPlaying
    {
        get
        {
            lock (_gate) return _currentOutput is { PlaybackState: PlaybackState.Playing };
        }
    }

    public async Task PlayAsync(
        byte[] audioBytes,
        string? mimeType,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audioBytes);
        if (audioBytes.Length == 0)
        {
            _logger.LogWarning("PlayAsync received empty audio buffer");
            return;
        }
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        // Build a readable stream + WaveStream first so we can close it cleanly.
        var memory = new MemoryStream(audioBytes, writable: false);
        WaveStream reader;
        try
        {
            reader = CreateReader(memory, mimeType);
        }
        catch (Exception ex)
        {
            memory.Dispose();
            _logger.LogWarning(ex, "Failed to decode TTS audio (mime {Mime})", mimeType);
            return;
        }

        var output = new WaveOutEvent();
        try
        {
            output.Init(reader);
        }
        catch (Exception ex)
        {
            reader.Dispose();
            memory.Dispose();
            output.Dispose();
            _logger.LogWarning(ex, "WaveOutEvent.Init failed");
            return;
        }

        var completionSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, args) =>
        {
            if (args.Exception is not null)
            {
                _logger.LogWarning(args.Exception, "Playback stopped with exception");
            }
            completionSource.TrySetResult(true);
        };

        lock (_gate)
        {
            // Stop anything that might still be running.
            _currentOutput?.Stop();
            _currentOutput = output;
        }

        try
        {
            output.Play();
            _logger.LogDebug("TTS playback started, {Bytes} bytes", audioBytes.Length);

            using var cancelReg = cancellationToken.Register(() =>
            {
                try { output.Stop(); } catch { }
            });

            await completionSource.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_currentOutput, output))
                {
                    _currentOutput = null;
                }
            }
            output.Dispose();
            reader.Dispose();
            memory.Dispose();
        }
    }

    public void Stop()
    {
        WaveOutEvent? target;
        lock (_gate)
        {
            target = _currentOutput;
        }
        if (target is null) return;
        try { target.Stop(); } catch { }
    }

    private static WaveStream CreateReader(Stream stream, string? mimeType)
    {
        bool isMp3 = mimeType?.StartsWith("audio/mpeg", StringComparison.OrdinalIgnoreCase) == true
                     || mimeType?.StartsWith("audio/mp3", StringComparison.OrdinalIgnoreCase) == true;
        bool isWav = mimeType?.StartsWith("audio/wav", StringComparison.OrdinalIgnoreCase) == true
                     || mimeType?.StartsWith("audio/x-wav", StringComparison.OrdinalIgnoreCase) == true
                     || mimeType?.StartsWith("audio/wave", StringComparison.OrdinalIgnoreCase) == true;

        // If mime type isn't set, sniff the leading bytes.
        if (!isMp3 && !isWav)
        {
            Span<byte> head = stackalloc byte[4];
            long position = stream.Position;
            stream.ReadExactly(head);
            stream.Position = position;

            if (head[0] == (byte)'R' && head[1] == (byte)'I' && head[2] == (byte)'F' && head[3] == (byte)'F')
            {
                isWav = true;
            }
            else if ((head[0] == 0xFF && (head[1] & 0xE0) == 0xE0) || // MPEG sync word
                     (head[0] == (byte)'I' && head[1] == (byte)'D' && head[2] == (byte)'3'))
            {
                isMp3 = true;
            }
        }

        if (isMp3)
        {
            return new Mp3FileReader(stream);
        }
        if (isWav)
        {
            return new WaveFileReader(stream);
        }
        // Unknown — try MP3 first (most common from ElevenLabs default), then WAV.
        try
        {
            stream.Position = 0;
            return new Mp3FileReader(stream);
        }
        catch
        {
            stream.Position = 0;
            return new WaveFileReader(stream);
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return default;
        Stop();
        return default;
    }
}
