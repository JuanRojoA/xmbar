using Microsoft.Win32;
using Xmbar.Common;
using Xmbar.ViewModels;

namespace Xmbar.Tests.ViewModels;

public sealed class ShortcutViewModelTests : IDisposable
{
    private const string Parent = @"Software\xmbar-tests";

    private readonly string _path = $@"{Parent}\{Guid.NewGuid():N}";
    private readonly FakeOwner _owner = new();
    private readonly ShortcutSettings _settings;
    private readonly ShortcutViewModel _shortcut;

    public ShortcutViewModelTests()
    {
        _settings = new ShortcutSettings(_path) { Keys = new KeyChord(KeyModifiers.Control, (ushort)'M') };
        _shortcut = new ShortcutViewModel(_settings, _owner);
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(Parent, throwOnMissingSubKey: false);

    [Fact]
    public void Says_what_the_shortcut_does()
    {
        _shortcut.ModesIndex = 2;

        Assert.Equal(NoiseModes.Ambient | NoiseModes.Off, _settings.Modes);
        Assert.Equal("Switch between Ambient and Off", _shortcut.Summary);
        Assert.Equal("Ctrl + M", _shortcut.KeysText);
        Assert.False(_shortcut.HasProblem);
    }

    [Fact]
    public void Lets_go_of_the_old_keys_while_recording_new_ones()
    {
        _shortcut.StartRecording();

        Assert.False(_owner.IsRegistered);
        Assert.Equal("Press the new shortcut", _shortcut.KeysText);

        _shortcut.StopRecording(new KeyChord(KeyModifiers.Alt, (ushort)'J'));

        Assert.True(_owner.IsRegistered);
        Assert.Equal("Alt + J", _shortcut.KeysText);
        Assert.Equal(new KeyChord(KeyModifiers.Alt, (ushort)'J'), _settings.Keys);
    }

    [Fact]
    public void Goes_back_to_the_old_keys_when_recording_is_cancelled()
    {
        _shortcut.StartRecording();
        _shortcut.StopRecording();

        Assert.True(_owner.IsRegistered);
        Assert.Equal("Ctrl + M", _shortcut.KeysText);
    }

    [Fact]
    public void Stopping_does_nothing_when_not_recording()
    {
        _shortcut.StopRecording(new KeyChord(KeyModifiers.Alt, (ushort)'J'));

        Assert.Equal("Ctrl + M", _shortcut.KeysText);
    }

    [Fact]
    public void Clears_the_keys_even_while_recording()
    {
        _shortcut.StartRecording();
        _shortcut.Clear();

        Assert.False(_shortcut.IsRecording);
        Assert.False(_shortcut.HasKeys);
        Assert.Equal("None", _shortcut.KeysText);
    }

    [Fact]
    public void Says_when_another_app_has_the_keys()
    {
        _owner.IsTaken = true;
        _shortcut.StartRecording();
        Assert.False(_shortcut.HasProblem);

        _shortcut.StopRecording(new KeyChord(KeyModifiers.Alt, (ushort)'J'));

        Assert.StartsWith("Another app", _shortcut.Problem);
    }

    [Fact]
    public void Works_without_an_owner()
    {
        var shown = new ShortcutViewModel(_settings);

        Assert.Equal("Ctrl + M", shown.KeysText);
        Assert.False(shown.HasProblem);
    }

    [Fact]
    public void Turns_the_middle_click_off()
    {
        Assert.True(_shortcut.MiddleClick);

        _shortcut.MiddleClick = false;

        Assert.False(_settings.MiddleClick);
    }

    private sealed class FakeOwner : IShortcutOwner
    {
        public bool IsTaken { get; set; }

        public bool IsRegistered { get; private set; }

        public bool Register() => IsRegistered = !IsTaken;

        public void Suspend() => IsRegistered = false;
    }
}
