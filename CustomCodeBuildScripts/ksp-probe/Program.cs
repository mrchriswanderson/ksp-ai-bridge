//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: CustomCodeBuildScripts/ksp-probe/Program.cs
// Version: 1.0.1
// Changed: 2026-12-02 03:32:40 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   A read-only probe of the game's code (Assembly-CSharp.dll), with no decompiler, so the
//   bridge's commands follow the game's own paths (style-guide sec. 5; reference/game-sources).
//   It opens the file read-only and changes nothing.
//     type:Name          a type's fields and methods, public or not (Name+Inner for nested)
//     il:Type::Method    a method's instructions, with the members it calls and its strings
//     grep:text          every method whose name contains text
//     uses:Type::Member  every method that calls or reads a member
//
//   Usage:
//     DLL="$KSP_DIR/KSP.app/Contents/Resources/Data/Managed/Assembly-CSharp.dll"
//     dotnet run --project CustomCodeBuildScripts/ksp-probe -c Release -- "$DLL" type:KerbalRoster il:KerbalRoster::HireApplicant
//   The game's IL is partly scrambled (switch jumps): read the calls, not the flow. Names are
//   shown without their namespace (UpgradeableFacility is Upgradeables.UpgradeableFacility),
//   and an out argument shows as ref: ./build.sh check settles both.
//-------------------------------------------------------------------------------------/
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

class Names : ISignatureTypeProvider<string, object>
{
    readonly MetadataReader md; public Names(MetadataReader m) { md = m; }
    public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
    public string GetByReferenceType(string e) => "ref " + e;
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
    public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericMethodParameter(object c, int i) => "!!" + i;
    public string GetGenericTypeParameter(object c, int i) => "!" + i;
    public string GetModifiedType(string m, string u, bool r) => u;
    public string GetPinnedType(string e) => e;
    public string GetPointerType(string e) => e + "*";
    public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString();
    public string GetSZArrayType(string e) => e + "[]";
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => Program.TypeName(h);
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) { var t = r.GetTypeReference(h); return r.GetString(t.Name); }
    public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, c);
}

