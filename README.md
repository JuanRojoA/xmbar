# xmbar

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/hero-dark.png">
  <img src="docs/images/hero-light.png" alt="Sony WH-1000XM6 headphones behind the xmbar flyout, which shows battery, noise control and sound settings">
</picture>

An unofficial Windows 11 tray app for the Sony WH-1000XM6: battery, noise control and sound settings from the taskbar.

## Taskbar flyout

Click the icon to set noise control, equalizer preset, DSEE Extreme, Speak-to-Chat, and which of two connected devices plays.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/flyout-dark.webp">
  <img src="docs/images/flyout-light.webp" alt="The flyout switching between ANC, Ambient and Off, next to one with two connected devices to play from">
</picture>

## App window

The button in the flyout's corner opens it. It adds the equalizer's bands, what happens when you take the headset off, and a chart of the battery over the last 7 days.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/app-dark.png">
  <img src="docs/images/app-light.png" alt="The app window with noise control, equalizer bands, behavior switches, a 7-day battery chart and the shortcut">
</picture>

## Tray icon battery gauge

The icon's headband is the battery gauge. A popup warns at 20%.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/tray-dark.png">
  <img src="docs/images/tray-light.png" alt="The tray icon at 100%, 80%, 50%, 20%, 10% and off, next to the low-battery popup">
</picture>

## Keyboard shortcut

Ctrl+Alt+N or a middle-click on the icon switches between ANC and Ambient. Right-click > Shortcut… changes the keys and the modes.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/shortcut-dark.png">
  <img src="docs/images/shortcut-light.png" alt="The shortcut settings, next to the popup that shows the new mode">
</picture>

## Install

```powershell
./install.ps1
```

Builds xmbar, installs it to `%LOCALAPPDATA%\Programs\xmbar` and starts it; run it again to update. Building needs PowerShell 7, the .NET 10 SDK and the Visual Studio C++ build tools; running needs none of them. "Start with Windows" is in the icon's right-click menu.

## Good to know

- The headset takes one control connection at a time. xmbar has it only while you use the flyout, the app window or the shortcut, and lets go 15 seconds later, so the Sony app on your phone works the rest of the time. Another program on this PC, such as Sony Device Center, keeps it: xmbar then says "In use by another app".
- A mode set while the headset is off your head takes effect when you put it on.
- The headset stores three equalizers: Manual, Custom 1 and Custom 2. Moving a band while Off or one of Sony's presets is selected starts from that preset and saves the result in Manual, replacing what was there.
- With two devices connected, the headset may still jump to the other one when it starts playing. That's "Switch to the device that starts playing" in the app window.

## How it's built

Two processes, so that what's always running stays tiny:

| Process | What it is | Memory |
| --- | --- | --- |
| `xmbar.exe` | The icon. Plain Win32, never opens a connection to the headset | 3 MB |
| `xmbar-flyout.exe` | All the windows (WinUI 3) and the link to the headset. Started when the pointer rests on the icon, gone 2 minutes after its last window | 85 MB |

Both are compiled ahead of time (Native AOT). They talk through window messages.

```
src/Xmbar.Core         the headset: Sony's protocol over Bluetooth, and when to connect
src/Xmbar.Common       what both processes share: messages, shortcut settings, battery log
src/Xmbar.ViewModels   what the windows show and do, without any UI
src/Xmbar.App          xmbar-flyout.exe: windows bound to the view models
src/Xmbar.Tray         xmbar.exe
src/Xmbar.Cli          xmctl, for trying things on a real headset
tests/Xmbar.Tests      all of the above except the windows, against a made-up headset
```

Where to start reading: `HeadsetService` decides when to have a link, `Headset` is an open one, and `Messages` has every byte that goes over it. `HeadsetViewModel` is behind both the flyout and the app window. `TrayApp` is the icon.

xmbar keeps its settings in `HKCU\Software\xmbar`, and the battery history and a log of problems in `%LOCALAPPDATA%\xmbar`.

## Working on it

```powershell
./check.ps1            # layout, analyzers and tests: has to pass before a commit
./check.ps1 -Fix       # lays the code out first
./check.ps1 -Coverage  # says how much the tests run
```

[CSharpier](https://csharpier.com) decides the layout of C#, XAML and project files, and `.editorconfig` the conventions. Every warning is an error. The first `./check.ps1` in a clone also turns on a Git hook that stops commits with files laid out differently.

The UI can be looked at without a headset. Build with `./install.ps1 -BuildOnly` and run `artifacts\App\xmbar-flyout.exe` with

- `--demo <state> --show --pin` for the flyout, or `--demo <state> --app` for the app window. States: disconnected, inuse, connecting, anc, ambient, off, charging, low, notworn, devices, longnames, eq, and motion, which keeps changing
- `--demo-popup <text>`, `--demo-low <level>` or `--demo-shortcut` for the smaller windows
- `--light` for the light theme

`xmbar.exe --demo-battery <level>` makes up a level for the icon. `tools/screenshots.ps1` takes a picture of every state and says which ones a change affected.

Things that only go wrong in the AOT build, so test that one: a list from another assembly can't be a control's `ItemsSource` unless it's an array, and a style looked up in `Resources` from code can't be cast.

With a real headset, `dotnet run --project src/Xmbar.Cli -- help` lists what `xmctl` can do, sending raw commands included.

## Credits

The protocol comes from [Sony Device Center](https://github.com/marconvcm/sony-device-center) (MIT, see THIRD_PARTY_NOTICES.md), checked against Gadgetbridge. The connected-device commands come from [SonyHeadphonesClient](https://github.com/mos9527/SonyHeadphonesClient) and [multipoint-switcher](https://github.com/pkhr/multipoint-switcher).

The headset picture in `assets` is Sony's, and is also in the hero and app window pictures in `docs/images`. Replace them all before making this repository public.
