using Microsoft.Win32;
using Xmbar.Common;

namespace Xmbar.Tests.Common;

public class FlyoutLaunchTests
{
    [Theory]
    [InlineData(0x1234, 0x581862000001UL, "2,7,1,0,1,0,41")]
    [InlineData(1, 0UL, null)]
    public void The_flyout_reads_what_the_tray_wrote(int tray, ulong device, string? settings)
    {
        var launch = new FlyoutLaunch(tray, device, settings);

        Assert.Equal(launch, FlyoutLaunch.Parse(["xmbar-flyout.exe", .. launch.ToArguments().Split(' ')]));
    }

    [Theory]
    [InlineData]
    [InlineData("--tray")]
    [InlineData("--tray", "x")]
    [InlineData("--demo", "anc")]
    public void Other_launches_arent_the_trays(params string[] args) => Assert.Null(FlyoutLaunch.Parse(args));
}

public class KeyChordTests
{
    private const ushort F5 = 0x74;
    private const ushort Left = 0x25;

    [Theory]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt, 'N', "Ctrl + Alt + N")]
    [InlineData(KeyModifiers.Windows | KeyModifiers.Shift, '1', "Win + Shift + 1")]
    [InlineData(KeyModifiers.None, F5, "F5")]
    [InlineData(KeyModifiers.Control, 0, "None")]
    public void Reads_like_people_write_it(KeyModifiers modifiers, ushort key, string text) =>
        Assert.Equal(text, new KeyChord(modifiers, key).ToString());

    [Fact]
    public void Tells_an_arrow_from_the_number_pads()
    {
        var arrow = new KeyChord(KeyModifiers.None, Left).ToString();

        Assert.DoesNotContain("4", arrow, StringComparison.Ordinal);
        Assert.DoesNotContain("Num", arrow, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(KeyModifiers.Control, 'N', true)]
    [InlineData(KeyModifiers.Windows, 'N', true)]
    [InlineData(KeyModifiers.None, F5, true)]
    [InlineData(KeyModifiers.Shift, F5, true)]
    [InlineData(KeyModifiers.None, 'N', false)]
    [InlineData(KeyModifiers.Shift, 'N', false)]
    [InlineData(KeyModifiers.Control, 0x11, false)]
    [InlineData(KeyModifiers.Control, 0xA2, false)]
    [InlineData(KeyModifiers.Windows, 0x5B, false)]
    public void Is_usable_when_it_doesnt_get_in_the_way_of_typing(KeyModifiers modifiers, ushort key, bool usable) =>
        Assert.Equal(usable, new KeyChord(modifiers, key).IsUsable);

    [Fact]
    public void Survives_being_stored()
    {
        var chord = new KeyChord(KeyModifiers.Windows | KeyModifiers.Alt, 0x87);

        Assert.Equal(chord, KeyChord.FromValue(chord.Value));
        Assert.Equal(KeyChord.None, KeyChord.FromValue(0));
    }

    [Fact]
    public void Only_ctrl_alt_can_be_altgr()
    {
        Assert.Null(new KeyChord(KeyModifiers.Control, 'Q').FindTypedCharacter());
        Assert.Null(
            new KeyChord(KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Windows, 'Q').FindTypedCharacter()
        );
    }
}

public sealed class ShortcutSettingsTests : IDisposable
{
    private readonly string _path = $@"Software\xmbar-tests-{Guid.NewGuid():N}";
    private readonly ShortcutSettings _settings;

    public ShortcutSettingsTests() => _settings = new ShortcutSettings(_path);

    public void Dispose() => Registry.CurrentUser.DeleteSubKey(_path, throwOnMissingSubKey: false);

    [Fact]
    public void Starts_with_ctrl_alt_n_between_anc_and_ambient()
    {
        Assert.Equal(new KeyChord(KeyModifiers.Control | KeyModifiers.Alt, 'N'), _settings.Keys);
        Assert.Equal(NoiseModes.NoiseCancelling | NoiseModes.Ambient, _settings.Modes);
        Assert.True(_settings.MiddleClick);
    }

    [Fact]
    public void Remembers_changes()
    {
        _settings.Keys = KeyChord.None;
        _settings.Modes = NoiseModes.Off | NoiseModes.Ambient;
        _settings.MiddleClick = false;

        var read = new ShortcutSettings(_path);

        Assert.Equal(KeyChord.None, read.Keys);
        Assert.Equal(NoiseModes.Off | NoiseModes.Ambient, read.Modes);
        Assert.False(read.MiddleClick);
    }

    [Fact]
    public void Ignores_a_value_of_the_wrong_kind()
    {
        using var key = Registry.CurrentUser.CreateSubKey(_path);
        key.SetValue("Shortcut", "Ctrl+Q");

        Assert.Equal("Ctrl + Alt + N", _settings.Keys.ToString());
    }
}
