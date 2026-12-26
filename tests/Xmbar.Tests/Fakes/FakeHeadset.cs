using System.Text;
using System.Threading.Channels;
using Xmbar.Core.Protocol;

namespace Xmbar.Tests.Fakes;

/// <summary>
/// The far end of a control link: acknowledges, answers and remembers settings like a real
/// WH-1000XM6. The answers it starts with were recorded from one, with the names changed.
/// </summary>
internal sealed class FakeHeadset : IHeadsetTransport
{
    public const string PcAddress = "00:11:22:33:44:55";
    public const string PhoneAddress = "66:77:88:99:AA:BB";

    private readonly Channel<byte[]> _toHost = Channel.CreateUnbounded<byte[]>();
    private readonly FrameReader _fromHost = new();
    private readonly Dictionary<(FrameType Table, byte Opcode, byte Subject), byte[]> _answers = [];
    private byte _sequence;

    public FakeHeadset()
    {
        Answer("01 00 03 00 30 32 00 00");
        Answer("05 02 05 33 2e 31 2e 35");
        Answer("13 02 02");
        Answer("23 00 4e 00");
        Answer("27 05 10 00");
        Answer("57 04 00 0a 06 06 06 06 06 06 06 06 06 06");
        Answer("67 19 01 01 00 01 14 00 00");
        Answer("e7 01 00");
        Answer("f3 10 00");
        Answer("f7 01 00");
        Answer("f7 0c 01 01");
        Answer("37 01 01", FrameType.Table2);
        AnswerDevices(playing: 2);
    }

    /// <summary>Every command received, as hex, without the acknowledgements.</summary>
    public List<string> Received { get; } = [];

    /// <summary>The sequence numbers those came with.</summary>
    public List<byte> Sequences { get; } = [];

    /// <summary>Acknowledges, but doesn't answer: busy with another host.</summary>
    public bool IsBusy { get; set; }

    /// <summary>Doesn't even acknowledge.</summary>
    public bool IsSilent { get; set; }

    public bool IsClosed { get; private set; }

    /// <summary>Sets the reply to the request it belongs to.</summary>
    public void Answer(string reply, FrameType table = FrameType.Table1)
    {
        var payload = Hex.Parse(reply);
        _answers[(table, (byte)(payload[0] - 1), payload[1])] = payload;
    }

    public void AnswerDevices(byte playing) => Answer(Devices(0x37, playing), FrameType.Table2);

    public static string Devices(byte opcode, byte playing) =>
        Hex.Format([
            opcode,
            0x02,
            0x02,
            .. Encoding.ASCII.GetBytes(PcAddress),
            0x02,
            .. new byte[] { 0x2e, 0x41, 0x0c },
            0x04,
            .. "DESK"u8,
            .. Encoding.ASCII.GetBytes(PhoneAddress),
            0x01,
            .. new byte[] { 0x7a, 0x02, 0x0c },
            0x09,
            .. "Ana’s 5"u8,
            playing,
        ]);

    /// <summary>Reports a change on its own, as after a button press.</summary>
    public void Announce(string payload, FrameType table = FrameType.Table1) =>
        Send(new Frame(table, NextSequence(), Hex.Parse(payload)));

    public void Send(Frame frame) => SendRaw(FrameCodec.Encode(frame));

    public void SendRaw(byte[] bytes) => _toHost.Writer.TryWrite(bytes);

    /// <summary>Powers off, or goes out of range.</summary>
    public void Close()
    {
        IsClosed = true;
        _toHost.Writer.TryComplete();
    }

    async Task<byte[]> IHeadsetTransport.ReceiveAsync(CancellationToken cancellationToken) =>
        await _toHost.Reader.WaitToReadAsync(cancellationToken) && _toHost.Reader.TryRead(out var bytes) ? bytes : [];

    Task IHeadsetTransport.SendAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        foreach (var frame in _fromHost.Read(bytes))
        {
            if (frame.Type != FrameType.Acknowledgement)
            {
                Receive(frame);
            }
        }

        return Task.CompletedTask;
    }

    ValueTask IAsyncDisposable.DisposeAsync()
    {
        Close();
        return ValueTask.CompletedTask;
    }

    private void Receive(Frame frame)
    {
        lock (Received)
        {
            Received.Add(Hex.Format(frame.Payload));
            Sequences.Add(frame.Sequence);
        }

        if (IsSilent)
        {
            return;
        }

        Send(new Frame(FrameType.Acknowledgement, (byte)(1 - frame.Sequence), []));
        Remember(frame);
        if (!IsBusy && _answers.TryGetValue((frame.Type, frame.Payload[0], frame.Payload[1]), out var answer))
        {
            Send(new Frame(frame.Type, NextSequence(), answer));
        }
    }

    /// <summary>A set command changes the answer to the request for the same thing.</summary>
    private void Remember(Frame frame)
    {
        switch (frame.Payload)
        {
            case [0x58, 0x04, var preset, 0x00]:
                Answer(Hex.Format([0x57, 0x04, preset, 10, .. Enumerable.Repeat((byte)6, 10)]));
                break;
            case [0x28 or 0x58 or 0x68 or 0xe8 or 0xf8, ..]:
                Answer(Hex.Format([(byte)(frame.Payload[0] - 1), .. frame.Payload[1..]]));
                break;
            case [0x38, 0x01, var on]:
                Answer(Hex.Format([0x37, 0x01, on]), FrameType.Table2);
                Answer(Hex.Format([0x39, 0x01, on, 0x00]), FrameType.Table2);
                break;
            case [0x3c, 0x01, .. var address]:
                AnswerDevices(playing: Encoding.ASCII.GetString(address) == PcAddress ? (byte)2 : (byte)1);
                _answers.TryAdd((FrameType.Table2, 0x3c, 0x01), [0x3d, 0x01, 0x00, .. address]);
                break;
        }
    }

    private byte NextSequence() => _sequence ^= 1;
}
