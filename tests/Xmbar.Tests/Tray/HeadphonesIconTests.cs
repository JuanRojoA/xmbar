using Xmbar.Tray;

namespace Xmbar.Tests.Tray;

public class HeadphonesIconTests
{
    public static TheoryData<int> Sizes => [16, 20, 24, 28, 32, 40, 48, 64];

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Is_symmetrical_when_full(int size)
    {
        var opacities = Opacities(new HeadphonesIcon(size, IsOnLight: false, Level: 100));

        Assert.All(opacities.Chunk(size), row => Assert.Equal(row, row.Reverse()));
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Fits_with_room_around_it(int size)
    {
        var rows = Opacities(new HeadphonesIcon(size, IsOnLight: false, Level: 100)).Chunk(size).ToList();

        Assert.All(rows[0].Concat(rows[^1]), opacity => Assert.Equal(0, opacity));
        Assert.All(rows, row => Assert.Equal(0, row[0] + row[^1]));
        Assert.Contains(rows, row => row.Contains((byte)255));
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void The_band_fills_with_the_level(int size)
    {
        var filled = Enumerable
            .Range(0, 6)
            .Select(step => step * 20)
            .Select(level => Opacities(new HeadphonesIcon(size, IsOnLight: false, level)).Sum(opacity => opacity))
            .ToList();

        Assert.Equal(filled.Order().Distinct(), filled);
    }

    [Fact]
    public void Is_dimmed_without_a_level()
    {
        var full = Opacities(new HeadphonesIcon(20, IsOnLight: false, Level: 100));
        var dimmed = Opacities(new HeadphonesIcon(20, IsOnLight: false, Level: null));

        Assert.InRange(dimmed.Max(), 108, 111); // 43%
        Assert.Equal(full.Select(opacity => opacity > 0), dimmed.Select(opacity => opacity > 0));
    }

    [Theory]
    [InlineData(true, 0x1c1c1e)]
    [InlineData(false, 0xf5f5f7)]
    public void Stands_out_from_the_taskbar(bool isOnLight, uint color) =>
        Assert.All(new HeadphonesIcon(20, isOnLight, 50).Render(), pixel => Assert.Equal(color, pixel & 0xffffff));

    private static byte[] Opacities(HeadphonesIcon icon) => [.. icon.Render().Select(pixel => (byte)(pixel >> 24))];
}
