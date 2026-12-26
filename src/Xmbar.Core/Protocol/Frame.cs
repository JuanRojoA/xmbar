namespace Xmbar.Core.Protocol;

/// <summary>What a frame carries. The same opcode means different things on each command table.</summary>
public enum FrameType : byte
{
    Acknowledgement = 1,
    Table1 = 12,
    Table2 = 14,
}

/// <param name="Sequence">Alternates between 0 and 1.</param>
public sealed record Frame(FrameType Type, byte Sequence, byte[] Payload)
{
    public override string ToString() => $"{Type} #{Sequence} [{Hex.Format(Payload)}]";
}
