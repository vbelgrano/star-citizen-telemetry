using System.Text;
using Google.Protobuf;
using Google.Protobuf.Reflection;

var exe = File.ReadAllBytes(args[0]);
var outDir = args[1];
// Uso: ProtoDump <StarCitizen.exe> <carpeta de salida> [prefijo, por defecto sc/game/telemetry/]
// Busca todos los FileDescriptorProto embebidos cuyo nombre empiece por "sc/game/" (0x0A <len> "sc/game/....proto")
// y los reescribe como .proto legibles. No inventa nada: solo decodifica lo que lleva el ejecutable.
var prefix = Encoding.ASCII.GetBytes("sc/game/");
var names = new SortedSet<string>(StringComparer.Ordinal);
for (int at = IndexOf(exe, prefix, 0); at >= 0; at = IndexOf(exe, prefix, at + 1))
{
    if (at < 2 || exe[at - 2] != 0x0A) continue;
    int len = exe[at - 1];
    if (len < prefix.Length || at + len > exe.Length) continue;
    var candidate = Encoding.ASCII.GetString(exe, at, len);
    if (candidate.EndsWith(".proto", StringComparison.Ordinal) && candidate.All(c => c > 32 && c < 127))
        names.Add(candidate);
}
Console.WriteLine($"Ficheros .proto bajo sc/game/: {string.Join(", ", names)}");
// Tercer argumento opcional: prefijo a extraer (por defecto solo telemetría; el resto son herramientas internas de CIG).
var extractPrefix = args.Length > 2 ? args[2] : "sc/game/telemetry/";
names.RemoveWhere(n => !n.StartsWith(extractPrefix, StringComparison.Ordinal));
var valid = new HashSet<int> { 1,2,3,4,5,6,7,8,9,10,11,12,14,15 };

foreach (var name in names)
{
    var needle = new byte[] { 0x0A, (byte)name.Length }.Concat(Encoding.ASCII.GetBytes(name)).ToArray();
    int found = 0;
    for (int start = IndexOf(exe, needle, 0); start >= 0; start = IndexOf(exe, needle, start + 1))
    {
        int end = WalkEnd(exe, start, valid);
        FileDescriptorProto fdp;
        try { fdp = FileDescriptorProto.Parser.ParseFrom(exe, start, end - start); }
        catch (Exception ex) { Console.WriteLine($"{name} @0x{start:X}: parse error {ex.Message}"); continue; }
        if (fdp.MessageType.Count == 0 && fdp.Service.Count == 0) continue;
        found++;
        Console.WriteLine($"{name} @0x{start:X} len={end - start} msgs={fdp.MessageType.Count} enums={fdp.EnumType.Count} services={fdp.Service.Count} deps=[{string.Join(",", fdp.Dependency)}] syntax={fdp.Syntax}");
        var path = Path.Combine(outDir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Printer.Print(fdp));
        File.WriteAllBytes(path + ".desc", exe.AsSpan(start, end - start).ToArray());
        break;
    }
    if (found == 0) Console.WriteLine($"{name}: NOT FOUND");
}

static int IndexOf(byte[] h, byte[] n, int from)
{
    for (int i = from; i <= h.Length - n.Length; i++)
    {
        if (h[i] != n[0]) continue;
        int j = 1; while (j < n.Length && h[i + j] == n[j]) j++;
        if (j == n.Length) return i;
    }
    return -1;
}

static int WalkEnd(byte[] b, int pos, HashSet<int> valid)
{
    while (pos < b.Length)
    {
        int p = pos;
        ulong tag = ReadVarint(b, ref p);
        int field = (int)(tag >> 3), wt = (int)(tag & 7);
        if (!valid.Contains(field)) return pos;
        if (wt == 2) { ulong len = ReadVarint(b, ref p); if (len > 10_000_000 || p + (long)len > b.Length) return pos; p += (int)len; }
        else if (wt == 0) ReadVarint(b, ref p);
        else return pos;
        pos = p;
    }
    return pos;
}

static ulong ReadVarint(byte[] b, ref int p)
{
    ulong r = 0; int s = 0;
    while (p < b.Length) { byte x = b[p++]; r |= (ulong)(x & 0x7F) << s; if ((x & 0x80) == 0) break; s += 7; if (s > 63) break; }
    return r;
}

