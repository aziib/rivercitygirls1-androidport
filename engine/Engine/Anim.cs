using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    /// <summary>All existing components of one kind.</summary>
    public static class All<T> where T : NComponent { public static readonly List<T> L = new(); public static void Add(T n) { n.slot = L.Count; L.Add(n); } public static void Remove(T n) { int i = n.slot; if (i < 0 || i >= L.Count || L[i] != n) return; var e = L[^1]; L[i] = e; e.slot = i; L.RemoveAt(L.Count - 1); n.slot = -1; } }

    /// <summary>One animated number (or object) on a component.</summary>
    public sealed class Slot
    {
        public int n = 1; public Action<float[]> set; public Func<float[]> get; public Action<Object> setObj; public Object defObj; public float[] def, val = new float[4], acc = new float[4]; public float w; public Object obj, accObj; public float objW; public bool quat, step;
    }
    public static class Binder
    {
        static readonly Dictionary<Type, Dictionary<uint, FieldInfo[]>> fields = new();
        static readonly Dictionary<uint, string> names = "m_IsActive m_Enabled m_Sprite m_Alpha m_Color.r m_Color.g m_Color.b m_Color.a m_FlipX m_FlipY m_Size.x m_Size.y m_Size.z m_Center.x m_Center.y m_Center.z m_Radius m_Height m_Offset.x m_Offset.y m_IsTrigger m_UseGravity m_IsKinematic m_SortingOrder m_AnchoredPosition.x m_AnchoredPosition.y m_SizeDelta.x m_SizeDelta.y m_AnchorMin.x m_AnchorMin.y m_AnchorMax.x m_AnchorMax.y m_Pivot.x m_Pivot.y m_LocalPosition.x m_LocalPosition.y m_LocalPosition.z".Split(' ').ToDictionary(Crc.Of);
        static bool Simple(Type t) => t == typeof(float) || t == typeof(int) || t == typeof(bool) || t.IsEnum || t == typeof(byte) || t == typeof(short) || t == typeof(double);
        static Dictionary<uint, FieldInfo[]> Of(Type t)
        {
            if (fields.TryGetValue(t, out var d)) return d; fields[t] = d = new();
            void Go(Type x, string pre, FieldInfo[] path)
            {
                if (path.Length > 4) return;
                foreach (var f in path.Length == 0 ? Serial.Fields(x) : x.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    var p = path.Append(f).ToArray(); if (Simple(f.FieldType) || typeof(Object).IsAssignableFrom(f.FieldType)) d.TryAdd(Crc.Of(pre + f.Name), p);
                    else if (!f.FieldType.IsPrimitive && !f.FieldType.IsArray && !f.FieldType.IsGenericType && f.FieldType != typeof(string)) Go(f.FieldType, pre + f.Name + ".", p);
                }
            }
            Go(t, "", Array.Empty<FieldInfo>()); return d;
        }
        static Slot Number(Func<float> g, Action<float> s, bool step = false) => new() { get = () => new[] { g() }, set = v => s(v[0]), step = step };
        static Slot Script(NScript s, uint attr)
        {
            if (names.GetValueOrDefault(attr) == "m_Enabled") return Number(() => s.enabled ? 1 : 0, v => Life.SetEnabled(s, v > .5f), true);
            if (!Of(s.obj.GetType()).TryGetValue(attr, out var path)) return null; object o = s.obj; var last = path[^1]; var ft = last.FieldType;
            object Read() { object x = o; foreach (var f in path) { if (x == null) return null; x = f.GetValue(x); } return x; }
            void Write(object v)
            {
                if (path.Length == 1) { last.SetValue(o, v); return; } var chain = new object[path.Length]; chain[0] = o; for (int i = 1; i < path.Length; i++) chain[i] = path[i - 1].GetValue(chain[i - 1]);
                last.SetValue(chain[^1], v); for (int i = path.Length - 1; i > 0 && path[i - 1].FieldType.IsValueType; i--) path[i - 1].SetValue(chain[i - 1], chain[i]);
            }
            if (typeof(Object).IsAssignableFrom(ft)) return new Slot { defObj = Read() as Object, setObj = v => { if (!ReferenceEquals(Read(), v)) { Write(v); Changed(s); } } };
            float Num() { var v = Read(); return v switch { float f => f, bool b => b ? 1 : 0, int i => i, null => 0, double d => (float)d, _ => Convert.ToSingle(v) }; }
            return new Slot
            {
                step = ft != typeof(float) && ft != typeof(double), get = () => new[] { Num() },
                set = a =>
                {
                    float v = a[0]; if (ft == typeof(float)) { if (Num() == v) return; Write(v); }
                    else { object b = ft == typeof(bool) ? v > .5f : ft.IsEnum ? Enum.ToObject(ft, (int)MathF.Round(v)) : Convert.ChangeType((int)MathF.Round(v), ft); if (Equals(b, Read())) return; Write(b); }
                    Changed(s);
                }
            };
        }
        static void Changed(NScript s) { if (s.msg?.Find("OnDidApplyAnimationProperties") is { } m) Life.Call(s.obj, m, "OnDidApplyAnimationProperties"); }
        static Slot Part(Func<Color> g, Action<Color> s, int i) => Number(() => g()[i], v => { var c = g(); if (c[i] == v) return; c[i] = v; s(c); });
        static Slot V2(NTransform t, Func<Vector2> g, Action<Vector2> s, int i) => Number(() => g()[i], v => { var c = g(); if (c[i] == v) return; c[i] = v; s(c); RectTransformCalls.Changed(t, true); });
        public static readonly HashSet<string> Unknown = new();
        public static Slot Make(NTransform t, Binding b)
        {
            var s = Find(t, b);
            if (s == null) { string k = $"{(b.type == 114 ? Assets.ScriptName(b.script) : b.type.ToString())}.{names.GetValueOrDefault(b.attr) ?? b.attr.ToString()}"; if (Unknown.Add(k)) Log.Info($"[anim] cannot animate {k} on {t.go.name}"); return null; }
            if (s.get != null) { s.def = s.get(); s.n = s.def.Length; } return s;
        }
        static Slot Find(NTransform t, Binding b)
        {
            var g = t.go; string name = names.GetValueOrDefault(b.attr) ?? "", stem = name.Split('.')[0]; int axis = 0; if (name.Length > 2 && name[^2] == '.') { axis = "xyzw".IndexOf(name[^1]); if (axis < 0) axis = "rgba".IndexOf(name[^1]); }
            if (b.type == 4) switch (b.attr)
                {
                    case 1: return new Slot { get = () => { var p = t.Pos; return new[] { p.x, p.y, p.z }; }, set = v => { var p = new Vector3(v[0], v[1], v[2]); var q = t.Pos; if (p.x != q.x || p.y != q.y || p.z != q.z) t.Pos = p; } };
                    case 2: return new Slot { quat = true, get = () => new[] { t.rot.x, t.rot.y, t.rot.z, t.rot.w }, set = v => { t.rot = Geo.Norm(new(v[0], v[1], v[2], v[3])); t.Dirty(); } };
                    case 3: return new Slot { get = () => new[] { t.scale.x, t.scale.y, t.scale.z }, set = v => { var p = new Vector3(v[0], v[1], v[2]); var q = t.scale; if (p.x == q.x && p.y == q.y && p.z == q.z) return; t.scale = p; t.Dirty(); } };
                    case 4: return new Slot { get = () => { var e = Geo.ToEuler(t.rot) * (180 / MathF.PI); return new[] { e.x, e.y, e.z }; }, set = v => { t.rot = Geo.Euler(new Vector3(v[0], v[1], v[2]) * (MathF.PI / 180)); t.Dirty(); } };
                    default: return null;
                }
            if (b.type == 1) return Number(() => g.self ? 1 : 0, v => Life.SetActive(g, v > .5f), true);
            if (b.type == 224) switch (stem)
                {
                    case "m_AnchoredPosition": return Number(() => t.aPos[axis], v => { if (t.aPos[axis] == v) return; t.aPos[axis] = v; t.Dirty(); });
                    case "m_SizeDelta": return V2(t, () => t.size, v => t.size = v, axis);
                    case "m_AnchorMin": return V2(t, () => t.aMin, v => t.aMin = v, axis);
                    case "m_AnchorMax": return V2(t, () => t.aMax, v => t.aMax = v, axis);
                    case "m_Pivot": return V2(t, () => t.pivot, v => t.pivot = v, axis);
                    case "m_LocalPosition": return Number(() => t.pos[axis], v => { t.pos[axis] = v; t.Dirty(); });
                    default: return null;
                }
            NComponent c = null; foreach (var x in g.comps) if (x.obj is { } so && (b.type == 114 ? x is NScript && IsScript(so.GetType(), b.script) : x.cls == b.type || x.cls == 0 && Assets.ClassOf(so.GetType()) == b.type)) { c = x; break; }
            if (c == null) return null; if (c is NScript ns) return Script(ns, b.attr); if (name == "m_Enabled") return Number(() => c.enabled ? 1 : 0, v => Life.SetEnabled(c, v > .5f), true);
            if (c is NSpriteRend r)
            {
                if (b.pptr) return new Slot { defObj = r.sprite, setObj = v => r.sprite = v };
                switch (stem)
                {
                    case "m_Color": return Part(() => r.color, v => r.color = v, axis);
                    case "m_FlipX": return Number(() => r.fx ? 1 : 0, v => r.fx = v > .5f, true);
                    case "m_FlipY": return Number(() => r.fy ? 1 : 0, v => r.fy = v > .5f, true);
                    case "m_Size": return Number(() => r.size[axis], v => r.size[axis] = v);
                    case "m_SortingOrder": return Number(() => r.order, v => r.order = (int)v, true);
                    default: return null;
                }
            }
            if (c is NGroup cg && name == "m_Alpha") return Number(() => cg.alpha, v => cg.alpha = v); var f = c.Animate(stem, axis); return f.g != null ? Number(f.g, f.s) : null;
        }
        static readonly Dictionary<(Type, (SFile, long)), bool> isScript = new();
        static bool IsScript(Type t, (SFile f, long p) s) { if (isScript.TryGetValue((t, s), out bool r)) return r; var w = s.f == null ? null : Assets.Script2(s).type; return isScript[(t, s)] = w != null && w.IsAssignableFrom(t); }
    }

    /// <summary>Plays a controller: states, transitions, blending, default values and events.</summary>
    public sealed class NAnimator : NComponent
    {
        public Object avatar, ctl; public AnimatorCullingMode cull; public AnimatorUpdateMode mode; public bool root, keep, fire = true; public float speed = 1; float[] floats; int[] ints; bool[] bools; Lay[] lays; Slot[] slots;
        readonly Dictionary<Object, (NClip c, int[] slot)> clips = new(ReferenceEqualityComparer.Instance); NController con; Object bound; bool live; float[] weights;
        public sealed class Lay { public NController.Layer def; public NController.Machine m; public float weight, t, nt, tt, dur, pendingTime, pendingFade, prev, nprev; public int cur, next = -1, pendingState = -1; public bool isFixed, pendingFixed, justSet; }
        public override void Parse(Rd r) { avatar = r.Obj(); ctl = r.Obj(); cull = (AnimatorCullingMode)r.I32(); mode = (AnimatorUpdateMode)r.I32(); root = r.Bool(); r.Bool(); r.Bool(); r.Align(); r.Bool(); r.Bool(); keep = r.Bool(); }
        public override Native Copy() => new NAnimator { cls = cls, name = name, enabled = enabled, avatar = avatar, ctl = ctl, cull = cull, mode = mode, root = root, keep = keep, speed = speed, weights = lays?.Select(l => l.weight).ToArray() ?? weights };
        public override void Added() => All<NAnimator>.Add(this); public override void Removed() => All<NAnimator>.Remove(this);
        public override void Switched(bool on) { if (on == live) return; live = on; if (on && !keep) ResetStates(); }
        static NController Source(Object o) { for (int i = 0; i < 8 && Table.Alive(o); i++) { var n = Table.Get(o); if (n is NController c) return c; if (n is NOverride v) o = v.source; else return null; } return null; }
        Object Clip(int i)
        {
            if (i < 0 || i >= con.clips.Length) return null; var c = con.clips[i];
            for (var o = ctl; Table.Alive(o) && Table.Get(o) is NOverride v; o = v.source) foreach (var (a, b) in v.clips) if (ReferenceEquals(a, c) && Table.Alive(b)) return b;
            return Table.Alive(c) ? c : null;
        }
        public void Unbind() { if (slots != null) WriteDefaults(); bound = null; con = null; clips.Clear(); lays = null; slots = null; }
        public void Bind()
        {
            if (ReferenceEquals(bound, ctl)) return; bound = ctl; clips.Clear(); con = Source(ctl); lays = null; slots = null; if (con?.machines == null) { con = null; return; }
            floats = (float[])con.floats.Clone(); ints = (int[])con.ints.Clone(); bools = (bool[])con.bools.Clone(); lays = con.layers.Select((l, i) => new Lay { def = l, m = con.machines[l.machine], weight = weights != null && i < weights.Length ? weights[i] : i == 0 ? 1 : l.weight }).ToArray();
            var paths = new Dictionary<uint, NTransform>(); void Walk(NTransform t, string p) { paths.TryAdd(p == "" ? 0 : Crc.Of(p), t); foreach (var k in t.kids) Walk(k, p == "" ? k.go.name : p + "/" + k.go.name); } Walk(go.tr, "");
            var made = new Dictionary<(uint, uint, int, (SFile, long)), int>(); var list = new List<Slot>();
            for (int i = 0; i < con.clips.Length; i++)
            {
                var o = Clip(i); if (o is null || clips.ContainsKey(o)) continue; var c = Table.Get<NClip>(o); var ix = new int[c.bindings.Length];
                for (int b = 0; b < ix.Length; b++) { var q = c.bindings[b]; var k = (q.path, q.attr, q.type, q.script); if (!made.TryGetValue(k, out int s)) { var sl = paths.TryGetValue(q.path, out var t) ? Binder.Make(t, q) : null; if (sl == null) s = -1; else { s = list.Count; list.Add(sl); } made[k] = s; } ix[b] = s; }
                clips[o] = (c, ix);
            }
            slots = list.ToArray(); ResetStates();
        }
        public void ResetStates() { if (lays == null) return; foreach (var l in lays) { l.cur = l.m.start; l.next = -1; var s = St(l, l.cur); l.t = s == null ? 0 : s.cycleId != 0 ? Float(s.cycleId) : s.cycle; l.prev = -1; l.justSet = true; l.pendingState = -1; } }
        public void WriteDefaults() { if (slots != null) foreach (var s in slots) if (s.setObj != null) s.setObj(s.defObj); else s.set(s.def); }

        #region parameters
        bool P(uint id, out NController.Param p) { Bind(); if (con != null) foreach (var x in con.pars) if (x.id == id) { p = x; return true; } p = default; return false; }
        public float Float(uint id) => !P(id, out var p) ? 0 : p.type == 1 ? floats[p.index] : p.type == 3 ? ints[p.index] : bools[p.index] ? 1 : 0;
        public void Set(uint id, float v) { if (!P(id, out var p)) return; if (p.type == 1) floats[p.index] = v; else if (p.type == 3) ints[p.index] = (int)v; else bools[p.index] = v != 0; }
        public NController Con { get { Bind(); return con; } }
        public Lay[] Lays { get { Bind(); return lays ?? Array.Empty<Lay>(); } }
        #endregion

        #region states
        readonly List<(Object clip, float w)> mix = new(), mix2 = new();
        static NController.State St(Lay l, int i) => i >= 0 && i < l.m.states.Length ? l.m.states[i] : null;
        /// <summary>The clips a state plays now, with their share.</summary>
        public void Motion(Lay l, int state, List<(Object clip, float w)> r)
        {
            r.Clear(); var s = St(l, state); if (s == null || l.def.set >= s.trees.Length) return; int t = s.trees[l.def.set]; if (t < 0 || t >= s.blend.Length) return; var nodes = s.blend[t];
            void Go(int i, float w)
            {
                if (w <= 0 || i >= nodes.Length) return; var n = nodes[i]; if (n.kids.Length == 0) { if (Clip((int)n.clip) is { } c) r.Add((c, w)); return; } if (n.kids.Length == 1) { Go(n.kids[0], w); return; }
                float x = Float(n.x); int k = 0; while (k < n.th.Length - 1 && x >= n.th[k + 1]) k++; if (k >= n.th.Length - 1 || x <= n.th[k]) { Go(n.kids[Math.Min(k, n.kids.Length - 1)], w); return; } float u = (x - n.th[k]) / (n.th[k + 1] - n.th[k]); Go(n.kids[k], w * (1 - u)); Go(n.kids[k + 1], w * u);
            }
            if (nodes.Length > 0) Go(0, 1);
        }
        float Length(Lay l, int state) { Motion(l, state, mix2); float d = 0; foreach (var (c, w) in mix2) d += w * Table.Get<NClip>(c).Length; return d > 1e-5f ? d : 1; }
        float Speed(NController.State s) => s == null ? 1 : s.speed * (s.speedId != 0 ? Float(s.speedId) : 1);
        bool Loops(Lay l, int state) { Motion(l, state, mix2); return mix2.Count > 0 && Table.Get<NClip>(mix2[0].clip).loop; }
        bool Pass(NController.Cond[] cs) { foreach (var c in cs) { float v = Float(c.id); if (!(c.mode switch { 1 => v != 0, 2 => v == 0, 3 => v > c.value, 4 => v < c.value, 6 => v == c.value, 7 => v != c.value, _ => true })) return false; } return true; }
        void Use(NController.Cond[] cs) { foreach (var c in cs) if (P(c.id, out var p) && p.type == 9) bools[p.index] = false; }
        public int Has(int layer, uint hash) { var l = Lays; return layer < 0 || layer >= l.Length ? -1 : Array.FindIndex(l[layer].m.states, x => x.name == hash || x.path == hash || x.full == hash); }
        public void Go(uint hash, int layer, float time, float fade, bool isFixed)
        {
            Bind(); if (lays == null) return;
            for (int i = 0; i < lays.Length; i++) { if (layer >= 0 && i != layer) continue; var l = lays[i]; int s = hash == 0 ? l.cur : Has(i, hash); if (s < 0) continue; l.pendingState = s; l.pendingTime = time; l.pendingFade = fade; l.pendingFixed = isFixed; return; }
            if (Binder.Unknown.Add(con.name + hash)) Log.Info($"[anim] {go.name}: no state {hash} in {con.name}");
        }
        static void Enter(Lay l, int dest, float offset, float fade, bool isFixed)
        {
            if (fade <= 0) { l.cur = dest; l.t = offset; l.prev = -1; l.next = -1; l.justSet = true; } else { l.next = dest; l.nt = offset; l.nprev = -1; l.tt = 0; l.dur = fade; l.isFixed = isFixed; }
        }
        int Dest(Lay l, int d) { for (int guard = 0; d >= 30000 && guard < 10; guard++) { if (d - 30000 >= l.m.sel.Length) return l.m.start; int x = -1; foreach (var (to, cs) in l.m.sel[d - 30000].trans) if (Pass(cs)) { x = to; break; } if (x < 0) return l.m.start; d = x; } return d; }
        bool Check(Lay l, NController.Trans[] ts, float from, float to, bool any)
        {
            foreach (var t in ts)
            {
                if (any && !t.self && Dest(l, t.dest) == l.cur) continue;
                if (t.hasExit) { float e = t.exit; if (!(e <= 1 && Loops(l, l.cur) ? MathF.Floor(to - e) > MathF.Floor(from - e) || from <= e && to >= e : to >= e)) continue; } else if (t.conds.Length == 0) continue;
                if (!Pass(t.conds)) continue; Use(t.conds); Enter(l, Dest(l, t.dest), t.offset, t.duration, t.isFixed); return true;
            }
            return false;
        }
        readonly List<(Object clip, int e, Lay l)> fired = new();
        public void Update(float dt)
        {
            Bind(); if (con == null) return; dt *= speed; fired.Clear();
            foreach (var l in lays)
            {
                if (l.pendingState >= 0)
                {
                    int s = l.pendingState; l.pendingState = -1; bool none = float.IsNegativeInfinity(l.pendingTime);
                    if (!(none && s == l.cur && l.next < 0 && l.pendingFade <= 0)) Enter(l, s, none ? 0 : l.pendingFixed ? l.pendingTime / Length(l, s) : l.pendingTime, l.pendingFade, l.pendingFixed);
                }
                var st = St(l, l.cur); if (st == null) continue; float len = Length(l, l.cur), from = l.t; if (!l.justSet) l.t += dt * Speed(st) / len; l.justSet = false; if (st.timeId != 0) l.t = Float(st.timeId); Events(l, l.cur, l.prev, l.t); l.prev = l.t;
                if (l.next >= 0)
                {
                    l.nt += dt * Speed(St(l, l.next)) / Length(l, l.next); Events(l, l.next, l.nprev, l.nt); l.nprev = l.nt; l.tt += l.isFixed ? dt / l.dur : dt / (len * l.dur);
                    if (l.tt >= 1) { l.cur = l.next; l.t = l.nt; l.prev = l.nprev; l.next = -1; }
                }
                else if (!Check(l, l.m.any, from, l.t, true)) Check(l, st.trans, from, l.t, false);
            }
            Apply(); if (fire && fired.Count > 0) foreach (var (c, e, l) in fired.ToArray()) Send(c, e, l);
        }
        void Events(Lay l, int state, float from, float to)
        {
            Motion(l, state, mix);
            foreach (var (o, w) in mix)
            {
                var c = Table.Get<NClip>(o); if (c.events.Length == 0) continue; float len = c.Length > 0 ? c.Length : 1;
                for (int i = 0; i < c.events.Length; i++)
                {
                    float e = Math.Clamp((c.events[i].time - c.start) / len, 0, 1); bool hit = from < 0 ? to >= e && to - e < .5f : c.loop ? MathF.Floor(to - e) > MathF.Floor(from - e) : from < e && to >= e; if (hit) fired.Add((o, i, l));
                }
            }
        }
        void Send(Object clip, int i, Lay l)
        {
            if (destroyed || !Table.Alive(clip)) return; var e = Table.Get<NClip>(clip).events[i]; string fn = e.functionName; if (string.IsNullOrEmpty(fn)) return; bool sent = false;
            e.m_Source = AnimationEventSource.Animator; e.m_AnimatorStateInfo = Info(l, false); e.m_AnimatorClipInfo = new AnimatorClipInfo { m_ClipInstanceID = Table.Get(clip).id, m_Weight = 1 };
            foreach (var c in go.comps.ToArray())
            {
                if (c is not NScript { awake: true, destroyed: false } s || (s.msg ??= Messages.Of(s.obj.GetType())).Find(fn) is not { } m) continue; sent = true; var ps = m.GetParameters(); if (ps.Length == 0) { Life.Call(s.obj, m, fn); continue; }
                var pt = ps[0].ParameterType; object a = pt == typeof(AnimationEvent) ? e : pt == typeof(float) ? e.floatParameter : pt == typeof(int) ? e.intParameter : pt == typeof(string) ? e.stringParameter : pt.IsEnum ? Enum.ToObject(pt, e.intParameter) : pt.IsInstanceOfType(e.objectReferenceParameter) ? e.objectReferenceParameter : null; Life.Call(s.obj, m, fn, new[] { a });
            }
            if (!sent && e.messageOptions == SendMessageOptions.RequireReceiver && Binder.Unknown.Add(go.name + fn)) Log.Info($"[anim] '{go.name}' AnimationEvent '{fn}' has no receiver");
        }
        public AnimatorStateInfo Info(Lay l, bool next)
        {
            int i = next ? l.next : l.cur; var s = St(l, i); if (s == null) return default; float sp = Math.Abs(Speed(s)); if (sp < 1e-5f) sp = 1;
            return new AnimatorStateInfo { m_Name = (int)s.name, m_Path = (int)s.path, m_FullPath = (int)s.full, m_NormalizedTime = next ? l.nt : l.t, m_Length = Length(l, i) / sp, m_Speed = s.speed, m_SpeedMultiplier = s.speedId != 0 ? Float(s.speedId) : 1, m_Tag = (int)s.tag, m_Loop = Loops(l, i) ? 1 : 0 };
        }
        #endregion

        static readonly float[] tmp = new float[4];
        void Gather(Lay l, int state, float t, float w)
        {
            if (w <= 0) return; Motion(l, state, mix);
            foreach (var (o, cw) in mix)
            {
                if (!clips.TryGetValue(o, out var e)) continue; var c = e.c; float k = w * cw, x = c.start + (c.loop ? t - MathF.Floor(t) : Math.Clamp(t, 0, 1)) * c.Length; int ci = 0;
                for (int b = 0; b < c.bindings.Length; b++)
                {
                    int n = c.bindings[b].Count, si = e.slot[b]; if (si < 0) { ci += n; continue; } var s = slots[si];
                    if (s.setObj != null) { int pi = (int)c.Eval(ci++, x); if (k > s.objW) { s.objW = k; s.accObj = pi >= 0 && pi < c.pptr.Length && c.pptr[pi].p != 0 ? Assets.Get(c.pptr[pi].f, c.pptr[pi].p) : null; } continue; }
                    for (int q = 0; q < n; q++) tmp[q] = c.Eval(ci + q, x); ci += n; if (s.step) { if (k > s.w) { s.acc[0] = tmp[0]; s.w = k; } continue; }
                    float sg = 1; if (s.quat && s.w > 0) { float d = 0; for (int q = 0; q < 4; q++) d += tmp[q] * s.acc[q]; if (d < 0) sg = -1; } for (int q = 0; q < n; q++) s.acc[q] += k * sg * tmp[q]; s.w += k;
                }
            }
        }
        void Apply()
        {
            foreach (var s in slots) if (s.setObj != null) s.obj = s.defObj; else Array.Copy(s.def, s.val, s.n);
            for (int li = 0; li < lays.Length; li++)
            {
                var l = lays[li]; float lw = li == 0 ? 1 : l.weight; if (lw <= 0) continue; foreach (var s in slots) { s.w = 0; s.objW = 0; Array.Clear(s.acc); }
                float u = l.next >= 0 ? Math.Clamp(l.tt, 0, 1) : 0; Gather(l, l.cur, l.t, 1 - u); if (l.next >= 0) Gather(l, l.next, l.nt, u);
                foreach (var s in slots)
                {
                    if (s.setObj != null) { if (s.objW > 0 && lw >= .5f) s.obj = s.accObj; continue; } if (s.w <= 0) continue; if (s.step) { if (lw >= .5f) s.val[0] = s.acc[0]; continue; }
                    float rest = Math.Max(0, 1 - s.w); for (int q = 0; q < s.n; q++) { float v = s.acc[q] + rest * (li == 0 ? s.def[q] : s.val[q]); s.val[q] += (v - s.val[q]) * lw; }
                }
            }
            var all = slots; foreach (var s in all) { if (destroyed) return; if (s.setObj != null) s.setObj(s.obj); else s.set(s.val); }
        }
        public static void Frame(bool isFixed)
        {
            foreach (var a in All<NAnimator>.L.ToArray()) { if (a.destroyed || !a.Live || (a.mode == AnimatorUpdateMode.AnimatePhysics) != isFixed) continue; try { a.Update(isFixed ? Player.FixedDelta : a.mode == AnimatorUpdateMode.UnscaledTime ? Player.UnscaledDelta : Player.Delta); } catch (Exception e) { Log.Error("animator " + a.go?.name, e); } }
        }
    }
}
