using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;
using STS2EditorMobile.Content;
using Sts2ContentExport;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: ProjectAcceptancePack <Sts2ContentTemplate.dll> <new isolated output directory>");
    return 2;
}

try
{
    string output = SafeDestination(args[1]);
    byte[] template = File.ReadAllBytes(args[0]);
    var templateRefs = CheckTemplate(template);
    var a = BuildSample(false);
    var b = BuildSample(true);
    Check(LocalIds(a).SequenceEqual(LocalIds(b)), "A/B local IDs must match.");
    var zipA = PackageExporter.BuildModZip(a, template);
    var zipB = PackageExporter.BuildModZip(b, template);
    var typesA = Verify(a, zipA, templateRefs);
    var typesB = Verify(b, zipB, templateRefs);
    Check(!typesA.Overlaps(typesB), "A/B generated type identities overlap.");

    Directory.CreateDirectory(output);
    Write(Path.Combine(output, a.PackageId + ".zip"), zipA);
    Write(Path.Combine(output, b.PackageId + ".zip"), zipB);
    string ZipHash(ContentPackage p, byte[] data) => $"{Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()}  {p.PackageId}.zip";
    Write(Path.Combine(output, "SHA256SUMS.txt"), System.Text.Encoding.ASCII.GetBytes(ZipHash(a, zipA) + "\n" + ZipHash(b, zipB) + "\n"));
    Write(Path.Combine(output, "验收步骤.md"), System.Text.Encoding.UTF8.GetBytes(AcceptanceNotes(a, b)));
    Console.WriteLine($"结构校验通过：{output}");
    Console.WriteLine("仅生成待验收样本；没有加载游戏、启动 DLL 或安装 MOD。");
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine("未完成验收包生成：" + e.Message);
    return 1;
}

static void Check(bool ok, string issue)
{
    if (!ok) throw new InvalidDataException(issue);
}

static string SafeDestination(string input)
{
    string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(input));
    Check(!Path.Exists(path), "输出路径已存在；请选择全新的隔离目录。");
    var parent = Directory.GetParent(path);
    Check(parent is not null && parent.Exists, "输出位置必须有已存在的上级目录。");
    for (var p = parent; p is not null; p = p.Parent)
    {
        string name = p.Name;
        Check((p.Attributes & FileAttributes.ReparsePoint) == 0, "输出路径不可经由符号链接或目录联接。");
        Check(!name.Equals("mods", StringComparison.OrdinalIgnoreCase) &&
              !name.Equals("Slay the Spire 2", StringComparison.OrdinalIgnoreCase) &&
              !name.StartsWith("data_sts2_", StringComparison.OrdinalIgnoreCase) &&
              !p.EnumerateFileSystemInfos("sts2.*").Any(f =>
                  f.Name.Equals("sts2.exe", StringComparison.OrdinalIgnoreCase) ||
                  f.Name.Equals("sts2.pck", StringComparison.OrdinalIgnoreCase) ||
                  f.Name.Equals("sts2.dll", StringComparison.OrdinalIgnoreCase)) &&
              !p.EnumerateDirectories("data_sts2_*").Any(),
            "不要把验收包写到游戏或 MOD 安装目录。");
    }
    return path;
}

static void Write(string path, byte[] bytes)
{
    // Even if another process creates an output file after preflight, do not overwrite.
    using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    stream.Write(bytes);
}

