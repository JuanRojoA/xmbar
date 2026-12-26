using static Xmbar.Tray.Native;

namespace Xmbar.Tray;

/// <summary>Starts, reuses and signals the flyout process.</summary>
sealed unsafe class FlyoutHost(nint tray)
{
    nint _process, _window;
    uint _pid;
    readonly List<(uint Message, nint W, nint L)> _pending = []; // sent before the flyout was ready

    /// <summary>Last settings the flyout saw, so a fresh process opens with them on screen.</summary>
    public string State { get; set; } = "";

    bool Alive
    {
        get
        {
            if (_process == 0) return false;
            if (WaitForSingleObject(_process, 0) != 0) return true;
            CloseHandle(_process);
            _process = _window = 0;
            return false;
        }
    }

    /// <summary>Starts the process hidden, ahead of a likely click.</summary>
    public void Warm(ulong address)
    {
        if (Alive) return;
        var exe = Path.Combine(AppContext.BaseDirectory, Ipc.FlyoutExe);
        var command = $"\"{exe}\" --tray {tray} --device {address:X}" + (State.Length > 0 ? $" --state {State}" : "");
        var si = new STARTUPINFO { cb = sizeof(STARTUPINFO) };
        fixed (char* cmd = (command + '\0').ToCharArray())
        {
            if (CreateProcess(exe, cmd, 0, 0, 0, 0, 0, null, si, out var pi) == 0) return;
            CloseHandle(pi.Thread);
            (_process, _pid, _window) = (pi.Process, pi.Pid, 0);
            _pending.Clear();
        }
    }

    public void Toggle(ulong address, nint anchor) => Post(address, Ipc.Toggle, 0, anchor);

    public void Post(ulong address, uint message, nint w = 0, nint l = 0)
    {
        Warm(address);
        if (_process == 0) return;
        AllowSetForegroundWindow(_pid); // our click's foreground right, passed on
        if (_window != 0) PostMessage(_window, message, w, l);
        else _pending.Add((message, w, l));
    }

    public void OnReady(nint window)
    {
        _window = window;
        if (_pending.Count == 0) return;
        AllowSetForegroundWindow(_pid);
        foreach (var (message, w, l) in _pending) PostMessage(window, message, w, l);
        _pending.Clear();
    }

    public void Quit()
    {
        if (Alive && _window != 0) PostMessage(_window, Ipc.Quit, 0, 0);
    }
}
