# STS2 Editor Mobile

An experimental, single-player, mobile-friendly in-game content editor for **Slay the Spire 2**.
This release (`v0.2.0`, **Schema 6**) targets **Windows game v0.114.0**. Older v0.111.x observations in
the changelog describe earlier builds, not a compatibility guarantee. All new output uses
the v0.114.0 minimum; a version number in a manifest is not proof of gameplay or later-patch compatibility.

From the main-menu **编辑 / EDIT** button, open **我的内容包** to create or resume
a package and edit its **cards, relics, events, characters, and potions**. The independent ZIP
contains its own runtime (`Sts2ContentTemplate.dll` rewritten via Mono.Cecil). Existing-game
model patches are separate and intentionally restricted; they are *not* included in an authored ZIP.
No game assets are redistributed, and nothing compiles C# on the device.

### Highlights in v0.2.0 (Schema 6)

- **Mobile-first touch UI**: Responsive 1.8× mobile scaling, touch-friendly controls, one-tap presets for cards/relics/events/potions, duplicate & safe delete (with reference-integrity checks), one-tap package pre-check, and JSON backup export.
- **Custom Cards (Schema 4+)**: Targets (`auto`, `single_enemy`, `all_enemies`, `self`), play conditions, dynamic `{eff_i:diff()}` descriptions, and embedded PNG custom art.
- **Random Events 2.0 (Schema 5+)**: Weighted random outcomes (`EventOutcomeDefinition`, driven by `Core.Random.Rng.NextInt`), option conditions (`MinHp`, `MaxHpPercent`, `RequiredRelicId`), DAG/reachability/free-option checks, and flow summary.
- **Enhanced Relics 2.0 (Schema 5+)**: Native `ShowCounter` / `DisplayAmount` / `Flash()` for turn-interval triggers, `HealthPercentAtLeast`, `MaxTriggersPerCombat`, combat actions (`dexterity`, `damage_all`, `weak_all`, `vulnerable_all`, `poison_all`), and non-combat `lose_hp` / `grant_card` / `grant_relic` / `grant_potion` / `gain_max_hp` / `lose_max_hp`.
- **Custom Potions (Schema 6)**: Concrete `DefinedPotion` runtime types injected into `SharedPotionPool`, rarity/usage/target configuration, single-target & AoE combat/utility actions, built-in fallback visuals (`PoisonPotion`) + custom PNG override, and cross-content `grant_potion` rewards.

Start with the [capability matrix, acceptance limits and next commands (中文)](docs/authoring-matrix-and-replay.zh-CN.md).
In-game gameplay verification and Android real-device touch/keyboard/launcher checks are still required before calling a build gameplay-verified.

## Layout

| Path | What it is |
| --- | --- |
| `src-mobile/STS2EditorMobile/` | The in-game editor mod (Godot UI + patch engine + content package editor + AI assistant UI) |
| `src-mobile/ContentRuntime/` | Runtime template embedded into every exported mod (interprets `content.json`) |
| `src-mobile/ContentExport/` | Mono.Cecil based exporter: rewrites the assembly identity and emits concrete types from stable package and content IDs |
| `tools/ApiDump/` | Reads a .NET assembly's metadata (no load, no Godot) and prints public type/member signatures |
| `tools/ExportSmoke/`, `tools/AgentSmoke/`, `tools/PersistenceSmoke/`, `tools/AuthoringUiSmoke/`, etc. | Offline C# smoke gates and Godot 4.5.1 headless UI layout/interaction checks |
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
Enable the mod in the launcher's mod list, then launch the game **through Steam in your own isolated test setup** (`steam://rungameid/2868840`);
starting the exe directly leaves Steamworks uninitialized and the game skips all mods.

A mod **exported by** the editor has its own runtime and does not need the editor or Mono.Cecil
installed. Export again to pick up runtime fixes; previously exported DLLs keep their original runtime.

Production builds exclude the legacy B0 test card. For historical diagnostics only, see the
[`B0Diagnostic` build and acceptance checklist](docs/card-acceptance.md). Do not use it on normal saves.

## Status

See the [current verification matrix](docs/authoring-matrix-and-replay.zh-CN.md). The historical [changelog](CHANGELOG.md) records older PC observations separately from this branch.

## Licence

Our code: no licence file yet (all rights reserved by the author until one is added).
`tools/Mono.Cecil.0.11.6/` is third-party MIT software, see `src-mobile/STS2EditorMobile/Mono.Cecil.LICENSE.txt`.
