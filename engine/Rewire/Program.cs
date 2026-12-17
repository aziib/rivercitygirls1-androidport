// refs  <Managed> <out>                : copies the Unity libraries with everything public, only to compile the engine against.
// link  <Managed> <RcgEngine.dll> <out> : replaces every engine call that has no C# body with a call into RcgEngine.dll.
// list  <Managed> <type,...>           : prints the engine calls of some types.
using Mono.Cecil; using Mono.Cecil.Cil;
void Say(string s) { if (OperatingSystem.IsAndroid()) Linker.__android_log_write(4, "RcgEngine", s); else Console.WriteLine(s); }
var src = args[1];
var res = new Finder(src, Path.GetDirectoryName(typeof(Linker).Assembly.Location)!);
var rp = new ReaderParameters { AssemblyResolver = res };
bool Unity(string f) { var n = Path.GetFileNameWithoutExtension(f); return n.StartsWith("UnityEngine") && n != "UnityEngine.UI" && n != "UnityEngine.SpatialTracking" && n != "UnityEngine.XR.LegacyInputHelpers"; }
static string Sig(MethodDefinition m) => $"{(m.IsStatic ? "static " : "")}{m.ReturnType.FullName} {m.Name}({string.Join(", ", m.Parameters.Select(p => p.ParameterType.FullName + " " + p.Name))})";

if (args[0] == "list") {
    var want = args[2].Split(',').ToHashSet();
    foreach (var f in Directory.GetFiles(src, "UnityEngine*.dll")) foreach (var t in ModuleDefinition.ReadModule(f, rp).GetTypes().Where(t => want.Contains(t.Name) || want.Contains(t.FullName))) {
        Console.WriteLine($"# {t.FullName} : {t.BaseType?.Name}  [{Path.GetFileName(f)}]");
        foreach (var m in t.Methods.Where(m => m.IsInternalCall)) Console.WriteLine("  " + Sig(m).Replace("System.", "").Replace("UnityEngine.", ""));
    }
    return 0;
}
if (args[0] == "pure") {   // drops the PC machine code from one of Microsoft's libraries and keeps the portable part: pure <in> <out>
    var b = File.ReadAllBytes(args[1]); int pe = BitConverter.ToInt32(b, 60), opt = pe + 24; bool wide = BitConverter.ToUInt16(b, opt) == 0x20b; int dirs = opt + (wide ? 112 : 96), rva = BitConverter.ToInt32(b, dirs + 14 * 8), sec = opt + BitConverter.ToUInt16(b, pe + 20), n = BitConverter.ToUInt16(b, pe + 6), cli = 0;
    for (int i = 0; i < n; i++) { int s0 = sec + i * 40, va = BitConverter.ToInt32(b, s0 + 12), sz = BitConverter.ToInt32(b, s0 + 16); if (rva >= va && rva < va + sz) cli = rva - va + BitConverter.ToInt32(b, s0 + 20); }
    b[cli + 16] = (byte)(b[cli + 16] & ~4 | 1); for (int i = 0; i < 8; i++) b[cli + 64 + i] = 0; BitConverter.GetBytes((ushort)0x14c).CopyTo(b, pe + 4);
    using var a = Mono.Cecil.AssemblyDefinition.ReadAssembly(new MemoryStream(b)); a.MainModule.Attributes = Mono.Cecil.ModuleAttributes.ILOnly; a.MainModule.Architecture = Mono.Cecil.TargetArchitecture.I386; a.Write(args[2]); Console.WriteLine($"{args[2]}: {new FileInfo(args[2]).Length} bytes, {a.MainModule.Types.Count} types"); return 0;
}
if (args[0] == "native") {   // every call into another native library
    foreach (var f in Directory.GetFiles(src, "*.dll")) { if (Unity(f) || Path.GetFileName(f).StartsWith("System") || Path.GetFileName(f).StartsWith("Mono") || Path.GetFileName(f) is "mscorlib.dll" or "netstandard.dll") continue; var m0 = ModuleDefinition.ReadModule(f, rp); foreach (var t in m0.GetTypes()) foreach (var m in t.Methods.Where(m => m.IsPInvokeImpl)) Console.WriteLine($"{Path.GetFileName(f)}|{m.PInvokeInfo?.Module?.Name}|{t.FullName}|{Sig(m)}"); }
    return 0;
}
if (args[0] == "refs") {
    Directory.CreateDirectory(args[2]);
    foreach (var f in Directory.GetFiles(src, "*.dll")) {
        if (!Unity(f) && !new[] { "UnityEngine.UI", "Unity.TextMeshPro", "Assembly-CSharp", "Assembly-CSharp-firstpass", "FMODUnity", "Rewired_Core", "Unity.Timeline" }.Contains(Path.GetFileNameWithoutExtension(f))) continue;
        var a = AssemblyDefinition.ReadAssembly(f, rp);
        foreach (var t in a.MainModule.GetTypes()) {
            if (t.IsNested) t.IsNestedPublic = true; else t.IsPublic = true;
            var ev = t.Events.Select(e => e.Name).ToHashSet();
            foreach (var m in t.Methods) m.IsPublic = true;
            foreach (var x in t.Fields) if (!ev.Contains(x.Name)) x.IsPublic = true;
        }
        a.Write(Path.Combine(args[2], Path.GetFileName(f)));
    }
    return 0;
}

