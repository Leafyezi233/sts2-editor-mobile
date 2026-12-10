# Native template selector smoke

Run `dotnet run --project tools/NativeTemplateSmoke` with .NET 9. No game, Godot, mods, or network are needed.

This executable compiles the exact production selector and supplies a stand-in game assembly. A generated third-party assembly defines types with the same full CLR names. The tests also exercise wrong namespaces in the selected game assembly, subclasses, missing native candidates, ambiguous native candidates, and all of the supported original names.

This verifies type-selection and type-isolation logic only. It does not load native game DLLs, verify the real ModelDb catalog or patches, or exercise an exported MOD in game.
