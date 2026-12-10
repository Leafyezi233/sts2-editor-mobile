using System.IO.Compression;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;
using STS2EditorMobile.Content;
using Sts2ContentExport;
using EventDefinition = STS2EditorMobile.Content.EventDefinition;

static void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException(label);
    Console.WriteLine("PASS " + label);
}

static ContentPackage Package() => new()
{
    SchemaVersion = 3, PackageId = "event_smoke", Name = "事件编辑试验包",
    Events = new() { EventExample.Create("mist_inn") }
};

static EventPageDefinition Page(EventDefinition ev, string id) => ev.Pages.Single(p => p.PageId == id);
static EventOptionDefinition Buy(EventDefinition ev) => Page(ev, "start").Options.Single(o => o.OptionId == "buy_soup");

static void Reject(string caseName, Action<EventDefinition> edit, params string[] expected)
{
    var pkg = Package();
    edit(pkg.Events[0]);
    try { pkg.Validate(); }
    catch (ArgumentException e)
    {
        Check(e.Message.Contains("mist_inn", StringComparison.Ordinal) &&
            expected.All(s => e.Message.Contains(s, StringComparison.Ordinal)), caseName + ": " + e.Message);
        return;
    }
    throw new InvalidOperationException("Unexpected success: " + caseName);
}

var original = Package();
original.Validate();
var sample = original.Events[0];
var start = Page(sample, "start");
var accessibleAtZeroGold = start.Options.Where(o => o.RequiredGold <= 0).Select(o => o.OptionId).ToArray();
Check(sample.Pages.Count == 4 && sample.InitialPageId == "start" && accessibleAtZeroGold.SequenceEqual(new[] { "help", "leave" }) &&
    start.Options.Single(o => o.OptionId == "leave").EndEvent, "template has free route and immediate safe exit");
var paid = Buy(sample);
var free = start.Options.Single(o => o.OptionId == "help");
Check(paid.RequiredGold == 15 && paid.Effects.Select(a => (a.Kind, a.Amount)).SequenceEqual(new[] { ("pay_gold", 15), ("heal", 8) }) &&
    free.Effects.Select(a => (a.Kind, a.Amount)).SequenceEqual(new[] { ("gold", 6) }) &&
    paid.NextPageId == "rest" && free.NextPageId == "yard" &&
    new[] { paid, free }.All(o => !o.EndEvent && Page(sample, Page(sample, o.NextPageId).Options.Single().NextPageId).IsEnd),
    "paid and free branch data reach distinct follow-up pages and converge at terminal page (not gameplay)");

Reject("missing target", ev => Buy(ev).NextPageId = "", "start", "buy_soup", "跳转目标", "\"\"");
Reject("null target", ev => Buy(ev).NextPageId = null!, "start", "buy_soup", "跳转目标", "空值");
Reject("malformed target", ev => Buy(ev).NextPageId = "Rest!", "start", "buy_soup", "Rest!");
Reject("missing page", ev => Buy(ev).NextPageId = "missing", "start", "buy_soup", "missing", "找不到");
Reject("end plus jump", ev => Buy(ev).EndEvent = true, "start", "buy_soup", "rest", "结束事件");
Reject("wrong start", ev => ev.InitialPageId = "bad_start", "找不到起始页", "bad_start");
Reject("cycle", ev => Page(ev, "rest").Options[0].NextPageId = "start", "rest", "head_out", "start", "回环");
Reject("unreachable", ev => ev.Pages.Add(new() { PageId = "orphan", Text = "从未到此", IsEnd = true }), "start", "orphan", "无法到达");
Reject("no free option", ev =>
{
    var opts = Page(ev, "start").Options;
    opts[1].RequiredGold = 7;
    opts[2].Effects.Add(new() { Kind = "lose_hp", Amount = 2 });
}, "免费选项", "help", "7", "leave", "lose_hp 2");
Reject("short gold threshold", ev => Buy(ev).RequiredGold = 14, "start", "buy_soup", "14", "15");
Reject("cost after reward", ev => Buy(ev).Effects.Reverse(), "start", "buy_soup", "第 2 个效果", "pay_gold 15", "第 1 个奖励");
Reject("unsupported action", ev => Buy(ev).Effects[1].Kind = "unknown_action", "start", "buy_soup", "unknown_action");
Reject("empty action reference", ev => Buy(ev).Effects[1] = new() { Kind = "grant_card", Amount = 1 },
    "start", "buy_soup", "第 2 个效果", "缺少内容引用");