static class Printer
{
    public static string Print(FileDescriptorProto f)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// Reconstruido a partir del descriptor embebido en StarCitizen.exe. No editar a mano.");
        sb.AppendLine($"syntax = \"{(string.IsNullOrEmpty(f.Syntax) ? "proto2" : f.Syntax)}\";");
        sb.AppendLine();
        sb.AppendLine($"package {f.Package};");
        sb.AppendLine();
        foreach (var d in f.Dependency) sb.AppendLine($"import \"{d}\";");
        if (f.Dependency.Count > 0) sb.AppendLine();
        if (f.Options != null)
        {
            if (f.Options.HasCsharpNamespace) sb.AppendLine($"option csharp_namespace = \"{f.Options.CsharpNamespace}\";");
            if (f.Options.HasJavaPackage) sb.AppendLine($"option java_package = \"{f.Options.JavaPackage}\";");
            if (f.Options.HasGoPackage) sb.AppendLine($"option go_package = \"{f.Options.GoPackage}\";");
            sb.AppendLine();
        }
        foreach (var e in f.EnumType) PrintEnum(sb, e, "");
        foreach (var m in f.MessageType) PrintMessage(sb, m, "", f);
        foreach (var s in f.Service)
        {
            sb.AppendLine($"service {s.Name} {{");
            foreach (var m in s.Method)
                sb.AppendLine($"  rpc {m.Name}({(m.ClientStreaming ? "stream " : "")}{m.InputType}) returns ({(m.ServerStreaming ? "stream " : "")}{m.OutputType});");
            sb.AppendLine("}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    static void PrintEnum(StringBuilder sb, EnumDescriptorProto e, string ind)
    {
        sb.AppendLine($"{ind}enum {e.Name} {{");
        foreach (var v in e.Value) sb.AppendLine($"{ind}  {v.Name} = {v.Number};");
        sb.AppendLine($"{ind}}}");
        sb.AppendLine();
    }

    static void PrintMessage(StringBuilder sb, DescriptorProto m, string ind, FileDescriptorProto f)
    {
        if (m.Options != null && m.Options.MapEntry) return;
        sb.AppendLine($"{ind}message {m.Name} {{");
        var i2 = ind + "  ";
        foreach (var e in m.EnumType) PrintEnum(sb, e, i2);
        foreach (var n in m.NestedType) PrintMessage(sb, n, i2, f);
        var mapEntries = m.NestedType.Where(n => n.Options != null && n.Options.MapEntry).ToDictionary(n => n.Name);

        var printedOneofs = new HashSet<int>();
        foreach (var fld in m.Field)
        {
            bool realOneof = fld.HasOneofIndex && !fld.Proto3Optional;
            if (realOneof)
            {
                if (!printedOneofs.Add(fld.OneofIndex)) continue;
                sb.AppendLine($"{i2}oneof {m.OneofDecl[fld.OneofIndex].Name} {{");
                foreach (var of in m.Field.Where(x => x.HasOneofIndex && !x.Proto3Optional && x.OneofIndex == fld.OneofIndex))
                    sb.AppendLine($"{i2}  {TypeName(of, mapEntries)} {of.Name} = {of.Number};");
                sb.AppendLine($"{i2}}}");
                continue;
            }
            sb.AppendLine($"{i2}{Label(fld, mapEntries)}{TypeName(fld, mapEntries)} {fld.Name} = {fld.Number};");
        }
        sb.AppendLine($"{ind}}}");
        sb.AppendLine();
    }

    static string Label(FieldDescriptorProto f, Dictionary<string, DescriptorProto> maps)
    {
        if (f.Label == FieldDescriptorProto.Types.Label.Repeated)
            return IsMap(f, maps) ? "" : "repeated ";
        if (f.Proto3Optional) return "optional ";
        return "";
    }

    static bool IsMap(FieldDescriptorProto f, Dictionary<string, DescriptorProto> maps) =>
        f.Type == FieldDescriptorProto.Types.Type.Message && maps.ContainsKey(f.TypeName.Split('.').Last());

    static string TypeName(FieldDescriptorProto f, Dictionary<string, DescriptorProto> maps)
    {
        if (f.Label == FieldDescriptorProto.Types.Label.Repeated && IsMap(f, maps))
        {
            var e = maps[f.TypeName.Split('.').Last()];
            return $"map<{TypeName(e.Field[0], maps)}, {TypeName(e.Field[1], maps)}>";
        }
        return f.Type switch
        {
            FieldDescriptorProto.Types.Type.Message or FieldDescriptorProto.Types.Type.Enum or FieldDescriptorProto.Types.Type.Group => f.TypeName,
            _ => f.Type.ToString().ToLowerInvariant(),
        };
    }
}
