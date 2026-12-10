# Standalone Godot authoring UI smoke

Run in Linux with [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0), [Godot 4.5.1 .NET](https://github.com/godotengine/godot-builds/releases/tag/4.5.1-stable) (the mono Linux release, including its sibling `GodotSharp/` folder), Python 3, GNU coreutils and a system CJK font such as Noto Sans CJK:

```sh
GODOT_MONO=/absolute/path/to/Godot_v4.5.1-stable_mono_linux.x86_64 \
  tools/AuthoringUiSmoke/run.sh
WIDTH=390 SCALE=1.0 GODOT_MONO=/absolute/path/to/Godot_v4.5.1-stable_mono_linux.x86_64 \
  tools/AuthoringUiSmoke/run.sh
```

Set `DOTNET=/absolute/path/to/dotnet` if it is not on PATH. Default is a 720 × 900 logical viewport at 1.8× UI scale. For a roomy control try `WIDTH=1920 SCALE=1.8`. Set `KEEP_WORK=1` to retain isolated logs and user data.

The runner copies an explicit list of current production authoring sources to a temporary project, restores from only the engine's offline SDK packages, uses an isolated home and XDG tree, then runs two **separate process** phases. It does not start Slay the Spire 2, read its files or saves, contact a model, install anything, or ship any game assets. A tiny host substitute supplies `EditorUi.Scale`; the embedded export fixture supplies only the constructor signatures the actual Cecil exporter expects. Its ZIP DLL is **not a playable mod**.

The test reaches the production content hub from the real catalog navigation, with game catalog and journal represented by callback spies. It verifies narrow layout, keyboard focus through discard → card, and a long custom-owner popup. The popup opens via real click; headless selection uses the Godot popup activation path through a temporary test shortcut. It then drives the real content hub and uses Godot controls, native GUI click hit-testing and keyboard input (other fixture field values are populated directly). It checks error visibility, confirmation/cancel/discard, package A/B separation including shared local IDs, event route preservation, character create/edit, persistent ID locks, restart/reopen and matching draft/ZIP data. It measures visible button bounds after container layout in a real `SubViewport` because the headless window has a fixed 64px backing size. This verifies logical layout and Godot UI handling, not screenshot appearance, Android text/input, game event selection, character gameplay or save/load compatibility.
