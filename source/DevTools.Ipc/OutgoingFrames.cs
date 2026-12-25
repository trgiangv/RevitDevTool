namespace DevTools.Ipc;

/// <summary>
/// The ordered outgoing frames of one connection. One writer drains them, so a caller never
/// blocks on the peer, and it sends the frames that are already waiting in one stream write.
/// <see cref="Close"/> completes every waiting write, including those the stream has not finished.
/// </summary>
internal sealed class OutgoingFrames(Stream stream, Action<string> fault, CancellationToken lifetime)
{
    private const int WriteSize = 64 * 1024;

    private readonly object _gate = new();
    private readonly Queue<Frame> _queue = new();
    private List<Frame> _inFlight = [];
    private byte[]? _buffer;
    private long _pendingBytes;
    private bool _writing;
    private bool _closed;

    public void Add(Frame frame)
    {
        lock (_gate)
        {
            if (_closed)
            {
                frame.Fail(Closed());
                return;
            }

            if (_pendingBytes + frame.Body.Length <= BridgePipeConnection.MaxPendingBytes)
            {
                Enqueue(frame);
                return;
            }
        }

        var reason = $"The peer is not reading: more than {BridgePipeConnection.MaxPendingBytes} bytes are waiting to be sent.";
        frame.Fail(new IOException(reason));
        Abort(reason);
    }

    public bool Close()
    {
        List<Frame> abandoned;
        lock (_gate)
        {
            if (_closed)
                return false;

            _closed = true;
            abandoned = [.. _inFlight, .. _queue];
            _queue.Clear();
            _inFlight = [];
            _pendingBytes = 0;
        }

        foreach (var frame in abandoned)
            frame.Fail(Closed());

        return true;
    }

    private void Enqueue(Frame frame)
    {
        _queue.Enqueue(frame);
        _pendingBytes += frame.Body.Length;
        if (_writing)
            return;

        _writing = true;
        _ = Task.Run(DrainAsync);
    }

    private async Task DrainAsync()
    {
        while (TryTake(out var batch))
        {
            try
            {
                await WriteAsync(batch).ConfigureAwait(false);
                Complete(batch);
            }
            catch (Exception ex)
            {
                batch.ForEach(frame => frame.Fail(ex));
                Abort($"Write failed: {ex.Message}");
                return;
            }
        }
    }

    /// <summary>Takes what is waiting now, up to <see cref="WriteSize"/>; a larger frame goes alone.</summary>
    private bool TryTake(out List<Frame> batch)
    {
        lock (_gate)
        {
            batch = [];
            if (_closed || _queue.Count == 0)
            {
                _writing = false;
                return false;
            }

            var size = 0;
            do
            {
                size += _queue.Peek().WireLength;
                batch.Add(_queue.Dequeue());
            }
            while (_queue.Count > 0 && size + _queue.Peek().WireLength <= WriteSize);

            _inFlight = batch;
            return true;
        }
    }

    private async Task WriteAsync(List<Frame> batch)
    {
        var frames = batch.FindAll(frame => !frame.IsAbandoned);
        var length = frames.Sum(frame => frame.WireLength);
        if (length == 0)
            return;

        var buffer = length <= WriteSize ? _buffer ??= new byte[WriteSize] : new byte[length];
        var offset = 0;
        foreach (var frame in frames)
            offset = frame.CopyTo(buffer, offset);

        await stream.WriteAsync(buffer.AsMemory(0, length), lifetime).ConfigureAwait(false);
        await stream.FlushAsync(lifetime).ConfigureAwait(false);
    }

    private void Complete(List<Frame> batch)
    {
        lock (_gate)
        {
            if (_closed)
                return;

            _inFlight = [];
            _pendingBytes -= batch.Sum(frame => (long)frame.Body.Length);
        }

        batch.ForEach(frame => frame.Succeed());
    }

    /// <summary>Closes once and reports off the caller's thread, which may be the host thread.</summary>
    private void Abort(string reason)
    {
        if (Close())
            _ = Task.Run(() => fault(reason));
    }

    private static ObjectDisposedException Closed() => new(nameof(BridgePipeConnection));

    internal sealed class Frame(byte[] body, TaskCompletionSource<bool>? sent = null)
    {
        private const int HeaderLength = 4;

        public byte[] Body { get; } = body;

        public int WireLength => HeaderLength + Body.Length;

        public bool IsAbandoned => sent?.Task.IsCompleted == true;

        public void Succeed() => sent?.TrySetResult(true);

        public void Fail(Exception error) => sent?.TrySetException(error);

        public int CopyTo(byte[] buffer, int offset)
        {
            BitConverter.GetBytes(Body.Length).CopyTo(buffer, offset);
            Body.CopyTo(buffer, offset + HeaderLength);
            return offset + WireLength;
        }
    }
}
