using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace Xmbar.App;

/// <summary>Picks the keys and modes for the noise-control shortcut. Changes apply at once.</summary>
public sealed partial class ShortcutWindow : Window
{
    readonly TrayLink? _tray;
    bool _recording, _loading = true;

    internal ShortcutWindow(TrayLink? tray)
    {
        _tray = tray;
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Bar);
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;

        MiddleSwitch.IsOn = Shortcut.MiddleClick;
        foreach (var (_, label) in Choices) ModesBox.Items.Add(label);
        var modes = Shortcut.Modes;
        ModesBox.SelectedIndex = Math.Max(0, Array.FindIndex(Choices, c => c.Modes == modes));
        ShowKeys(Shortcut.Keys);
        _loading = false;
        Root.SizeChanged += (_, _) => Fit();
        Activated += (_, e) => { if (e.WindowActivationState == WindowActivationState.Deactivated) StopRecording(); };
        Closed += (_, _) => StopRecording();
    }

    nint Hwnd => Win32Interop.GetWindowFromWindowId(AppWindow.Id);

    public void Open()
    {
        if (!AppWindow.IsVisible)
        {
            Fit();
            var work = DisplayArea.Primary.WorkArea;
            AppWindow.Move(new PointInt32(work.X + (work.Width - AppWindow.Size.Width) / 2, work.Y + (work.Height - AppWindow.Size.Height) / 2));
        }
        Activate();
        Native.SetForegroundWindow(Hwnd);
    }

    void Fit()
    {
        const double width = 400;
        var scale = Native.GetDpiForWindow(Hwnd) / 96.0;
        Host.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
        // Not ResizeClient, which adds the height of the title bar we draw ourselves.
        AppWindow.Resize(new SizeInt32((int)(width * scale) + AppWindow.Size.Width - AppWindow.ClientSize.Width,
            (int)Math.Ceiling(Host.DesiredSize.Height * scale) + AppWindow.Size.Height - AppWindow.ClientSize.Height));
    }

    // --- Keys

    void KeysButton_Click(object sender, RoutedEventArgs e)
    {
        if (_recording) return;
        _recording = true;
        _tray?.SuspendShortcut(); // or the current keys would fire instead of being recorded
        _recorder = this;
        unsafe { _hook = Native.SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, &KeyboardHook, Native.GetModuleHandle(0), 0); }
        ShowOnButton("Press the new shortcut");
    }

    // Keys another app has registered never arrive as key presses, so recording listens ahead of
    // them. The hook only exists while recording.
    static ShortcutWindow? _recorder;
    nint _hook;

    [UnmanagedCallersOnly]
    static nint KeyboardHook(int code, nint message, nint data)
    {
        const nint WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
        if (code == 0 && message is WM_KEYDOWN or WM_SYSKEYDOWN && _recorder?.OnKey((uint)Marshal.ReadInt32(data)) == true) return 1;
        return Native.CallNextHookEx(0, code, message, data);
    }

    /// <summary>Records the key; true keeps it from everyone else.</summary>
    bool OnKey(uint key)
    {
        if (!_recording) return false;
        if (key is >= 0x10 and <= 0x12 or >= 0xA0 and <= 0xA5 or 0x5B or 0x5C) return false; // a modifier on its own

        uint modifiers = 0;
        if (Down(0x12)) modifiers |= Shortcut.Alt;
        if (Down(0x11)) modifiers |= Shortcut.Ctrl;
        if (Down(0x10)) modifiers |= Shortcut.Shift;
        if (Down(0x5B) || Down(0x5C)) modifiers |= Shortcut.Win;

        var cancel = key == 0x1B && modifiers == 0;
        // Alone or with Shift, a normal key would stop working for typing everywhere.
        if (!cancel && (modifiers & ~Shortcut.Shift) == 0 && key is not (>= 0x70 and <= 0x87)) return false;

        // Windows must see some key go by, or letting go of Win opens Start.
        if ((modifiers & Shortcut.Win) != 0) Native.keybd_event(0xE8, 0, 2, 0);
        // Hooks have to return quickly.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_recording) return;
            if (!cancel) Shortcut.Keys = modifiers << 16 | key;
            StopRecording();
        });
        return true;

        static bool Down(int k) => Native.GetAsyncKeyState(k) < 0;
    }
    void KeysButton_LostFocus(object sender, RoutedEventArgs e) => StopRecording();

    void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        Shortcut.Keys = 0;
        if (_recording) StopRecording();
        else ShowKeys(0);
    }

    void StopRecording()
    {
        if (!_recording) return;
        _recording = false;
        Native.UnhookWindowsHookEx(_hook);
        _hook = 0;
        _recorder = null;
        ShowKeys(Shortcut.Keys);
    }

    /// <summary>Applies the keys and shows them, with whatever is wrong with them.</summary>
    void ShowKeys(uint keys)
    {
        var free = _tray?.ApplyShortcut() ?? true;
        ShowOnButton(KeysText(keys));
        ClearButton.IsEnabled = keys != 0;
        Problem.Text = !free ? "Another app already uses this shortcut, so it won\u2019t work here."
            : TypedCharacter(keys) is { } c ? $"On one of your keyboard layouts these keys type \u201c{c}\u201d. The shortcut will replace it."
            : "";
        Problem.Visibility = Problem.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void ShowOnButton(string text)
    {
        KeysButton.Content = text;
        AutomationProperties.SetName(KeysButton, $"{KeysLabel.Text}: {text}");
    }

    /// <summary>The keys as text, for other windows.</summary>
    internal static string KeysText(uint keys) => keys == 0 ? "None" : Name(keys);

    /// <summary>The modes the shortcut goes through, as in "ANC and Ambient".</summary>
    internal static string ModesText => Choices[Math.Max(0, Array.FindIndex(Choices, c => c.Modes == Shortcut.Modes))].Label;

    static unsafe string Name(uint keys)
    {
        var modifiers = keys >> 16;
        var vk = keys & 0xffff;
        var parts = new List<string>();
        if ((modifiers & Shortcut.Win) != 0) parts.Add("Win");
        if ((modifiers & Shortcut.Ctrl) != 0) parts.Add("Ctrl");
        if ((modifiers & Shortcut.Alt) != 0) parts.Add("Alt");
        if ((modifiers & Shortcut.Shift) != 0) parts.Add("Shift");
        var scan = Native.MapVirtualKey(vk, 4 /* MAPVK_VK_TO_VSC_EX */);
        var extended = (scan & 0xff00) != 0 || vk is >= 0x21 and <= 0x2e;
        var buffer = stackalloc char[64];
        var length = vk is (>= 'A' and <= 'Z') or (>= '0' and <= '9') ? 0
            : Native.GetKeyNameText((int)((scan & 0xff) << 16 | (extended ? 1u << 24 : 0)), buffer, 64);
        parts.Add(length > 0 ? new string(buffer, 0, length) : vk is >= 0x30 and <= 0x5a ? ((char)vk).ToString() : $"Key {vk}");
        return string.Join(" + ", parts);
    }

    /// <summary>Ctrl+Alt is AltGr: the character these keys type on an installed layout, if any.</summary>
    internal static unsafe string? TypedCharacter(uint keys)
    {
        var modifiers = keys >> 16;
        if ((modifiers & (Shortcut.Ctrl | Shortcut.Alt | Shortcut.Win)) != (Shortcut.Ctrl | Shortcut.Alt)) return null;
        var state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        state[0x11] = state[0x12] = 0x80;
        if ((modifiers & Shortcut.Shift) != 0) state[0x10] = 0x80;
        var layouts = stackalloc nint[16];
        var count = Native.GetKeyboardLayoutList(16, layouts);
        var buffer = stackalloc char[8];
        for (var i = 0; i < count; i++)
        {
            var n = Native.ToUnicodeEx(keys & 0xffff, 0, state, buffer, 8, 4 /* leave dead-key state alone */, layouts[i]);
            if (n != 0 && !char.IsControl(buffer[0])) return new string(buffer, 0, Math.Max(1, n));
        }
        return null;
    }

    // --- Modes and middle-click

    // Bits as in Shortcut.Modes
    static readonly (uint Modes, string Label)[] Choices =
        [(0b110, "ANC and Ambient"), (0b011, "ANC and Off"), (0b101, "Ambient and Off"), (0b111, "ANC, Ambient and Off")];

    void ModesBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ModesBox.SelectedIndex >= 0) Shortcut.Modes = Choices[ModesBox.SelectedIndex].Modes;
    }

    void MiddleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) Shortcut.MiddleClick = MiddleSwitch.IsOn;
    }
}