static class Program
{
    static MetadataReader md; static PEReader pe; static Names names;
    public static string TypeName(TypeDefinitionHandle h)
    {
        var t = md.GetTypeDefinition(h); string n = md.GetString(t.Name);
        var d = t.GetDeclaringType(); return d.IsNil ? n : TypeName(d) + "+" + n;
    }
    static string Member(EntityHandle h)
    {
        switch (h.Kind)
        {
            case HandleKind.MethodDefinition: { var m = md.GetMethodDefinition((MethodDefinitionHandle)h); return TypeName(m.GetDeclaringType()) + "::" + md.GetString(m.Name); }
            case HandleKind.FieldDefinition: { var f = md.GetFieldDefinition((FieldDefinitionHandle)h); return TypeName(f.GetDeclaringType()) + "::" + md.GetString(f.Name); }
            case HandleKind.MemberReference:
            {
                var r = md.GetMemberReference((MemberReferenceHandle)h); string p = "?";
                if (r.Parent.Kind == HandleKind.TypeReference) p = md.GetString(md.GetTypeReference((TypeReferenceHandle)r.Parent).Name);
                else if (r.Parent.Kind == HandleKind.TypeDefinition) p = TypeName((TypeDefinitionHandle)r.Parent);
                else if (r.Parent.Kind == HandleKind.TypeSpecification) p = md.GetTypeSpecification((TypeSpecificationHandle)r.Parent).DecodeSignature(names, null);
                return p + "::" + md.GetString(r.Name);
            }
            case HandleKind.MethodSpecification: return Member(md.GetMethodSpecification((MethodSpecificationHandle)h).Method);
            case HandleKind.TypeDefinition: return TypeName((TypeDefinitionHandle)h);
            case HandleKind.TypeReference: return md.GetString(md.GetTypeReference((TypeReferenceHandle)h).Name);
            case HandleKind.TypeSpecification: return md.GetTypeSpecification((TypeSpecificationHandle)h).DecodeSignature(names, null);
        }
        return h.Kind.ToString();
    }
    static int Operand(ILOpCode op)
    {
        int v = (int)op;
        if (op.IsBranch()) return op.GetBranchOperandSize();
        switch (v)
        {
            case 0x0E: case 0x0F: case 0x10: case 0x11: case 0x12: case 0x13: case 0x1F: case 0xFE12: return 1;
            case 0x20: case 0x22: return 4;
            case 0x21: case 0x23: return 8;
            case 0xFE09: case 0xFE0A: case 0xFE0B: case 0xFE0C: case 0xFE0D: case 0xFE0E: return 2;
            case 0x27: case 0x28: case 0x29: case 0x6F: case 0x70: case 0x71: case 0x72: case 0x73: case 0x74: case 0x75: case 0x79:
            case 0x7B: case 0x7C: case 0x7D: case 0x7E: case 0x7F: case 0x80: case 0x81: case 0x8C: case 0x8D: case 0x8F: case 0xA3: case 0xA4:
            case 0xA5: case 0xC2: case 0xC6: case 0xD0: case 0xFE06: case 0xFE07: case 0xFE15: case 0xFE16: case 0xFE1C: return -4;
        }
        return 0;
    }
    static IEnumerable<string> Walk(MethodDefinition m)
    {
        if (m.RelativeVirtualAddress == 0) yield break;
        var body = pe.GetMethodBody(m.RelativeVirtualAddress); var r = body.GetILReader();
        while (r.RemainingBytes > 0)
        {
            int at = r.Offset; byte b0 = r.ReadByte(); var op = (ILOpCode)(b0 == 0xFE ? 0xFE00 | r.ReadByte() : b0); int n = Operand(op);
            if ((int)op == 0x45) { int c = r.ReadInt32(); for (int i = 0; i < c; i++) r.ReadInt32(); yield return at.ToString("x4") + " switch"; continue; }
            if (n == -4)
            {
                int tok = r.ReadInt32(); string what;
                if ((int)op == 0x72) what = "\"" + md.GetUserString(MetadataTokens.UserStringHandle(tok & 0xFFFFFF)) + "\"";
                else { try { what = Member(MetadataTokens.EntityHandle(tok)); } catch { what = "tok" + tok.ToString("x"); } }
                yield return at.ToString("x4") + " " + op + " " + what;
            }
            else if (n == 1) { var b = r.ReadSByte(); yield return at.ToString("x4") + " " + op + " " + b; }
            else if (n == 2) { r.ReadInt16(); yield return at.ToString("x4") + " " + op; }
            else if (n == 4) { var i4 = r.ReadInt32(); yield return at.ToString("x4") + " " + op + " " + ((int)op == 0x22 ? BitConverter.Int32BitsToSingle(i4).ToString() : i4.ToString()); }
            else if (n == 8) { var i8 = r.ReadInt64(); yield return at.ToString("x4") + " " + op + " " + ((int)op == 0x23 ? BitConverter.Int64BitsToDouble(i8).ToString() : i8.ToString()); }
            else yield return at.ToString("x4") + " " + op;
        }
    }
    static string Sig(MethodDefinition m)
    {
        try { var s = m.DecodeSignature(names, null); return s.ReturnType + " " + md.GetString(m.Name) + "(" + string.Join(", ", s.ParameterTypes) + ")"; }
        catch { return md.GetString(m.Name) + "(?)"; }
    }
    static string Access(MethodAttributes a) => (a & MethodAttributes.MemberAccessMask) == MethodAttributes.Public ? "public " : "-      ";
    static void Main(string[] args)
    {
        pe = new PEReader(File.OpenRead(args[0])); md = pe.GetMetadataReader(); names = new Names(md);
        foreach (string q in args.Skip(1))
        {
            Console.WriteLine("== " + q);
            if (q.StartsWith("type:"))
            {
                string want = q.Substring(5);
                foreach (var h in md.TypeDefinitions)
                {
                    if (TypeName(h) != want) continue; var t = md.GetTypeDefinition(h);
                    Console.WriteLine("base: " + (t.BaseType.IsNil ? "" : Member(t.BaseType)));
                    foreach (var fh in t.GetFields()) { var f = md.GetFieldDefinition(fh); bool pub = (f.Attributes & FieldAttributes.FieldAccessMask) == FieldAttributes.Public;
                        Console.WriteLine((pub ? "public " : "-      ") + ((f.Attributes & FieldAttributes.Static) != 0 ? "static " : "") + "field " + f.DecodeSignature(names, null) + " " + md.GetString(f.Name)); }
                    foreach (var mh in t.GetMethods()) { var m = md.GetMethodDefinition(mh); Console.WriteLine(Access(m.Attributes) + ((m.Attributes & MethodAttributes.Static) != 0 ? "static " : "") + Sig(m)); }
                }
            }
            else if (q.StartsWith("il:"))
            {
                string[] p = q.Substring(3).Split("::");
                foreach (var h in md.TypeDefinitions) { if (TypeName(h) != p[0]) continue;
                    foreach (var mh in md.GetTypeDefinition(h).GetMethods()) { var m = md.GetMethodDefinition(mh); if (md.GetString(m.Name) != p[1]) continue;
                        Console.WriteLine("-- " + Sig(m)); foreach (string l in Walk(m)) Console.WriteLine(l); } }
            }
            else if (q.StartsWith("grep:"))
            {
                string w = q.Substring(5);
                foreach (var h in md.TypeDefinitions) foreach (var mh in md.GetTypeDefinition(h).GetMethods())
                { var m = md.GetMethodDefinition(mh); if (md.GetString(m.Name).Contains(w, StringComparison.OrdinalIgnoreCase)) Console.WriteLine(Access(m.Attributes) + TypeName(h) + "::" + Sig(m)); }
            }
            else if (q.StartsWith("uses:"))
            {
                string w = q.Substring(5);
                foreach (var h in md.TypeDefinitions) foreach (var mh in md.GetTypeDefinition(h).GetMethods())
                { var m = md.GetMethodDefinition(mh); IEnumerable<string> lines; try { lines = Walk(m).ToList(); } catch { continue; }
                  if (lines.Any(l => l.EndsWith(" " + w))) Console.WriteLine(TypeName(h) + "::" + md.GetString(m.Name)); }
            }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, kept in the repository (the one written for cs03
//                     lived in a session's scratchpad and was lost at a reboot); used for
//                     cs09's hiring path.
// 2026-12-02 - 1.0.1: The 8-byte constants shown (ldc.r8, ldc.i8), as the 4-byte ones
//                     were: cs10 needed the number a strategy's duration is compared with.
//-------------------------------------------------------------------------------------/
