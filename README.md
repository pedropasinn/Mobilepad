<p align="center">
  <img src="docs/images/icon.png" width="96" alt="Mobilepad icon">
</p>

<h1 align="center">Mobilepad</h1>

<p align="center">
  Turn your Android phone into a low-latency game controller for Windows, Linux, macOS,
  Android phones, tablets and TVs, and Nintendo Switch.<br>
  USB · Wi‑Fi · Bluetooth · editable layouts and presets · game profiles · motion · macros and radial menus · skins
</p>

<p align="center">
  <a href="#download">Download</a> ·
  <a href="docs/PROTOCOL.md">Protocol</a> ·
  <a href="docs/ARQUITETURA-MULTIPROTOCOLO.md">Arquitetura dos perfis (PT)</a> ·
  <a href="CONTRIBUTING.md">Contributing</a>
</p>

<p align="center">
  <img src="docs/images/controller.png" width="720" alt="Controller screen, violet skin">
</p>
<p align="center">
  <img src="docs/images/skin-frost.png" width="238" alt="Frost skin">
  <img src="docs/images/skin-cream.png" width="238" alt="Cream skin">
  <img src="docs/images/mario-kart.png" width="238" alt="Mario Kart 8 layout: floating stick and icon buttons">
</p>

https://github.com/user-attachments/assets/23830aa1-3279-40f5-998a-7bd0f6a0e140

<p align="center">
  Launch video (90 s, with sound, in Portuguese). Also in the repository as
  <a href="docs/video/mobilepad-lancamento.mp4">docs/video/mobilepad-lancamento.mp4</a>; made with Remotion, source in
  <a href="video-lancamento/">video-lancamento/</a>.
</p>

## How it works: what to install where

Mobilepad has two halves. The **app** goes on the phone. For a cable or Wi‑Fi connection, the
computer also needs the small **companion** program: it is what creates the controller that games
see. Only Bluetooth works with nothing installed on the other side.

