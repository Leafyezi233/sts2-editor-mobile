using System.Reflection;
using System.Reflection.Emit;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.RelicPools;
using Sts2ContentRuntime;

static void Check(bool yes, string test)
{
    if (!yes) throw new InvalidOperationException(test);
    Console.WriteLine("PASS " + test);
}
static bool Throws<T>(Action action) where T : Exception
{
    try { action(); return false; }
    catch (T) { return true; }
}
var ironclad = new Ironclad();
var ironPool = new IroncladCardPool();
var sharedRelics = new SharedRelicPool();
var game = typeof(Ironclad).Assembly;
var other = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("FixtureExternalMod"), AssemblyBuilderAccess.Run)
    .DefineDynamicModule("FixtureExternalMod");
object SameNameAs(object real) =>
    Activator.CreateInstance(other.DefineType(real.GetType().FullName!, TypeAttributes.Public).CreateType()!)!;

var fakeIronclad = SameNameAs(ironclad);
var fakeIronPool = SameNameAs(ironPool);
var fakeSharedRelics = SameNameAs(sharedRelics);
Check(fakeIronclad.GetType().FullName == ironclad.GetType().FullName && fakeIronclad.GetType().Assembly != game,
    "fixture external mod truly has same full CLR name");
Check(ReferenceEquals(ironclad, NativeTemplateSelector.Character(game, new object[] {
    fakeIronclad, new FixtureSameAssembly.Ironclad(), new FixtureSameAssembly.IroncladSubclass(), ironclad }, "Ironclad")),
    "character template rejects external match, wrong namespace and native-type subclass");
Check(ReferenceEquals(ironPool, NativeTemplateSelector.CharacterPool(game,
    new object[] { fakeIronPool, new FixtureSameAssembly.IroncladCardPool(), ironPool }, "Ironclad")),
    "character pool lookup rejects duplicate same-name external pool");
Check(ReferenceEquals(ironPool, NativeTemplateSelector.CardPool(game, new object[] { fakeIronPool, ironPool }, "IroncladCardPool")),
    "ordinary card assignment ignores external name collision");
Check(NativeTemplateSelector.IsSharedRelicPool(game, sharedRelics)
    && !NativeTemplateSelector.IsSharedRelicPool(game, fakeSharedRelics)
    && !NativeTemplateSelector.IsSharedRelicPool(game, new FixtureSameAssembly.SharedRelicPool())
    && !NativeTemplateSelector.IsSharedRelicPool(game, new FixtureSameAssembly.SharedSubclass()),
    "relic injection only accepts the game assembly's exact shared pool");
Check(NativeTemplateSelector.SameRuntimePoolType(new IroncladCardPool(), ironPool)
    && !NativeTemplateSelector.SameRuntimePoolType(ironPool, fakeIronPool),
    "pool injection rejects a third-party type even if a model ID matches");
Check(Throws<InvalidOperationException>(() => NativeTemplateSelector.Character(game, new[] { fakeIronclad }, "Ironclad"))
    && Throws<InvalidOperationException>(() => NativeTemplateSelector.CardPool(game, new[] { fakeIronPool }, "IroncladCardPool")),
    "no external fallback when the native instance is missing");
Check(Throws<InvalidOperationException>(() => NativeTemplateSelector.Character(game, new[] { ironclad, new Ironclad() }, "Ironclad")),
    "two actual candidates of the native type fail closed");
Check(Throws<ArgumentException>(() => NativeTemplateSelector.Character(game, new[] { ironclad }, "ironclad"))
    && Throws<ArgumentException>(() => NativeTemplateSelector.CharacterPool(game, new[] { ironPool }, "Unknown")),
    "unsupported declared template names do not enter type lookup");

object[] characters = [ironclad, new Silent(), new Defect(), new Regent(), new Necrobinder()];
object[] pools = [ironPool, new SilentCardPool(), new DefectCardPool(), new RegentCardPool(), new NecrobinderCardPool(), new ColorlessCardPool()];
for (int i = 0; i < characters.Length; i++)
{
    var name = characters[i].GetType().Name;
    Check(ReferenceEquals(characters[i], NativeTemplateSelector.Character(game, characters, name))
        && ReferenceEquals(pools[i], NativeTemplateSelector.CharacterPool(game, pools, name)),
        "exact stock template and pool remain valid: " + name);
}
Check(ReferenceEquals(pools[^1], NativeTemplateSelector.CardPool(game, pools, "ColorlessCardPool")),
    "exact ColorlessCardPool remains valid");
