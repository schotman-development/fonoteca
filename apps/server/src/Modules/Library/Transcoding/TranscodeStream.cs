using System.Diagnostics;
using System.Text;

namespace Fonoteca.Library.Transcoding;

/// <summary>
/// What a running ffmpeg writes. Its end is checked against the exit code, so that audio cut short
/// is not taken for the whole.
/// </summary>
internal sealed class TranscodeStream(Process process, StringBuilder errors, Action release) : Stream
{
    private readonly Stream _output = process.StandardOutput.BaseStream;
    private ReadOnlyMemory<byte> _ahead;
    private bool _isDisposed;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Waits for the first bytes, to fail early where there are none.</summary>
    public async Task ReadAheadAsync(int count, CancellationToken cancellationToken)
    {
        var buffer = new byte[count];
        var read = await ReadOutputAsync(buffer, cancellationToken).ConfigureAwait(false);
        _ahead = buffer.AsMemory(0, read);
        if (read == 0)
        {
            throw new TranscodeException($"ffmpeg made nothing of the file. {errors}");
        }
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_ahead.IsEmpty)
        {
            return ReadOutputAsync(buffer, cancellationToken);
        }

        var count = Math.Min(buffer.Length, _ahead.Length);
        _ahead[..count].CopyTo(buffer);
        _ahead = _ahead[count..];
        return ValueTask.FromResult(count);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override void Flush() => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_isDisposed)
        {
            _isDisposed = true;
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit();
            }

            process.Dispose();
            release();
        }

        base.Dispose(disposing);
    }

    private async ValueTask<int> ReadOutputAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var read = await _output.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (read > 0 || buffer.IsEmpty)
        {
            return read;
        }

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return process.ExitCode == 0
            ? 0
            : throw new TranscodeException($"ffmpeg broke off with exit code {process.ExitCode}. {errors}");
    }
}
