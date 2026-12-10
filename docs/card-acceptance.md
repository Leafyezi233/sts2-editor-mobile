# Historical standalone card checklist (v0.111.x baseline)

For current v0.114.0 authoring builds use [the verification matrix](authoring-matrix-and-replay.zh-CN.md).

## 1. Offline checks

Use .NET SDK 9. From the repository root:

```powershell
dotnet run --project tools/PersistenceSmoke -c Release
dotnet run --project tools/AgentSmoke -c Release
dotnet build src-mobile/STS2EditorMobile/STS2EditorMobile.csproj -c Release "-p:GameDir=<path to game>"
dotnet run --project tools/ExportSmoke -c Release -- src-mobile/ContentRuntime/bin/Release/net9.0/Sts2ContentTemplate.dll
```

The first two checks do not need the game or a model API. The full build and export
smoke check need the matching game assemblies to produce a fresh runtime template.
Structure checks do not substitute for loading the result in the game.

The `Release` and `Debug` editor builds compile out B0, its test card, and its
hooks. To reproduce a historical B0 issue only, build with `-c B0Diagnostic` and
the same `GameDir` argument. This configuration intentionally retains the legacy
serialization behavior. Never distribute it, use it alongside the regular editor
(they share a mod ID), or load a normal save in it. Back up any old B0-only test
save; the regular editor does not restore the old test card.

## 2. Windows: confirm a standalone mod can be played and reloaded

Use Steam and a disposable game profile/save isolated from normal progress and
Steam Cloud sync. If isolation cannot be verified, stop before installing or
launching. Snapshot the active mods and don't copy over personal saves. Record the
game version, source commit and export ZIP hashes.

1. Start the Release editor through Steam. Check the main menu opens the editor
   and the old B0 test card is not registered. Create two packages with distinct
   package IDs and the same local card ID, `probe`. Use the existing
   [AcceptancePack fixtures](../tools/AcceptancePack/Program.cs) as the expected
   values: A deals 6 damage and applies 1 Weak; B gives 7 Block and 1 Strength;
   both cost 0 when upgraded. Use the editor UI, not just the fixture generator.
2. Save a draft, close/reopen the editor, check the draft, and export both ZIPs
   from the current build. No B0 flags or old exported DLLs.
3. Close the game. Disable the editor, install and enable only the two exported
   packages. Restart through Steam. Verify both card IDs resolve to distinct
   cards. In an isolated run, obtain both cards through a controlled test
   setup, not random rewards. Verify their base and upgraded values and play
   both; check effects and energy actually change in combat.
4. Save at a supported save point, exit the process completely, and reload
   with the same two packages and the editor still disabled. Check both cards'
   identities, upgrades, and effects again, and confirm they are not duplicated.
   Save the relevant log excerpts. A card visible in the compendium alone does
   not pass this checklist.

## 3. Android: run the same workflow on a real device

Record the device, Android version, launcher/version and game build. First
verify the editor can open, the Chinese keyboard works and can be dismissed
without blocking buttons, and the draft survives closing and reopening. Locate
the exported ZIP, import it with that launcher's supported method, and restart
with the editor disabled. Then repeat Windows steps 3–4 on an isolated test
save. A scaled desktop screenshot is not Android evidence.
