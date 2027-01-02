using System.Text;

namespace AgenticAI.Api.Tests.Fakes;

public sealed class StallingResponseStream : Stream
{
    private readonly byte[] _prefix;

    private readonly TaskCompletionSource _readBlocked =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource _release =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int _position;
    private int _disposed;
    private int _readCancelled;

    public StallingResponseStream(string prefix = "")
    {
        _prefix = Encoding.UTF8.GetBytes(prefix);
    }

    public Task ReadBlocked => _readBlocked.Task;

    public bool IsDisposed =>
        Volatile.Read(ref _disposed) != 0;

    public bool ReadWasCancelled =>
        Volatile.Read(ref _readCancelled) != 0;

    public override bool CanRead => !IsDisposed;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length =>
        throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);

        cancellationToken.ThrowIfCancellationRequested();

        if (buffer.IsEmpty)
        {
            return 0;
        }

        if (_position < _prefix.Length)
        {
            var count = Math.Min(
                buffer.Length,
                _prefix.Length - _position);

            _prefix
                .AsMemory(_position, count)
                .CopyTo(buffer);

            _position += count;

            return count;
        }

        _readBlocked.TrySetResult();

        try
        {
            await _release.Task.WaitAsync(cancellationToken);

            return 0;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            Interlocked.Exchange(ref _readCancelled, 1);

            throw;
        }
    }

    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken)
    {
        return ReadAsync(
                buffer.AsMemory(offset, count),
                cancellationToken)
            .AsTask();
    }

    public void Release()
    {
        _release.TrySetResult();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Interlocked.Exchange(ref _disposed, 1);

            Release();
        }

        base.Dispose(disposing);
    }

    public override int Read(
        byte[] buffer,
        int offset,
        int count)
    {
        throw new NotSupportedException();
    }

    public override void Flush()
    {
        throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(
        byte[] buffer,
        int offset,
        int count)
    {
        throw new NotSupportedException();
    }
}
