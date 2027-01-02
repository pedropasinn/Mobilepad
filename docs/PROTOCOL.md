# Mobilepad wire protocol

The protocol between the phone and the PC. The base messages are compatible with the Remote Gamepad
PC app (phone protocol 1.9, PC protocol 1.22); Mobilepad adds a negotiated extension.

All integers are **little‑endian**, except the 64‑bit device id in the hello message (big‑endian).

## Transports

| Mode | Control channel | Controller state |
|---|---|---|
| Wi‑Fi | TCP, phone connects to the PC | UDP, phone → PC port announced in the hello reply |
| USB | TCP to `127.0.0.1:47800` on the phone, forwarded to the PC with `adb reverse` | TCP (same connection) |

The Mobilepad Companion listens on TCP port **47800** (or a random port if busy). Controller
states over Wi‑Fi arrive on UDP **47802–47805**, one port per connected phone (a random port only
if all four are taken), so a firewall can open a fixed range. UDP **47801** is discovery.
Connections and discovery from outside the local network are refused, a connection that sends no hello
within 5 s is closed, and only messages 1 and 17 are read from UDP: everything else must come over TCP.

### QR code

- Mobilepad Companion: `mobilepad://connect?c=<host1>_<host2>_..._<port>`
- Remote Gamepad PC app: `https://c.remotegamepad.com?c=<host>_<port>`

Hosts are tried in order.

## Framing

Phone → PC (7‑byte header):

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | total length, header included |
| 2 | u8 | major version (1) |
| 3 | u8 | minor version (9) |
| 4 | u16 | sequence number (mod 65535) |
| 6 | u8 | message type |
| 7 | … | payload |

PC → phone (5‑byte header, no sequence):

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | total length, header included |
| 2 | u8 | major version (1) |
| 3 | u8 | minor version (22) |
| 4 | u8 | message type |
| 5 | … | payload |

## Messages

### 0 – Hello

Phone → PC, first message on the TCP connection:

| Type | Field |
|---|---|
| u64 (big‑endian) | random device id, stable across launches |
| `"MBP"` + u8 | *optional* Mobilepad extension marker and version (1) |

PC → phone reply:

| Type | Field |
|---|---|
| u16 | UDP port for controller states (0 = send states over TCP) |
| u8 | host: 1 Windows, 2 Linux, 3 macOS, 4 Nintendo Switch (Mobilepad sysmodule) |
| `"MBP"` + u8 | *optional*, present only when the phone sent the marker |

The PC may send feedback messages before the reply; the phone skips them until it receives type 0.

### 1 – Controller state

Phone → PC, over UDP (Wi‑Fi) or TCP (USB). Sent on every change and repeated every 200 ms as a keep‑alive.
The header sequence orders states sent over UDP (see 35–37 below).

| Type | Field |
|---|---|
| u16 | buttons (bits below) |
| i16 | left stick X |
| i16 | left stick Y (up is positive) |
| i16 | right stick X |
| i16 | right stick Y (up is positive) |
| u8 | left trigger 0–255 |
| u8 | right trigger 0–255 |

Button bits match `XINPUT_GAMEPAD_*`:

| Bit | Button | Bit | Button |
|---|---|---|---|
| 0x0001 | D‑pad up | 0x0100 | LB |
| 0x0002 | D‑pad down | 0x0200 | RB |
| 0x0004 | D‑pad left | 0x0400 | Guide |
| 0x0008 | D‑pad right | 0x1000 | A |
| 0x0010 | Start | 0x2000 | B |
| 0x0020 | Back | 0x4000 | X |
| 0x0040 | Left stick click | 0x8000 | Y |
| 0x0080 | Right stick click | | |

### 2 – Feedback

PC → phone, over TCP:

| Type | Field |
|---|---|
| u8 | large motor 0–255 |
| u8 | small motor 0–255 |
| u8 | player LED index (0–3; 255 = the host has no player numbers, e.g. Linux) |

### 16 – Keyboard (Mobilepad extension)

Phone → PC over TCP, only when both sides sent the `"MBP"` marker. It carries the full current state,
like a USB HID keyboard report:

