namespace Xmbar.Core;

public enum DataType : byte
{
    Data = 0,
    Ack = 1,
    DataMdr = 12,
    DataCommon = 13,
    DataMdrNo2 = 14,
}

public sealed record Frame(DataType Type, byte Sequence, byte[] Payload)
{
    public override string ToString() => $"{Type} seq={Sequence} [{Hex.Format(Payload)}]";
}

/// <summary>
/// Wire format: 3E | escape(type, seq, len(4, BE), payload, checksum) | 3C.
/// Checksum is the byte sum of the unescaped body.
/// </summary>
public static class FrameCodec
{
    public const byte Start = 0x3e, End = 0x3c, Escape = 0x3d;
    public const int MaxFrameSize = 2048;

    public static byte[] Encode(Frame frame)
    {
        var body = new List<byte>(frame.Payload.Length + 7)
        {
            (byte)frame.Type,
            frame.Sequence,
            (byte)(frame.Payload.Length >> 24),
            (byte)(frame.Payload.Length >> 16),
            (byte)(frame.Payload.Length >> 8),
            (byte)frame.Payload.Length,
        };
        body.AddRange(frame.Payload);
        body.Add(Checksum(body));

        var wire = new List<byte>(body.Count + 4) { Start };
        foreach (var b in body)
        {
            if (b is Start or End or Escape)
            {
                wire.Add(Escape);
                wire.Add((byte)(b & 0xef)); // 3C→2C, 3D→2D, 3E→2E
            }
            else wire.Add(b);
        }
        wire.Add(End);
        if (wire.Count > MaxFrameSize) throw new SonyException("Frame exceeds max size");
        return [.. wire];
    }

    /// <summary>Decodes the bytes between the start and end markers.</summary>
    public static Frame DecodeBody(ReadOnlySpan<byte> escaped)
    {
        var body = new List<byte>(escaped.Length);
        for (var i = 0; i < escaped.Length; i++)
        {
            var b = escaped[i];
            if (b == Escape)
            {
                if (++i >= escaped.Length) throw new SonyException("Dangling escape byte");
                var e = escaped[i];
                if (e is not (0x2c or 0x2d or 0x2e)) throw new SonyException("Unexpected escaped byte");
                body.Add((byte)(e | 0x10));
            }
            else body.Add(b);
        }

        if (body.Count < 7) throw new SonyException("Frame too short");
        var len = (body[2] << 24) | (body[3] << 16) | (body[4] << 8) | body[5];
        if (len < 0 || body.Count < 7 + len) throw new SonyException("Declared length exceeds data");
        if (body[6 + len] != Checksum(body.Take(6 + len))) throw new SonyException("Bad checksum");
        return new Frame((DataType)body[0], body[1], body.GetRange(6, len).ToArray());
    }

    static byte Checksum(IEnumerable<byte> bytes)
    {
        byte sum = 0;
        foreach (var b in bytes) sum += b;
        return sum;
    }
}

public static class Hex
{
    public static string Format(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes).ToLowerInvariant() is var s
        ? string.Join(' ', Enumerable.Range(0, s.Length / 2).Select(i => s.Substring(i * 2, 2)))
        : "";

    public static byte[] Parse(string text) =>
        Convert.FromHexString(new string(text.Where(Uri.IsHexDigit).ToArray()));
}

public class SonyException(string message) : Exception(message);
public sealed class SonyTimeoutException(string message) : SonyException(message);
public sealed class SonyDisconnectedException(string message) : SonyException(message);