Reject("foreign reference", ev => Buy(ev).Effects[1] = new()
{
    Kind = "grant_card", Amount = 1, Content = new() { PackageId = "wrong_pkg", ContentId = "lost_card", Kind = "card" }
}, "start", "buy_soup", "wrong_pkg", "event_smoke", "lost_card");
Reject("missing in-package reference", ev => Buy(ev).Effects[1] = new()
{
    Kind = "grant_relic", Amount = 1, Content = new() { PackageId = "event_smoke", ContentId = "lost_relic", Kind = "relic" }
}, "start", "buy_soup", "lost_relic", "找不到引用");

var candidate = JsonSerializer.Deserialize<ContentPackage>(JsonSerializer.Serialize(original))!;
var edit = candidate.Events.Single(e => e.EventId == "mist_inn");
edit.Title = "雾中的新驿站";
Page(edit, "rest").PageId = "warm_room";
Page(edit, "warm_room").Text = "热汤见底。";
Buy(edit).NextPageId = "warm_room";
Buy(edit).RequiredGold = 18;
Buy(edit).Effects[0].Amount = 18;
Page(edit, "yard").Options[0].Title = "挥手告别";
candidate.Validate();
Check(original.Events.Single().Title != edit.Title && Buy(original.Events.Single()).NextPageId == "rest",
    "editing a copy cannot mutate the original draft");

static byte[] BuildCecilFixture()
{
    using var fixture = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("EventSmokeFixture", new Version(1, 0)),
        "EventSmokeFixture.dll", ModuleKind.Dll);
    var module = fixture.MainModule;
    var type = new TypeDefinition("Sts2ContentRuntime", "DefinedEvent", TypeAttributes.Public | TypeAttributes.Abstract, module.TypeSystem.Object);
    var ctor = new MethodDefinition(".ctor", MethodAttributes.Family | MethodAttributes.HideBySig |
        MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, module.TypeSystem.Void);
    ctor.Parameters.Add(new ParameterDefinition("contentId", ParameterAttributes.None, module.TypeSystem.String));
    var il = ctor.Body.GetILProcessor();
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Call, module.ImportReference(typeof(object).GetConstructor(Type.EmptyTypes)));
    il.Emit(OpCodes.Ret);
    type.Methods.Add(ctor);
    module.Types.Add(type);
    using var output = new MemoryStream();
    fixture.Write(output);
    return output.ToArray();
}

bool realTemplate = args.Length > 0;
byte[] template = realTemplate ? File.ReadAllBytes(args[0]) : BuildCecilFixture();
using var zip = new ZipArchive(new MemoryStream(PackageExporter.BuildModZip(candidate, template)), ZipArchiveMode.Read);
const string folder = "Sts2Content_event_smoke/";
using var manifest = JsonDocument.Parse(zip.GetEntry(folder + "Sts2Content_event_smoke.json")!.Open());
Check(manifest.RootElement.GetProperty("id").GetString() == "Sts2Content_event_smoke", "exported ZIP includes matching manifest");
using var contentFile = zip.GetEntry(folder + "content.json")!.Open();
var sidecar = JsonSerializer.Deserialize<ContentPackage>(contentFile)!;
sidecar.Validate();
using var dllFile = zip.GetEntry(folder + "Sts2Content_event_smoke.dll")!.Open();
using var dll = new MemoryStream();
dllFile.CopyTo(dll);
dll.Position = 0;
using var assembly = AssemblyDefinition.ReadAssembly(dll);
var embedded = (EmbeddedResource)assembly.MainModule.Resources.Single(r => r.Name == "content.json");
var restored = JsonSerializer.Deserialize<ContentPackage>(embedded.GetResourceData())!;
restored.Validate();
string expectedGraph = JsonSerializer.Serialize(candidate);
Check(JsonSerializer.Serialize(sidecar) == expectedGraph && JsonSerializer.Serialize(restored) == expectedGraph,
    "complete edited graph survives sidecar and embedded JSON round-trip");
var generated = assembly.MainModule.Types.Single(t => t.Namespace == "Sts2ContentRuntime.Events");
using var before = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(original, template)));
Check(generated.FullName == before.MainModule.Types.Single(t => t.Namespace == "Sts2ContentRuntime.Events").FullName &&
    generated.Methods.Single(m => m.IsConstructor).Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && Equals(i.Operand, edit.EventId)),
    "editing keeps the generated event type and constructor event ID stable");
Console.WriteLine(realTemplate ? "Structural checks with supplied DLL; no game or Godot loaded."
    : "Structural checks using a synthetic Cecil template; no game, game DLL or Godot loaded.");
