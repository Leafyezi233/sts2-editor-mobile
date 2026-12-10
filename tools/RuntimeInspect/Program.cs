using Mono.Cecil;
using var a=AssemblyDefinition.ReadAssembly(args[0]);
foreach(var t in a.MainModule.Types.Where(t=>args.Skip(1).Any(f=>t.Name==f))) {
 Console.WriteLine(t.FullName);
 foreach(var f in t.Fields) Console.WriteLine("FIELD "+f.Attributes+" "+f.Name);
 foreach(var m in t.Methods.Where(m=>m.Name is ".ctor" or "Init" or "get_AllCards" or "get_ShouldShowInCardLibrary" or "Inject" or "GetCardPool" || m.Name.Contains("Card" ) && t.Name.Contains("Library"))) {
 Console.WriteLine(m.FullName); if(m.HasBody) foreach(var i in m.Body.Instructions) Console.WriteLine(i);
 }
}
