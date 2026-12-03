// Lists the types and members of a .NET assembly without loading or running it (System.Reflection.Metadata).
// Usage: TypeDump <assembly.dll> [type-name-regex] [--members]
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

if (args.Length < 1) { Console.WriteLine("TypeDump <assembly.dll> [type-regex] [--members]"); return; }
var filter = args.Length > 1 && !args[1].StartsWith("--") ? new Regex(args[1]) : null;
bool members = args.Contains("--members");
using var fs = File.OpenRead(args[0]);
using var pe = new PEReader(fs);
var md = pe.GetMetadataReader();
var provider = new SigProvider(md);
foreach (var th in md.TypeDefinitions)
{
    var t = md.GetTypeDefinition(th);
    string name = md.GetString(t.Name), ns = md.GetString(t.Namespace);
    string full = string.IsNullOrEmpty(ns) ? name : ns + "." + name;
    if (filter != null && !filter.IsMatch(full)) continue;
    string baseName = t.BaseType.IsNil ? "" : " : " + SigProvider.Name(md, t.BaseType);
    Console.WriteLine($"type {full}{baseName}");
    if (!members) continue;
    foreach (var fh in t.GetFields())
    {
        var f = md.GetFieldDefinition(fh);
        string ty; try { ty = f.DecodeSignature(provider, null); } catch { ty = "?"; }
        Console.WriteLine($"  field {((f.Attributes & System.Reflection.FieldAttributes.Static) != 0 ? "static " : "")}{ty} {md.GetString(f.Name)}");
    }
    foreach (var ph in t.GetProperties())
        Console.WriteLine($"  prop {md.GetString(md.GetPropertyDefinition(ph).Name)}");
    foreach (var mh in t.GetMethods())
    {
        var m = md.GetMethodDefinition(mh);
        string sig;
        try { var s = m.DecodeSignature(provider, null); sig = $"{s.ReturnType} {md.GetString(m.Name)}({string.Join(", ", s.ParameterTypes)})"; }
        catch { sig = md.GetString(m.Name) + "(?)"; }
        Console.WriteLine($"  method {((m.Attributes & System.Reflection.MethodAttributes.Static) != 0 ? "static " : "")}{sig}");
    }
}

class SigProvider : ISignatureTypeProvider<string, object>
{
    readonly MetadataReader md;
    public SigProvider(MetadataReader md) { this.md = md; }
    public static string Name(MetadataReader md, EntityHandle h)
    {
        switch (h.Kind)
        {
            case HandleKind.TypeDefinition: return md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)h).Name);
            case HandleKind.TypeReference: return md.GetString(md.GetTypeReference((TypeReferenceHandle)h).Name);
            default: return "?";
        }
    }
    public string GetArrayType(string e, ArrayShape s) => e + "[,]";
    public string GetByReferenceType(string e) => "ref " + e;
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
    public string GetGenericInstantiation(string g, System.Collections.Immutable.ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericMethodParameter(object c, int i) => "!!" + i;
    public string GetGenericTypeParameter(object c, int i) => "!" + i;
    public string GetModifiedType(string m, string u, bool r) => u;
    public string GetPinnedType(string e) => e;
    public string GetPointerType(string e) => e + "*";
    public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString().ToLowerInvariant();
    public string GetSZArrayType(string e) => e + "[]";
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => r.GetString(r.GetTypeDefinition(h).Name);
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => r.GetString(r.GetTypeReference(h).Name);
    public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte k) => "spec";
}
