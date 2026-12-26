using System.Buffers.Binary;

namespace Xmbar.Core.Protocol;

/// <summary>
/// The wire format: 3e | type, sequence, payload length (4, big-endian), payload, checksum | 3c.
/// Between the markers, 3c, 3d and 3e are written as 3d followed by the byte without bit 4.
/// The checksum is the sum of the bytes before it, unescaped.
/// </summary>
public static class FrameCodec
{
    internal const byte Start = 0x3e;
    internal const byte End = 0x3c;
    private const byte Escape = 0x3d;
    private const byte EscapedBit = 0x10;
    private const int HeaderLength = 6;

    public static byte[] Encode(Frame frame)
    {
        Span<byte> length = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(length, frame.Payload.Length);
        byte[] body = [(byte)frame.Type, frame.Sequence, .. length, .. frame.Payload];

        var wire = new List<byte>(body.Length + 8) { Start };
        foreach (var value in (ReadOnlySpan<byte>)[.. body, Checksum(body)])
        {
            if (value is Start or End or Escape)
            {
                wire.Add(Escape);
                wire.Add((byte)(value & ~EscapedBit));
            }
            else
            {
                wire.Add(value);
            }
        }

        wire.Add(End);
        return [.. wire];
    }

    /// <summary>Decodes what was between the start and end markers.</summary>
    /// <exception cref="SonyException">The frame is damaged.</exception>
    public static Frame Decode(ReadOnlySpan<byte> escaped)
    {
        ReadOnlySpan<byte> body = Unescape(escaped);
        if (body.Length <= HeaderLength)
        {
            throw new SonyException("Frame too short");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(body[2..]);
        if (length != body.Length - HeaderLength - 1)
        {
            throw new SonyException("Frame length doesn't match its contents");
        }

        if (body[^1] != Checksum(body[..^1]))
        {
            throw new SonyException("Bad checksum");
        }

        return new Frame((FrameType)body[0], body[1], body[HeaderLength..^1].ToArray());
    }

    private static byte[] Unescape(ReadOnlySpan<byte> escaped)
    {
        var plain = new List<byte>(escaped.Length);
        for (var i = 0; i < escaped.Length; i++)
        {
            if (escaped[i] != Escape)
            {
                plain.Add(escaped[i]);
                continue;
            }

            if (++i == escaped.Length)
            {
                throw new SonyException("Frame ends in the middle of an escape");
            }

            plain.Add((byte)(escaped[i] | EscapedBit));
        }

        return [.. plain];
    }

    private static byte Checksum(ReadOnlySpan<byte> bytes)
    {
        byte sum = 0;
        foreach (var value in bytes)
        {
            sum += value;
        }

        return sum;
    }
}