| Type | Field |
|---|---|
| u8 | HID modifier bits (LCtrl, LShift, LAlt, LGui, RCtrl, RShift, RAlt, RGui) |
| u8 | count *n* (≤ 6) |
| n × u8 | HID keyboard usages of the keys held down |

The companion presses and releases keys according to the difference with the previous report
(`SendInput` scan codes on Windows, a uinput keyboard on Linux). The Switch sysmodule ignores it.
The companion applies it for phones on the cable and for the device ids allowed on that computer
(`keyboard-phones.json`); for any other it drops the report and asks the person at the computer. Nothing
about it goes back to the phone.

### 17 – Motion (Mobilepad extension)

Phone → host over **UDP**, only to hosts that answered the hello with the `"MBP"` marker and only while
the motion sensor is on in the app (⟲ on the controller screen), at up to ~200 Hz (one packet per
gyroscope sample, at least 4.5 ms apart). Not sent over USB. 16‑byte payload:

| Type | Field |
|---|---|
| u32 | sensor timestamp in µs (phone clock, wraps) |
| i16 ×3 | acceleration x, y, z in mg (1/1000 g) |
| i16 ×3 | angular velocity x, y, z in 0.1 °/s |

Axes are the **controller frame**: the phone held in landscape like a gamepad, x towards the right edge,
y towards the top edge (shoulder buttons), z out of the screen towards the player — Android's sensor axes
rotated to the current screen orientation. Acceleration is proper acceleration as Android reports it
(lying flat face up: z = +1000). Rotations are counter‑clockwise positive around each axis (right‑hand
rule): +x tilts the top edge towards the player, +y moves the right edge away, +z turns the phone like a
steering wheel to the left.

The Linux Companion displays these values from older phones. Xbox 360 pads have no gyro.

### 39 – Live sensor preview

Linux advertises this feature by appending `4d 50 01` to its MBP hello reply.
A supporting app sends type 39 instead of type 17 to this host, over TCP on both links.
The display samples active modes every 40 ms and idle status every 250 ms. Values expire
after 750 ms without a packet. The preview never drives the virtual pad.

| Offset | Field |
|---|---|
| 0 | Enabled bits 1 steering, 2 shake, 4 IMU, 8 DSU, 32 pitch |
| 1 | Fresh bits 1 steering, 2 shake, 4 IMU (250 ms), 16 shake triggered within 400 ms |
| 2, 4 | i16 X and Y after steering calibration, before merging touch input |
| 6 | i16 linear acceleration magnitude in mg |
| 8 | 16 bytes in type 17 format, before game-specific scaling or axis inversion |

### 23 – Motion recentre (Mobilepad extension, Switch sysmodule)

Phone → console over TCP, no payload, sent by ◎ while the motion sensor is on. The controller's angle is
integrated from the position the phone had when the controller was created and games read it as the
controller's orientation; this message resets it, so the current position becomes neutral.

### 30–34 – Programs on the PC and layout (Mobilepad extension, companion)

Over the control channel (TCP), only between the Mobilepad app and the Mobilepad companion.

| Type | Direction | Payload |
| --- | --- | --- |
| 30 | phone → PC | empty: asks for the programs the PC offers to start |
| 31 | PC → phone | UTF‑8 JSON array of `{ "id", "name", "layout"? }` |
| 32 | phone → PC | UTF‑8 `id` of the entry to start |
| 33 | PC → phone | u8 `1` started / `0` failed, then the UTF‑8 `id` |
| 34 | PC → phone | UTF‑8 name of a controller layout to switch to (`NINTENDO_3DS`, `MARIO_KART`, `MARIO_KART_8`…) |

The phone only names an `id`; the command behind it comes from `launchers.json` on the PC and is
never sent or received. `layout` is the layout that suits the entry: the app switches to it when it
starts the entry. Type 34 is sent when a script on the PC writes a layout name into the
`layout-request` file next to `launchers.json` (a game launcher choosing the layout for what it
opens); a phone that connects within a minute of the write gets it too.

### 38 – Host name (Mobilepad extension, companion)

