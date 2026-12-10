using System.Text.Json;
using STS2EditorMobile;
using STS2EditorMobile.Content;
int passed=0;
void Check(bool valid,string name) { if(!valid)throw new Exception(name);Console.WriteLine("PASS "+name);passed++; }
void Reject(Action action,string name) { try{action();}catch{Check(true,name);return;}throw new Exception("Accepted: "+name); }
ContentPackage baseline=new(){SchemaVersion=3,PackageId="smoke_pack",Name="Smoke",Cards=new(){new(){CardId="first",Title="First",Effects=new(){new()}}}};
baseline.Validate();string original=ContentAgent.Fingerprint(baseline);
ContentPackage Stage(string json){using var doc=JsonDocument.Parse(json);return ContentAgent.Stage(baseline,doc.RootElement);}
var changed=Stage("""{"changes":[{"kind":"card","data":{"CardId":"first","Title":"Changed","Effects":[{"Kind":"block","Amount":8,"UpgradedAmount":11}]}}]}""");
Check(changed.Cards[0].Title=="Changed"&&changed.Cards.Count==1,"existing ID updates rather than appends");
Check(ContentAgent.Fingerprint(baseline)==original,"candidate cannot mutate baseline");
var added=Stage("""{"changes":[{"kind":"character","data":{"CharacterId":"hero","Title":"Hero"}},{"kind":"card","data":{"CardId":"owned","Title":"Owned","CharacterId":"hero","Effects":[{}]}}]}""");
Check(added.Characters.Count==1&&added.Cards.Count==2,"atomic cross-reference character and card batch");
Reject(()=>Stage("""{"changes":[{"kind":"card","data":{"CardId":"bad","Title":"Bad","Cost":99,"Effects":[{}]}}]}"""),"reject invalid cost");
Reject(()=>Stage("""{"changes":[{"kind":"card","data":{"CardId":"bad","Title":"Bad","RunScript":"x","Effects":[{}]}}]}"""),"reject unknown property or script field");
Reject(()=>Stage("""{"changes":[{"kind":"file","data":{"Path":"x"}}]}"""),"reject non-content tool target");
Reject(()=>Stage("""{"changes":[{"kind":"card","data":{"CardId":"bad","Title":"Bad","CharacterId":"missing","Effects":[{}]}}]}"""),"reject broken reference");
Reject(()=>Stage("""{"changes":[{"kind":"card","data":{"CardId":"first","Title":"A","Effects":[{}]}},{"kind":"card","data":{"CardId":"first","Title":"B","Effects":[{}]}}]}"""),"reject duplicate changes");
Check(ContentAgent.Fingerprint(baseline)==original,"rejected changes leave baseline intact");
Check(ContentAgent.Endpoint("https://example.com/v1/chat/completions").Scheme=="https","accept full HTTPS endpoint");
foreach(var url in new[]{"http://example.com/v1","https://user:secret@example.com/v1","https://example.com/v1?key=secret","https://example.com/v1#secret"})Reject(()=>ContentAgent.Endpoint(url),"reject unsafe endpoint "+url.Split(':')[0]);
var clone=ContentAgent.Clone(baseline);clone.Cards[0].Effects[0].Amount=33;
Check(baseline.Cards[0].Effects[0].Amount!=33,"deep clone isolates nested effects");
using var cancelled=new CancellationTokenSource();cancelled.Cancel();
try { await new ContentAgent().Run(new("https://example.invalid/v1/chat/completions","smoke",""),baseline,"make card",_=>{},cancelled.Token);throw new Exception("Ignored cancellation"); }
catch(OperationCanceledException){Check(true,"pre-cancelled request never sends network call");}
Console.WriteLine($"RESULT {passed} PASS; no game or model network requests executed.");
