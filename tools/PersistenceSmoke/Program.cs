using System.Text.Json;
using STS2EditorMobile;
var root = Path.Combine(Path.GetTempPath(), "sts2-persistence-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var path = Path.Combine(root, "data.json");
var options = new JsonSerializerOptions();
void Validate(Dictionary<string, string> value) { if (!value.ContainsKey("description")) throw new InvalidDataException("invalid document"); }
Dictionary<string,string> Load() => SafeJsonFile.Load(path, () => new Dictionary<string,string> { ["description"]="" }, options, Validate);
void Save(string description) => SafeJsonFile.Save(path, new Dictionary<string,string> { ["description"]=description }, options, Validate);
int count=0;
void Check(bool value,string name) { if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);count++; }
void Fails(Action action,string name) { bool failed=false;try{action();}catch{failed=true;}Check(failed,name); }
try {
 Check(Load()["description"]=="","missing file is empty");
 Save("first");Check(Load()["description"]=="first","first save roundtrip");
 Save("updated");Check(Load()["description"]=="updated","update persists without added IDs");
 Check(JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(path+".bak"))["description"]=="first","backup is previous complete document");
 Check(SafeJsonFile.SavedDescription("custom","custom","custom")=="custom","unchanged override survives resave");
 Check(SafeJsonFile.SavedDescription("old","old","new")=="new","edited override replaces prior");
 Check(SafeJsonFile.SavedDescription(null,"vanilla","vanilla")==null,"unmodified vanilla not overridden");
 File.WriteAllText(path,"{broken");Fails(()=>Load(),"corrupt load propagates");Fails(()=>Save("overwrite"),"corrupt save refused");Check(File.ReadAllText(path)=="{broken","corrupt original preserved");
 File.WriteAllText(path,"null");Fails(()=>Load(),"null document refused");Fails(()=>Save("overwrite"),"null overwrite refused");
 File.WriteAllText(path,"{}");Fails(()=>Load(),"invalid shape refused");Fails(()=>Save("overwrite"),"invalid shape overwrite refused");
 File.WriteAllText(path,"{broken");Check(!Directory.EnumerateFiles(root,"*.tmp").Any(),"no staging leftovers");
 Console.WriteLine($"{count} PASS");
} finally { Directory.Delete(root,true); }
