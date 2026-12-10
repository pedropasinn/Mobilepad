# Mobilepad for Nintendo Switch (Atmosphère)

A background sysmodule that accepts Mobilepad phones over Wi‑Fi and gives each one a virtual
**Pro Controller** through `hiddbg` HDLS, the interface Atmosphère tools such as sys-botbase use.
Up to four phones at once. It needs custom firmware (Atmosphère): stock consoles cannot load it.

## Install

Copy `atmosphere/contents/0100000000004D50/` (from the release zip or `dist/`) to the SD card, then
start *Mobilepad* from [ovl-sysmodules](https://github.com/WerWolv/ovl-sysmodules) (Tesla menu).
The package does not start at boot: once it works on your console, ovl-sysmodules can turn that on
(it creates `flags/boot2.flag`). If the console ever misbehaves, a normal restart stops it.

Then in the app tap *Cerca* and pick *Nintendo Switch*, or type `<Switch IP>:47800`.

## What it does

- TCP and UDP 47800: the Mobilepad / Remote Gamepad protocol ([docs/PROTOCOL.md](../docs/PROTOCOL.md)), host code 4.
- UDP 47801: answers `MBP-DISCOVER` with `MBP-HERE 47800 Nintendo Switch`.
- Buttons by position (Xbox A, the bottom button, is Switch B), Guide → Home, analog triggers past
  half press ZL/ZR. Keyboard messages from macros are ignored.
- Motion (HOS 12.0.0+): with the motion sensor on in the app (⟲ on the controller screen), the phone's
  accelerometer and gyroscope drive the controller's six-axis sensor like a Joy-Con's: tilt steering in
  Mario Kart 8 Deluxe, cap throws in Super Mario Odyssey. Off in the app, the controller rests flat and
  still. The controller is created through `ApplyHdlsStateList`, the only way HID gives a virtual
  controller a sensor games read (see [docs/PROTOCOL.md](../docs/PROTOCOL.md)); a controller left behind
  when the module is stopped from ovl-sysmodules is removed at the next start, or by a reboot.
- `tools/motion-test`: homebrew app that shows what games read from every controller's motion sensor.
- A phone silent for 10 s is disconnected and its controller removed. After sleep mode the sockets
  are reopened.
- Sleep and shutdown: registered with PSC (module id 0x4750, depending on fs only, like sys-con).
  Before the console sleeps it removes the controllers and stops writing
  the log, with no socket calls (the network may already be asleep); the sockets are closed
  and reopened after wake-up, and phones reconnect. Without PSC handling spsm timed out (omm fatal
  2165-0001); with extra hid and socket dependencies the console froze going to sleep.
- Memory: about 500 KiB in total (256 KiB heap, small socket buffers). The System pool shared by all
  sysmodules has only a few MiB free, and overrunning it crashes the console.

## Diagnostics

Events (sockets, connections, controller creation and the `hiddbg` result codes) are written to
`sdmc:/config/Mobilepad/log.txt`. The same lines can be read over Wi‑Fi: send `MBP-STATUS` to
UDP 47801 of the console, for example

```sh
python3 -c "import socket;s=socket.socket(2,2);s.settimeout(2);s.sendto(b'MBP-STATUS',('192.168.1.x',47801));print(s.recv(2048).decode())"
```

## Build

Install [devkitPro](https://devkitpro.org/wiki/Getting_Started) with `switch-dev`, then:

```sh
make dist   # → dist/atmosphere/contents/0100000000004D50/{exefs.nsp, flags/boot2.flag, toolbox.json}
```

devkitPro's makefiles do not support spaces in the path, so build from a folder without spaces.
CI builds it in the `devkitpro/devkita64` container.
