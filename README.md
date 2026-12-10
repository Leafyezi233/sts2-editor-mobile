# STS2 Editor Mobile

Mobile-friendly content editor for **Slay the Spire 2** (v0.111.x), shipped as an in-game mod:
it adds an "编辑 / EDIT" button to the main menu. Edit existing cards, relics, potions and events,
or create cards, relics, events and characters for export as a standalone mod package.
Creating new potions is not supported. The UI is designed for touch, but the Android install
and play workflow has not yet been validated end to end.

Clean-room implementation. No game assets are redistributed; nothing here compiles C# on device.

## Layout

| Path | What it is |
| --- | --- |
| `src-mobile/STS2EditorMobile/` | The in-game editor mod (Godot UI + patch engine + content package editor + AI assistant UI) |
| `src-mobile/ContentRuntime/` | Runtime template embedded into every exported mod (interprets `content.json`) |
| `src-mobile/ContentExport/` | Mono.Cecil based exporter: rewrites the assembly identity and emits one concrete type per card |
| `tools/ApiDump/` | Reads a .NET assembly's metadata (no load, no Godot) and prints public type/member signatures |
| `tools/ExportSmoke/`, `tools/AgentSmoke/`, `tools/PersistenceSmoke/`, `tools/AcceptancePack/`, `tools/RuntimeInspect/` | Offline checks and acceptance-pack builders |
| `CHANGELOG.md` | The project record: what changed, how it was verified, what is still unverified |

## Build

Requires .NET SDK 9.0 and an installed copy of the game (only its managed assemblies are referenced).

```powershell
dotnet build src-mobile/STS2EditorMobile/STS2EditorMobile.csproj -c Release
```

The game directory defaults to `E:\SteamLibrary\steamapps\common\Slay the Spire 2`; override with
`-p:GameDir=<path>`. Referenced game assemblies are `sts2.dll`, `0Harmony.dll`, `GodotSharp.dll`
under `<GameDir>\data_sts2_windows_x86_64\` and are never copied to the output.

## Install (desktop)

Copy these four files from the Release output into `<GameDir>\mods\STS2EditorMobile\`:
`STS2EditorMobile.dll`, `STS2EditorMobile.json`, `Mono.Cecil.dll` and `Mono.Cecil.LICENSE.txt`.
Enable the mod in the launcher's mod list, then launch the game **through Steam** (`steam://rungameid/2868840`);
starting the exe directly leaves Steamworks uninitialized and the game skips all mods.

A mod **exported by** the editor has its own runtime and does not need the editor or Mono.Cecil
installed. Export again to pick up runtime fixes; previously exported DLLs keep their original runtime.

Production builds exclude the legacy B0 test card. For historical diagnostics only, see the
[`B0Diagnostic` build and acceptance checklist](docs/card-acceptance.md). Do not use it on normal saves.

## Status

Read `CHANGELOG.md` before trusting anything here. Much of the content-authoring work is
compile-verified and covered by offline checks only; in-game combat/save verification for the
newer features is still outstanding. See the last entries for the exact list.

## Licence

Our code: no licence file yet (all rights reserved by the author until one is added).
`tools/Mono.Cecil.0.11.6/` is third-party MIT software, see `src-mobile/STS2EditorMobile/Mono.Cecil.LICENSE.txt`.
