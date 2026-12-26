using Xmbar.Core;
using Xmbar.Core.Protocol;

namespace Xmbar.Tests.Core;

public class FrameTests
{
    [Fact]
    public void Encodes_the_documented_layout() =>
        Assert.Equal("3e 0c 01 00 00 00 02 66 19 8e 3c", Hex.Format(Encode(FrameType.Table1, 1, "66 19")));

    [Fact]
    public void Escapes_marker_bytes_in_the_payload() =>
        Assert.Equal(
            "3e 0c 00 00 00 00 03 3d 2c 3d 2d 3d 2e c6 3c",
            Hex.Format(Encode(FrameType.Table1, 0, "3c 3d 3e"))
        );

    [Fact]
    public void Escapes_a_checksum_that_looks_like_a_marker()
    {
        var wire = Encode(FrameType.Table1, 0, "2f"); // 0c + 01 + 2f = 3c

        Assert.EndsWith("3d 2c 3c", Hex.Format(wire));
        Assert.Equal([0x2f], Assert.Single(new FrameReader().Read(wire)).Payload);
    }

    [Fact]
    public void Every_payload_byte_survives_the_round_trip()
    {
        var payload = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();

        var frame = Assert.Single(new FrameReader().Read(FrameCodec.Encode(new Frame(FrameType.Table2, 1, payload))));

        Assert.Equal((FrameType.Table2, (byte)1), (frame.Type, frame.Sequence));
        Assert.Equal(payload, frame.Payload);
    }

    [Theory]
    [InlineData("", "short")]
    [InlineData("0c 00 00 00 00 00", "short")]
    [InlineData("0c 00 00 00 00 05 66 19 90", "length")]
    [InlineData("0c 00 ff ff ff ff 66 19 8d", "length")]
    [InlineData("0c 01 00 00 00 02 66 19 8f", "checksum")]
    [InlineData("0c 01 00 00 00 02 66 19 3d", "escape")]
    public void Refuses_damaged_frames(string body, string reason)
    {
        var error = Assert.Throws<SonyException>(() => FrameCodec.Decode(Hex.Parse(body)));

        Assert.Contains(reason, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Finds_frames_that_arrive_in_pieces()
    {
        byte[] stream =
        [
            .. Encode(FrameType.Table1, 0, "23 00 4e 00"),
            .. Encode(FrameType.Acknowledgement, 1, ""),
            .. Encode(FrameType.Table1, 1, "3c 3d 3e"),
        ];

        for (var size = 1; size <= stream.Length; size++)
        {
            var reader = new FrameReader();
            var frames = stream.Chunk(size).SelectMany(chunk => reader.Read(chunk)).ToList();

            Assert.Equal(["23 00 4e 00", "", "3c 3d 3e"], frames.Select(frame => Hex.Format(frame.Payload)));
        }
    }

    [Fact]
    public void Skips_noise_and_recovers_from_a_cut_off_frame()
    {
        var dropped = new List<string>();
        var reader = new FrameReader(ex => dropped.Add(ex.Message));
        var good = Encode(FrameType.Table1, 0, "e7 01 01");

        var frames = reader.Read([0x00, 0x3c, 0x17, .. good[..5], .. good, 0x3e, 0x01, 0x3c, .. good]);

        Assert.Equal(["e7 01 01", "e7 01 01"], frames.Select(frame => Hex.Format(frame.Payload)));
        Assert.Single(dropped); // "3e 01 3c"
    }

    [Fact]
    public void Gives_up_on_a_frame_that_never_ends()
    {
        var dropped = 0;
        var reader = new FrameReader(_ => dropped++);

        Assert.Empty(reader.Read([0x3e, .. new byte[100_000]]));
        Assert.Equal(1, dropped);
        Assert.Single(reader.Read(Encode(FrameType.Table1, 0, "e7 01 01")));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("0a", "0a")]
    [InlineData("66 19, 01", "66 19 01")]
    [InlineData("FFee00", "ff ee 00")]
    public void Hex_reads_what_people_write(string text, string formatted) =>
        Assert.Equal(formatted, Hex.Format(Hex.Parse(text)));

    private static byte[] Encode(FrameType type, byte sequence, string payload) =>
        FrameCodec.Encode(new Frame(type, sequence, Hex.Parse(payload)));
}