static HashSet<string> CheckReferences(ModuleDefinition module)
{
    // This checks direct AssemblyRef names only. The trusted input must be the
    // locally compiled runtime, not an arbitrary DLL that passes metadata checks.
    var platform = Directory.EnumerateFiles(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "*.dll")
        .Select(f => Path.GetFileNameWithoutExtension(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var approved = new HashSet<string>(StringComparer.Ordinal) { "sts2", "GodotSharp", "0Harmony" };
    var actual = new HashSet<string>(StringComparer.Ordinal);
    foreach (var r in module.AssemblyReferences)
    {
        Check(!r.Name.Contains("Editor", StringComparison.OrdinalIgnoreCase) &&
            !r.Name.StartsWith("Mono.Cecil", StringComparison.OrdinalIgnoreCase) &&
            (approved.Contains(r.Name) || platform.Contains(r.Name)),
            "运行时程序集包含意外依赖：" + r.FullName);
        Check(actual.Add(r.FullName), "运行时程序集包含重复依赖：" + r.FullName);
    }
    return actual;
}

static HashSet<string> CheckTemplate(byte[] template)
{
    // Cecil reads metadata, not an executable assembly load.
    using var input = new MemoryStream(template);
    using var asm = AssemblyDefinition.ReadAssembly(input);
    var mod = asm.MainModule;
    Check(asm.Name.Name == "Sts2ContentTemplate" && mod.AssemblyReferences.Any(r => r.Name == "sts2") &&
        mod.Types.Any(t => t.FullName == "Sts2ContentRuntime.RuntimeEntry" &&
            t.CustomAttributes.Any(a => a.AttributeType.Name == "ModInitializerAttribute")),
        "需要本项目实际构建的游戏运行时模板 Sts2ContentTemplate.dll；不是已导出的 MOD，也不是合成测试模板。");
    Check(mod.Resources.Count == 0,
        "运行时模板不应内嵌任何文件；请使用未打包且没有额外资源的模板。");
    var references = CheckReferences(mod);
    foreach (var category in new[] { "Cards", "Relics", "Events", "Characters", "CardPools" })
        ExpectedBase(mod, category);
    return references;
}

static (TypeDefinition Type, MethodDefinition Constructor) ExpectedBase(ModuleDefinition module, string category)
{
    string typeName = category switch
    {
        "Cards" => "DefinedCard",
        "Relics" => "DefinedRelic",
        "Events" => "DefinedEvent",
        "Characters" => "DefinedCharacter",
        "CardPools" => "DefinedCharacterPool",
        _ => throw new InvalidDataException("Unexpected generated model category: " + category)
    };
    var type = module.Types.SingleOrDefault(t => t.FullName == "Sts2ContentRuntime." + typeName);
    Check(type is { IsAbstract: true, IsClass: true }, "Missing abstract template model: " + typeName);
    var ctor = type!.Methods.SingleOrDefault(m => m.IsConstructor && !m.IsStatic &&
        m.Parameters.Count == 1 && m.Parameters[0].ParameterType.MetadataType == MetadataType.String);
    Check(ctor is { HasBody: true }, "Missing template constructor: " + typeName + "(string)");
    return (type, ctor!);
}

static ContentPackage BuildSample(bool second)
{
    string id = second ? "accept_story_b" : "accept_story_a";
    string theme = second ? "赤桥" : "蓝雾";
    int startingHp = second ? 73 : 61;
    int startingGold = second ? 91 : 47;
    int deckCount = second ? 6 : 5;
    int strike = second ? 11 : 7;
    int block = second ? 9 : 5;
    int relicBlock = second ? 4 : 2;
    int price = second ? 24 : 15;
    int heal = second ? 12 : 8;
    int freeGold = second ? 9 : 6;
    var story = EventExample.Create("waystation");
    story.Title = theme + "验收驿站";
    var start = story.Pages.Single(p => p.PageId == "start");
    start.Text = theme + "的店主招呼你进门，旁边写着搬货可以领钱和一张护符牌。";
    var paid = start.Options.Single(o => o.OptionId == "buy_soup");
    paid.RequiredGold = price;
    paid.Description = $"支付 {price} 金币，恢复 {heal} 点生命。";
    paid.Effects[0].Amount = price;
    paid.Effects[1].Amount = heal;
    var free = start.Options.Single(o => o.OptionId == "help");
    free.Effects[0].Amount = freeGold;
    free.Effects.Add(new ContentAction
    {
        Kind = "grant_card", Amount = 1,
        Content = new ContentReference { PackageId = id, Kind = "card", ContentId = "pool_guard" }
    });
    free.Description = $"不付金币，获得 {freeGold} 金币及「{theme}护符」。";
    story.Pages.Single(p => p.PageId == "rest").Text = theme + "路线：你喝完了汤。";
    story.Pages.Single(p => p.PageId == "yard").Text = theme + "路线：搬货后收到了酬金和护符。";
    story.Pages.Single(p => p.PageId == "road").Text = theme + "验收结束：你继续前进。";

    var pkg = new ContentPackage
    {
        SchemaVersion = 3, PackageId = id, Name = theme + "角色与事件验收包",
        Characters = new()
        {
            new() { CharacterId = "traveler", Title = theme + "旅人", Description = "部署隔离验收样本。",
                BaseCharacter = "Ironclad", StartingHp = startingHp, StartingGold = startingGold,
                UseBaseStartingDeck = false, UseBaseStartingRelics = false,
                StartingDeck = new() { new() { CardId = "starter_hit", Count = deckCount } },
                StartingRelics = new() { "starter_charm" } }
        },
        Cards = new()
        {
            new() { CardId = "starter_hit", Title = theme + "打击", CharacterId = "traveler", Type = "Attack", Cost = 1,
                Effects = new() { new() { Kind = "damage", Amount = strike, UpgradedAmount = strike + 3 } } },
            new() { CardId = "pool_guard", Title = theme + "护符", CharacterId = "traveler", Type = "Skill", Cost = 1,
                Effects = new() { new() { Kind = "block", Amount = block, UpgradedAmount = block + 3 } } }
        },
        Relics = new()
        {
            new() { RelicId = "starter_charm", Title = theme + "徽章", Description = $"每场战斗开始时获得 {relicBlock} 点格挡。",
                Rules = new() { new() { Trigger = "combat_start", OncePerCombat = true,
                    Effects = new() { new() { Kind = "block", Amount = relicBlock } } } } }
        },
        Events = new() { story }
    };
    pkg.Validate();
    return pkg;
}

static IEnumerable<(string Category, string Id)> LocalIds(ContentPackage p)
{
    foreach (var c in p.Cards) yield return ("Cards", c.CardId);
    foreach (var r in p.Relics) yield return ("Relics", r.RelicId);
    foreach (var e in p.Events) yield return ("Events", e.EventId);
    foreach (var c in p.Characters)
    {
        yield return ("Characters", c.CharacterId);
        yield return ("CardPools", c.CharacterId);
    }
}

// Frozen fixture identities in their emitted metadata order. Do not derive them
// by calling PackageExporter (or by hashing IDs at test time): the fixture is the
// independent compatibility oracle for these existing sample model names.
static (string Category, string Id, string Name)[] GoldenModels(string packageId) => packageId switch
{
    "accept_story_a" => new (string, string, string)[]
    {
        ("Cards", "pool_guard", "Custom638056CC63A810980EE3B91DCC205A8D5528D0EECAFFBC3B5F3E52B7C24FE6EC"),
        ("Cards", "starter_hit", "Custom635F3AE999FCF13CEEAA5C7995B20E61C31B5545137AA1DB3B922CF776C08FBF"),
        ("Relics", "starter_charm", "CustomE8F9E2A2F27DFD922151B34711BBF8E4F9862A19169B4B3C5723ABEAD12A95C3"),
        ("Events", "waystation", "Custom1629268533EAA3D3C8E5E2781A8A963C27FF4BF05B75C94487ADF217FB404D24"),
        ("Characters", "traveler", "Custom7623BF268976CBA583E724B41F6D800EC29612785757338311EE2C7100BBA546"),
        ("CardPools", "traveler", "CustomB2F1FEF947AEC3E15D16D6CEBED9D2D41D37BFB3B4DBCD901EBC29CEE484A7C1"),
    },
    "accept_story_b" => new (string, string, string)[]
    {
        ("Cards", "pool_guard", "Custom2015065B77BFE3A077BA3F66DE9EA04AADC0F101C71CF855D2C0D229CA639C58"),
        ("Cards", "starter_hit", "Custom97B1CA7AEBEACFF1687A048EB7173CFE9A9B1D0B6CAC6AFA3D098307AF6D527B"),
        ("Relics", "starter_charm", "Custom637A6F575E77C6B787A23327206D4E8E74E01A20D06BE14D4F64F217E12BA4C9"),
        ("Events", "waystation", "CustomC56D1742698E6A3C2CE39CEB3DD167E8A047295BB44914CCDDE155BDF084D955"),
        ("Characters", "traveler", "Custom85B8B6BED336164C04DB595684E8D5F22F0CD02431D6F68B23F813377FD3175E"),
        ("CardPools", "traveler", "Custom5343C5275C26209909AF89A074ACB3EC2EE374F9ED91771309A2EE7A4C6FD2F8"),
    },
    _ => throw new InvalidDataException("No stable model fixture for " + packageId),
};

static HashSet<string> Verify(ContentPackage p, byte[] data, HashSet<string> templateRefs)
{
    string id = "Sts2Content_" + p.PackageId;
    string prefix = id + "/";
    using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
    string[] expectedFiles = { id + ".dll", id + ".json", "content.json", "README.txt" };
    Check(zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal)
        .SequenceEqual(expectedFiles.Select(f => prefix + f).Order(StringComparer.Ordinal)), "Unexpected ZIP entries.");
    using var ms = zip.GetEntry(prefix + id + ".json")!.Open();
    using var manifest = JsonDocument.Parse(ms);
    var m = manifest.RootElement;
    Check(m.GetProperty("id").GetString() == id && m.GetProperty("name").GetString() == p.Name &&
        m.GetProperty("has_dll").GetBoolean() && !m.GetProperty("has_pck").GetBoolean() &&
        m.GetProperty("dependencies").GetArrayLength() == 0 &&
        m.GetProperty("min_game_version").GetString() == "0.114.0", "Invalid manifest; samples require min_game_version 0.114.0.");
    using var sideFile = zip.GetEntry(prefix + "content.json")!.Open();
    var side = JsonSerializer.Deserialize<ContentPackage>(sideFile)!;
    using var dllFile = zip.GetEntry(prefix + id + ".dll")!.Open();
    using var buf = new MemoryStream();
    dllFile.CopyTo(buf);
    buf.Position = 0;
    using var asm = AssemblyDefinition.ReadAssembly(buf);
    Check(asm.Name.Name == id && asm.MainModule.Name == id + ".dll", "Invalid assembly name.");
    Check(CheckReferences(asm.MainModule).SetEquals(templateRefs), "Export changes the runtime assembly references.");
    var embeddedResources = asm.MainModule.Resources.OfType<EmbeddedResource>().ToDictionary(r => r.Name, StringComparer.Ordinal);
    var expectedResources = new HashSet<string>(StringComparer.Ordinal) { "content.json" };
    foreach (var asset in p.Assets) expectedResources.Add("assets/" + asset.FileName);
    Check(asm.MainModule.Resources.Count == embeddedResources.Count && embeddedResources.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expectedResources),
        "Unexpected DLL resources; only content.json and declared assets/*.png are allowed.");
    foreach (var asset in p.Assets)
    {
        var assetBytes = embeddedResources["assets/" + asset.FileName].GetResourceData();
        PngAssetGuard.ValidatePngBytes(assetBytes, out _, out _);
        Check(PngAssetGuard.ComputeSha256Hex(assetBytes) == asset.Sha256, "Embedded asset SHA256 mismatch: " + asset.FileName);
    }
    var embedded = embeddedResources["content.json"];
    var restored = JsonSerializer.Deserialize<ContentPackage>(embedded.GetResourceData())!;
    side.Validate();
    restored.Validate();
    string expectedJson = JsonSerializer.Serialize(p);
    Check(JsonSerializer.Serialize(side) == expectedJson && JsonSerializer.Serialize(restored) == expectedJson, "Exported project content differs.");
    var known = LocalIds(p).ToHashSet();
    var names = new HashSet<string>(StringComparer.Ordinal);
    var golden = GoldenModels(p.PackageId);
    int position = 0;
    foreach (var t in asm.MainModule.Types.Where(t => t.Namespace.StartsWith("Sts2ContentRuntime.", StringComparison.Ordinal)))
    {
        string suffix = t.Namespace["Sts2ContentRuntime.".Length..];
        var (baseType, baseCtor) = ExpectedBase(asm.MainModule, suffix);
        Check(t is { IsClass: true, IsAbstract: false, IsSealed: true } &&
            t.BaseType is TypeDefinition parent && ReferenceEquals(parent, baseType),
            "Generated model must inherit the matching in-module base: " + t.FullName);
        var ctor = t.Methods.Single(m => m.IsConstructor);
        Check(ctor is { IsPublic: true, IsStatic: false, HasBody: true } && ctor.Parameters.Count == 0,
            "Generated model lacks the expected public parameterless constructor: " + t.FullName);
        var il = ctor.Body.Instructions;
        Check(il.Count == 4 && il[0].OpCode == OpCodes.Ldarg_0 &&
            il[1].OpCode == OpCodes.Ldstr && il[1].Operand is string &&
            il[2].OpCode == OpCodes.Call && il[2].Operand is MethodDefinition called && ReferenceEquals(called, baseCtor) &&
            il[3].OpCode == OpCodes.Ret, "Generated constructor does not pass the content ID to the expected in-module base: " + t.FullName);
        string localId = (string)il[1].Operand;
        Check(position < golden.Length, "Unexpected generated model: " + t.FullName);
        var expected = golden[position++];
        Check((suffix, localId, t.Name) == expected,
            $"Golden model mismatch for {p.PackageId} at position {position}: " +
            $"expected {expected.Category}/{expected.Id}/{expected.Name}, actual {suffix}/{localId}/{t.Name}.");
        Check(known.Remove((suffix, localId)) && names.Add(t.FullName), "Unexpected or duplicate generated model.");
    }
    Check(known.Count == 0 && position == golden.Length, "Missing generated models.");
    return names;
}

