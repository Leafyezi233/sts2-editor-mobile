# Draft authoring smoke

From the repository root, with the .NET 9 SDK:

```sh
dotnet run --project tools/DraftAuthoringSmoke
```

Links the real draft store and content model without Godot, game files, or a
third-party dependency. The suite uses an isolated temporary directory and a
local ZIP builder. It covers Chinese and empty draft defaults, stable IDs,
same-local-ID isolation, nested snapshot copies, stale writes, lock contention,
v1/v2 migration including Windows reserved names, independent corruption
listing, explicit recovery, event-only and character-only packages, ZIP
snapshot consistency, and failures in ZIP building, draft replacement, and
final ZIP rename (including a retry from the committed snapshot). The
symlink check runs only off Windows. This is not an actual game or Android test.

Under the existing content editor folder, new drafts are stored as a single
`drafts/p-<package-id>/draft.json` with a prior complete revision next to it
(`draft.json.bak`). Unchanged saves and exports preserve the last distinct
backup. The leading `p-` is storage-only. Migration does not modify
or remove the old root `draft.json`. Recovery does not overwrite a valid current
revision and keeps a corrupt current file as `draft.corrupt-*.json`.
ZIP staging and draft staging use unique temporary files on the same filesystem.
A ZIP is published only after the draft has been saved; failure of the final
rename leaves the saved draft and reports that no ZIP was published.
