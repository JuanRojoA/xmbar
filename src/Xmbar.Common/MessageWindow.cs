using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xmbar.Common;

/// <summary>
/// The hidden window a process gets its messages through. Costs nothing while nobody sends any.
/// </summary>
public static unsafe class MessageWindow
{
    private static Handler? _handler;

    /// <returns>The result; null for the usual handling.</returns>
    public delegate nint? Handler(uint message, nint wParam, nint lParam);

    /// <summary>Creates it. A process has one at most.</summary>
    /// <param name="broadcasts">
    /// Whether it also gets the messages Windows sends to every window, such as a theme change.
    /// </param>
    /// <returns>Its handle.</returns>
    public static nint Create(string name, Handler handler, bool broadcasts = false)
    {
        _handler = handler;
        var instance = PInvoke.GetModuleHandle((PCWSTR)null);
        fixed (char* className = name)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WindowProcedure,
                hInstance = instance,
                lpszClassName = className,
            };
            PInvoke.RegisterClassEx(windowClass);
            return PInvoke.CreateWindowEx(
                0,
                className,
                className,
                0,
                0,
                0,
                0,
                0,
                broadcasts ? default : HWND.HWND_MESSAGE,
                default,
                instance,
                null
            );
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam) =>
        _handler?.Invoke(message, (nint)wParam.Value, lParam) is { } result
            ? (LRESULT)result
            : PInvoke.DefWindowProc(window, message, wParam, lParam);
}
