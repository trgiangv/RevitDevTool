using System.Text.Json;

namespace DevTools.Ipc;

/// <summary>
/// Bidirectional length-prefixed JSON framing over a raw stream.
/// Thread-safe writes through one ordered queue. Single read loop dispatches to <see cref="MessageReceived"/>.
/// Message format: [4-byte little-endian body length][UTF-8 JSON body]
/// <see cref="MaxFrameBytes"/> stops a bad header from allocating without a limit.
/// </summary>
public sealed class BridgePipeConnection : IDisposable
{
    public const int MaxFrameBytes = 16 * 1024 * 1024;

    /// <summary>Unsent bytes one connection holds before it gives up on the peer.</summary>
    public const long MaxPendingBytes = 64 * 1024 * 1024;

    private readonly Stream _stream;
    private readonly CancellationTokenSource _cts = new();
    private readonly OutgoingFrames _outgoing;
    private int _disposed;

    public BridgePipeConnection(Stream stream)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _outgoing = new OutgoingFrames(_stream, reason => SendFault?.Invoke(reason), _cts.Token);
    }

    public event Action<BridgeMessage>? MessageReceived;
    public event Action<string>? FrameFault;
    public event Action? Disconnected;

    /// <summary>Raised once when nothing more can be sent: a failed write or a full queue.</summary>
    public event Action<string>? SendFault;

    public Task ReadTask { get; private set; } = Task.CompletedTask;

    public Exception? ReadError { get; private set; }

    public void StartReadLoop() => ReadTask = ReadLoopAsync();

    /// <summary>Queues <paramref name="message"/> and completes when the stream has taken it.</summary>
    public async Task WriteAsync(BridgeMessage message, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ct.ThrowIfCancellationRequested();

        var sent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _outgoing.Add(new OutgoingFrames.Frame(Serialize(message), sent));
        using (ct.Register(() => sent.TrySetCanceled(ct)))
            await sent.Task.ConfigureAwait(false);
    }

    /// <summary>
    /// Queues <paramref name="message"/> without waiting for the peer. A message for a closed
    /// connection is discarded; <see cref="SendFault"/> or <see cref="Disconnected"/> reports why.
    /// </summary>
    public void Post(BridgeMessage message) => _outgoing.Add(new OutgoingFrames.Frame(Serialize(message)));

    private static byte[] Serialize(BridgeMessage message)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message, IpcJsonContext.Default.BridgeMessage);
        return body.Length > MaxFrameBytes ? throw new BridgeFrameTooLargeException(body.Length) : body;
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            await ReadMessagesAsync(_cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsStreamClosed(ex))
        {
            // A closed stream is the normal end of the read loop; Disconnected is raised below.
        }
        catch (Exception ex)
        {
            ReadError = ex;
        }

        Disconnected?.Invoke();
    }

    private async Task ReadMessagesAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var read = await ReadMessageAsync(ct).ConfigureAwait(false);
            if (!Deliver(read))
                return;
        }
    }

    private bool Deliver(MessageRead read)
    {
        if (read.Fault is not null)
        {
            FrameFault?.Invoke(read.Fault);
            return false;
        }

        if (read.Message is null)
            return false;

        MessageReceived?.Invoke(read.Message);
        return true;
    }

    private static bool IsStreamClosed(Exception ex) =>
        ex is IOException or ObjectDisposedException or OperationCanceledException;

    private async Task<MessageRead> ReadMessageAsync(CancellationToken ct)
    {
        var header = new byte[4];
        if (!await ReadExactAsync(header, 0, 4, ct).ConfigureAwait(false))
            return MessageRead.End();

        var bodyLen = BitConverter.ToInt32(header, 0);
        if (bodyLen is <= 0 or > MaxFrameBytes)
            return MessageRead.Bad("Message length is invalid.");

        var body = new byte[bodyLen];
        if (!await ReadExactAsync(body, 0, bodyLen, ct).ConfigureAwait(false))
            return MessageRead.End();

        try
        {
            var message = JsonSerializer.Deserialize(body, IpcJsonContext.Default.BridgeMessage);
            return message is null
                ? MessageRead.Bad("Body is not a BridgeMessage.")
                : MessageRead.Ok(message);
        }
        catch (JsonException)
        {
            return MessageRead.Bad("Body is not a BridgeMessage.");
        }
    }

    private async Task<bool> ReadExactAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        while (count > 0)
        {
            var read = await _stream.ReadAsync(buffer.AsMemory(offset, count), ct).ConfigureAwait(false);
            if (read == 0) return false;
            offset += read;
            count -= read;
        }

        return true;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _outgoing.Close();
        _cts.Cancel();
        _cts.Dispose();
        _stream.Dispose();
    }

    private readonly struct MessageRead
    {
        public BridgeMessage? Message { get; private init; }
        public string? Fault { get; private init; }

        public static MessageRead Ok(BridgeMessage message) => new() { Message = message };
        public static MessageRead Bad(string fault) => new() { Fault = fault };
        public static MessageRead End() => new();
    }
}

/// <summary>A message over <see cref="BridgePipeConnection.MaxFrameBytes"/>; nothing was written.</summary>
public sealed class BridgeFrameTooLargeException(int frameBytes)
    : InvalidOperationException($"Test pipe frame is {frameBytes} bytes. The limit is {BridgePipeConnection.MaxFrameBytes}.")
{
    public int FrameBytes { get; } = frameBytes;
}