static string AcceptanceNotes(ContentPackage a, ContentPackage b)
{
    string Row(ContentPackage p)
    {
        var c = p.Characters.Single();
        var card = p.Cards.Single(x => x.CardId == "starter_hit");
        var pool = p.Cards.Single(x => x.CardId == "pool_guard");
        var relic = p.Relics.Single();
        var e = p.Events.Single();
        var start = e.Pages.Single(x => x.PageId == e.InitialPageId);
        var paid = start.Options.Single(o => o.OptionId == "buy_soup");
        var free = start.Options.Single(o => o.OptionId == "help");
        return $"| {p.PackageId} | {c.Title} | {c.StartingHp} / {c.StartingGold} | {c.StartingDeck.Single().Count} 张{card.Title}，每张 {card.Effects[0].Amount} 伤害 | {relic.Title}，战斗开始 +{relic.Rules[0].Effects[0].Amount} 格挡 | {e.Title}：−{paid.Effects[0].Amount} 金币、+{paid.Effects[1].Amount} 生命 | +{free.Effects[0].Amount} 金币、1 张{pool.Title}（{pool.Effects[0].Amount} 格挡） |";
    }
    return """
# STS2 Windows 真机待验收样本

这两个 ZIP 已做结构校验，并非游戏通过记录。需在独立测试档、与模板编译一致的游戏版本（最低 0.114.0）上手工验收；勿用于主档。

| 包 | 角色 | 开局生命 / 金币 | 初始牌组 | 初始遗物 | 付费路线 | 免费路线 |
|---|---|---|---|---|---|---|
""" + "\n" + Row(a) + "\n" + Row(b) + "\n\n" + """
1. 使用测试档的备份；不要用主档。禁用编辑器及无关 MOD，仅启用包 A，完全退出并重启游戏。先确认开局值、牌数和遗物（在任何改变开局资源的选择前核对），实打一张牌，记下角色、初始牌、遗物和奖励池内容。
2. 遇到对应验收驿站，用分开的测试流程分别选择付费、免费和直接离开。付费需有足额金币，建议先受伤以便看见未被最大生命截断的回血；金币不足时观察付费项不能触发。免费分支要出现独立后续页、金币和同包护符；付费分支要出现另一后续页。两条后续路线从各自页面进入终止页；直接离开不应有代价或奖励。若没遇到事件则标记未验，不算通过。
3. 在游戏支持的保存节点保存，两份独立档分别退出至桌面再以相同 MOD 集合重启续档。确认角色、牌组、遗物和已到账奖励仍属于正确的包，且不重复发放。不要假设事件对话中的每一页都是存档点。
4. 在新的隔离档单独测试 B，再同时启用 A 与 B 完全重启。分别开局和续档，检查不会因共享局部 ID 串角色、牌、遗物、奖励或事件。有一包未实际进游戏或某个断言未观察到，就记录为未验。
5. 保留完整错误日志、当前游戏构建号、实际模板来源和出错图。测试当前档仍使用的内容时，不要更改包/角色/卡/遗物/事件 ID，不要卸载包，不要覆盖主档。

ZIP 中只含生成的 MOD DLL、清单、内容 JSON 与说明。角色使用游戏内置资源，包不分发游戏文件。SHA256SUMS.txt 记录本次 ZIP 哈希；重新生成的 DLL 有新的 MVID，不保证 ZIP 字节相同。
""";
}