var eng = ModuleDefinition.ReadModule(args[2], rp);
var outDir = args[3]; Directory.CreateDirectory(outDir);
var map = new Dictionary<string, TypeDefinition>();
foreach (var t in eng.Types) foreach (var a in t.CustomAttributes.Where(a => a.AttributeType.Name == "ForAttribute")) map[(string)a.ConstructorArguments[0].Value] = t;
var miss = eng.Types.First(t => t.Name == "Stub").Methods.First(m => m.Name == "Miss");
var modDir = Path.GetDirectoryName(Path.GetFullPath(args[2]))!; bool modded = File.Exists(Path.Combine(modDir, "RcgHooks.dll")); if (modded) res.Add(modDir);
int linked = 0, missing = 0, bad = 0; var used = new HashSet<MethodDefinition>();
foreach (var f in Directory.GetFiles(src, "*.dll")) {
    var n = Path.GetFileNameWithoutExtension(f);
    if (n is "mscorlib" or "netstandard" || n.StartsWith("System") || n.StartsWith("Mono.")) continue;   // the Android runtime has its own
    var to = Path.Combine(outDir, n + ".dll");
    var mod = ModuleDefinition.ReadModule(f, rp); bool unity = Unity(f);
    if (modded && n == "Assembly-CSharp") { Mods.Apply(mod, ModuleDefinition.ReadModule(Path.Combine(modDir, "RcgHooks.dll"), rp), Say); foreach (var x in new[] { "RcgHooks.dll", "RcgAndroid.dll" }) File.Copy(Path.Combine(modDir, x), Path.Combine(outDir, x), true); }
    else    if (!unity && !mod.GetTypes().Any(t => t.Methods.Any(m => m.IsPInvokeImpl))) { File.Copy(f, to, true); continue; }
    foreach (var t in mod.GetTypes()) {
        map.TryGetValue(t.FullName, out var impl);
        foreach (var m in t.Methods.Where(m => m.IsInternalCall || m.IsPInvokeImpl).ToList()) {
            if (m.IsPInvokeImpl && unity) continue;
            var ps = (m.IsStatic ? Array.Empty<string>() : new[] { t.FullName }).Concat(m.Parameters.Select(p => p.ParameterType.FullName)).ToArray();
            var c = impl?.Methods.Where(x => x.IsStatic && x.Name == m.Name && x.Parameters.Count == ps.Length).ToList();
            var target = c?.FirstOrDefault(x => x.ReturnType.FullName.TrimEnd('&') == m.ReturnType.FullName && x.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(ps));
            if (target == null && c?.Count > 0) { Say($"SIGNATURE {t.FullName}: {Sig(m)}"); bad++; }
            m.ImplAttributes = MethodImplAttributes.IL; m.IsPInvokeImpl = false;
            var il = (m.Body = new MethodBody(m)).GetILProcessor();
            if (target != null) {
                used.Add(target); linked++;
                for (int i = 0; i < ps.Length; i++) il.Emit(OpCodes.Ldarg, i == 0 && !m.IsStatic ? m.Body.ThisParameter : m.Parameters[i - (m.IsStatic ? 0 : 1)]);
                il.Emit(OpCodes.Call, mod.ImportReference(target));
            } else {
                missing++;
                il.Emit(OpCodes.Ldstr, t.FullName + "." + m.Name); il.Emit(OpCodes.Call, mod.ImportReference(miss));
                if (m.ReturnType.MetadataType != MetadataType.Void) {
                    var v = new VariableDefinition(m.ReturnType); m.Body.Variables.Add(v); m.Body.InitLocals = true; il.Emit(OpCodes.Ldloc, v);
                }
            }
            il.Emit(OpCodes.Ret);
        }
    }
    mod.Write(to);
}
foreach (var t in map.Values.Distinct()) foreach (var m in t.Methods.Where(m => m.IsPublic && m.IsStatic && !used.Contains(m))) { Say($"UNUSED {t.Name}.{m.Name}"); bad++; }
File.Copy(args[2], Path.Combine(outDir, "RcgEngine.dll"), true); if (File.Exists(Path.Combine(src, "RuntimeInitializeOnLoads.json"))) File.Copy(Path.Combine(src, "RuntimeInitializeOnLoads.json"), Path.Combine(outDir, "RuntimeInitializeOnLoads.json"), true);
Say($"linked {linked}, not written yet {missing}, problems {bad}");
return bad > 0 ? 1 : 0;

/// <summary>The same link step, for the Android app to call.</summary>
public static class Linker { [System.Runtime.InteropServices.DllImport("log")] internal static extern int __android_log_write(int level, string tag, string text); /// <summary>Returns null, or what went wrong.</summary>
    public static string? Run(string from, string engine, string to)
    {
        try { int r = (int)typeof(Linker).Assembly.EntryPoint!.Invoke(null, new object[] { new[] { "link", from, engine, to } })!; return r == 0 ? null : "the game's libraries do not fit this app version"; }
        catch (Exception e) { foreach (var l in e.ToString().Split('\n')) __android_log_write(4, "RcgEngine", l); return (e.InnerException ?? e).Message; }
    }
}

/// <summary>Finds libraries in the game's folder, then among the runtime's own.</summary>
sealed class Finder(params string[] first) : IAssemblyResolver
{
    readonly List<string> dirs = new(first); public void Add(string d) => dirs.Add(d);
    readonly Dictionary<string, AssemblyDefinition> known = new();
    public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name, new ReaderParameters());
    public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters p)
    {
        if (known.TryGetValue(name.Name, out var a)) return a; p.AssemblyResolver ??= this;
        foreach (var d in dirs) if (File.Exists(Path.Combine(d, name.Name + ".dll"))) return known[name.Name] = AssemblyDefinition.ReadAssembly(Path.Combine(d, name.Name + ".dll"), p);
        throw new AssemblyResolutionException(name);
    }
    public void Dispose() { }
}
