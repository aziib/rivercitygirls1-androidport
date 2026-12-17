// Usage: Patcher <game Managed folder> <folder with RcgHooks.dll and RcgAndroid.dll> <output folder>
// Reads the user's own game assemblies, inserts calls into RcgHooks and writes patched copies. Fails loudly if a target is missing.
using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

string src = args[0], mods = args[1], dst = args[2];
Directory.CreateDirectory(dst);
var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(src);
resolver.AddSearchDirectory(mods);
var rp = new ReaderParameters { AssemblyResolver = resolver };
var hooksAsm = AssemblyDefinition.ReadAssembly(Path.Combine(mods, "RcgHooks.dll"), rp);
TypeDefinition hooks = hooksAsm.MainModule.GetType("RcgAndroid.Hooks"), pad = hooksAsm.MainModule.GetType("RcgAndroid.Pad");

MethodDefinition Hook(string n) => hooks.Methods.Single(m => m.Name == n);
MethodDefinition Target(ModuleDefinition m, string type, string method, int argc) =>
    (m.GetType(type) ?? throw new Exception("No type " + type)).Methods.Single(x => x.Name == method && x.Parameters.Count == argc);

int Redirect(ModuleDefinition m)
{
    int n = 0;
    foreach (var type in m.GetTypes())
        foreach (var body in type.Methods.Where(x => x.HasBody).Select(x => x.Body))
            foreach (var i in body.Instructions)
            {
                if (i.Operand is not MethodReference r || (i.OpCode != OpCodes.Call && i.OpCode != OpCodes.Callvirt)) continue;
                MethodDefinition to = null;
                if (r.DeclaringType.FullName == "Rewired.Player" && r.Parameters.Count == 1 && r.Parameters[0].ParameterType.FullName == "System.String")
                    to = pad.Methods.SingleOrDefault(x => x.Name == r.Name && x.IsPublic && x.Parameters.Count == 2) ?? throw new Exception("Unhandled input call " + r.Name);
                else if (r.DeclaringType.FullName == "UnityEngine.Application")
                    to = r.Name switch
                    {
                        "get_streamingAssetsPath" => Hook("StreamingAssets"),
                        "get_persistentDataPath" => Hook("PersistentData"),
                        "set_targetFrameRate" => Hook("SetTargetFps"),
                        _ => null
                    };
                if (to == null) continue;
                i.OpCode = OpCodes.Call;
                i.Operand = m.ImportReference(to);
                n++;
            }
    return n;
}

void Prepend(MethodDefinition t, params Instruction[] ins)
{
    var il = t.Body.GetILProcessor();
    var first = t.Body.Instructions[0];
    foreach (var i in ins) il.InsertBefore(first, i);
}

void Replace(MethodDefinition t, Action<ILProcessor> write)
{
    t.Body = new MethodBody(t);
    write(t.Body.GetILProcessor());
}

var game = AssemblyDefinition.ReadAssembly(Path.Combine(src, "Assembly-CSharp.dll"), rp);
var gm = game.MainModule;
MethodReference H(string n) => gm.ImportReference(Hook(n));
Instruction I(OpCode o) => Instruction.Create(o);
Instruction Call(string n) => Instruction.Create(OpCodes.Call, H(n));

Console.WriteLine("Assembly-CSharp: redirected " + Redirect(gm) + " calls");

