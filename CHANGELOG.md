# Changelog

## v0.3.9 — 2026-12-24

Windows **0.3.9**, Android **0.2.5**.

- Windows now uses Windows Forms. The self-contained x64 ZIP shrank from 97.4 MB to 58.3 MB compared with v0.3.7.
- To reduce idle memory use, Windows creates the guide, logs and settings pages on first use. Audio meter and timer updates pause when the connection page is hidden or the window is minimized.
- Bluetooth, Wi-Fi, audio routing, RNNoise, gain, mute, pairing and light, dark and system themes remain available.
- This release reuses the Android 0.2.5 APK currently attached to v0.3.7. The source now includes its audio capture recovery and notification permission handling changes.
- LinkMic's original application code and documentation now use the [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE). The reused APK retains its embedded MIT license. Earlier releases, third-party components and the experimental driver retain their existing licenses.

## v0.3.7 — 2026-12-02

Windows **0.3.7**, Android **0.2.5**.

- Windows keeps listening after a phone disconnects or times out during Wi-Fi pairing. The local IPv4 list refreshes when switching to Wi-Fi or starting reception.
- Android reports a failed pairing reset and lets you retry. Audio capture reuses its sample buffer and encodes directly into the packet.
- Windows logs playout buffer drops, underruns, and output drops at the end of a session.
- Release verification requires a SHA-256 checksum for both the Windows ZIP and Android APK.

## v0.3.6 — 2026-11-26

Windows **0.3.6**, Android **0.2.4**.

- Streamlined the project and driver documentation. The Windows ZIP includes the revised notices.

## v0.3.5 — 2026-11-26

Windows **0.3.5**, Android **0.2.4**.

- Windows now uses WinUI 3 with Mica, native navigation, and the Windows system title bar. The title bar follows the selected light, dark, or system theme.
- Start and Disconnect remain accessible while navigating or scrolling. The Windows checks cover native window controls and closing during reception.
- The Windows x64 ZIP includes the Windows App SDK runtime. Extract all files and run `LinkMic.exe`. This release reuses the Android 0.2.4 APK.

## v0.3.4 — 2026-11-06

Windows **0.3.4**, Android **0.2.4**.

- Disconnecting an established session from either app now shows **Disconnected** on the other app. Both updated apps exchange an explicit disconnect signal.
- Unexpected link loss, receive timeouts, and truncated audio remain distinguishable from an intentional disconnect. Pairing and the audio frame format are unchanged.
- The Android APK retains its signing certificate so it can update existing installations without clearing paired computers.

## v0.3.3 — 2026-10-19

First regular GitHub Release, promoted from the verified public preview. Windows **0.3.3**, Android **0.2.3**. Original application code is MIT-licensed; third-party licenses remain unchanged.

- Bluetooth RFCOMM and Wi-Fi microphone streaming from Android to Windows.
- Fluent 2 desktop UI, system light/dark themes, gain, mute and optional RNNoise background noise reduction.
- Material 3 Android UI, per-second connection duration, named remembered computers and selective forgetting.
- Chinese UI when Chinese is the phone's first system language; English for other first languages, including recording notifications.
- Fix vertical alignment of Android Bluetooth/Wi-Fi buttons.
- Fix Windows close-event reentrancy when cancellation completes synchronously. The regression exercises actual close-during-session ten times.

Validation: 27 Android tests, Lint, signature continuity, Java/.NET audio and pairing loopback, Windows audio-processing/theme/trust-store checks and 17 session/disconnect cases. Release attachments and license notices were verified. These checks do not replace a physical Bluetooth/audio endurance test of this build.

The promotion retains the existing release files, download URLs and Android development certificate. Android's APK remains named `LinkMic-Android-0.2.3-debug.apk` so its build/signing status stays explicit.
