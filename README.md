# realness

**English** | [Русский](README.ru.md)

Standalone open-source **Android** (`uwu.realness.gitveu`) and **Windows Desktop** (`realness-desktop`) companion app for direct Bluetooth & USB HID control of **24 audio brands across 22+ protocol families** — no vendor bloatware, no accounts, no cloud services.

- **Latest release:** `v2.2 (build 26)` — `realness 2.2.apk` (Android) and `realness 2.2.exe` (Windows, ~270 KB single file)
- **Supported models:** [SUPPORTED_DEVICES.md](SUPPORTED_DEVICES.md) ([Русский](SUPPORTED_DEVICES.ru.md))
- **Technical & protocol reference:** [AGENTS.md](AGENTS.md) ([Русский](AGENTS.ru.md))

---

## Editions

| Edition | Platform | Size | UI & Stack | Notes |
|---|---|---|---|---|
| **realness** | Android 8.0+ (API 26+) | ~2.0 MB | Kotlin, Jetpack Compose, native **Material 3 Expressive** (Material You dynamic color, 5 Material You home screen widgets, interactive spline EQ + AutoEQ catalog, Logitech USB-OTG HID, Google Fast Pair BLE battery, AirPods/Beats BLE beacon + replicas, Mono Audio toggle, GitHub Releases updater) | Main Android release |
| **realness-desktop** | Windows 10 / 11 (x64) | ~270 KB | Single standalone `.exe` on built-in `.NET Framework 4.8` (zero DLLs), 1:1 Material 3 Expressive olive-dark UI, dark tray menu, zero-touch BT/USB auto-connect, **Windows Hands-Free (HFP) toggle**, **Windows Mono Audio toggle**, Logitech USB HID (G733 / G435 / Zone Vibe), GitHub Releases updater | Main Windows release |
| **realness-tiny** | Android 8.0+ (API 26+) | ~70 KB | Pure Java 8 + Android SDK (no Gradle, no AndroidX), classic compact dark UI | Legacy / paused in CI |

---

## Supported Brands (22+ Protocol Families)

Full per-model capability matrix: **[SUPPORTED_DEVICES.md](SUPPORTED_DEVICES.md)**.

- **realme Buds & DIZO** — T300, T200, T310, T500, Air 5 / 6 / 7 / 8 / Air 8 Pro, Buds Clip, Wireless (`TL + OPPOv1`)
- **OnePlus Buds** — Buds / 3 / 3V / 4, Ace, Clip, Flow, N, Pro..Pro 4, Z, Nord Buds..4 Pro (`TL + OPPOv1`)
- **OPPO Enco** — Air..Air5 Pro, Buds..Buds3 Pro+, Clip, Free..Free4, X..X4, R, W, M (`TL + OPPOv1`)
- **HUAWEI** — FreeBuds 3 / 4i / 5i / 6i / Pro..Pro 5 / SE..SE 4 / Studio / FreeClip / FreeLace (`Huawei SPP`)
- **HONOR** — Earbuds 2 / S2, HONOR CHOICE Earbuds X8 / X5 / X5 Pro / X3 / X2 / X (`Huawei SPP` & `HONOR CHOICE SPP`)
- **Nothing & CMF** — all 23 models: Ear (1)/(2)/(a)/(3)/(3a)/(stick)/(open), Headphone, CMF Buds / Neo / Pro / 2 / Clip Pro (`Nothing SPP`)
- **Samsung Galaxy Buds** — Buds, Buds+, Live, Pro, Buds2 / 2 Pro, FE, Buds3 / 3 Pro, Core, Buds4 (`Galaxy Buds SPP`)
- **Sony** — WH-1000XM3..XM6, WF-1000XM3..XM5, LinkBuds, WH-CH, ULT WEAR (`Sony MDR V1/V2 SPP`)
- **Bose** — QuietComfort 35 / 45 / QC / QC Ultra, NC 700, SoundSport (`Bose BMAP SPP`)
- **Anker Soundcore** — Liberty, Space, Life, Sport X (`Soundcore SPP`)
- **Xiaomi / Redmi / POCO** — Xiaomi Buds 3..5 Pro, Redmi Buds 4 Active / 4..6 Pro / 8 Active, POCO Buds (`Xiaomi SPP + SAFER+`)
- **Sennheiser** — MOMENTUM, ACCENTUM, CX True Wireless (`GAIA v3 SPP`)
- **Jabra** — Elite 4..10 / 75t / 85t, Evolve2 (`Jabra SPP`)
- **Google Pixel Buds** — Pro, Pro 2 (incl. Adaptive ANC, Conversation Detection, Audio Balance, Hardware Mono), A-Series, 2a (`Maestro HDLC + Pigweed RPC`)
- **JBL** — Tour, Live, Tune, Wave, Reflect, Club (`JBL BLE GATT`)
- **Logitech G & Zone Vibe** — **G733 LIGHTSPEED** (USB HID++ 2.0), **G435 LIGHTSPEED / BT** (USB FFC0 + BT HFP/BAS), and **Zone Vibe 100 / 125 / 130 / Wireless** (Logitech Centurion over both Bluetooth SPP and USB dongle `Report 0x51 + CentBridge 0x0003`)
- **Edifier, SoundPEATS, 1MORE, EarFun, Marshall, TOZO** — native SPP / BLE control (battery, ANC, EQ, game mode, wear detection)
- **Apple AirPods / Beats & Replicas** — passive BLE Proximity Pairing beacon (L/R/Case + lid state) + active control for **Airoha (AB1562/1565)**, **Huilian**, and **JieLi** chipsets

