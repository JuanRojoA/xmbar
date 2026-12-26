using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Xmbar.Common;

namespace Xmbar.Tray;

/// <summary>Starts the flyout process, or uses the one that's running, and sends it messages.</summary>
internal sealed unsafe class FlyoutHost(HWND tray)
{
    private readonly List<(uint Message, nint WParam, nint LParam)> _waiting = []; // until it's ready
    private HANDLE _process;
    private uint _processId;
    private HWND _window;

    /// <summary>What the last flyout process handed over, for the next one to open with.</summary>
    public string? Settings { get; set; }

    private bool IsRunning
    {
        get
        {
            if (_process.IsNull)
            {
                return false;
            }

            if (PInvoke.WaitForSingleObject(_process, 0) == WAIT_EVENT.WAIT_TIMEOUT)
            {
                return true;
            }

            PInvoke.CloseHandle(_process);
            (_process, _window) = (default, default);
            return false;
        }
    }

    /// <summary>Starts the process, hidden, ahead of a likely click.</summary>
    /// <param name="headset">Its address.</param>
    public void Warm(ulong headset)
    {
        if (IsRunning)
        {
            return;
        }

        _waiting.Clear();
        var path = Path.Combine(AppContext.BaseDirectory, FlyoutLaunch.ExeName);
        var launch = new FlyoutLaunch(tray, headset, Settings);
        var startup = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
        PROCESS_INFORMATION started;
        fixed (char* application = path)
        fixed (char* commandLine = $"\"{path}\" {launch.ToArguments()}\0".ToCharArray()) // Windows may write to it
        {
            if (!PInvoke.CreateProcess(application, commandLine, null, null, false, 0, null, null, &startup, &started))
            {
                return;
            }
        }

        PInvoke.CloseHandle(started.hThread);
        (_process, _processId) = (started.hProcess, started.dwProcessId);
    }

    /// <summary>Sends one of <see cref="TrayMessages"/>, starting the process if needed.</summary>
    public void Post(ulong headset, uint message, nint wParam = 0, nint lParam = 0)
    {
        Warm(headset);
        if (_process.IsNull)
        {
            return;
        }

        if (_window.IsNull)
        {
            _waiting.Add((message, wParam, lParam));
        }
        else
        {
            Send(message, wParam, lParam);
        }
    }

    public void OnReady(HWND window)
    {
        _window = window;
        foreach (var (message, wParam, lParam) in _waiting)
        {
            Send(message, wParam, lParam);
        }

        _waiting.Clear();
    }

    public void Quit()
    {
        if (IsRunning && !_window.IsNull)
        {
            Send(TrayMessages.Quit, 0, 0);
        }
    }

    private void Send(uint message, nint wParam, nint lParam)
    {
        PInvoke.AllowSetForegroundWindow(_processId); // passes on the right that a click gave us
        PInvoke.PostMessage(_window, message, (nuint)wParam, lParam);
    }
}