| You want to play on | On the phone | On the other device | Connection |
|---|---|---|---|
| Windows PC | Mobilepad app | **Companion** (+ ViGEmBus driver) | USB cable or Wi‑Fi → [steps](#windows-wifi-and-usb) |
| Linux PC | Mobilepad app | **Companion** (+ one udev rule) | USB cable or Wi‑Fi → [steps](#linux-wifi-and-usb) |
| Any PC, without installing anything | Mobilepad app | nothing | Bluetooth → [steps](#bluetooth-no-software-on-the-host) |
| Mac | Mobilepad app | nothing | Bluetooth (SDL and Steam games) → [steps](#bluetooth-no-software-on-the-host) |
| Android phone, tablet or TV | Mobilepad app | nothing | Bluetooth → [steps](#bluetooth-no-software-on-the-host) |
| Nintendo Switch with Atmosphère | Mobilepad app | **Sysmodule** | Wi‑Fi → [steps](#nintendo-switch-atmosphère) |
| Nintendo Switch, stock | Compatible Android up to 13 + Shizuku | nothing | Bluetooth → [steps](#switch-over-bluetooth) |

Which one to pick on a PC: the **cable** is the fastest and most stable link, **Wi‑Fi** is the same
thing without the wire, and **Bluetooth** is the one to use when you cannot or do not want to
install the companion.

Everything is on the [Releases](../../releases) page. The app shows this guide the first time it
opens and keeps it under *Help* on its home screen; the companion has the same entry in
its window. Em português: [docs/COMO-CONFIGURAR.md](docs/COMO-CONFIGURAR.md).

## Features

- **Three ways to connect**
  | Link | How | Host sees |
  |---|---|---|
  | USB | Companion on the PC. On Linux the cable works without USB debugging (Android accessory mode); on Windows it goes through `adb`, set up by the companion | Xbox 360 controller |
  | Wi‑Fi | Companion (Windows/Linux) or the Switch sysmodule (Atmosphère) | Xbox 360 controller / Pro Controller |
  | Bluetooth HID | *PC · Android · TV*: generic gamepad + keyboard, Xbox controller or DualSense, no software on the host; *Switch*: Pro Controller (Android 13 or older with Shizuku) | The chosen controller |

  | Host | USB / Wi‑Fi | Bluetooth |
  |---|---|---|
  | Windows 10/11 | Companion → Xbox 360 controller (XInput, ViGEm) | Generic gamepad + keyboard |
  | Linux | Companion → Xbox 360 controller (uinput) | Generic gamepad + keyboard |
  | macOS | – | Generic gamepad + keyboard (SDL/Steam games) |
  | Android phone, tablet, Android TV, Google TV | – | Gamepad + keyboard, recognised natively |
  | Nintendo Switch | Sysmodule → Pro Controller (Atmosphère, Wi‑Fi) | Pro Controller (Shizuku) |
- **Measured latency** (Galaxy S25 → laptop, touch command → what a game reads): median by USB
  cable 0.8–2.7 ms on Linux and ~5.6 ms on Windows, Wi‑Fi 4.5–5.7 ms, Bluetooth 6.7–9 ms. Details in
  [Measured results](#measured-results).
- **Home** with a bottom dock (Play, Controller, Motion, Settings). *Play* finds the cable and the
  computers on the Wi‑Fi by itself and connects with one tap; QR code and `IP:port` still work.
- **Disconnects when you are done**: closing the app disconnects at once, leaving it open in the background
  disconnects after a time you choose (30 s to 1 h, 5 minutes at first; *Settings → Leaving the app*),
  and while connected the notification has a red **Disconnect** button.
- **Several phones at once** on one PC, each with its own controller (tested with four simulated phones on Linux, where
  each phone also keeps its player number after a reconnection).
- **Update notice**: the app tells you when there is a new release, checks the download and opens the
  installer (from 0.4.0 on; *Settings → About* checks right away).
- **HOME is the menu button**: a tap opens the in-game menu, a hold presses Home/Guide on the PC.
  A lit ring around it shows the connection: orange by cable, teal over Wi‑Fi, blue over Bluetooth,
  pulsing while it connects, red when it dropped.
- **Layout editor**: drag, resize, change the opacity of or hide any part (a hidden part leaves the
  screen and comes back from the editor's **+** list); landscape and portrait are
  saved separately (orientation: landscape, reversed, auto-rotate or a Game Boy-style vertical
  layout). Optional floating stick that centres where the thumb lands.
- **Custom buttons**: name, icon, output and size; a button can latch after a 0.25 s hold (a tap
  stays an ordinary press), with a vibration when it locks and releases.
- **Ready-made layouts**, including **Mario Kart Wii** and **Mario Kart 8 Deluxe** layouts (icon buttons, latching gas pedal,
  floating stick). Two layouts at hand: swap race ⇄ menus from the quick menu or a custom swap button.
  A preset the PC asks for keeps the edits made to it.
- **Skins**: built-in skins with per-button face colours, plus imported Delta skins (`.deltaskin`).
- **Button names** per console: Auto, Xbox, PlayStation (symbols in their colours) or Nintendo.
- **Game profiles** keep skin, layouts, button names, remap, macros and motion together; edits are
  saved into the active profile. The Bluetooth name the phone shows to hosts is editable.
- **Motion**: gyro/accelerometer as a Joy-Con-style motion sensor (Switch sysmodule, Bluetooth Pro
  Controller) or tilt as left-stick input (any host).
- **Macros and radial menus**, reWASD style, with a visual editor: combo triggers recorded from the
  controller (e.g. **L3 + R3**); sequences of buttons, **PC keys**, stick moves and waits, with
  optional turbo; radial menus with icons and coloured slices, chosen with a stick.
- **Physical controller passthrough**: a controller plugged into the phone is merged with the touch
  controls. **Rumble and player index** are forwarded from the game to the phone.
- **Start games from the phone**: the controller menu lists what the PC offers (a game library, each
  game); one tap starts it on the PC and switches the controller to that game's layout. The list is a
  file on the PC, so the phone can only pick from it ([pc-companion/README.md](pc-companion/README.md)).
- **Second screen in the controller** (experimental; Linux with Hyprland): layouts with a screen
  area that shows a window from the PC and sends touches back, for the lower screen of DS and 3DS
  emulators or a Mario Kart Wii race panel, over the cable or Wi‑Fi
  ([labs/tela-auxiliar/](labs/tela-auxiliar/README.md)).
- **Dark and OLED black themes**; layouts adapt to phones, tablets and Android handhelds.
- **Mobilepad Lab**: latency per stage, multi-button, analog, throughput, reliability and reconnect
  tests, run from the companion ([labs/README.md](labs/README.md), see below).
- **Dolphin profiles** for the GameCube controller over USB/Wi‑Fi and Bluetooth in
  [docs/dolphin/](docs/dolphin/README.md).
- **Languages**: English, Portuguese (Brazil), Italian, Chinese (simplified and traditional) and
  Japanese; the system language is used, English otherwise.

## Screenshots

<p align="center">
  <img src="docs/images/home.png" width="420" alt="Play: the computer on the cable and the ones on this Wi‑Fi">
  <img src="docs/images/cable-guide.png" width="420" alt="First-run guide: using the cable on Linux">
  <img src="docs/images/bluetooth.png" width="420" alt="Bluetooth: universal gamepad, Xbox, DualSense or Switch, and saved devices">
  <img src="docs/images/layouts.png" width="420" alt="Ready-made button layouts">
  <img src="docs/images/layout-editor.png" width="420" alt="Layout editor: drag, resize and add buttons">
  <img src="docs/images/skins.png" width="420" alt="Controller skins">
  <img src="docs/images/profiles.png" width="420" alt="Game profiles">
  <img src="docs/images/menu.png" width="420" alt="In-game menu">
  <img src="docs/images/macros.png" width="420" alt="Macros and radial wheels">
  <img src="docs/images/update.png" width="420" alt="Notice of a new version">
</p>

The companion on Linux, with one phone on the cable and another on Wi‑Fi (two simulated phones here):

<p align="center">
  <img src="docs/images/companion.png" width="720" alt="Companion window: QR code to join and the live controller of each player">
</p>

## Download

> Corrections from native speakers and new languages are welcome – see [CONTRIBUTING.md](CONTRIBUTING.md).

Get the latest builds from the [Releases](../../releases) page. You need the app, plus the companion
for your computer if you will connect by cable or Wi‑Fi ([what to install where](#how-it-works-what-to-install-where)):

- `Mobilepad-<version>.apk` – the Android app (Android 9 or later).
- `MobilepadCompanion-<version>.exe` – the Windows companion (Windows 10/11).
- `MobilepadCompanion-<version>-linux-x64.tar.gz` / `-linux-arm64.tar.gz` – the Linux companion.
- `Mobilepad-Switch-<version>.zip` – the sysmodule for a Switch running Atmosphère.
- `Mobilepad-<version>.ipa` – unsigned iOS/iPadOS app (16+) to sideload with SideStore or AltStore:
  Wi‑Fi to companions and the Switch, touch controls and physical controllers ([ios/README.md](ios/README.md)).

## Getting started

### Windows (Wi‑Fi and USB)

1. Install the [ViGEmBus driver](https://github.com/nefarius/ViGEmBus/releases) and the
   [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0).
2. Run `MobilepadCompanion.exe`. Allow it on private networks when Windows Firewall asks.
3. **Wi‑Fi:** in the app tap *Scan QR* and frame the code shown by the companion
   (or type `IP:47800`).
   **USB:** enable USB debugging on the phone, plug it in and tap *Connect via USB*.
   The companion needs `adb` ([Android platform-tools](https://developer.android.com/tools/releases/platform-tools))
   in `PATH` or in `C:\platform-tools`.

### Linux (Wi‑Fi and USB)

1. Extract the archive for your CPU and let your user create virtual devices (once):
   ```sh
   sudo modprobe uinput
   sudo cp 70-mobilepad-uinput.rules /etc/udev/rules.d/
   sudo udevadm control --reload && sudo udevadm trigger
   sudo usermod -aG input $USER   # then log out and back in
   ```
2. Run `./mobilepad-companion`: its window shows a QR code (`--terminal` for no window). Connect as on Windows
   (QR, *Search* or `IP:47800`). Open TCP 47800 and UDP 47801–47805 if a firewall is active.
3. **USB:** plug the phone in with the companion open and tap **OK** when the phone asks to open
   Mobilepad. No USB debugging and no `adb` needed. If you installed the udev rule before 0.4.0,
   install it again: it changed. If the phone has USB debugging on, the companion uses `adb` when it finds it.

Phone and computer must be on the same Wi‑Fi: guest networks usually keep devices from seeing each other.

Games see a wired Xbox 360 controller (same identity as the kernel `xpad` driver), with rumble.

### Nintendo Switch (Atmosphère)

1. Copy the `atmosphere` folder from `Mobilepad-Switch-<version>.zip` to the root of the SD card,
   then start *Mobilepad* from ovl-sysmodules in the Tesla menu (it does not start at boot until
   you enable that there).
2. Connect the Switch to the same Wi‑Fi as the phone. In the app tap *Search* and pick
   *Nintendo Switch* (or type `<Switch IP>:47800`; the IP is in *System Settings → Internet*).
3. A black and blue Pro Controller appears; up to four phones can connect. The buttons follow the
   Nintendo layout, by position (the bottom button is B).

#### Motion

Tap **⟲** on the controller screen: the virtual controller gets a motion sensor like a Joy-Con, fed by
the phone's accelerometer and gyroscope, so games read shakes and rotation natively (tilt steering in
Mario Kart 8 Deluxe, cap throws in Super Mario Odyssey). **⎈** is a different thing: it turns tilting the
phone into left-stick input, for games without motion controls; the two exclude each other. While the
sensor is on, two buttons pick the axis convention per game: 🏎 for Mario Kart (tilt steering) and
🎩 for Super Mario Odyssey (Cappy throws). 📳 turns the phone's vibration for the game's rumble on
or off (companions and Bluetooth; the Switch does not report rumble for virtual controllers).

See [switch-sysmodule/README.md](switch-sysmodule/README.md) for sleep handling, memory use and logs.
It only runs on consoles with custom firmware: on a stock Switch use the Bluetooth route below,
which needs a phone that can change its Bluetooth device class (most cannot without root).

### Bluetooth (no software on the host)

1. In the app open *Bluetooth*, turn on *Phone's Bluetooth*, pick the kind of controller
   (*Universal* works everywhere) and tap *Pair a device*.
2. On the PC, Mac, phone or TV add a Bluetooth device and pick the phone.
3. Next time the phone reconnects by itself when the app starts.

On Android and Google TV the gamepad and keyboard work out of the box. On macOS the gamepad is
seen by SDL and Steam games; Apple's GameController framework (App Store games) only accepts
Xbox, PlayStation and Switch controllers, and macOS has no virtual Xbox driver for a companion.

While the phone is connected (cable, Wi‑Fi or Bluetooth) the app shows a notification with a
**Disconnect** button. Closing the app disconnects at once; leaving it open in the background
or locking the screen disconnects after the time chosen in *Settings → Leaving the app* (5 minutes at
first). If the phone was paired before with
another gamepad app, remove it from the PC and pair again: hosts cache the HID descriptor at pairing.

### Switch over Bluetooth

A Switch with system 12 or later only takes devices whose Bluetooth class says "gamepad". Up to
Android 13 the app changes it through [Shizuku](https://shizuku.rikka.app/) (start it, then tap
*Grant* in *Settings → Shizuku*). Android 14 removed that call: there, use the Wi‑Fi sysmodule.

### Xbox and PlayStation controllers

Over Bluetooth LE the phone can be an Xbox Wireless Controller or a DualSense for a PC, phone or TV.
The consoles themselves do not take it: the Xbox has no Bluetooth for controllers, and the PlayStation
asks for a proof only Sony's controllers can give. Play them through Remote Play on a PC.

## Security

The link between the phone and the companion has no password and no encryption: use it on a network you
trust, not on a café's Wi‑Fi. What the companion does about it:

- It answers only the local network (private addresses, VPNs such as Tailscale, and addresses of the
  computer's own network), even when the computer has a public address.
- **PC keys from macros** can do anything a keyboard can, so a phone that arrives over Wi‑Fi for the first
  time needs a yes at the computer: the *Allow keyboard* button that appears in the window. A phone that
  was once connected by cable is already allowed, and the controller itself never asks.
  `--keyboard usb` refuses keys over the network, `--keyboard all` accepts them from anyone.
- A phone can only start the programs listed in `launchers.json`, and any phone on the network can: list
  only what you would let a guest open.

Found a security problem? Open an issue without the details and ask for a private way to send them.

## Mobilepad Lab

<p align="center">
  <img src="docs/images/lab.png" width="720" alt="Mobilepad Lab on Linux: is the link good to play with, how late a press is and where the time goes">
</p>

Measures the controller end to end: latency per stage, several buttons at once, analog axes,
throughput, reliability and reconnection, over USB, Wi‑Fi or Bluetooth. The phone stays on the USB
cable (ADB) for clock sync and triggering whatever link is tested.

- In the companion click **Lab**. It says what is missing until the phone is ready; then **Full test** (about
  3 minutes) runs every test on the chosen link and answers whether it is good to play with. *Details* has the
  charts and every number, *History* the evolution per version and the comparison of two runs.
- Results are kept per app version under `%LOCALAPPDATA%\Mobilepad\lab\runs\`
  (Linux: `~/.local/share/Mobilepad/lab/runs/`).
- Scripted runs on Linux: `mobilepad-companion --battery usb|wifi|bt [test[:count] …]`; on Windows: `MobilepadCompanion.exe --lab <test> <link> [count]`, with `<test>` one of
  `latency`, `multi`, `analog`, `throughput`, `reliability`, `reconnect` and `<link>` one of
  `usb`, `wifi`, `bt`.
- Spec and results: [labs/README.md](labs/README.md), [labs/SPEC.md](labs/SPEC.md),
  [labs/AUDITORIA.md](labs/AUDITORIA.md).

### Measured results

From the moment the app commands a press to the moment a game can read it. Phone→PC times depend on
clock sync (±0.2 ms on Linux, ±5 ms on Windows); times inside one device are measured directly.

**Linux** – Galaxy S25 → laptop, app and companion 0.4.0, 26 December 2026:

| Link | Presses | Median | P90 | P95 | P99 | Worst | Lost |
|---|---|---|---|---|---|---|---|
| **USB, no debugging** (accessory mode) | 250 | **2.4 ms** | 4.1 ms | 5.9 ms | 16.0 ms | 27.8 ms | 0 |
| **USB through adb** (debugging on) | 350 | **2.7 ms** | 5.0 ms | 8.7 ms | 16.4 ms | 23.4 ms | 0 |
| **Wi‑Fi**, 5 GHz network shared with other devices | 250 | **5.7 ms** | 16.4 ms | 19.1 ms | 22.9 ms | 31.1 ms | 0 |

**Linux, the Lab's full test** – Galaxy S25 → laptop, app 0.4.1, 30 December 2026. Times are from the
*Latency* test (80 presses); *presses seen* adds the very short ones of *Taps*:

| Link | Median | P95 | P99 | Presses seen | Tests passed |
|---|---|---|---|---|---|
| **USB** (debugging on) | **0.8 ms** | 1.8 ms | 5.3 ms | 200 of 200 | 9 of 9 |
| **Wi‑Fi**, 5 GHz, phone and PC both on Wi‑Fi | **4.5 ms** | 20.9 ms | 32.2 ms | 200 of 200 | 3 of 9 |
| **Bluetooth** (universal gamepad) | **6.7 ms** | 34.9 ms | 44.8 ms | 200 of 200 | 1 of 8 |

What failed over Wi‑Fi and Bluetooth is mostly the slowest 5% of the commands, not lost presses: the network
stalled for about 30 ms and then delivered everything at once. For a fast game, use the cable.

The Bluetooth row was measured while an earbud auto-switching program on the PC kept scanning for Bluetooth devices. With
it paused, a *Latency* run on the same day had a median of 7.3 ms and a P95 of 12.5 ms: close such programs to play.

**Windows** – Galaxy S25 → laptop, first version, November 2026, 2,000 presses per link:

| Link | Median | P90 | P95 | P99 | Worst | Lost |
|---|---|---|---|---|---|---|
| **USB through adb** | **5.6 ms** | 11.2 ms | 17.7 ms | 51 ms | 209 ms | 0 |
| **Bluetooth** (universal gamepad) | **9.0 ms** | 19.5 ms | 22.0 ms | 27.5 ms | 85 ms | 0 |

Where the time goes (medians):

| Stage | Linux, USB no debugging | Windows, USB adb | Windows, Bluetooth |
|---|---|---|---|
| Inside the phone (command → handed to the link) | 1.4 ms | 1.3 ms | 1.9 ms |
| Link → PC | 0.9 ms | 4.1 ms | 6.3 ms (radio → game) |
| Companion → virtual pad → game | 0.02 ms | 0.19 ms | — |

- **Very short taps** (a few ms, shorter than a finger makes): 0.4.0 lost 1 of 240 on the cable, dropped
  inside the app when it was busy. Fixed in 0.4.1: 400 of 400 arrived.
- **Four phones at once** (simulated, on two Linux computers): 500 presses each, all delivered in
  order and only to the right player. From the companion to the game: median 0.15–0.34 ms, worst 1.9 ms.
  Run it with `tools/teste-celulares.py <companion>`.
- **Wi‑Fi depends on the network**: with the stick moving all the time (four runs, about 195 updates per
  second), the median was 4.1–4.4 ms in every run, and P95 was 8.5–14.4 ms in three. In the other one the network
  stalled for 3 s: P95 96 ms and 4% of the updates lost. For a race or a fighting game, use the cable.
- **Bluetooth**: about 60% of presses arrive in 2–8 ms; the rest wait for the next radio window
  when the link has been idle (Bluetooth power saving), up to ~25 ms. Turning the phone's Wi‑Fi off
  made no difference.
- **Bluetooth with a moving stick**: the radio delivers about 100 reports per second. Sending every
  touch update (~250/s) used to queue them, and while steering the delay grew to 200–290 ms (P95–P99).
  The app now sends the newest state at most every 12 ms: P95 ~35 ms, P99 ~55–65 ms in the same test,
  and a press after a quiet moment still leaves at once.
- For reference, one frame at 60 fps is 16.7 ms.

## Compatibility with Remote Gamepad

Over Wi‑Fi the app also works with the PC app of *Remote Gamepad* by SmartFusionLabs: scan its QR
code. PC keys from macros are only delivered by the Mobilepad Companion or over Bluetooth.
Mobilepad is an independent project, not affiliated with SmartFusionLabs; compatibility comes from
an independent analysis of the network protocol, documented in [docs/PROTOCOL.md](docs/PROTOCOL.md).

## Building from source

| Part | Requirements | Command |
|---|---|---|
| Android app | JDK 17+, Android SDK (platform 36) | `cd android && ./gradlew assembleRelease` |
| Unit tests | same | `cd android && ./gradlew testDebugUnitTest` |
| README pictures | same, ImageMagick | `tools/imagens-readme.sh` |
| Windows companion | .NET 8 SDK | `cd pc-companion/Windows && dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o ../publish/win-x64` |
| Linux companion | .NET 8 SDK | `cd pc-companion/Linux && dotnet publish -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o ../publish/linux-x64` |
| iOS app | macOS, Xcode 15+, XcodeGen | `cd ios && xcodegen generate` (see [ios/README.md](ios/README.md)) |
| Switch sysmodule | [devkitPro](https://devkitpro.org/wiki/Getting_Started) `switch-dev` | `cd switch-sysmodule && make dist` |

Release APKs are signed with the key described in `android/keystore.properties`
(`storeFile`, `storePassword`, `keyAlias`, `keyPassword`); without it the debug key is used.
See [CONTRIBUTING.md](CONTRIBUTING.md) for details.

## Project layout

```
android/          Android app (Kotlin, Jetpack Compose)
pc-companion/     PC companion (C#, .NET 8)
  Core/           shared protocol, sessions, discovery, ADB
  Windows/        WinForms app, ViGEmBus pad, SendInput keyboard, Lab screen
  Linux/          Avalonia window and terminal, uinput pad and keyboard, Lab
switch-sysmodule/ Atmosphère sysmodule (C, libnx): virtual Pro Controller over Wi‑Fi
ios/              iPhone/iPad app (SwiftUI), Wi‑Fi only
labs/             Mobilepad Lab: spec, audit and results
docs/             Protocol specification, images, launch video, Dolphin profiles
video-lancamento/ Launch video source (Remotion) and its synthesised soundtrack
tools/            Helper scripts
```

## Credits

- [ViGEmBus / ViGEm.Client](https://github.com/nefarius/ViGEmBus) (MIT/BSD‑3) – virtual Xbox controller.
- [Shizuku](https://github.com/RikkaApps/Shizuku-API) (Apache‑2.0) and
  [HiddenApiBypass](https://github.com/LSPosed/AndroidHiddenApiBypass) (Apache‑2.0) – Bluetooth calls for the Switch.
- [ZXing Android Embedded](https://github.com/journeyapps/zxing-android-embedded) (Apache‑2.0) – QR scanner.
- [QRCoder](https://github.com/codebude/QRCoder) (MIT) – QR code in the companion.
- [libnx](https://github.com/switchbrew/libnx) (ISC) – Switch sysmodule; the HDLS virtual controller
  approach is the one used by [sys-botbase](https://github.com/olliz0r/sys-botbase) and
  [MissionControl](https://github.com/ndeadly/MissionControl).

Mobilepad was developed by pedropasinn with the help of AI tools, including Anthropic's Claude.

## License

[MIT](LICENSE) for the code. The license does not cover the Mobilepad name and logo.
Nintendo Switch and Joy-Con are trademarks of Nintendo; Xbox is a trademark of Microsoft;
other names belong to their owners. Mobilepad is not affiliated with or endorsed by them.
