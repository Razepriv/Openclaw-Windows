using System.Net.Http;
using System.Security.Cryptography;

namespace OpenClaw.Core.Update;

/// <summary>
/// Concrete <see cref="IUpdateDownloader"/> that streams the enclosure
/// to a staging file and verifies the optional SHA-256 hash as it goes.
/// Pluggable byte-stream provider + directory lets unit tests feed in a
/// <see cref="MemoryStream"/> without reaching the network or touching
/// the real <c>%LOCALAPPDATA%</c>.
/// </summary>
public sealed class UpdateDownloader : IUpdateDownloader
{
    /// <summary>Signature for the streaming byte provider injected by tests.</summary>
    public delegate Task<Stream> StreamProvider(string url, CancellationToken cancellationToken);

    private readonly StreamProvider _streamProvider;
    private readonly string _stagingDirectory;

    public UpdateDownloader() : this(DefaultStreamProvider, DefaultStagingDirectory()) { }

    public UpdateDownloader(StreamProvider streamProvider, string stagingDirectory)
    {
        _streamProvider = streamProvider ?? throw new ArgumentNullException(nameof(streamProvider));
        _stagingDirectory = stagingDirectory ?? throw new ArgumentNullException(nameof(stagingDirectory));
    }

    public async Task<UpdateDownloadResult> DownloadAsync(
        AppcastItem item,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.DownloadUrl))
        {
            return UpdateDownloadResult.Failure("NO_URL", "Appcast item has no download url");
        }

        Directory.CreateDirectory(_stagingDirectory);
        var fileName = DeriveFileName(item);
        var destinationPath = Path.Combine(_stagingDirectory, fileName);

        Stream source;
        try
        {
            source = await _streamProvider(item.DownloadUrl, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return UpdateDownloadResult.Failure("TRANSPORT", ex.Message);
        }

        long bytesDownloaded = 0;
        string sha256Hex;
        try
        {
            await using (source.ConfigureAwait(false))
            await using (var fileStream = new FileStream(
                    destinationPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    useAsync: true))
            using (var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                while (true)
                {
                    var read = await source.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                    if (read <= 0) break;
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    hasher.AppendData(buffer, 0, read);
                    bytesDownloaded += read;
                    progress?.Report(new UpdateDownloadProgress
                    {
                        BytesDownloaded = bytesDownloaded,
                        TotalBytes = item.DownloadLength,
                    });
                }
                sha256Hex = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryDelete(destinationPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(destinationPath);
            return UpdateDownloadResult.Failure("WRITE_ERROR", ex.Message);
        }

        if (!string.IsNullOrEmpty(item.Sha256))
        {
            if (!string.Equals(item.Sha256.Trim(), sha256Hex, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(destinationPath);
                return UpdateDownloadResult.Failure(
                    "HASH_MISMATCH",
                    $"SHA-256 mismatch. Expected {item.Sha256}, got {sha256Hex}");
            }
        }

        return UpdateDownloadResult.Success(destinationPath, bytesDownloaded, sha256Hex);
    }

    /// <summary>
    /// Derive a filesystem-safe file name for a staged artifact. Public
    /// so unit tests can assert the derivation logic (stable, no path
    /// traversal, falls back to "openclaw-update.bin" when the URL has
    /// no useful suffix).
    /// </summary>
    public static string DeriveFileName(AppcastItem item)
    {
        if (string.IsNullOrEmpty(item.DownloadUrl)) return "openclaw-update.bin";
        try
        {
            var uri = new Uri(item.DownloadUrl);
            var lastSegment = uri.Segments.LastOrDefault()?.Trim('/');
            if (string.IsNullOrEmpty(lastSegment)) return "openclaw-update.bin";
            // Strip any path components to avoid ending up with a
            // subfolder under the staging directory.
            var safe = Path.GetFileName(lastSegment);
            if (string.IsNullOrEmpty(safe)) return "openclaw-update.bin";
            // Prefix with the version so consecutive checks don't
            // overwrite each other if a partial download was interrupted.
            if (!string.IsNullOrEmpty(item.Version))
            {
                return $"openclaw-{item.Version}-{safe}";
            }
            return safe;
        }
        catch
        {
            return "openclaw-update.bin";
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best-effort */ }
    }

    internal static string DefaultStagingDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "OpenClaw", "updates");
    }

    private static async Task<Stream> DefaultStreamProvider(string url, CancellationToken cancellationToken)
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OpenClawWindows/1.0 (+https://openclaw.ai)");
        var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return new OwnedStream(stream, client, response);
    }

    /// <summary>
    /// Wraps the HTTP response body so disposing the stream also
    /// disposes the response and client that own it.
    /// </summary>
    private sealed class OwnedStream : Stream
    {
        private readonly Stream _inner;
        private readonly HttpClient _client;
        private readonly HttpResponseMessage _response;

        public OwnedStream(Stream inner, HttpClient client, HttpResponseMessage response)
        {
            _inner = inner;
            _client = client;
            _response = response;
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => _inner.CanWrite;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }
        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => _inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _inner.Dispose(); } catch { }
                try { _response.Dispose(); } catch { }
                try { _client.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
