using Xmbar.Tray;

namespace Xmbar.Tests.Tray;

public class LowBatteryWatchTests
{
    private readonly LowBatteryWatch _watch = new();

    [Fact]
    public void Warns_after_a_second_look()
    {
        Assert.False(_watch.Update(21));
        Assert.True(_watch.Update(20));
        Assert.False(_watch.Update(19)); // already waiting for the second look

        Assert.True(_watch.Confirm());
    }

    [Fact]
    public void Warns_once_per_discharge()
    {
        _watch.Update(20);
        _watch.Confirm();

        Assert.False(_watch.Update(19));
        Assert.False(_watch.Confirm());
        Assert.False(_watch.Update(29)); // a short charge doesn't start another
        Assert.False(_watch.Update(20));
        Assert.False(_watch.Update(30));
        Assert.True(_watch.Update(20));
        Assert.True(_watch.Confirm());
    }

    [Theory]
    [InlineData(80)] // that was the level from before a charge
    [InlineData(null)] // disconnected
    public void Doesnt_warn_if_the_second_look_says_otherwise(int? level)
    {
        _watch.Update(5);
        _watch.Update(level);

        Assert.False(_watch.Confirm());
        Assert.True(_watch.Update(5)); // still to be said
    }
}
