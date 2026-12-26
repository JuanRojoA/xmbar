namespace Xmbar.Core;

/// <summary>
/// Stop-and-wait session over the transport: every DataMdr frame is ACKed by the
/// peer with the toggled 1-bit sequence, and replies are matched by opcode/subtype.
/// </summary>
public sealed class ProtocolSession : IAsyncDisposable
{
    static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(1);

    readonly RfcommTransport _transport;
    readonly CancellationTokenSource _cts = new();
    readonly SemaphoreSlim _requestLock = new(1, 1);
    readonly List<byte> _buffer = [];
    readonly LinkedList<Frame> _unmatched = new();
    readonly object _gate = new();

    Task? _readerTask;
    byte _nextSeq;
    byte? _lastSeenSeq;
    TaskCompletionSource? _ack;
    Pending? _pending;

    sealed record Pending(DataType Type, byte Opcode, int Subtype, TaskCompletionSource<Frame> Reply);

    public event Action<Frame>? Notification;
    public event Action<string>? Trace;
    public event Action? Closed;

    public bool IsOpen { get; private set; }

    public ProtocolSession(RfcommTransport transport) => _transport = transport;

    public void Start()
    {
        IsOpen = true;
        _readerTask = Task.Run(ReadLoopAsync);
    }

    async Task ReadLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var bytes = await _transport.ReceiveAsync(_cts.Token);
                if (bytes.Length == 0) break;
                foreach (var frame in Parse(bytes)) await HandleFrameAsync(frame);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_cts.IsCancellationRequested) Trace?.Invoke($"reader stopped: {ex.Message}");
        }
        finally
        {
            IsOpen = false;
            lock (_gate)
            {
                _ack?.TrySetException(new SonyDisconnectedException("Link closed"));
                _pending?.Reply.TrySetException(new SonyDisconnectedException("Link closed"));
            }
            Closed?.Invoke();
        }
    }

    List<Frame> Parse(byte[] bytes)
    {
        var frames = new List<Frame>();
        _buffer.AddRange(bytes);
        while (true)
        {
            var start = _buffer.IndexOf(FrameCodec.Start);
            if (start < 0) { _buffer.Clear(); break; }
            if (start > 0) _buffer.RemoveRange(0, start);

            var end = -1;
            var restart = -1;
            for (var i = 1; i < _buffer.Count; i++)
            {
                if (_buffer[i] == FrameCodec.Start) { restart = i; break; }
                if (_buffer[i] == FrameCodec.End) { end = i; break; }
            }
            if (restart > 0) { _buffer.RemoveRange(0, restart); continue; }
            if (end < 0)
            {
                if (_buffer.Count > FrameCodec.MaxFrameSize * 2) _buffer.RemoveAt(0);
                break;
            }

            var body = _buffer.GetRange(1, end - 1).ToArray();
            _buffer.RemoveRange(0, end + 1);
            try { frames.Add(FrameCodec.DecodeBody(body)); }
            catch (SonyException ex) { Trace?.Invoke($"dropped frame: {ex.Message}"); }
        }
        return frames;
    }

    async Task HandleFrameAsync(Frame frame)
    {
        if (frame.Type == DataType.Ack)
        {
            Trace?.Invoke($"RX ack seq={frame.Sequence}");
            lock (_gate)
            {
                if (frame.Sequence <= 1) _nextSeq = frame.Sequence;
                _ack?.TrySetResult();
            }
            return;
        }

        if (frame.Type is not (DataType.DataMdr or DataType.DataMdrNo2))
        {
            Trace?.Invoke($"RX ignored {frame}");
            return;
        }

        Trace?.Invoke($"RX {Hex.Format(frame.Payload)}");
        try { await WriteFrameAsync(new Frame(DataType.Ack, (byte)(1 - (frame.Sequence & 1)), [])); }
        catch (Exception ex) { Trace?.Invoke($"ack failed: {ex.Message}"); }

        lock (_gate)
        {
            if (_lastSeenSeq == frame.Sequence) return; // retransmission
            _lastSeenSeq = frame.Sequence;

            if (_pending is { } p && Matches(frame, p.Type, p.Opcode, p.Subtype))
            {
                p.Reply.TrySetResult(frame);
                return;
            }
            _unmatched.AddLast(frame);
            if (_unmatched.Count > 32) _unmatched.RemoveFirst();
        }
        Notification?.Invoke(frame);
    }

    static bool Matches(Frame f, DataType type, byte opcode, int subtype) =>
        f.Type == type && f.Payload.Length > 0 && f.Payload[0] == opcode &&
        (subtype < 0 || (f.Payload.Length > 1 && f.Payload[1] == subtype));

    async Task WriteFrameAsync(Frame frame)
    {
        if (frame.Type != DataType.Ack) Trace?.Invoke($"TX {Hex.Format(frame.Payload)} seq={frame.Sequence}");
        await _transport.SendAsync(FrameCodec.Encode(frame), _cts.Token);
    }

    /// <summary>Sends a command and waits for the peer's ACK.</summary>
    public async Task SendAsync(byte[] payload, TimeSpan? timeout = null, DataType type = DataType.DataMdr)
    {
        await _requestLock.WaitAsync();
        try
        {
            var ack = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            byte seq;
            lock (_gate) { _ack = ack; seq = _nextSeq; _nextSeq ^= 1; }
            EnsureOpen();
            await WriteFrameAsync(new Frame(type, seq, payload));
            await Await(ack.Task, timeout, "ACK");
        }
        finally
        {
            lock (_gate) _ack = null;
            _requestLock.Release();
        }
    }

    /// <summary>Sends a query and waits for the reply whose first bytes are opcode/subtype.</summary>
    public async Task<Frame> RequestAsync(byte[] payload, byte replyOpcode, int replySubtype = -1, TimeSpan? timeout = null, DataType type = DataType.DataMdr)
    {
        await _requestLock.WaitAsync();
        try
        {
            var reply = new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
            byte seq;
            lock (_gate)
            {
                _ack = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                for (var node = _unmatched.First; node is not null; node = node.Next)
                {
                    if (Matches(node.Value, type, replyOpcode, replySubtype))
                    {
                        _unmatched.Remove(node);
                        break; // a stale buffered copy; still ask for a fresh one
                    }
                }
                _pending = new Pending(type, replyOpcode, replySubtype, reply);
                seq = _nextSeq;
                _nextSeq ^= 1;
            }
            EnsureOpen();
            await WriteFrameAsync(new Frame(type, seq, payload));
            return await Await(reply.Task, timeout, $"reply {replyOpcode:x2}");
        }
        finally
        {
            lock (_gate) { _pending = null; _ack = null; }
            _requestLock.Release();
        }
    }

    void EnsureOpen()
    {
        if (!IsOpen) throw new SonyDisconnectedException("Link closed");
    }

    static async Task<T> Await<T>(Task<T> task, TimeSpan? timeout, string what)
    {
        try { return await task.WaitAsync(timeout ?? DefaultTimeout); }
        catch (TimeoutException) { throw new SonyTimeoutException($"Timed out waiting for {what}"); }
    }

    static async Task Await(Task task, TimeSpan? timeout, string what)
    {
        try { await task.WaitAsync(timeout ?? DefaultTimeout); }
        catch (TimeoutException) { throw new SonyTimeoutException($"Timed out waiting for {what}"); }
    }

    int _disposed;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _cts.Cancel();
        await _transport.DisposeAsync();
        if (_readerTask is not null)
        {
            try { await _readerTask.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
        }
        _cts.Dispose();
    }
}
