using System; using System.Collections.Generic; using System.Linq; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    public static class Crc { static readonly uint[] t = Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1; return c; }).ToArray(); public static uint Of(string s) { uint c = 0xFFFFFFFF; foreach (byte b in System.Text.Encoding.UTF8.GetBytes(s ?? "")) c = t[(c ^ b) & 255] ^ c >> 8; return ~c; } }

    public struct Binding { public uint path, attr; public (SFile, long) script; public int type; public byte custom; public bool pptr; public int Count => type == 4 ? attr is 2 ? 4 : attr is 1 or 3 or 4 ? 3 : 1 : 1; }
    /// <summary>An animation clip: streamed (cubic), dense (sampled) and constant curves, in that order.</summary>
    public sealed class NClip : NAsset
    {
        public bool legacy, loop, hasEvents; public float rate = 60, start, stop, cycle; public WrapMode wrap; public Binding[] bindings = Array.Empty<Binding>(); public (SFile f, long p)[] pptr = Array.Empty<(SFile, long)>(); public AnimationEvent[] events = Array.Empty<AnimationEvent>(); public Bounds bounds;
        public (float t, float a, float b, float c, float d)[][] streamed = Array.Empty<(float, float, float, float, float)[]>(); public float[] dense = Array.Empty<float>(), constant = Array.Empty<float>(); public int denseCount, frames; public float denseRate, denseBegin; public int left; public int oldCurves;
        public float Length => stop - start;
        static void X(ref Rd r) => r.o += 40;
        static void Hand(ref Rd r) { X(ref r); r.Skip(4); r.o += 16; }
        public override void Parse(Rd r)
        {
            legacy = r.Bool(); r.Bool(); r.Bool(); r.Align(); void Keys(ref Rd r, int size) { for (int i = r.Count(); i > 0; i--) { for (int k = r.Count(); k > 0; k--) r.o += 4 + 3 * size + 4 + 2 * size; r.o += 12; r.Str(); oldCurves++; } }
            Keys(ref r, 16); int nc = r.Count(); if (nc > 0) throw new System.IO.InvalidDataException("compressed curves"); Keys(ref r, 12); Keys(ref r, 12); Keys(ref r, 12);
            for (int i = r.Count(); i > 0; i--) { Serial.ReadCurve(ref r); r.Str(); r.Str(); r.I32(); r.Ref(); oldCurves++; } for (int i = r.Count(); i > 0; i--) { for (int k = r.Count(); k > 0; k--) { r.F(); r.Ref(); } r.Str(); r.Str(); r.I32(); r.Ref(); oldCurves++; }
            rate = r.F(); wrap = (WrapMode)r.I32(); var c = r.V3(); bounds = new Bounds(c, r.V3() * 2); int msize = r.I32();
            X(ref r); r.o += 28; for (int i = r.Count(); i > 0; i--) { X(ref r); r.o += 24; } Hand(ref r); Hand(ref r); r.Skip(4); r.Skip(12); X(ref r); X(ref r); X(ref r); X(ref r); r.o += 12;
            int n = r.Count(4); int end = r.o + 4 * n; var raw = r; r.o = end; int sc = r.I32(); var tmp = new List<(float, float, float, float, float)>[sc]; for (int i = 0; i < sc; i++) tmp[i] = new();
            while (raw.o < end) { float t = raw.F(); int k = raw.I32(); if (float.IsPositiveInfinity(t)) break; for (; k > 0; k--) { int ix = raw.I32(); tmp[ix].Add((t, raw.F(), raw.F(), raw.F(), raw.F())); } } streamed = tmp.Select(t => t.ToArray()).ToArray();
            frames = r.I32(); denseCount = r.I32(); denseRate = r.F(); denseBegin = r.F(); dense = new float[r.Count(4)]; for (int i = 0; i < dense.Length; i++) dense[i] = r.F(); constant = new float[r.Count(4)]; for (int i = 0; i < constant.Length; i++) constant[i] = r.F();
            start = r.F(); stop = r.F(); r.F(); r.F(); cycle = r.F(); r.F(); r.Skip(4); r.Skip(8); r.Skip(4); r.Bool(); loop = r.Bool(); r.o += 9; r.Align();
            bindings = new Binding[r.Count()]; for (int i = 0; i < bindings.Length; i++) { bindings[i] = new Binding { path = (uint)r.I32(), attr = (uint)r.I32(), script = r.Ref(), type = r.I32(), custom = r.U8(), pptr = r.Bool() }; r.Align(); } pptr = new (SFile, long)[r.Count(12)]; for (int i = 0; i < pptr.Length; i++) pptr[i] = r.Ref(); r.Bool(); r.Bool(); r.Align();
            events = new AnimationEvent[r.Count()]; for (int i = 0; i < events.Length; i++) { float t = r.F(); string fn = r.Str(), data = r.Str(); var o = r.Obj(); events[i] = new AnimationEvent { time = t, functionName = fn, stringParameter = data, objectReferenceParameter = o, floatParameter = r.F(), intParameter = r.I32(), messageOptions = (SendMessageOptions)r.I32() }; } left = r.end - r.o;
        }
        public int Curves => streamed.Length + denseCount + constant.Length;
        /// <summary>The value of one curve at a time inside the clip.</summary>
        public float Eval(int i, float t)
        {
            if (i < streamed.Length) { var s = streamed[i]; if (s.Length == 0) return 0; int lo = 0, hi = s.Length - 1; while (lo < hi) { int m = (lo + hi + 1) / 2; if (s[m].t <= t) lo = m; else hi = m - 1; } var k = s[lo]; if (float.IsInfinity(k.t) || t < k.t) return k.d; float x = t - k.t; return ((k.a * x + k.b) * x + k.c) * x + k.d; }
            i -= streamed.Length; if (i < denseCount) { float f = Math.Clamp((t - denseBegin) * denseRate, 0, frames - 1); int a = (int)f, b = Math.Min(a + 1, frames - 1); float u = f - a; return dense[a * denseCount + i] * (1 - u) + dense[b * denseCount + i] * u; } i -= denseCount; return i < constant.Length ? constant[i] : 0;
        }
    }

    public sealed class NController : NAsset
    {
        public struct Cond { public int mode; public uint id; public float value; }
        public sealed class Trans { public Cond[] conds; public int dest; public uint id, user, full; public float duration, offset, exit; public bool hasExit, isFixed, ordered, self; public int interrupt; }
        public sealed class Node { public int type; public uint x, y, clip; public int[] kids; public float[] th, mag, pairMag; public Vector2[] pos, pair; public int[][] near; public uint[] direct; public bool normalized; public float duration, cycle; public bool mirror; }
        public sealed class State { public Trans[] trans; public int[] trees; public Node[][] blend; public uint name, path, full, tag, speedId, mirrorId, cycleId, timeId; public float speed, cycle; public bool defaults, loop; }
        public sealed class Selector { public (int dest, Cond[] conds)[] trans; public uint full; public bool entry; }
        public sealed class Machine { public State[] states; public Trans[] any; public Selector[] sel; public int start, sets; }
        public sealed class Layer { public int machine, set, mode; public float weight; public bool ik, timing; public uint binding; public Dictionary<uint, float> mask; }
        public struct Param { public uint id; public int type, index; }
        public Layer[] layers = Array.Empty<Layer>(); public Machine[] machines; public Param[] pars; public float[] floats; public int[] ints; public bool[] bools; public Dictionary<uint, string> names = new(); public Object[] clips = Array.Empty<Object>(), behaviours = Array.Empty<Object>(); public Dictionary<(uint, int), (int at, int n)> ranges = new(); public int[] indices = Array.Empty<int>(); public int left;
        static T[] A<T>(ref Rd r, ReadFn<T> f) { var a = new T[r.Count()]; for (int i = 0; i < a.Length; i++) a[i] = f(ref r); return a; } delegate T ReadFn<T>(ref Rd r);
        static Cond C(ref Rd r) { var c = new Cond { mode = r.I32(), id = (uint)r.I32(), value = r.F() }; r.F(); return c; }
        static Trans Tr(ref Rd r) { var t = new Trans { conds = A(ref r, C), dest = r.I32(), full = (uint)r.I32(), id = (uint)r.I32(), user = (uint)r.I32(), duration = r.F(), offset = r.F(), exit = r.F(), hasExit = r.Bool(), isFixed = r.Bool() }; r.Align(); t.interrupt = r.I32(); t.ordered = r.Bool(); t.self = r.Bool(); r.Align(); return t; }
        static int I(ref Rd r) => r.I32(); static float F(ref Rd r) => r.F(); static Vector2 V(ref Rd r) => r.V2(); static uint U(ref Rd r) => (uint)r.I32();
        static Node Nd(ref Rd r) { var n = new Node { type = r.I32(), x = U(ref r), y = U(ref r), kids = A(ref r, I), th = A(ref r, F), pos = A(ref r, V), mag = A(ref r, F), pair = A(ref r, V), pairMag = A(ref r, F), near = A(ref r, (ref Rd q) => A(ref q, I)), direct = A(ref r, U), normalized = r.Bool() }; r.Align(); n.clip = U(ref r); n.duration = r.F(); n.cycle = r.F(); n.mirror = r.Bool(); r.Align(); return n; }
        static State St(ref Rd r) { var s = new State { trans = A(ref r, Tr), trees = A(ref r, I), blend = A(ref r, (ref Rd q) => A(ref q, Nd)), name = U(ref r), path = U(ref r), full = U(ref r), tag = U(ref r), speedId = U(ref r), mirrorId = U(ref r), cycleId = U(ref r), timeId = U(ref r), speed = r.F(), cycle = r.F() }; r.Bool(); s.defaults = r.Bool(); s.loop = r.Bool(); r.Bool(); r.Align(); return s; }
        static Selector Se(ref Rd r) { var s = new Selector { trans = A(ref r, (ref Rd q) => (q.I32(), A(ref q, C))), full = U(ref r), entry = r.Bool() }; r.Align(); return s; }
        static Machine Ma(ref Rd r) => new() { states = A(ref r, St), any = A(ref r, Tr), sel = A(ref r, Se), start = r.I32(), sets = r.I32() };
        static Layer La(ref Rd r) { var l = new Layer { machine = r.I32(), set = r.I32() }; r.o += 12; l.mask = new(); for (int i = r.Count(8); i > 0; i--) { uint k = U(ref r); l.mask[k] = r.F(); } l.binding = U(ref r); l.mode = r.I32(); l.weight = r.F(); l.ik = r.Bool(); l.timing = r.Bool(); r.Align(); return l; }
        public override void Parse(Rd r)
        {
            if (cls != 91) { raw = r; return; } r.I32(); layers = A(ref r, La); machines = A(ref r, Ma); pars = A(ref r, (ref Rd q) => new Param { id = U(ref q), type = q.I32(), index = q.I32() }); r.Skip(12); r.Skip(16); r.Skip(12); floats = A(ref r, F); ints = A(ref r, I); bools = A(ref r, (ref Rd q) => q.Bool()); r.Align();
            for (int i = r.Count(8); i > 0; i--) { uint k = U(ref r); names[k] = r.Str(); } clips = A(ref r, (ref Rd q) => q.Obj()); for (int i = r.Count(16); i > 0; i--) { var k = (U(ref r), r.I32()); ranges[k] = (r.I32(), r.I32()); } indices = A(ref r, I); behaviours = A(ref r, (ref Rd q) => q.Obj()); r.Bool(); r.Align(); left = r.end - r.o;
        }
    }
    public sealed class NOverride : NAsset { public Object source; public List<(Object a, Object b)> clips = new(); public override void Parse(Rd r) { source = r.Obj(); for (int i = r.Count(24); i > 0; i--) clips.Add((r.Obj(), r.Obj())); } public override Native Copy() { var n = (NOverride)base.Copy(); n.clips = new(clips); return n; } }
}