The **Model** side drawer (`☰`) lets you keep **Automatic** detection or pick any model/protocol manually.

---

## Key Features

- **Zero-Touch Auto-Connect:** Automatically connects to paired Bluetooth headsets or Logitech USB dongles on both Android and Windows as soon as they are active.
- **Windows Hands-Free (HFP/HSP) & Mono Audio Toggles (Desktop):**
  - Disable Windows Bluetooth **Hands-Free Telephony (HFP)** in one click (`BluetoothSetServiceState` with automatic UAC helper) to lock headphones into high-quality A2DP stereo in games and Discord.
  - Toggle **Windows Mono Audio** (`AccessibilityMonoMixState` + automatic `Audiosrv` refresh) or **Android Mono Audio** directly in-app.
- **Material You Home Screen Widgets (Android) & Dark Tray Menu (Windows):**
  - Android: 5 Material You widget sizes (4×2, 4×1, 2×2, 1×2, 1×1) with live previews, last known case battery + relative timestamp, and one-tap ANC switches.
  - Windows: custom dark olive tray menu with model-aware ANC controls and instant minimize-to-tray.
- **Protocol-Aware Custom EQ + AutoEQ / RNQ1 Share Codes:**
  - Brand-native presets + interactive custom EQ tailored to each protocol's native band count and dB range (3/5/6/8/10 bands).
  - Built-in **AutoEQ / Wavelet (`GraphicEQ:`)** catalog & importer plus compact **`RNQ1:`** preset share codes compatible between Android and Windows.
- **Extended Multi-Protocol Controls:** ANC + intensity levels (including Pixel Buds Pro 2 / Galaxy Buds3 Pro Adaptive ANC), Game Mode / Low Latency, Spatial Audio & Head Tracking, Conversation Detection, Touch Lock, Wind Noise Reduction, Ambient Volume, Sidetone, Battery Protection (Eco Mode), Auto Power-Off, Multipoint, Touch Gestures, and Usage Time (shown only when supported by the headset).
- **Universal Find My Earbuds:** Escalating stereo locator tone (`2950 + 3450 Hz`, `15% -> 100%` over 20s) with Left / Both / Right panning on any headset, plus native firmware ring where supported.
- **Built-in GitHub Releases Updater:** Automatic & manual update checks (Stable / Pre-release channel toggle, Skip version, direct APK/EXE download with progress) on both Android and Windows.
- **Live Protocol Console:** Full TX/RX hex and decoded event log with copy and clear actions.

> **Intentionally omitted:** vendor cloud features (MindFlow, Hearing Test, AI Translate, Fit Test, Find My Phone) and risky write operations (OTA firmware flashing, factory reset).

---

## Repository Structure

```text
Realness/
├── README.md / README.ru.md                  # Project overview
├── SUPPORTED_DEVICES.md / .ru.md             # Full supported models matrix
├── AGENTS.md / AGENTS.ru.md                  # Engineering rules & byte-level protocol docs
├── .github/workflows/
│   ├── build-release.yml                     # CI Android signed APK release build
│   └── build-windows.yml                     # CI Windows .exe release build + smoke test
├── realness/                                 # Main Android app (Kotlin, Jetpack Compose, M3 Expressive)
│   └── app/src/main/java/uwu/realness/gitveu/
│       ├── protocol/                         # 22+ protocol families & BudsModel capability matrix
│       ├── ble/                              # BudsConnectionManager, BluetoothConfig, FastPair
│       ├── usb/                              # LogitechUsbManager (G733 / G435 / Zone Vibe)
│       ├── audio/                            # FindBudsPlayer, AutoEqCatalog, EqShareCodec
│       ├── update/                           # AppUpdater (GitHub Releases)
│       ├── widget/                           # Material You home screen widgets
│       ├── viewmodel/                        # BudsViewModel
│       └── ui/                               # ExpressiveTheme, ExpressiveSheets, MainActivity
├── realness-desktop/                         # Windows Desktop port (.NET Framework 4.8 WPF, ~270 KB)
│   ├── Protocols/                            # ProtocolEngine.cs (all RFCOMM SPP families + Centurion)
│   ├── Transport/                            # WindowsBluetoothTransport.cs (SPP + HFP), LogitechHidTransport.cs
│   ├── Audio/                                # DesktopAudioUtils.cs (FindBuds, Windows Mono, RNQ1/AutoEQ)
│   ├── Services/                             # AppPersistenceAndUpdater.cs (state.ini + GitHub updater)
│   └── MainWindow.xaml / .cs                 # 1:1 Material 3 Expressive olive-dark UI + dark tray menu
└── tiny-realness/                            # Legacy pure Java 8 Android edition
```

---

## Installation & Building

1. Download `realness <version>.apk` (Android 8.0+) or `realness <version>.exe` (Windows 10/11 x64) from [GitHub Releases](https://github.com/Gitveu/Realness/releases/latest).
2. Connect your earbuds via Bluetooth or plug in a Logitech USB receiver — `realness` detects and connects automatically.

### Build from Source

```bash
git clone https://github.com/Gitveu/Realness.git
cd Realness

# Android Material 3 Expressive release build (Gradle + R8)
cd realness && ./gradlew assembleRelease

# Windows Desktop single-file .exe (.NET Framework 4.8, ~270 KB)
cd ../realness-desktop && dotnet build RealnessDesktop.csproj -c Release -o dist
```
