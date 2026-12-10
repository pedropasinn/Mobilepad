# Mobilepad for iOS

SwiftUI version of the controller for iPhone and iPad (iOS 16+): connects over Wi‑Fi to the
Mobilepad Companion (Windows, Linux) or to the Switch sysmodule, with the same protocol as the
Android app.

- Touch controls with Xbox labels, or Nintendo labels when connected to a Switch.
- Physical controllers (Xbox, PlayStation, Switch Pro, MFi, Backbone, GameSir…) through Apple's
  GameController framework, merged with the touch controls.
- *Search the network* finds companions and the Switch on the local network; scanning the companion QR
  code with the Camera app opens Mobilepad and connects.
- Rumble becomes haptic taps on the phone.
- Dark theme, or OLED black (pure black) under *Appearance* on the connection screen.
- *How to set up*: shown on first launch and kept on the connection screen; it explains the companion.
- English, Portuguese (Brazil), Italian, Chinese (simplified and traditional) and Japanese, picked from the system language
  (English otherwise).

Not available on iOS: Bluetooth HID mode (iOS apps cannot act as a Bluetooth gamepad), panel off,
USB, macros.

## Install (sideload)

Releases include an **unsigned** `Mobilepad-<version>.ipa`. Install it with
[SideStore](https://sidestore.io) or [AltStore](https://altstore.io), which sign it with your Apple ID;
with a free account the app has to be refreshed every 7 days.

The first time you tap *Search the network* or *Connect*, allow **Local Network** access.

## Build

On a Mac with Xcode 15 or later:

```sh
brew install xcodegen
cd ios && xcodegen generate
open Mobilepad.xcodeproj    # pick your team under Signing to run it on a device
```

Unsigned IPA, as CI does it:

```sh
xcodebuild -project Mobilepad.xcodeproj -scheme Mobilepad -configuration Release \
  -sdk iphoneos -derivedDataPath build CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO build
mkdir -p Payload && cp -R build/Build/Products/Release-iphoneos/Mobilepad.app Payload/
zip -qr Mobilepad.ipa Payload
```

## Tests

`MobilepadUITests` drives the app in the simulator against `tests/mock_companion.py`, a small host
that speaks the phone protocol and writes every controller state it receives: first-run guide,
connection, buttons, trigger and stick reaching the host, disconnect, and the message for a refused
connection. CI runs it on every push (job `ios-test`) and keeps the screenshots as an artifact.

```sh
python3 tests/mock_companion.py --log /tmp/mock.jsonl &
xcodebuild test -project Mobilepad.xcodeproj -scheme Mobilepad \
  -destination 'platform=iOS Simulator,name=iPhone 16' CODE_SIGNING_ALLOWED=NO
python3 tests/mock_companion.py --check /tmp/mock.jsonl
```

What the simulator cannot show, and needs a real iPhone: the Local Network permission prompt,
searching the network, the QR code opened from the Camera, haptics, physical controllers and
latency over real Wi‑Fi.
