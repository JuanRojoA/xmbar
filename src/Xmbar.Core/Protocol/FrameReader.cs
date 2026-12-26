namespace Xmbar.Core.Protocol;

/// <summary>Finds the frames in a stream that arrives in arbitrary pieces.</summary>
/// <param name="onDamaged">Told about the frames that had to be dropped.</param>
public sealed class FrameReader(Action<SonyException>? onDamaged = null)
{
    private const int MaxLength = 4096; // the longest real one is well under 200 bytes

    private readonly List<byte> _body = [];
    private bool _inFrame;

    public List<Frame> Read(ReadOnlySpan<byte> received)
    {
        var frames = new List<Frame>();
        foreach (var value in received)
        {
            if (value == FrameCodec.Start)
            {
                // Even inside a frame: the end of that one got lost.
                _inFrame = true;
                _body.Clear();
            }
            else if (!_inFrame)
            {
                continue;
            }
            else if (value == FrameCodec.End)
            {
                _inFrame = false;
                Decode(frames);
            }
            else if (_body.Count < MaxLength)
            {
                _body.Add(value);
            }
            else
            {
                _inFrame = false;
                onDamaged?.Invoke(new SonyException("Frame too long"));
            }
        }

        return frames;
    }

    private void Decode(List<Frame> frames)
    {
        try
        {
            frames.Add(FrameCodec.Decode([.. _body]));
        }
        catch (SonyException ex)
        {
            onDamaged?.Invoke(ex);
        }
    }
}
