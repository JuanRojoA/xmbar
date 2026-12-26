# xmbar

Taskbar companion for the Sony WH-1000XM6 on Windows: battery, noise control and EQ without an app window.

- `src/Xmbar.Core`: RFCOMM transport, Sony V2 framing/session, XM6 command set.
- `src/Xmbar.Tray`: `xmbar.exe`, the process that is always running. Plain Win32 on Native AOT: the icon, its menu, the battery level Windows already has, and a popup at 20%. `--demo-battery <level>` makes one up. The icon's headband is the battery gauge, re-read on hover, on connect and every 10 minutes while connected. No WinUI; ~2 MB.
- `src/Xmbar.App`: `xmbar-flyout.exe`, the WinUI 3 flyout, the full app window (the button in the flyout's corner) and the headset link. The tray starts it when the pointer rests on the icon (or on click) and it exits 2 minutes after its last window closes, so WinUI's ~30 MB are only in use around actual use. `--demo <state> --show --pin` renders a fixed state (disconnected, inuse, connecting, anc, ambient, off, charging, low, notworn, devices, longnames, eq, or motion, which keeps changing), `--demo <state> --app` the app window, `--light` either in light mode, `--demo-popup <text>` the shortcut's popup, `--demo-low <level>` the low-battery one and `--demo-shortcut` its settings.
- `src/Shared`: the window messages between the two, and the shortcut settings (HKCU\Software\xmbar).
- `src/Xmbar.Cli`: `xmctl`, a test CLI (`xmctl help`).

Ctrl+Alt+N or a middle-click on the icon switches between ANC and Ambient; right-click > Shortcut… changes the keys and the modes. A mode set while the headset is off your head takes effect when you put it on.

The headset accepts one control connection at a time, so xmbar opens it only while the flyout is open, the app window is the active one or the shortcut is switching modes, and releases it 15 s later; the Sony app on your phone works the rest of the time. Opening the flyout takes control from the phone. Another program on the PC, such as Sony Device Center, keeps it: the flyout then says "In use by another app".

With two devices connected to the headset, the flyout's "Play from" row shows both and moves the sound to the one you pick. The headset may still jump to the other when that one starts playing (the app window's "Switch to the device that starts playing").

The app window's equalizer edits Manual, Custom 1 and Custom 2, which the headset itself stores. Moving a band while Off or one of Sony's presets is selected starts from that preset's levels and saves the result in Manual, replacing what was there.

While the headset is connected, the tray adds its battery level to `%LOCALAPPDATA%\xmbar\battery.txt` whenever it reads it: on hover and about every 10 minutes. The app window charts the last 7 days, dashed across the time the headset was off or away from this PC.

Protocol details are ported from [Sony Device Center](https://github.com/marconvcm/sony-device-center) (MIT, see THIRD_PARTY_NOTICES.md) and cross-checked against Gadgetbridge; the connected-device commands come from [SonyHeadphonesClient](https://github.com/mos9527/SonyHeadphonesClient) and [multipoint-switcher](https://github.com/pkhr/multipoint-switcher).

## Install

```powershell
./install.ps1
```

Builds both processes, installs them to `%LOCALAPPDATA%\Programs\xmbar` and restarts xmbar; run it again to update. Building needs the .NET 10 SDK and the Visual Studio C++ build tools; running needs neither. Start with Windows is the tray icon's right-click menu (HKCU Run key).

`assets` holds the app icon and Sony's product picture of the black WH-1000XM6. The picture is Sony's; replace it before making this repository public.
