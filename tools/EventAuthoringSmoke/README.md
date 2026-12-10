# Event authoring smoke

Run with .NET 9 from the repository root:

```sh
dotnet run --project tools/EventAuthoringSmoke
# Optional: use a locally built, not-yet-packed template instead of the synthetic fixture
dotnet run --project tools/EventAuthoringSmoke -- /path/to/Sts2ContentTemplate.dll
```

The default fixture contains only the constructor shape the real exporter needs.
The smoke uses that exporter to build a ZIP and then verifies the manifest,
emitted event constructor, and full edited graph in both the sidecar and DLL.
It checks branch data, Chinese validation diagnostics, and stable identity. It
does not open the form, boot the game, or verify gameplay, rewards, or saves.