// Companion: PlayerInput.Update prefix and postfix. Every return becomes a jump to the postfix.
var upd = Target(gm, "PlayerInput", "Update", 0);
upd.Body.SimplifyMacros_();
{
    var il = upd.Body.GetILProcessor();
    var post = I(OpCodes.Ldarg_0);
    foreach (var i in upd.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList()) { i.OpCode = OpCodes.Br; i.Operand = post; }
    il.Append(post); il.Append(Call("PlayerInputPost")); il.Append(I(OpCodes.Ret));
    Prepend(upd, I(OpCodes.Ldarg_0), Call("PlayerInputPre"));
}
var cont = Target(gm, "RCG.UI_ContinueOrExit_Main", "Update", 0);
Prepend(cont, I(OpCodes.Ldarg_0), Call("ContinuePre"));
Prepend(Target(gm, "SessionManager", "SaveAndExit", 0), Call("SaveExitPre"));
var phone = Target(gm, "UI_PhoneScreen_Settings", "OnPlayerSelected", 3);
Prepend(phone, I(OpCodes.Ldarg_0), I(OpCodes.Ldarg_1), I(OpCodes.Ldarg_2), I(OpCodes.Ldarg_3), Call("PhoneSelectPre"),
    Instruction.Create(OpCodes.Brtrue, phone.Body.Instructions[0]), I(OpCodes.Ret));

// God mode: RCG.Player.CanGetHit returns false.
var hit = Target(gm, "RCG.Player", "CanGetHit", 0);
Prepend(hit, Call("IsGodMode"), Instruction.Create(OpCodes.Brfalse, hit.Body.Instructions[0]), I(OpCodes.Ldc_I4_0), I(OpCodes.Ret));

// Vibration goes to the Android setting instead of Rewired joysticks.
TypeDefinition rumble = gm.GetType("Rumble"), data = gm.GetType("RumbleAttachmentData");
Replace(Target(gm, "Rumble", "RumbleController", 2), il =>
{
    var end = I(OpCodes.Ret);
    il.Emit(OpCodes.Ldsfld, rumble.Fields.Single(f => f.Name == "Enabled"));
    il.Emit(OpCodes.Brfalse, end);
    il.Emit(OpCodes.Ldarg_0);
    foreach (var f in new[] { "intensity", "duration" }) { il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Ldfld, data.Fields.Single(x => x.Name == f)); }
    il.Append(Call("Rumble"));
    il.Append(end);
});

// On-screen prompts match the chosen layout.
var bpt = gm.GetType("ButtonPromptText");
Replace(Target(gm, "ButtonPromptText", "GetPlatformSpriteAsset", 0), il =>
{
    foreach (var f in new[] { "_ps4SpriteAsset", "_switchSpriteAsset", "_xBoxOneSpriteAsset", "_defaultSpriteAsset" })
    { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, bpt.Fields.Single(x => x.Name == f)); }
    il.Append(Call("Prompts"));
    il.Emit(OpCodes.Ret);
});

// Epic's Windows-only achievement service has no Android library here. Keep the object, skip the service calls.
var eos = gm.GetType("EOSPlatformManager");
Replace(Target(gm, "EOSPlatformManager", "Awake", 0), il =>
{
    il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Stsfld, eos.Fields.Single(f => f.Name == "s_instance")); il.Emit(OpCodes.Ret);
});
Replace(Target(gm, "EOSPlatformManager", "UnlockAchievement", 1), il => il.Emit(OpCodes.Ret));

game.Write(Path.Combine(dst, "Assembly-CSharp.dll"));
foreach (var (dir, file) in new[] { (src, "FMODUnity.dll"), (mods, "RcgAndroid.dll") })
{
    var a = AssemblyDefinition.ReadAssembly(Path.Combine(dir, file), rp);
    Console.WriteLine(file + ": redirected " + Redirect(a.MainModule) + " calls");
    a.Write(Path.Combine(dst, file));
}
File.Copy(Path.Combine(mods, "RcgHooks.dll"), Path.Combine(dst, "RcgHooks.dll"), true);
Console.WriteLine("Patched assemblies written to " + dst);

static class Ext
{
    /// <summary>Short branches may not reach the appended postfix, so widen them all.</summary>
    public static void SimplifyMacros_(this MethodBody b)
    {
        foreach (var i in b.Instructions)
        {
            if (i.OpCode.OperandType != OperandType.ShortInlineBrTarget) continue;
            string name = i.OpCode.Code.ToString().Replace("_S", "");
            i.OpCode = (OpCode)typeof(OpCodes).GetField(name).GetValue(null);
        }
    }
}
