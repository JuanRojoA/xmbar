# xmbar

Taskbar companion for the Sony WH-1000XM6 on Windows: battery, noise control and EQ without an app window.

- `src/Xmbar.Core`: RFCOMM transport, Sony V2 framing/session, XM6 command set.
- `src/Xmbar.Cli`: `xmctl`, a test CLI (`xmctl help`).

Close Sony Device Center first: the headset accepts one control connection per host.

Protocol details are ported from [Sony Device Center](https://github.com/marconvcm/sony-device-center) (MIT) and cross-checked against Gadgetbridge.
