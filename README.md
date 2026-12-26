# xmbar

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/hero-dark.png">
  <img src="docs/images/hero-light.png" alt="Sony WH-1000XM6 headphones behind the xmbar flyout, which shows battery, noise control and sound settings">
</picture>

An unofficial Windows 11 tray app for battery, noise control, and sound settings on the Sony WH-1000XM6, not affiliated with or endorsed by Sony.

## Taskbar flyout

Click the tray icon to set noise control, equalizer preset, DSEE Extreme, Speak-to-Chat, and which of two connected devices plays.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/flyout-dark.webp">
  <img src="docs/images/flyout-light.webp" alt="The flyout switching between ANC, Ambient and Off, next to one with two connected devices to play from">
</picture>

## App window

Open it from the button in the flyout's corner. It adds equalizer bands, settings for what happens when you take the headset off, and a 7-day battery chart.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/app-dark.png">
  <img src="docs/images/app-light.png" alt="The app window with noise control, equalizer bands, behavior switches, a 7-day battery chart and the shortcut">
</picture>

## Tray icon battery gauge

The icon's headband shows the battery level. A popup warns at 20%.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/tray-dark.png">
  <img src="docs/images/tray-light.png" alt="The tray icon at 100%, 80%, 50%, 20%, 10% and off, next to the low-battery popup">
</picture>

## Keyboard shortcut

`Ctrl+Alt+N` or middle-clicking the icon switches between ANC and Ambient. Right-click > Shortcut… changes the keys and the modes.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/shortcut-dark.png">
  <img src="docs/images/shortcut-light.png" alt="The shortcut settings, next to the popup that shows the new mode">
</picture>

## Install

There are no prebuilt downloads; xmbar must be built from source.

Requirements to build:

- Windows 11
- PowerShell 7
- .NET 10 SDK
- Visual Studio C++ build tools

Only Windows 11 is needed to run the installed app.

```powershell
git clone https://github.com/JuanRojoA/xmbar.git
cd xmbar
./install.ps1
```

`install.ps1` builds xmbar, installs it to `%LOCALAPPDATA%\Programs\xmbar`, and starts it. To update, run `git pull` and then `./install.ps1` again. Pass `-To <path>` to install to a different folder (everything else in that folder is removed), or `-BuildOnly` to leave the build in `artifacts\App` without installing.

"Start with Windows" is in the icon's right-click menu.

## Uninstall

1. Turn off "Start with Windows" in the icon's right-click menu.
2. Quit from the same menu.
3. Delete `%LOCALAPPDATA%\Programs\xmbar` (or the folder passed to `-To`).

Settings in `HKCU\Software\xmbar` and battery history and log in `%LOCALAPPDATA%\xmbar` can be deleted too.

## Good to know

- Made for the Sony WH-1000XM6 only and tested on firmware 3.1.5; other Sony models are untested.
- The headset takes one control connection at a time. xmbar holds it only while you use the flyout, the app window, or the shortcut, and releases it 15 seconds later so the Sony app on your phone works the rest of the time. Another program on the PC, such as Sony Device Center, keeps the connection open; xmbar then shows "In use by another app".
- A mode set while the headset is off your head takes effect when you put it on.
- The headset stores three equalizers: Manual, Custom 1, and Custom 2. Moving a band while Off or one of Sony's presets is selected starts from that preset and saves the result in Manual, replacing what was there.
- With two devices connected, the headset may still switch to the other one when it starts playing. This is controlled by "Switch to the device that starts playing" in the app window.

## How it's built

xmbar runs as two processes so what stays running remains small:

| Process | What it is | Memory |
| --- | --- | --- |
| `xmbar.exe` | The tray icon. Plain Win32, never opens a connection to the headset | 3 MB |
| `xmbar-flyout.exe` | All windows (WinUI 3) and the headset connection. Started when the pointer rests on the icon, exits 2 minutes after its last window closes | 85 MB |

Both are compiled ahead of time (Native AOT) and communicate through window messages.

```
src/Xmbar.Core         the headset: Sony's protocol over Bluetooth, and when to connect
src/Xmbar.Common       what both processes share: messages, shortcut settings, battery log
src/Xmbar.ViewModels   what the windows show and do, without any UI
src/Xmbar.App          xmbar-flyout.exe: windows bound to the view models
src/Xmbar.Tray         xmbar.exe
src/Xmbar.Cli          xmctl, for trying things on a real headset
tests/Xmbar.Tests      all of the above except the windows, against a made-up headset
```

Where to start reading: `HeadsetService` decides when to hold a connection, `Headset` represents an open connection, and `Messages` defines every byte sent over it. `HeadsetViewModel` backs both the flyout and the app window. `TrayApp` implements the tray icon.

xmbar stores its settings in `HKCU\Software\xmbar`, and the battery history and a log of problems in `%LOCALAPPDATA%\xmbar`.

## Working on it

```powershell
./check.ps1            # formatting, analyzers, and tests; must pass before a commit
./check.ps1 -Fix       # formats files first
./check.ps1 -Coverage  # reports test coverage
```

[CSharpier](https://csharpier.com) handles formatting for C#, XAML, and project files, and `.editorconfig` defines the conventions. Every warning is an error. The first `./check.ps1` run in a clone also enables a Git hook that blocks commits with unformatted files.

The UI can be inspected without a headset. Build with `./install.ps1 -BuildOnly` and run `artifacts\App\xmbar-flyout.exe` with:

- `--demo <state> --show --pin` for the flyout, or `--demo <state> --app` for the app window. States: `disconnected`, `inuse`, `connecting`, `anc`, `ambient`, `off`, `charging`, `low`, `notworn`, `devices`, `longnames`, `eq`, and `motion` (which keeps changing)
- `--demo-popup <text>`, `--demo-low <level>`, or `--demo-shortcut` for the smaller windows
- `--light` for the light theme

`xmbar.exe --demo-battery <level>` simulates a battery level for the icon. `tools/screenshots.ps1` captures every state and reports which ones a change affected.

Test with the AOT build, as some issues only occur there: a list from another assembly cannot be a control's `ItemsSource` unless it is an array, and a style looked up in `Resources` from code cannot be cast.

With a real headset, `dotnet run --project src/Xmbar.Cli -- help` lists what `xmctl` can do, including sending raw commands.

## Credits

The protocol comes from [Sony Device Center](https://github.com/marconvcm/sony-device-center) (MIT, see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)), checked against Gadgetbridge. The connected-device commands come from [SonyHeadphonesClient](https://github.com/mos9527/SonyHeadphonesClient) and [multipoint-switcher](https://github.com/pkhr/multipoint-switcher).

The picture of the headphones, in `assets` and in some pictures in `docs/images`, belongs to Sony; Sony and WH-1000XM6 are trademarks of Sony.

## License

[MIT](LICENSE), except the picture of the headphones.
