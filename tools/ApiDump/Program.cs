using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

// usage: ApiDump <dll> [filter]
var dll = args[0];
var filter = args.Length > 1 ? args[1] : "";

using var fs = File.OpenRead(dll);
using var pe = new PEReader(fs);
var md = pe.GetMetadataReader();

string TypeName(TypeDefinitionHandle h)
{
    var td = md.GetTypeDefinition(h);
    var ns = md.GetString(td.Namespace);
    var nm = md.GetString(td.Name);
    return string.IsNullOrEmpty(ns) ? nm : ns + "." + nm;
}

if (filter.Length == 0)
{
    var names = new List<string>();
    foreach (var h in md.TypeDefinitions)
    {
        var td = md.GetTypeDefinition(h);
        if ((td.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public)
            names.Add(TypeName(h));
    }
    names.Sort(StringComparer.Ordinal);
    foreach (var n in names) Console.WriteLine(n);
    Console.Error.WriteLine($"TYPES={names.Count}");
    return;
}

foreach (var h in md.TypeDefinitions)
{
    var full = TypeName(h);
    if (!full.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
    var td = md.GetTypeDefinition(h);
    Console.WriteLine($"===== {full} =====");
    foreach (var fh in td.GetFields())
    {
        var f = md.GetFieldDefinition(fh);
        var fa = f.Attributes;
        if ((fa & FieldAttributes.Public) == 0 && (fa & FieldAttributes.Assembly) == 0) continue;
        Console.WriteLine($"  field {md.GetString(f.Name)} : {f.DecodeSignature(new SigProvider(), null)}");
    }
    foreach (var mh in td.GetMethods())
    {
        var m = md.GetMethodDefinition(mh);
        if ((m.Attributes & MethodAttributes.Public) == 0) continue;
        var sig = m.DecodeSignature(new SigProvider(), null);
        Console.WriteLine($"  method {md.GetString(m.Name)}({string.Join(", ", sig.ParameterTypes)}) : {sig.ReturnType}");
    }
    foreach (var ph in td.GetProperties())
    {
        var p = md.GetPropertyDefinition(ph);
        var sig = p.DecodeSignature(new SigProvider(), null);
        Console.WriteLine($"  prop {md.GetString(p.Name)} : {sig.ReturnType}");
    }
}

class SigProvider : ISignatureTypeProvider<string, object?>
{
    public string GetArrayType(string e, ArrayShape s) => e + "[]";
    public string GetByReferenceType(string e) => e + "&";
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
    public string GetGenericInstantiation(string g, System.Collections.Immutable.ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericMethodParameter(object? c, int i) => "!!" + i;
    public string GetGenericTypeParameter(object? c, int i) => "!" + i;
    public string GetModifiedType(string m, string u, bool r) => u;
    public string GetPinnedType(string e) => e;
    public string GetPointerType(string e) => e + "*";
    public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString();
    public string GetSZArrayType(string e) => e + "[]";
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte raw) => r.GetString(r.GetTypeDefinition(h).Name);
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte raw) => r.GetString(r.GetTypeReference(h).Name);
    public string GetTypeFromSpecification(MetadataReader r, object? c, TypeSpecificationHandle h, byte raw) => "spec";
}
