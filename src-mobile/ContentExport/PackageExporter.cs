using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;
using STS2EditorMobile.Content;

namespace Sts2ContentExport;

public static class PackageExporter
{
    // Full digest avoids delimiter/underscore ambiguity and installation-order slots.
    public static string TypeName(ContentPackage package, CardDefinition card) =>
        "Custom" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(package.CardIdentity(card))));

    public static byte[] BuildModZip(ContentPackage package, byte[] template)
    {
        var dll = BuildAssembly(package, template);
        string id = "Sts2Content_" + package.PackageId;
        using var output = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            void Add(string name, byte[] bytes)
            {
                using var stream = zip.CreateEntry(id + "/" + name).Open();
                stream.Write(bytes);
            }
            Add(id + ".dll", dll);
            Add(id + ".json", JsonSerializer.SerializeToUtf8Bytes(new
            {
                id, name = package.Name, version = "0.1.0", author = "Content author",
                description = "Created with STS2 mobile content editor",
                dependencies = Array.Empty<string>(), has_pck = false, has_dll = true,
                affects_gameplay = true, min_game_version = "0.114.0"
            }));
            Add("content.json", JsonSerializer.SerializeToUtf8Bytes(package, new JsonSerializerOptions { WriteIndented = true }));
            Add("README.txt", Encoding.UTF8.GetBytes("Extract this folder into the game's mods directory. Enable it and restart the game. Editor is not required. Targets v0.114.0; single-player experimental content. The minimum version is not a compatibility guarantee for other game patches. Keep package/card/relic/event/character IDs unchanged for existing saves. Character/relic/event gameplay is unverified. Schema 3 packages need this editor/runtime version; old exported DLLs are not updated automatically. Visuals use built-in placeholder art; custom image import is not included. Do not uninstall content used by an active save. Android compatibility requires validation with your launcher."));
        }
        return output.ToArray();
    }

    public static byte[] BuildAssembly(ContentPackage package, byte[] template)
    {
        package.Validate();
        using var input = new MemoryStream(template, false);
        using var assembly = AssemblyDefinition.ReadAssembly(input);
        string name = "Sts2Content_" + package.PackageId;
        assembly.Name.Name = name;
        assembly.MainModule.Name = name + ".dll";
        assembly.MainModule.Mvid = Guid.NewGuid();
        var module = assembly.MainModule;
        void Emit(string baseName, string category, string contentId, string typeName)
        {
            var parent = module.Types.Single(t => t.FullName == "Sts2ContentRuntime." + baseName);
            var constructor = parent.Methods.Single(m => m.IsConstructor && m.Parameters.Count == 1);
            var type = new TypeDefinition("Sts2ContentRuntime." + category, typeName,
                TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, parent);
            var ctor = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig |
                MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, module.TypeSystem.Void);
            var il = ctor.Body.GetILProcessor();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldstr, contentId);
            il.Emit(OpCodes.Call, constructor);
            il.Emit(OpCodes.Ret);
            type.Methods.Add(ctor);
            module.Types.Add(type);
        }
        foreach (var card in package.Cards.OrderBy(c => c.CardId, StringComparer.Ordinal))
            Emit("DefinedCard", "Cards", card.CardId, TypeName(package, card));
        string TypedName(string kind, string id) => "Custom" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(package.PackageId + ":" + kind + ":" + id)));
        foreach (var relic in package.Relics.OrderBy(r => r.RelicId, StringComparer.Ordinal))
            Emit("DefinedRelic", "Relics", relic.RelicId, TypedName("relic", relic.RelicId));
        foreach (var ev in package.Events.OrderBy(e => e.EventId, StringComparer.Ordinal))
            Emit("DefinedEvent", "Events", ev.EventId, TypedName("event", ev.EventId));
        foreach (var character in package.Characters.OrderBy(c => c.CharacterId, StringComparer.Ordinal))
        {
            Emit("DefinedCharacter", "Characters", character.CharacterId, TypedName("character", character.CharacterId));
            Emit("DefinedCharacterPool", "CardPools", character.CharacterId, TypedName("character_pool", character.CharacterId));
        }
        if (module.Resources.Any(r => r.Name == "content.json"))
            throw new InvalidDataException("Template already contains content; refusing to repack.");
        module.Resources.Add(new EmbeddedResource("content.json", ManifestResourceAttributes.Private,
            JsonSerializer.SerializeToUtf8Bytes(package)));
        using var output = new MemoryStream();
        assembly.Write(output);
        return output.ToArray();
    }
}
