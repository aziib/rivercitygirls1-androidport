# River City Girls 1 — Experimental Android Port

> **Experimental Build:** Tested **only on Snapdragon devices**. Non-Snapdragon SoCs/GPUs are untested and may experience rendering, video decoding/encoding, or stability issues.
>
> **No Game Files Included:** This repository contains only the Android wrapper, custom runtime/engine layer, IL rewriter/patcher, and mod integration source code. You must provide your own legal **Windows PC copy** of *River City Girls*.

Download the latest test APK from [**Releases**](https://github.com/aziib/rivercitygirls1-androidport/releases) (`rcg1-v0.1-test9.apk`).

---

## Features

- **On-Device PC Zip → OBB Converter**
  - Select a `.zip` of your Windows *River City Girls* installation directly inside the app (`Make OBB from PC game zip`) to generate `main.1.com.recomp.rcg1.obb` on your device.
  - Automatically packs Unity asset files (LZ4HC), converts FMOD `.bank` audio, and optionally shrinks `.mp4` cutscenes using hardware HEVC encoding when available.
  - Alternatively, load an existing OBB manually via **Locate OBB file** or place it in `/sdcard/Android/obb/com.recomp.rcg1/`.
- **Virtual Touch Controls**
  - Built-in on-screen analog stick, face buttons, shoulder/trigger buttons, Start/Select, and pause menu button (`≡`).
  - Modes: **Disabled**, **Auto hide** (hides automatically when a physical gamepad is connected), or **Always on**.
  - Adjustable **Button opacity** (10%–100%).
- **3 Gamepad Layouts (Nintendo / Xbox / PlayStation)**
  - Switches both the virtual pad button positions/labels and in-game button prompt sprites between **Nintendo**, **Xbox**, and **PlayStation**.
  - Includes a **Nintendo layout: swap A/B and X/Y on the gamepad** option (automatically detects Retroid handhelds' `flip_button_layout` system setting to avoid double-swapping).
- **Vibration Selection**
  - Choose between **Disabled**, **On device** (device vibrator motor), or **On gamepad** (controller rumble motor, falling back to device vibration if the controller has no motor).
- **Frame Rate Target**
  - Switch between **60 fps** and **120 fps** with matching display refresh rate mode selection.
- **AI Companion Mod (Player 2)**
  - Includes an **AI companion (Player 2)** toggle powered by [RCGCompanion](https://github.com/aziib/rivercitygirls-ai-companion), adapted to run ahead-of-time on Android via BepInEx/Harmony compatibility shims and off-screen companion indicator arrows.
- **Built-in Cheats**
  - Toggleable cheats (accessible in the launcher and in-game pause menu):
    - Infinite health, Full special, God mode, Super speed (2×), Slow motion (0.5×), Turbo (2×), Super jump, One-hit kills, Freeze enemies
    - Dev flags: `debugInvincible`, `Invincible`, `ignore special cost`
  - In-game one-shot actions: `+500 XP`, `+1000 money`
- **Save Export & Import (ZIP)**
  - Choose a custom save directory or use the default app save folder.
  - **Export saves as zip** (`rcg1-saves.zip`) and **Import saves from zip** (also accepts zipped PC `_savedata` folders; keeps an automatic `_savedata.bak` backup when restoring).

---

## Quick Start (Using the Release APK)

1. Install **`rcg1-v0.1-test9.apk`** from [Releases](https://github.com/aziib/rivercitygirls1-androidport/releases) on a Snapdragon Android device (Android 10 / API 29 or newer).
2. On your PC, compress your Windows *River City Girls* game folder into a `.zip` file.
   - The zip must contain the `*_Data` folder with `globalgamemanagers`, `Managed/Assembly-CSharp.dll`, `StreamingAssets/Master Bank.bank`, `RuntimeInitializeOnLoads.json`, and `Resources/`.
3. Copy the `.zip` to your Android device (make sure you have ~3.5–4 GB of free storage for conversion).
4. Launch **River City Girls**, allow file access if prompted, and choose **Make OBB from PC game zip** (or **Use PC game zip** from the prompt).
5. Once conversion finishes, tap **Play**.
   - While playing, press Android **Back** or tap the top-center **`≡`** button to open the pause menu (Settings, Cheats, Quit game).

---

## Repository Structure

```text
├── app/                        # Android app shell & native JNI libraries
│   ├── src/main/java/com/recomp/rcg1/
│   │   ├── MainActivity.java   # Launcher UI, OBB/zip picker, save import/export
│   │   ├── GameActivity.java   # Game surface host, input & display refresh rate
│   │   ├── GameMenu.java       # In-game pause overlay (Settings, Cheats, Quit)
│   │   ├── VirtualPad.java     # Multi-touch virtual controller overlay
│   │   ├── Bridge.java         # Input, layout swap, vibration & JNI state bridge
│   │   ├── Engine.java         # Mono runtime thread & OBB managed DLL extraction
│   │   ├── Converter.java      # On-device Windows PC zip -> Android OBB builder
│   │   ├── Recode.java         # Hardware HEVC MediaCodec video transcoding
│   │   ├── Film.java           # Android MediaExtractor/MediaCodec video playback
│   │   ├── Obb.java            # OBB discovery & integrity verification
│   │   ├── SaveZip.java        # ZIP save export/import with .bak safety backup
│   │   ├── Prefs.java          # SharedPreferences & Retroid swap detection
│   │   ├── Cheat.java          # 14 cheat bitflags matching managed Boot.cs
│   │   └── Ui.java             # Shared launcher/pause-menu UI components
│   └── src/main/jni/
│       ├── host.c              # Native Mono SGen + EGL/OpenGL ES host
│       ├── convert.c           # JNI LZ4HC packer & FMOD bank converter
│       ├── bank.h              # FMOD bank parser/rewriter helpers
│       └── lz4hc.h             # LZ4HC compression implementation
├── engine/                     # Custom C# Unity runtime & tooling
│   ├── Engine/                 # RcgEngine.csproj (UnityEngine/OpenGL ES/FMOD/physics/UI)
│   ├── Rewire/                 # Rewire.csproj (Mono.Cecil IL linker & rewriter)
│   ├── PcHost/                 # PcHost.csproj (Desktop host for local testing)
│   └── *.sh, play.py           # Build & emulator test scripts
├── managed/                    # Managed hooks, IL patcher & Android mod layer
│   ├── Directory.Build.props   # MSBuild paths (GameDir, Companion, Cecil)
│   ├── Hooks/                  # RcgHooks.csproj (Android hooks & input redirection)
│   ├── Patcher/                # Patcher.csproj (Mono.Cecil patcher for Assembly-CSharp)
│   └── RcgAndroid/             # RcgAndroid.csproj (Cheats, Companion shims & arrows)
├── build.sh                    # Shell APK build script using Android SDK/NDK + JDK 17
├── build.gradle / settings.gradle / gradle.properties
└── LICENSE                     # GNU GPL v3.0
```

---

## Building from Source

The included `build.sh` and `engine/make.sh` scripts are tailored for a local Windows MSYS/Git Bash setup; adjust the SDK, NDK, JDK, `.NET 8`, and game paths to match your machine.

### Prerequisites

- **Android SDK** (Platform `android-36`, Build-Tools `36.1.0`, NDK `27.0.12077973`)
- **JDK 17**
- **.NET 8 SDK**
- **.NET 8 Android Mono Runtime NuGet packages** (`Microsoft.NETCore.App.Runtime.Mono.android-arm64`, and `android-x64` if targeting emulators), unpacked into:
  - `runtime/pkg/arm64/`
  - `runtime/pkg/x64/` (optional, for `X64=1`)
- **PC Game Managed DLLs** from your own Windows *River City Girls* install (`RiverCityGirls_Data/Managed`), passed to `engine/make.sh` or set via `GameDir` in `managed/Directory.Build.props`.
- **Companion & Cecil references** (for rebuilding `managed/RcgAndroid` with `MODS=1`):
  - Sibling checkout of [rivercitygirls-ai-companion](https://github.com/aziib/rivercitygirls-ai-companion) at `../RCGCompanion` (or override `Companion` in `managed/Directory.Build.props`).
  - `Mono.Cecil.dll` at the path configured by `Cecil` in `managed/Directory.Build.props`.

### Build Steps

1. Build `Rewire`, `RcgEngine`, `RcgHooks`, `RcgAndroid`, and link against your PC game `Managed` folder:
   ```bash
   MODS=1 ./engine/make.sh "/path/to/RiverCityGirls_Data/Managed"
   ```
2. Build and sign the Android APK (`build/shell/rcg1-shell.apk`):
   ```bash
   ./build.sh
   ```
   Pass `X64=1 ./build.sh` to include `x86_64` libraries for Android emulators.

---

## Disclaimer & License

This is an unofficial, experimental fan port provided for educational and preservation purposes. *River City Girls* is owned by WayForward Technologies and Arc System Works. No game assets or proprietary binaries are distributed in this repository.

Licensed under the **GNU General Public License v3.0** — see [LICENSE](LICENSE).
