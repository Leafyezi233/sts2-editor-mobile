#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    public static byte[] BuildModZip(ContentPackage package, byte[] template) =>
        BuildModZip(package, template, (string?)null);

    public static byte[] BuildModZip(ContentPackage package, byte[] template, string? assetsDirectory) =>
        BuildModZipCore(package, BuildAssembly(package, template, assetsDirectory));

    public static byte[] BuildModZip(ContentPackage package, byte[] template, IReadOnlyDictionary<string, byte[]> assetBytes) =>
        BuildModZipCore(package, BuildAssembly(package, template, assetBytes));

    private static byte[] BuildModZipCore(ContentPackage package, byte[] dll)
    {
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
            Add("README.txt", Encoding.UTF8.GetBytes("Extract this folder into the game's mods directory. Enable it and restart the game. Editor is not required. Targets v0.114.0; single-player experimental content. The minimum version is not a compatibility guarantee for other game patches. Keep package/card/relic/event/character/potion IDs unchanged for existing saves. Schema 6 packages support custom cards, enhanced relics, weighted random events, characters, custom potions, dynamic descriptions, and optional embedded PNG assets; old exported DLLs are not updated automatically. Items without custom art use built-in placeholder visuals. Do not uninstall content used by an active save. Android compatibility requires validation with your launcher."));
        }
        return output.ToArray();
    }

    public static byte[] BuildAssembly(ContentPackage package, byte[] template) =>
        BuildAssembly(package, template, (string?)null);

    public static byte[] BuildAssembly(ContentPackage package, byte[] template, string? assetsDirectory) =>
        BuildAssemblyCore(package, template, fileName => ReadAssetFromDirectory(assetsDirectory, fileName));

    public static byte[] BuildAssembly(ContentPackage package, byte[] template, IReadOnlyDictionary<string, byte[]> assetBytes)
    {
        if (assetBytes == null) throw new ArgumentNullException(nameof(assetBytes));
        return BuildAssemblyCore(package, template, fileName =>
        {
            if (!assetBytes.TryGetValue(fileName, out var bytes) || bytes == null)
                throw new FileNotFoundException("缺少自定义素材文件：" + fileName, fileName);
            return bytes;
        });
    }

    private static byte[] ReadAssetFromDirectory(string? assetsDirectory, string fileName)
    {
        if (string.IsNullOrWhiteSpace(assetsDirectory))
            throw new InvalidDataException("内容包引用了自定义素材，但导出未提供素材目录：" + fileName);
        if (!PngAssetGuard.IsValidFileName(fileName))
            throw new InvalidDataException("非法素材文件名：" + fileName);
        string fullDir = Path.GetFullPath(assetsDirectory);
        string fullPath = Path.GetFullPath(Path.Combine(fullDir, fileName));
        string dirPrefix = fullDir.EndsWith(Path.DirectorySeparatorChar) ? fullDir : fullDir + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(dirPrefix, StringComparison.Ordinal))
            throw new InvalidDataException("素材路径越界：" + fileName);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("在素材目录中找不到 PNG 文件：" + fileName, fullPath);
        var attrs = File.GetAttributes(fullPath);
        if ((attrs & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("不支持符号链接素材文件：" + fileName);
        var info = new FileInfo(fullPath);
        if (info.Length > PngAssetGuard.MaxFileBytes)
            throw new InvalidDataException($"素材文件体积超出上限（{info.Length} B > {PngAssetGuard.MaxFileBytes} B）：{fileName}");
        return File.ReadAllBytes(fullPath);
    }

    private static byte[] BuildAssemblyCore(ContentPackage package, byte[] template, Func<string, byte[]> readAssetBytes)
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
        foreach (var potion in package.Potions.OrderBy(p => p.PotionId, StringComparer.Ordinal))
            Emit("DefinedPotion", "Potions", potion.PotionId, TypedName("potion", potion.PotionId));
        foreach (var character in package.Characters.OrderBy(c => c.CharacterId, StringComparer.Ordinal))
        {
            Emit("DefinedCharacter", "Characters", character.CharacterId, TypedName("character", character.CharacterId));
            Emit("DefinedCharacterPool", "CardPools", character.CharacterId, TypedName("character_pool", character.CharacterId));
        }
        if (module.Resources.Any(r => r.Name == "content.json" || r.Name.StartsWith("assets/", StringComparison.Ordinal)))
            throw new InvalidDataException("Template already contains content or asset resources; refusing to repack.");
        module.Resources.Add(new EmbeddedResource("content.json", ManifestResourceAttributes.Private,
            JsonSerializer.SerializeToUtf8Bytes(package)));

        long totalAssetBytes = 0;
        foreach (var asset in package.Assets.OrderBy(a => a.FileName, StringComparer.Ordinal))
        {
            byte[] bytes = readAssetBytes(asset.FileName);
            PngAssetGuard.ValidatePngBytes(bytes, out _, out _);
            totalAssetBytes += bytes.Length;
            if (totalAssetBytes > PngAssetGuard.MaxTotalBytes)
                throw new InvalidDataException($"自定义素材总大小超出上限（{PngAssetGuard.MaxTotalBytes} B）。");
            string actualHash = PngAssetGuard.ComputeSha256Hex(bytes);
            if (!string.Equals(actualHash, asset.Sha256, StringComparison.Ordinal))
                throw new InvalidDataException($"素材 {asset.FileName} 的 SHA256 与声明不一致（可能文件已被修改，请重新选择素材）。");
            module.Resources.Add(new EmbeddedResource("assets/" + asset.FileName, ManifestResourceAttributes.Private, bytes));
        }

        using var output = new MemoryStream();
        assembly.Write(output);
        return output.ToArray();
    }
}
