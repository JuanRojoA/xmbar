using Xmbar.Cli;
using Xmbar.Core;
using Xmbar.Tests.Fakes;

namespace Xmbar.Tests.Cli;

public sealed class CommandTests : IDisposable
{
    private readonly FakeHeadset _device = new();
    private readonly TextWriter _console = Console.Out;
    private readonly StringWriter _output = new();

    public CommandTests() => Console.SetOut(_output);

    public void Dispose() => Console.SetOut(_console);

    [Fact]
    public async Task Shows_the_status()
    {
        var output = await RunAsync("status");

        Assert.Contains("battery   78%", output);
        Assert.Contains("noise     noise cancelling", output);
        Assert.Contains("eq        Off [6 6 6 6 6 6 6 6 6 6]", output);
        Assert.Contains("(playing)", output);
        Assert.Contains("firmware  3.1.5", output);
        Assert.DoesNotContain("?", output);
    }

    [Theory]
    [InlineData("ambient 7", "ambient 7, voice")]
    [InlineData("ambient", "ambient 20, voice")]
    [InlineData("off", "off")]
    [InlineData("voice off", "noise cancelling")]
    [InlineData("eq heavy", "Heavy [")]
    [InlineData("eq bands 9 10 8 6 5 5 6 7 9 8", "Manual [9 10 8 6 5 5 6 7 9 8]")]
    [InlineData("dsee on", "dsee on")]
    [InlineData("stc on", "stc on")]
    [InlineData("pause off", "pause off")]
    [InlineData("poweroff off", "poweroff off")]
    [InlineData("switch off", "switch off")]
    public async Task Changes_a_setting_and_says_so(string command, string expected) =>
        Assert.StartsWith(expected, await RunAsync(command));

    [Theory]
    [InlineData("dsee")]
    [InlineData("dsee maybe")]
    [InlineData("eq nope")]
    [InlineData("eq bands 1 2 3")]
    [InlineData("ambient loud")]
    [InlineData("play the radio")]
    public async Task Says_what_it_doesnt_understand(string command)
    {
        await Assert.ThrowsAsync<SonyException>(() => RunAsync(command));

        Assert.All(_device.Received, sent => Assert.DoesNotMatch("^(e8|58|68)", sent)); // nothing changed
    }

    [Fact]
    public void Knows_only_its_own_commands()
    {
        Assert.Null(Command.Find("dance"));
        Assert.Contains("poweroff on|off", Command.Help);
    }

    [Fact]
    public void Reads_raw_payloads_and_waits()
    {
        var steps = Command.ParseRaw("66 19, wait 500, 6819").ToList();

        Assert.Equal([0x66, 0x19], steps[0].Payload);
        Assert.Equal(TimeSpan.FromMilliseconds(500), steps[1].Wait);
        Assert.Equal([0x68, 0x19], steps[2].Payload);
    }

    private async Task<string> RunAsync(string line)
    {
        var words = line.Split(' ');
        await using var headset = await Headset.ConnectAsync(_device);
        await Command.Find(words[0])!.RunAsync(headset, words[1..]);
        return _output.ToString();
    }
}
