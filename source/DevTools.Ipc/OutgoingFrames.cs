namespace DevTools.Ipc;

/// <summary>
/// The ordered outgoing frames of one connection. One writer drains them, so a caller never
/// blocks on the peer. <see cref="Close"/> completes every waiting write, including the one
/// the stream has not finished.
/// </summary>
internal sealed class OutgoingFrames(Stream stream, Action<string> fault, CancellationToken lifetime)
{
    private readonly object _gate = new();
    private readonly Queue<Frame> _queue = new();
    private Frame? _current;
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
            abandoned = [.. _queue];
            if (_current is not null)
                abandoned.Add(_current);
            _queue.Clear();
            _current = null;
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
        while (TryTake(out var frame))
        {
            try
            {
                if (!frame.IsAbandoned)
                    await WriteAsync(frame.Body).ConfigureAwait(false);
                Complete(frame);
            }
            catch (Exception ex)
            {
                frame.Fail(ex);
                Abort($"Write failed: {ex.Message}");
                return;
            }
        }
    }

    private bool TryTake(out Frame frame)
    {
        lock (_gate)
        {
            if (_closed || _queue.Count == 0)
            {
                _writing = false;
                frame = null!;
                return false;
            }

            frame = _current = _queue.Dequeue();
            return true;
        }
    }

    private async Task WriteAsync(byte[] body)
    {
        var header = BitConverter.GetBytes(body.Length);
        await stream.WriteAsync(header.AsMemory(0, 4), lifetime).ConfigureAwait(false);
        await stream.WriteAsync(body.AsMemory(), lifetime).ConfigureAwait(false);
        await stream.FlushAsync(lifetime).ConfigureAwait(false);
    }

    private void Complete(Frame frame)
    {
        lock (_gate)
        {
            if (_closed)
                return;

            _current = null;
            _pendingBytes -= frame.Body.Length;
        }

        frame.Succeed();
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
        public byte[] Body { get; } = body;

        public bool IsAbandoned => sent?.Task.IsCompleted == true;

        public void Succeed() => sent?.TrySetResult(true);

        public void Fail(Exception error) => sent?.TrySetException(error);
    }
}
