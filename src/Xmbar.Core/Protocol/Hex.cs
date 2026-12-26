namespace Xmbar.Core.Protocol;

/// <summary>Bytes as people write them: "66 19 01".</summary>
public static class Hex
{
    public static string Format(ReadOnlySpan<byte> bytes) =>
        string.Join(' ', Convert.ToHexStringLower(bytes).Chunk(2).Select(pair => new string(pair)));

    /// <exception cref="FormatException">An odd number of digits.</exception>
    public static byte[] Parse(string text) => Convert.FromHexString(string.Concat(text.Where(char.IsAsciiHexDigit)));
}
