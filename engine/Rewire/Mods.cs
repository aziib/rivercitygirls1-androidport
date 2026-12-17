using Mono.Cecil; using Mono.Cecil.Cil;
/// <summary>Puts the calls for cheats, the companion, vibration and button pictures into the game's main library. A place that another game version lacks is skipped.</summary>
static class Mods
{
    public static void Apply(ModuleDefinition gm, ModuleDefinition mods, Action<string> say)
    {
        var hooks = mods.GetType("RcgAndroid.Hooks"); int done = 0;
        MethodReference H(string n) => gm.ImportReference(hooks.Methods.Single(m => m.Name == n)); Instruction Call(string n) => Instruction.Create(OpCodes.Call, H(n)); Instruction I(OpCode o) => Instruction.Create(o);
        MethodDefinition T(string type, string method, int argc) => (gm.GetType(type) ?? throw new Exception("no type " + type)).Methods.Single(x => x.Name == method && x.Parameters.Count == argc);
        void Try(string what, Action a) { try { a(); done++; } catch (Exception e) { say($"mod skipped, {what}: {e.Message}"); } }
        void Prepend(MethodDefinition t, params Instruction[] ins) { var il = t.Body.GetILProcessor(); var first = t.Body.Instructions[0]; foreach (var i in ins) il.InsertBefore(first, i); }
        void Replace(MethodDefinition t, Action<ILProcessor> write) { var b = new MethodBody(t); write(b.GetILProcessor()); t.Body = b; }
        // Every return of PlayerInput.Update becomes a jump to the companion's second half.
        Try("companion input", () =>
        {
            var u = T("PlayerInput", "Update", 0); foreach (var i in u.Body.Instructions) if (i.OpCode.OperandType == OperandType.ShortInlineBrTarget) i.OpCode = (OpCode)typeof(OpCodes).GetField(i.OpCode.Code.ToString().Replace("_S", ""))!.GetValue(null)!;
            var il = u.Body.GetILProcessor(); var post = I(OpCodes.Ldarg_0); foreach (var i in u.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList()) { i.OpCode = OpCodes.Br; i.Operand = post; } il.Append(post); il.Append(Call("PlayerInputPost")); il.Append(I(OpCodes.Ret)); Prepend(u, I(OpCodes.Ldarg_0), Call("PlayerInputPre"));
        });
        Try("companion continue screen", () => Prepend(T("RCG.UI_ContinueOrExit_Main", "Update", 0), I(OpCodes.Ldarg_0), Call("ContinuePre")));
        Try("companion save and exit", () => Prepend(T("SessionManager", "SaveAndExit", 0), Call("SaveExitPre")));
        Try("companion phone", () => { var p = T("UI_PhoneScreen_Settings", "OnPlayerSelected", 3); Prepend(p, I(OpCodes.Ldarg_0), I(OpCodes.Ldarg_1), I(OpCodes.Ldarg_2), I(OpCodes.Ldarg_3), Call("PhoneSelectPre"), Instruction.Create(OpCodes.Brtrue, p.Body.Instructions[0]), I(OpCodes.Ret)); });
        Try("god mode", () => { var h = T("RCG.Player", "CanGetHit", 0); Prepend(h, Call("IsGodMode"), Instruction.Create(OpCodes.Brfalse, h.Body.Instructions[0]), I(OpCodes.Ldc_I4_0), I(OpCodes.Ret)); });
        Try("vibration", () =>
        {
            var on = gm.GetType("Rumble").Fields.Single(f => f.Name == "Enabled"); var data = gm.GetType("RumbleAttachmentData"); Replace(T("Rumble", "RumbleController", 2), il => { var end = I(OpCodes.Ret); il.Emit(OpCodes.Ldsfld, on); il.Emit(OpCodes.Brfalse, end); il.Emit(OpCodes.Ldarg_0); foreach (var f in new[] { "intensity", "duration" }) { il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Ldfld, data.Fields.Single(x => x.Name == f)); } il.Append(Call("Rumble")); il.Append(end); });
        });
        Try("button pictures", () => { var b = gm.GetType("ButtonPromptText"); Replace(T("ButtonPromptText", "GetPlatformSpriteAsset", 0), il => { foreach (var f in new[] { "_ps4SpriteAsset", "_switchSpriteAsset", "_xBoxOneSpriteAsset", "_defaultSpriteAsset" }) { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, b.Fields.Single(x => x.Name == f)); } il.Append(Call("Prompts")); il.Emit(OpCodes.Ret); }); });
        // Achievements are off: nothing is counted or sent, the Epic service is never started, and its debug text stays hidden.
        Try("achievements off", () =>
        {
            Replace(T("AchievementTracker", "SetAchievementPercentComplete", 2), il => il.Emit(OpCodes.Ret)); Replace(T("EOSPlatformManager", "UnlockAchievement", 1), il => il.Emit(OpCodes.Ret));
            var eos = gm.GetType("EOSPlatformManager"); var awake = T("EOSPlatformManager", "Awake", 0); MethodReference Used(string n) => awake.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().First(m => m.Name == n); var go = Used("get_gameObject"); var act = Used("SetActive"); FieldDefinition F(string n) => eos.Fields.Single(f => f.Name == n);
            Replace(awake, il => { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Stsfld, F("s_instance")); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, F("m_eosDebugDisplay")); il.Emit(OpCodes.Callvirt, go); il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Callvirt, act); il.Emit(OpCodes.Ret); });
        });
        say($"mods: {done} of 8 places connected");
    }
}
