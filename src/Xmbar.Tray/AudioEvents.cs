using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace Xmbar.Tray;

/// <summary>
/// Posts <see cref="Message"/> when an audio device appears, disappears or changes state, which is
/// what a headset connecting or disconnecting does. The Bluetooth radio's own events won't do:
/// they carry every advertisement nearby, some 20 wake-ups a second.
/// </summary>
/// <remarks>
/// Implements IMMNotificationClient by hand, as an object with only a table of functions, because
/// .NET's COM support would take more memory than the rest of the process.
/// </remarks>
internal static unsafe class AudioEvents
{
    public const uint Message = PInvoke.WM_APP + 2;

    private static HWND _window;

    public static void Listen(HWND window)
    {
        _window = window;
        PInvoke.CoInitializeEx(null, COINIT.COINIT_MULTITHREADED);
        if (MMDeviceEnumerator.CreateInstance<IMMDeviceEnumerator>(out var devices).Failed)
        {
            return;
        }

        // Never freed: they're in use for as long as the process runs.
        var functions = (IMMNotificationClient.Vtbl*)NativeMemory.Alloc((nuint)sizeof(IMMNotificationClient.Vtbl));
        functions->QueryInterface_1 = &QueryInterface;
        functions->AddRef_2 = &CountReference;
        functions->Release_3 = &CountReference;
        functions->OnDeviceStateChanged_4 = &OnDeviceStateChanged;
        functions->OnDeviceAdded_5 = &OnDeviceAddedOrRemoved;
        functions->OnDeviceRemoved_6 = &OnDeviceAddedOrRemoved;
        functions->OnDefaultDeviceChanged_7 = &OnDefaultDeviceChanged;
        functions->OnPropertyValueChanged_8 = &OnPropertyValueChanged;
        var listener = (IMMNotificationClient.Vtbl**)NativeMemory.Alloc((nuint)sizeof(void*));
        *listener = functions;
        devices->RegisterEndpointNotificationCallback((IMMNotificationClient*)listener);
    }

    private static HRESULT Post()
    {
        PInvoke.PostMessage(_window, Message, 0, 0);
        return HRESULT.S_OK;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static HRESULT QueryInterface(IMMNotificationClient* self, Guid* id, void** result)
    {
        var isKnown = *id == IUnknown.IID_Guid || *id == IMMNotificationClient.IID_Guid;
        *result = isKnown ? self : null;
        return isKnown ? HRESULT.S_OK : HRESULT.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint CountReference(IMMNotificationClient* self) => 1;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static HRESULT OnDeviceStateChanged(IMMNotificationClient* self, PCWSTR device, DEVICE_STATE state) =>
        Post();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static HRESULT OnDeviceAddedOrRemoved(IMMNotificationClient* self, PCWSTR device) => Post();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static HRESULT OnDefaultDeviceChanged(
        IMMNotificationClient* self,
        EDataFlow flow,
        ERole role,
        PCWSTR device
    ) => HRESULT.S_OK;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static HRESULT OnPropertyValueChanged(IMMNotificationClient* self, PCWSTR device, PROPERTYKEY key) =>
        HRESULT.S_OK;
}
