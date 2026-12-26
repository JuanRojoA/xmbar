# xmbar

Taskbar companion for the Sony WH-1000XM6 on Windows: battery, noise control and EQ without an app window.

- `src/Xmbar.Core`: RFCOMM transport, Sony V2 framing/session, XM6 command set.
- `src/Xmbar.App`: `xmbar`, the WinUI 3 tray app. Click the icon for the flyout; right-click for Start with Windows and Quit. `--demo <state> --show --pin` renders a fixed state (disconnected, connecting, anc, ambient, off, charging, low).
- `src/Xmbar.Cli`: `xmctl`, a test CLI (`xmctl help`).

The headset accepts one control connection at a time, so xmbar opens it only while the flyout is open and releases it 15 s after it closes; the Sony app on your phone works the rest of the time. The tray tooltip reads the battery level Windows already has. Close Sony Device Center before opening the flyout.

Protocol details are ported from [Sony Device Center](https://github.com/marconvcm/sony-device-center) (MIT, see THIRD_PARTY_NOTICES.md) and cross-checked against Gadgetbridge.

## Install

```powershell
dotnet publish src/Xmbar.App -c Release -o "$env:LOCALAPPDATA\Programs\xmbar"
```

Needs the .NET 10 runtime; the Windows App SDK is bundled. Start with Windows is the tray icon's right-click menu (HKCU Run key). To update, quit xmbar from the tray and publish again.
