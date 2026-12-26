using System.Runtime.InteropServices;
using static Xmbar.Tray.Native;

namespace Xmbar.Tray;

/// <summary>
/// Posts <see cref="Message"/> when an audio endpoint appears, disappears or changes state, which
/// is what a headset connecting or disconnecting does. The Bluetooth radio's own notifications are
/// no good for this: they also carry every LE advertisement nearby, ~20 wake-ups a second.
/// </summary>
static unsafe class AudioEvents
{
    public const uint Message = WM_APP + 2;

    static readonly Guid IUnknown = new("00000000-0000-0000-C000-000000000046");
    static readonly Guid IMMNotificationClient = new("7991EEC9-7E89-4D85-8390-6C703CEC60C0");
    static nint _hwnd;

    public static void Listen(nint hwnd)
    {
        _hwnd = hwnd;
        CoInitializeEx(0, 0);
        if (CoCreateInstance(new("BCDE0395-E52F-467C-8E3D-C4579291692E"), 0, 1, new("A95664D2-9614-4F35-A746-DE8DB63617E6"), out var enumerator) != 0) return;

        // A hand-made IMMNotificationClient that lives as long as the process: { vtable* } + vtable.
        var obj = (nint*)NativeMemory.Alloc(9, (nuint)sizeof(nint));
        obj[0] = (nint)(obj + 1);
        obj[1] = (nint)(delegate* unmanaged<nint, Guid*, nint*, int>)&QueryInterface;
        obj[2] = obj[3] = (nint)(delegate* unmanaged<nint, uint>)&AddRefRelease;
        obj[4] = (nint)(delegate* unmanaged<nint, nint, uint, int>)&OnStateChanged;
        obj[5] = obj[6] = (nint)(delegate* unmanaged<nint, nint, int>)&OnAddedOrRemoved;
        obj[7] = (nint)(delegate* unmanaged<nint, int, int, nint, int>)&OnDefaultChanged;
        obj[8] = (nint)(delegate* unmanaged<nint, nint, nint, int>)&OnPropertyChanged; // PROPERTYKEY goes by reference on x64
        var register = (delegate* unmanaged<nint, nint, int>)(*(nint**)enumerator)[6];
        register(enumerator, (nint)obj);
    }

    [UnmanagedCallersOnly]
    static int QueryInterface(nint self, Guid* iid, nint* result)
    {
        var known = *iid == IUnknown || *iid == IMMNotificationClient;
        *result = known ? self : 0;
        return known ? 0 : unchecked((int)0x80004002);
    }

    [UnmanagedCallersOnly] static uint AddRefRelease(nint self) => 1;
    [UnmanagedCallersOnly] static int OnStateChanged(nint self, nint id, uint state) { PostMessage(_hwnd, Message, 0, 0); return 0; }
    [UnmanagedCallersOnly] static int OnAddedOrRemoved(nint self, nint id) { PostMessage(_hwnd, Message, 0, 0); return 0; }
    [UnmanagedCallersOnly] static int OnDefaultChanged(nint self, int flow, int role, nint id) => 0;
    [UnmanagedCallersOnly] static int OnPropertyChanged(nint self, nint id, nint key) => 0;
}
