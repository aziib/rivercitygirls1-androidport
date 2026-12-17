using System; using System.Collections.Generic; using System.Linq; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    [For("UnityEngine.Animator")] public static class AnimatorCalls
    {
        static NAnimator N(Animator a) => Table.Get<NAnimator>(a); static uint H(string s) => Crc.Of(s);
        public static int StringToHash(string name) => (int)Crc.Of(name);
        public static bool get_isInitialized(Animator a) => N(a).Con != null && N(a).Live;
        public static bool get_applyRootMotion(Animator a) => N(a).root;
        public static void set_applyRootMotion(Animator a, bool v) => N(a).root = v;
        public static AnimatorUpdateMode get_updateMode(Animator a) => N(a).mode;
        public static void set_updateMode(Animator a, AnimatorUpdateMode v) => N(a).mode = v;
        public static AnimatorCullingMode get_cullingMode(Animator a) => N(a).cull;
        public static void set_cullingMode(Animator a, AnimatorCullingMode v) => N(a).cull = v;
        public static float get_speed(Animator a) => N(a).speed;
        public static void set_speed(Animator a, float v) => N(a).speed = v;
        public static bool get_hasTransformHierarchy(Animator a) => true;
        public static bool get_fireEvents(Animator a) => N(a).fire;
        public static void set_fireEvents(Animator a, bool v) => N(a).fire = v;
        public static bool get_keepAnimatorStateOnDisable(Animator a) => N(a).keep;
        public static void set_keepAnimatorStateOnDisable(Animator a, bool v) => N(a).keep = v;
        public static Avatar get_avatar(Animator a) => N(a).avatar as Avatar;
        public static void set_avatar(Animator a, Avatar v) => N(a).avatar = v;
        public static RuntimeAnimatorController get_runtimeAnimatorController(Animator a) => N(a).ctl as RuntimeAnimatorController;
        public static void set_runtimeAnimatorController(Animator a, RuntimeAnimatorController v) { var n = N(a); if (ReferenceEquals(n.ctl, v)) return; n.Unbind(); n.ctl = v; }
        public static int get_layerCount(Animator a) => N(a).Lays.Length;
        public static string GetLayerName(Animator a, int i) => N(a).Con is { } c && i >= 0 && i < c.layers.Length ? c.names.GetValueOrDefault(c.layers[i].binding) ?? "" : "";
        public static int GetLayerIndex(Animator a, string s) => N(a).Con is { } c ? Array.FindIndex(c.layers, l => l.binding == H(s)) : -1;
        public static float GetLayerWeight(Animator a, int i) { var l = N(a).Lays; return i >= 0 && i < l.Length ? l[i].weight : 0; }
        public static void SetLayerWeight(Animator a, int i, float w) { var l = N(a).Lays; if (i >= 0 && i < l.Length) l[i].weight = w; }
        public static void GetAnimatorStateInfo(Animator a, int layer, StateInfoIndex which, ref AnimatorStateInfo info) { var n = N(a); var l = n.Lays; info = layer >= 0 && layer < l.Length ? which == StateInfoIndex.NextState ? n.Info(l[layer], true) : which == StateInfoIndex.CurrentState ? n.Info(l[layer], false) : default : default; }
        public static bool IsInTransition(Animator a, int layer) { var l = N(a).Lays; return layer >= 0 && layer < l.Length && l[layer].next >= 0; }
        static AnimatorClipInfo[] Clips(Animator a, int layer, bool cur) { var n = N(a); var l = n.Lays; if (layer < 0 || layer >= l.Length || !cur && l[layer].next < 0) return Array.Empty<AnimatorClipInfo>(); var m = new List<(Object clip, float w)>(); n.Motion(l[layer], cur ? l[layer].cur : l[layer].next, m); return m.Select(x => new AnimatorClipInfo { m_ClipInstanceID = Table.Get(x.clip).id, m_Weight = x.w }).ToArray(); }
        public static int GetAnimatorClipInfoCount(Animator a, int layer, bool cur) => Clips(a, layer, cur).Length;
        public static AnimatorClipInfo[] GetCurrentAnimatorClipInfo(Animator a, int layer) => Clips(a, layer, true);
        public static AnimatorClipInfo[] GetNextAnimatorClipInfo(Animator a, int layer) => Clips(a, layer, false);
        public static void GetAnimatorClipInfoInternal(Animator a, int layer, bool cur, object list) { var l = (List<AnimatorClipInfo>)list; l.Clear(); l.AddRange(Clips(a, layer, cur)); }
        public static int get_parameterCount(Animator a) => N(a).Con?.pars.Length ?? 0;
        public static AnimatorControllerParameter[] get_parameters(Animator a) { var c = N(a).Con; return c == null ? Array.Empty<AnimatorControllerParameter>() : c.pars.Select(p => new AnimatorControllerParameter { m_Name = c.names.GetValueOrDefault(p.id), m_Type = (AnimatorControllerParameterType)p.type, m_DefaultFloat = p.type == 1 ? c.floats[p.index] : 0, m_DefaultInt = p.type == 3 ? c.ints[p.index] : 0, m_DefaultBool = p.type is 4 or 9 && c.bools[p.index] }).ToArray(); }
        public static void Play(Animator a, int hash, int layer, float time) => N(a).Go((uint)hash, layer, time, 0, false);
        public static void PlayInFixedTime(Animator a, int hash, int layer, float time) => N(a).Go((uint)hash, layer, time, 0, true);
        public static void CrossFade(Animator a, int hash, float fade, int layer, float offset, float nt) => N(a).Go((uint)hash, layer, offset, fade, false);
        public static void CrossFadeInFixedTime(Animator a, int hash, float fade, int layer, float offset, float nt) => N(a).Go((uint)hash, layer, offset, fade, true);
        public static bool HasState(Animator a, int layer, int hash) => N(a).Has(layer, (uint)hash) >= 0;
        public static void Update(Animator a, float dt) => N(a).Update(dt);
        public static void Rebind(Animator a, bool write) { var n = N(a); if (write) n.Unbind(); else n.ResetStates(); n.Bind(); }
        public static void WriteDefaultValues(Animator a) => N(a).WriteDefaults();
        public static void SetFloatString(Animator a, string s, float v) => N(a).Set(H(s), v);
        public static void SetFloatID(Animator a, int id, float v) => N(a).Set((uint)id, v);
        public static float GetFloatString(Animator a, string s) => N(a).Float(H(s));
        public static float GetFloatID(Animator a, int id) => N(a).Float((uint)id);
        public static void SetBoolString(Animator a, string s, bool v) => N(a).Set(H(s), v ? 1 : 0);
        public static void SetBoolID(Animator a, int id, bool v) => N(a).Set((uint)id, v ? 1 : 0);
        public static bool GetBoolString(Animator a, string s) => N(a).Float(H(s)) != 0;
        public static bool GetBoolID(Animator a, int id) => N(a).Float((uint)id) != 0;
        public static void SetIntegerString(Animator a, string s, int v) => N(a).Set(H(s), v);
        public static void SetIntegerID(Animator a, int id, int v) => N(a).Set((uint)id, v);
        public static int GetIntegerString(Animator a, string s) => (int)N(a).Float(H(s));
        public static int GetIntegerID(Animator a, int id) => (int)N(a).Float((uint)id);
        public static void SetTriggerString(Animator a, string s) => N(a).Set(H(s), 1);
        public static void SetTriggerID(Animator a, int id) => N(a).Set((uint)id, 1);
        public static void ResetTriggerString(Animator a, string s) => N(a).Set(H(s), 0);
        public static void ResetTriggerID(Animator a, int id) => N(a).Set((uint)id, 0);
    }
    [For("UnityEngine.AnimatorClipInfo")] public static class ClipInfoCalls { public static AnimationClip InstanceIDToAnimationClipPPtr(int id) => Table.At(id)?.obj as AnimationClip; }
    [For("UnityEngine.RuntimeAnimatorController")] public static class ControllerCalls
    {
        public static AnimationClip[] get_animationClips(RuntimeAnimatorController c)
        {
            var n = Table.Get(c); if (n is NController k) return k.clips.OfType<AnimationClip>().Where(x => Table.Alive(x)).ToArray(); if (n is not NOverride o || !Table.Alive(o.source)) return Array.Empty<AnimationClip>();
            return get_animationClips((RuntimeAnimatorController)o.source).Select(x => o.clips.Find(p => ReferenceEquals(p.a, x)).b is AnimationClip y && Table.Alive(y) ? y : x).ToArray();
        }
    }
    [For("UnityEngine.AnimatorOverrideController")] public static class OverrideCalls
    {
        static NOverride N(AnimatorOverrideController c) => Table.Get<NOverride>(c); static List<AnimationClip> Orig(AnimatorOverrideController c) => Table.Alive(N(c).source) ? ControllerCalls.get_animationClips((RuntimeAnimatorController)N(c).source).Distinct().ToList() : new();
        static string Name(AnimationClip c) => Table.Get(c).name;
        static void Dirty(AnimatorOverrideController c) { foreach (var a in All<NAnimator>.L) if (ReferenceEquals(a.ctl, c)) a.Unbind(); }
        public static void Internal_Create(AnimatorOverrideController self, RuntimeAnimatorController c) => Table.Add(self, new NOverride { cls = 221, source = c });
        public static RuntimeAnimatorController get_runtimeAnimatorController(AnimatorOverrideController c) => N(c).source as RuntimeAnimatorController;
        public static void set_runtimeAnimatorController(AnimatorOverrideController c, RuntimeAnimatorController v) { N(c).source = v; Dirty(c); }
        public static int get_overridesCount(AnimatorOverrideController c) => Orig(c).Count;
        public static AnimationClip GetOriginalClip(AnimatorOverrideController c, int i) { var l = Orig(c); return i < l.Count ? l[i] : null; }
        public static AnimationClip GetOverrideClip(AnimatorOverrideController c, AnimationClip o) => N(c).clips.Find(p => ReferenceEquals(p.a, o)).b as AnimationClip;
        public static AnimationClip GetClip(AnimatorOverrideController c, AnimationClip o, bool eff) => GetOverrideClip(c, o) is { } x && Table.Alive(x) ? x : eff ? o : null;
        public static void SetClip(AnimatorOverrideController c, AnimationClip o, AnimationClip v, bool notify) { var l = N(c).clips; l.RemoveAll(p => ReferenceEquals(p.a, o)); l.Add((o, v)); if (notify) Dirty(c); }
        public static void SendNotification(AnimatorOverrideController c) => Dirty(c);
        public static AnimationClip Internal_GetClipByName(AnimatorOverrideController c, string name, bool eff) => Orig(c).Find(x => Name(x) == name) is { } o ? GetClip(c, o, eff) : null;
        public static void Internal_SetClipByName(AnimatorOverrideController c, string name, AnimationClip v) { if (Orig(c).Find(x => Name(x) == name) is { } o) SetClip(c, o, v, true); }
    }
    [For("UnityEngine.AnimationClip")] public static class ClipCalls
    {
        static NClip N(AnimationClip c) => Table.Get<NClip>(c);
        public static float get_length(AnimationClip c) => N(c).Length;
        public static float get_startTime(AnimationClip c) => N(c).start;
        public static float get_stopTime(AnimationClip c) => N(c).stop;
        public static float get_frameRate(AnimationClip c) => N(c).rate;
        public static WrapMode get_wrapMode(AnimationClip c) => N(c).wrap;
        public static void set_wrapMode(AnimationClip c, WrapMode v) => N(c).wrap = v;
        public static bool get_legacy(AnimationClip c) => N(c).legacy;
        public static bool get_empty(AnimationClip c) => N(c).Curves == 0;
        public static Array GetEventsInternal(AnimationClip c) => (Array)N(c).events.Clone();
        public static void SetEventsInternal(AnimationClip c, Array v) => N(c).events = (AnimationEvent[])v;
        public static void AddEventInternal(AnimationClip c, object e) { var n = N(c); n.events = n.events.Append((AnimationEvent)e).OrderBy(x => x.time).ToArray(); }
        public static void get_localBounds_Injected(AnimationClip c, ref Bounds r) => r = N(c).bounds;
    }
    [For("UnityEngine.Motion")] public static class MotionCalls { public static bool get_isLooping(Motion m) => Table.Get(m) is NClip { loop: true }; public static float get_averageDuration(Motion m) => Table.Get(m) is NClip c ? c.Length : 0; }
}
