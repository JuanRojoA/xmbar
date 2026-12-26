namespace Xmbar.Core.Protocol;

/// <summary>
/// One exchange at a time over the link. The headset acknowledges every frame with the next
/// sequence number, expects the same from us, and answers a request with its opcode plus one.
/// </summary>
public sealed class ProtocolSession : IAsyncDisposable
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);

    private readonly IHeadsetTransport _transport;
    private readonly TimeProvider _time;
    private readonly FrameReader _frames;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _turn = new(1, 1);

    private readonly Lock _gate = new(); // guards the four below
    private Pending? _pending;
    private byte _nextSequence;
    private byte? _lastReceived;
    private bool _closed;

    private bool _disposed;

    /// <param name="transport">Owned by the session from here on.</param>
    public ProtocolSession(IHeadsetTransport transport, TimeProvider? time = null)
    {
        _transport = transport;
        _time = time ?? TimeProvider.System;
        _frames = new FrameReader(ex => Trace?.Invoke($"dropped a frame: {ex.Message}"));
    }

    private sealed record Pending(Predicate<Frame> IsAnswer, TaskCompletionSource<Frame> Answer);

    /// <summary>A frame that answers nothing we asked. Raised on the reading thread; don't block it.</summary>
    public event Action<Frame>? Notification;

    public event Action<string>? Trace;

    /// <summary>Ends when the link closes, from either side. Never fails.</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Starts reading. Attach to the events first.</summary>
    public void Start() => Completion = Task.Run(ReadAsync);

    /// <summary>Sends a command and waits until the headset acknowledges it.</summary>
    public Task SendAsync(byte[] payload, FrameType table = FrameType.Table1) =>
        ExchangeAsync(payload, table, frame => frame.Type == FrameType.Acknowledgement, DefaultTimeout);

    /// <summary>Sends a request and returns the payload that answers it.</summary>
    /// <param name="payload">At least an opcode and what it's about.</param>
    public async Task<byte[]> RequestAsync(byte[] payload, FrameType table = FrameType.Table1, TimeSpan? timeout = null)
    {
        var (opcode, subject) = (payload[0] + 1, payload[1]);
        var reply = await ExchangeAsync(
            payload,
            table,
            frame => frame.Type == table && frame.Payload is [var o, var s, ..] && o == opcode && s == subject,
            timeout ?? DefaultTimeout
        );
        return reply.Payload;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, true))
        {
            return;
        }

        await _stop.CancelAsync();
        await _transport.DisposeAsync();
        await Task.WhenAny(Completion, Task.Delay(StopTimeout, _time));
    }

    private async Task<Frame> ExchangeAsync(
        byte[] payload,
        FrameType table,
        Predicate<Frame> isAnswer,
        TimeSpan timeout
    )
    {
        await _turn.WaitAsync();
        try
        {
            var answer = new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
            byte sequence;
            lock (_gate)
            {
                if (_closed)
                {
                    throw LinkClosed();
                }

                _pending = new Pending(isAnswer, answer);
                sequence = _nextSequence;
                _nextSequence ^= 1;
            }

            Trace?.Invoke($"> {Hex.Format(payload)}");
            await WriteAsync(new Frame(table, sequence, payload));
            return await answer.Task.WaitAsync(timeout, _time);
        }
        catch (TimeoutException)
        {
            throw new SonyTimeoutException($"No answer to {Hex.Format(payload)}");
        }
        finally
        {
            lock (_gate)
            {
                _pending = null;
            }

            _turn.Release();
        }
    }

    private Task WriteAsync(Frame frame) => _transport.SendAsync(FrameCodec.Encode(frame), _stop.Token);

    private async Task ReadAsync()
    {
        try
        {
            while (await _transport.ReceiveAsync(_stop.Token) is { Length: > 0 } received)
            {
                foreach (var frame in _frames.Read(received))
                {
                    await ReceiveAsync(frame);
                }
            }
        }
        catch (Exception ex)
        {
            if (!_stop.IsCancellationRequested)
            {
                Trace?.Invoke($"stopped reading: {ex.Message}");
            }
        }
        finally
        {
            lock (_gate)
            {
                _closed = true;
                _pending?.Answer.TrySetException(LinkClosed());
            }
        }
    }

    private async Task ReceiveAsync(Frame frame)
    {
        switch (frame.Type)
        {
            case FrameType.Acknowledgement:
                lock (_gate)
                {
                    _nextSequence = (byte)(frame.Sequence & 1);
                    TryAnswer(frame);
                }

                break;

            case FrameType.Table1
            or FrameType.Table2:
                Trace?.Invoke($"< {Hex.Format(frame.Payload)}");
                await WriteAsync(new Frame(FrameType.Acknowledgement, (byte)(~frame.Sequence & 1), []));
                lock (_gate)
                {
                    if (_lastReceived == frame.Sequence) // sent again: our acknowledgement got lost
                    {
                        return;
                    }

                    _lastReceived = frame.Sequence;
                    if (TryAnswer(frame))
                    {
                        return;
                    }
                }

                Notification?.Invoke(frame);
                break;

            default:
                Trace?.Invoke($"ignored {frame}");
                break;
        }
    }

    private bool TryAnswer(Frame frame) =>
        _pending is { } pending && pending.IsAnswer(frame) && pending.Answer.TrySetResult(frame);

    private static SonyDisconnectedException LinkClosed() => new("The link closed");
}