PC → phone, once after the handshake and only to a phone that sent the `"MBP"` marker: the computer's
name in UTF-8, which the app shows in place of the address. Phones that do not know it ignore it.

### 35–37 – Link health (Mobilepad extension, companion)

Over the control channel (TCP), only when both sides sent the `"MBP"` marker. Phones and hosts that do
not know them ignore them; a host that never sends 35 keeps the old behaviour on the phone.

| Type | Direction | Payload |
| --- | --- | --- |
| 35 heartbeat | PC → phone, every 500 ms | u32 PC time in ms (wraps), u16 last round trip in 0.1 ms (`0xFFFF` unknown), u8 flags (bit 0: no state for 1.2 s, the pad was set to neutral) |
| 36 heartbeat echo | phone → PC | the u32 of the heartbeat it answers |
| 37 goodbye | phone → PC | empty: the user disconnected on purpose |

Rules (state contract for the UI: [ESTADO-CONEXAO.md](ESTADO-CONEXAO.md)):

- **Phone**: after the first heartbeat, 2 s without one means the host is gone (a PC that vanished
  without closing TCP); the phone drops the link and reconnects. A new or re‑established link starts
  with the phone's *current* state, so a held button is pressed again at once.
- **PC, stalled link**: with no state from a Mobilepad phone for 1.2 s (six missed keep‑alives) the pad
  is set to neutral and macro keys are released; the next state resumes. With no message at all for
  10 s the session is closed.
- **PC, order**: a state that arrives over UDP with a sequence 1–1024 behind the last one applied
  (modulo 65535) is dropped: reordered or repeated datagrams cannot undo a newer press or release.
- **PC, reconnection**: when a session ends without a goodbye, its pad stays plugged in, neutral, for
  60 s by default (`--reconnect-hold <seconds>`, eight pads at most); a phone with the same device id that connects in that
  time gets the same pad (same player slot, the game does not see the controller leave) and its player
  LED again. A hello with the device id of a session that is still open closes that older (half‑open)
  session first.
- **PC, player slots** (Linux): each device id keeps a fixed slot across reconnects and restarts
  (`~/.config/mobilepad/slots.json`). The pad of slot 1 is named `Microsoft X-Box 360 pad` as always; the
  others are `Microsoft X-Box 360 pad 2`, `… 3`, so emulators that order identical pads by arrival
  (Dolphin's `evdev/0`, `evdev/1`) can map each phone by name instead.

## LAN discovery

The phone sends the ASCII datagram `MBP-DISCOVER` to UDP port **47801**, both to the subnet broadcast
addresses and to every host of the local /22–/30 IPv4 subnets (many phones do not route broadcasts to
Wi‑Fi). Companions and the Switch sysmodule answer to the sender:

```
MBP-HERE <tcp port> <name>
```

for example `MBP-HERE 47800 DESKTOP-1234` or `MBP-HERE 47800 Nintendo Switch`. At the same time the
phone tries a bare TCP connection to port 47800 on every subnet host, for networks that drop UDP; hosts
found only this way are listed by address. That probe sends no hello, so no controller is created.

## Nintendo Switch sysmodule

The sysmodule (`switch-sysmodule/`, program id `0100000000004D50`) speaks the same protocol on TCP and
UDP 47800 and answers with host code 4. Each phone that completes the hello gets a virtual Pro
Controller (hiddbg HDLS); states are accepted over UDP only from the address of a greeted TCP client.
Xbox buttons map by position (A → B, B → A, X → Y, Y → X, Guide → Home), triggers above 128 press
ZL/ZR. A phone silent for 10 s is dropped.

### Motion on the Switch

On HOS 12.0.0+ the virtual Pro Controller gets a motion sensor that games read natively (verified on
HOS 21.1.0 with Mario Kart 8 Deluxe and Super Mario Odyssey). HID only gives a virtual controller a
sensor when `HasVirtualSixAxisSensorAcceleration | HasVirtualSixAxisSensorAngle` are already in its state
**when it is created**, and only `ApplyHdlsStateList` creates a device that way: one made with
`AttachHdlsVirtualDevice` keeps the values written later, but games read zeros. The sysmodule therefore
dumps the HDLS state list, appends its device with a handle of its own (prefix `0x4F4750…`, unique per
device) and applies it. Devices created like this outlive the process, so every start removes the ones
with that prefix left by an earlier run (stopping the module from ovl-sysmodules).

| HDLS field | From the type‑17 sample |
|---|---|
| `six_axis_sensor_acceleration` (g) | (x, y, −z) / 1000 |
| `six_axis_sensor_angle` (revolutions, 1.0 = 360°) | integral of (x, y, −z) × 0.1 °/s ÷ 360 over the sample timestamps |

The axes are the phone's (x right, y top edge, z out of the screen) with z negated for both vectors.
The app's axis preset changes what it sends, per game: 🏎 (kart, default) sends the axes as they are,
🎩 (Cappy) flips x and y of the acceleration only, so gravity reaches the controller in the console
sensor's convention.
This is the mapping tested in games (Mario Kart 8 Deluxe tilt steering, Super Mario Odyssey throws).
The console's own sensor reads x and y of the acceleration with the opposite sign (flat 0, 0, −1;
upright 0, −1, 0; right side down +1, 0, 0), but negating them, alone or together with the gyro, made
Mario Kart's steering drift. The angle follows `HidSixAxisSensorState.angle`: rotation integrated per axis. With no sample for 0.5 s the acceleration returns to the resting (0, 0, −1) and the
angle stays where it is. Late UDP packets (older timestamp) are dropped; gaps are not extrapolated beyond
0.1 s.

