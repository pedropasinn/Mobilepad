# Mobilepad Companion

Receives input from the Mobilepad app and creates a **virtual Xbox 360 controller** for every
connected phone. It sends rumble (and on Windows the player index) back to the phone and turns the
PC keys of macros into real key presses.

| Folder | Content |
|---|---|
| `Core/` | Shared by every OS: protocol, `CompanionServer` (TCP listener, LAN discovery), `PhoneSession` (handshake, UDP/TCP states, feedback), `AdbBridge` (USB), backend interfaces in `Platform.cs` |
| `Windows/` | WinForms window with QR code; `ViGEmPad` (ViGEmBus) and `KeyboardInjector` (`SendInput` scan codes) |
| `Linux/` | Console app with QR code in the terminal; `UinputPad` and `UinputKeyboard` on `/dev/uinput` |
| `Core/Lab/` | Mobilepad Lab engine (`labs/SPEC.md`): recv/submit log, clock sync over ADB, XInput observer, run orchestration, analysis, history |
| `Windows/Lab/` | Lab screen (button **Lab** in the header), charts, Windows.Gaming.Input observer for Bluetooth |
| `Tests/` | Lab analysis and setup guide tests: `dotnet test Tests` |

A new OS needs an `IPlatform` that creates an `IVirtualPad` and an `IKeyboardOutput`, plus a small
`Program.cs`.

## Windows

Requirements: Windows 10/11, .NET 8 Desktop Runtime, [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases);
for USB, Android platform-tools (`adb.exe` in `PATH`, in `C:\platform-tools` or next to the exe).

```bash
cd Windows
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o ../publish/win-x64
```

The Remote Gamepad PC app ships its own `adb`: if both are open, the two ADB servers may disturb each
other. Close the one you are not using.

## Linux

Requirements: a kernel with `uinput` (every mainstream distribution) and access to `/dev/uinput`
(see `70-mobilepad-uinput.rules`); USB needs nothing else, only `adb` in `PATH` if the phone has USB debugging on. Release builds are self-contained.

```bash
cd Linux
dotnet publish -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o ../publish/linux-x64
sudo modprobe uinput && sudo ../publish/linux-x64/mobilepad-companion   # quick test as root
python3 smoke_test.py   # in another terminal: acts as a phone and checks the devices
```

The pad reports itself as `Microsoft X-Box 360 pad` (045E:028E) with the event layout of the kernel
`xpad` driver, so SDL, Steam and Wine games map it as an Xbox controller. Rumble effects uploaded by
games are forwarded to the phone.

## Use

The window has a **How to set up** button in the header: numbered steps (app on the phone, USB,
Wi‑Fi, Bluetooth, what this system needs, how to check the controller), with a QR code for the
app's download page. It opens by itself the first time the companion runs; that is remembered in
`setup-guide-seen` in the configuration folder (`~/.config/mobilepad/`, `%APPDATA%\Mobilepad\`).
The text is `Core/SetupGuide.cs`, shared by both windows; on Linux `mobilepad-companion --guide`
prints it and `--help` lists the options.

- **Wi‑Fi**: phone and host on the same network; in the app use *Search*, scan the QR code or type
  `IP:47800`. Firewall: TCP 47800, UDP 47801 (discovery) and UDP 47802–47805 (controller states, one port per phone).
- **USB on Linux**: plug the phone in and tap OK when it asks to open Mobilepad; no USB debugging
  (Android accessory mode, through libusb and the udev rule). A phone already set up over ADB keeps using it;
  `MOBILEPAD_DIRECT_CABLE=1` prefers the direct cable.
- **USB on Windows**: enable USB debugging and plug the phone in; the companion keeps
  `adb reverse tcp:47800 tcp:47800` in place by itself. In the app tap *Connect via USB*.

## Starting games from the phone

The app's in-game menu gets a tab, *On the PC*, listing what this computer offers to start. The
list is `launchers.json` in the companion's configuration folder (`~/.config/mobilepad/` on Linux
and macOS, `%APPDATA%\Mobilepad\` on Windows); without the file there is no tab.

```json
[
  { "id": "es-de", "name": "ES-DE", "command": "es-de", "layout": "DEFAULT" },
  { "id": "kart", "name": "Mario Kart", "command": "/path/to/launcher.sh \"/path/to/game\"", "layout": "MARIO_KART" }
]
```

`command` runs in a shell, detached from the companion. The phone can only pick an `id` from this
file: it cannot send a command. Anyone who can reach the companion's port can start what is listed,
so list only what you would let a guest on your network open. `layout` is optional.

A script can also set the layout of every connected phone, with or without a cable:
`echo NINTENDO_3DS > ~/.config/mobilepad/layout-request`.

## Keys from macros

Macros can press PC keys. A phone may do it when it is on the cable, or was once, or after someone clicked
*Allow keyboard* in the window (it appears when a new phone tries). The allowed phones are in
`keyboard-phones.json` in the configuration folder: delete a line to take the permission back, with the
companion closed. The phones in `slots.json` at the first start with this file are allowed already.

`--keyboard ask` is the default; `--keyboard usb` refuses keys over the network; `--keyboard all` accepts
them from anyone who reaches the port. Without a window (`--terminal`), use the cable once or `all`.

The file is a JSON list of device ids. An id travels unencrypted over Wi‑Fi and is what identifies the phone:
it keeps out whoever just finds the port, not someone who can listen to the network.

## Lab

The **Lab** button in the header opens the measurement screen: pick a test, the link and its
parameters, press Run. ADB must reach the phone on every link (clock sync, trigger, file
collection). Runs are saved under `%LOCALAPPDATA%\Mobilepad\lab\runs\` (`meta.json`, `phone.csv`,
`pc.csv`, `obs.csv`, `res.csv`, `summary.json`); formats and stage names are in `labs/SPEC.md`.
Outside a run the instrumentation costs one volatile read per state.

Scripted runs: `MobilepadCompanion.exe --lab <test> <link> [count]` opens the Lab and runs one test
(`latency`, `multi`, `analog`, `throughput`, `reliability`, `reconnect`; link `usb`, `wifi` or `bt`).
