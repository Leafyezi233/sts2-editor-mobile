using STS2EditorMobile.Content;
using Sts2ContentExport;
var template=File.ReadAllBytes(args[0]);
Directory.CreateDirectory(args[1]);
foreach(var second in new[]{false,true})
{
    var id=second ? "accept_beta" : "accept_alpha";
    var package=new ContentPackage { PackageId=id,Name=second ? "验收 B · 守备" : "验收 A · 攻击",Cards=new(){new(){
        CardId="probe",Title=second ? "验收B：守备" : "验收A：攻击",Cost=1,UpgradedCost=0,
        Type=second ? "Skill" : "Attack",Rarity="Common",Pool="IroncladCardPool",
        Keywords=new(){"Innate"},Effects=second ? new(){new(){Kind="block",Amount=7,UpgradedAmount=10},new(){Kind="strength",Amount=1,UpgradedAmount=2}} : new(){new(){Kind="damage",Amount=6,UpgradedAmount=9},new(){Kind="weak",Amount=1,UpgradedAmount=2}}
    }}};
    var path=Path.Combine(args[1],id+".zip");
    if(File.Exists(path)) throw new IOException("Refusing overwrite: "+path);
    File.WriteAllBytes(path,PackageExporter.BuildModZip(package,template));
    Console.WriteLine("Created "+path);
}