## DSU server (emulators)

With "Server DSU per emulatori" on, the app listens on UDP **26760** and speaks the cemuhook DSU
protocol, version 1001, as one controller in slot 0 (model "full gyro", Bluetooth, battery full). In the
emulator set the DSU/cemuhook server to the phone's address and port 26760. Clients must repeat their
pad‑data request: after 5 s without one they stop receiving. The server runs only while the option is on
and the app is in the foreground.

Every packet: `"DSUS"`, u16 version 1001, u16 length after the 16‑byte header, u32 CRC32 (zlib) of the
whole packet with this field zeroed, u32 server id, u32 message type, data. Requests (`"DSUC"`) are
checked the same way. Supported: 0x100000 version, 0x100001 port info, 0x100002 pad data (100 bytes).

Pad data carries buttons (by position, as on the Switch: Xbox A → B, B → A, X → Y, Y → X), sticks
(0–255, up positive), triggers, and motion converted from the controller frame:

| DSU field | Value |
|---|---|
| accel X, Y, Z (g) | x, −z, −y (lying flat face up: Y = −1) |
| gyro pitch, yaw, roll (°/s) | x, z, y |
| timestamp | sensor time in µs |

## Bluetooth HID

Without a companion the phone registers as a Bluetooth HID device (Android `BluetoothHidDevice`) with a
composite descriptor:

- **Report 1 – gamepad** (13 bytes): 16 buttons, hat switch (0 = up, clockwise, 8 = released) + 4 bits
  padding, X/Y/Z/Rz as signed 16‑bit (Y axes grow downwards), Brake/Accelerator 0–255 as triggers.
  Buttons use the slots Android and Linux expect from generic gamepads, so they map correctly without
  a per-device layout: 1 A, 2 B, 4 X, 5 Y, 7 LB, 8 RB, 9 L2, 10 R2 (digital, trigger > 128),
  11 Back, 12 Start, 13 Guide, 14 L3, 15 R3.
- **Report 2 – keyboard** (8 bytes): modifiers, reserved byte, six key usages (0x00–0xE7).

Hosts cache the descriptor at pairing time: after changing it the phone must be paired again.

The Switch Pro Controller profile fills the three IMU samples of report 0x30 (bytes 13–48 after the
report id) with the latest motion sample while gyro passthrough is on, otherwise they stay at zero. Pro
Controller sensor axes: x towards the top edge, y towards the left, z out of the face; raw values invert
the factory calibration the profile serves from SPI 0x6020 (accel ±4 g span over sensitivity − origin,
gyro 936 °/s over sensitivity − origin).
