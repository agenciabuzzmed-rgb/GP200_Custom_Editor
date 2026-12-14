# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Regras principais

- O usuário não é programador. Responda em português simples e explique antes de fazer mudanças grandes.
- Objetivo: portar para macOS arm64 mantendo o Windows funcionando. Plano e status em `docs/PORTE_MACOS.md`.
- Nunca alterar bytes de protocolo, formatos de preset, lógica de gravação, `OperationGate` ou backups.
- Sem atualização de firmware nem reset de fábrica.
- Ao terminar uma etapa, atualizar o status dela em `docs/PORTE_MACOS.md`.

## What this is

A GPL-3.0-only C# editor for the Valeton GP-200 pedalboard. It talks to the device over USB MIDI SysEx. It supports two device profiles: **Stock** and **Custom**. Custom is the community firmware at github.com/Goaltoday/GP-200-FIRMWARE-MODS, and it is called **MX42** everywhere in the code. Today the app is WPF on .NET 10 and runs only on Windows x64. The `porte-macos` branch holds the macOS port. `docs/PORTE_MACOS.md` lists every Windows touchpoint, the 4 stages and their risks.

## Build

There are no tests, no test project and no linter. CI (`.github/workflows/build.yml`, `windows-latest`) only runs the app build.

- **App (Windows, PowerShell):** `.\scripts\build-app.ps1 [-Configuration Release] [-Dotnet path]`. It publishes a single-file, framework-dependent `GP200 Replica.exe` to `artifacts/app/GP200_Custom_Editor/`. A private .NET runtime (including `Microsoft.WindowsDesktop.App`) is copied into `runtime/`. The script fails if any `.dll` ends up beside the exe.
- **Quick compile:** `dotnet build Editor/Gp200.Replica.csproj`. The SDK is pinned in `global.json` (10.0.100, latestFeature). The project targets `net10.0-windows` with `UseWPF`, so it does not build on macOS until the port changes it.
- **Native (optional):** `.\scripts\build-native.ps1 [-Install]` runs CMake on `Native/`. `Native/CMakeLists.txt` hard-fails unless the build is WIN32 + MSVC + x64. `-Install` overwrites the committed runtime binaries `Editor/Converter/GP200ConversionWorker.exe` and `Editor/Data/r8brain-gp200.dll`. CI does not build native code; the app ships these prebuilt binaries.
- **Run options:** `--english` / `--spanish`, plus `.prst` paths to open. Any other `--` flag exits with code 2.

## Code layout and flow

`Editor/Source` is one flat namespace, `Gp200.Replica`. The csproj compiles `Source/**/*.cs`, and each data file must be listed explicitly as `Content` in the csproj.

- `Model/`: PRST preset codec (`PresetDocument`), protocol framing (`Protocol`, `Crc32`), catalogs, chain routing, MX42 models and codecs. This is pure logic with no UI.
- `Transport/`: the device I/O stack. `ReadOnlyMidi.cs` holds the exchange logic and calls the OS MIDI API only through `IMidiTransport` (`IMidiTransport.cs`): `WinMmMidiTransport` (P/Invoke to `winmm.dll`, Windows) or `CoreMidiTransport` (DryWetMIDI, macOS). `Tools/MidiProbe` is a read-only console probe that compiles the same transport files. `DeviceMidi` wraps it with audited writes and holds `DeviceMidi.OperationGate`. `DeviceSession` holds per-connection state such as MX42 capabilities and chunk size. `Mx42Integration` probes the Custom firmware and gates features through `Supports(Mx42Capability)`.
- `Services/`: operations built on the transport, such as `LiveEditCoordinator`/`LiveEditing` for live edits, `BankService`/`Mx42PresetTransactions` for library saves, and the NAM, IR, SnapTone and drum services. `CompactDialogs.cs` and `ParallelChainRibbon.cs` contain WPF UI code even though they live here.
- `UI/`: WPF built entirely in C# code; there is no XAML. `EditorWindow` is the main window.
- `Infrastructure/`: `Program` (entry point, `[STAThread]`, WPF `Application`), `AppPaths` (user data under LocalApplicationData `GP200 Replica/`), and `UiText`.

Call path: UI → LiveEditCoordinator/LiveEditing or BankService/Mx42PresetTransactions → DeviceSession/DeviceMidi → ReadOnlyMidi → IMidiTransport (WinMM on Windows, CoreMIDI on macOS).

**Strings:** source text in the code is mostly Spanish and goes through `UiText.T("...")`. English comes from the built-in table plus `Data/ui-en-extra.json`, and Spanish from its own table plus `Data/ui-es-extra.json`. When you add user-visible text, wrap it in `UiText.T` and add the translations.

**Runtime data** is loaded from `AppContext.BaseDirectory/Data` and `/Converter`: `algorithms.json` (catalog), `mx42-catalog.json`, `midi-control-list.json`, images in `Data/OfficialImages/`, the empty-preset template `clear-default-gp200-1.8.2.prst`, `r8brain-gp200.dll` (loaded with `NativeLibrary.Load` in `LegacyIrResampler`), and `GP200ConversionWorker.exe` (spawned with a JSON request file by `SnapToneLibrary`).

## Invariants (from docs/ARCHITECTURE.md, CONTRIBUTING.md and LIMITATIONS.md)

These protect real hardware. Do not weaken them:

- Keep `OperationGate` for complete operations, driver serialization for exchanges, preflight, backups, verified readback, and **no automatic retry or resend after an uncertain write**. Multi-position writes are not atomic and do not roll back.
- `PresetDocument` preserves unknown words and padding when it round-trips a file.
- Internal slot, visual order, effective family and algorithm are separate concepts; keep them separate. CHAIN uses words 13/14 of internal slot10, and word12 can belong to an effect. Preserve empty parallel branches and the existing BLEND curve.
- NAM: at most one *selected* NAM block per preset, and a bypassed block still counts. The device stores up to 32 models.
- Scene capture marks the Scene bank dirty independently of the PRST. Recall, BASE, STORE and capture are distinct operations.
- Stock and Custom share only mechanisms that behave the same on both.
- Do not change protocol bytes, firmware handling, DSP or audio algorithms. Firmware update and factory reset are out of scope.
- Do not commit firmware, proprietary or branded artwork, commercial NAM/CLO/IR files, private device logs or SDKs. New artwork must be original and unbranded, with its provenance recorded in `docs/ASSETS.md`. Keep third-party notices current in `THIRD_PARTY_NOTICES.md` and `Editor/Converter/Licenses/`.

## Repo conventions

- `.gitattributes` uses LF for `.cs`, `.md` and `.json`, and **CRLF for `.ps1`**.
- `SOURCE_MANIFEST_SHA256.json` and `PUBLICATION.json` are publication records with file hashes and flags. They go stale when files change.
- `Native/vendor/` and `Native/IR/reference-r8brain-2017/` are unmodified upstream sources (NAMCore, Eigen, nlohmann, r8brain, Ooura). Put platform changes in the project's own wrapper files (`Native/Converter/worker.cpp`, `Native/Converter/upstream/src/common.cpp`, `Native/IR/native-ir/LegacyResampler.cpp`), not in vendor code.
