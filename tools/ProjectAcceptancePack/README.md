# Windows acceptance sample builder

Build a clean `Sts2ContentTemplate.dll` with the repository's ContentRuntime
project against your installed Windows game build. Pass that template and a
nonexistent child of an existing scratch directory (not the game directory):

```powershell
dotnet run --project tools/ProjectAcceptancePack -- C:\scratch\Sts2ContentTemplate.dll C:\scratch\sts2-accept-run1
```

The builder calls the production exporter and validates two ZIPs before writing.
It emits two separate project packages, SHA-256 hashes, and Chinese manual
acceptance instructions. It does not launch or load the game, run any DLL,
install mods, or modify saves. A valid ZIP is not evidence of game compatibility.

Template checks verify expected assembly metadata and resource shape, not
provenance. Only use a template you built from the project yourself. The two
samples are intentionally distinct and share all local model IDs to catch
co-installation collisions in the actual game.

The manifest floor must be 0.114.0. The builder checks direct runtime assembly
references (the game, Godot, Harmony and the .NET shared framework only),
exact ZIP entries, and generated class/constructor wiring to the in-module
runtime base. These structural checks are not a security scan and do not
verify the safety or provenance of an unknown DLL.

Each fixture has an ordered golden table for the emitted type names,
including both cards, the event, the relic, the character and its card pool.
The table is independent of the exporter; changing name generation or
reordering generated definitions makes the structural check fail.

To exercise the negative controls with a metadata-only template in a disposable
checkout, replace emitted type names with fresh names once, then restore the
exporter and reverse only its card emission order. Each altered exporter should
fail with `Golden model mismatch` before creating an output directory. Restore
the actual exporter before generating Windows acceptance samples.
