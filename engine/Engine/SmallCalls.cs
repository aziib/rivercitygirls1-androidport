using System; using System.Linq; using UnityEngine;
namespace Rcg
{
    [For("UnityEngine.RectOffset")] public static class RectOffsetCalls
    {
        sealed class V { public int l, r, t, b; }
        static V N(RectOffset o) => Boxes.Get<V>(o.m_Ptr);
        public static IntPtr InternalCreate() => Boxes.Add(new V());
        public static void InternalDestroy(IntPtr p) => Boxes.Free(p);
        public static int get_left(RectOffset o) => N(o).l;
        public static void set_left(RectOffset o, int v) => N(o).l = v;
        public static int get_right(RectOffset o) => N(o).r;
        public static void set_right(RectOffset o, int v) => N(o).r = v;
        public static int get_top(RectOffset o) => N(o).t;
        public static void set_top(RectOffset o, int v) => N(o).t = v;
        public static int get_bottom(RectOffset o) => N(o).b;
        public static void set_bottom(RectOffset o, int v) => N(o).b = v;
        public static int get_horizontal(RectOffset o) => N(o).l + N(o).r;
        public static int get_vertical(RectOffset o) => N(o).t + N(o).b;
        public static void Add_Injected(RectOffset o, ref Rect a, ref Rect r) { var n = N(o); r = new Rect(a.x - n.l, a.y - n.t, a.width + n.l + n.r, a.height + n.t + n.b); }
        public static void Remove_Injected(RectOffset o, ref Rect a, ref Rect r) { var n = N(o); r = new Rect(a.x + n.l, a.y + n.t, a.width - n.l - n.r, a.height - n.t - n.b); }
    }
    [For("UnityEngine.Gradient")] public static class GradientCalls
    {
        public sealed class G { public GradientColorKey[] c = { new(Color.white, 0), new(Color.white, 1) }; public GradientAlphaKey[] a = { new(1, 0), new(1, 1) }; public GradientMode mode; }
        static G N(Gradient g) => Boxes.Get<G>(g.m_Ptr);
        public static IntPtr Init() => Boxes.Add(new G());
        public static void Cleanup(Gradient g) => Boxes.Free(g.m_Ptr);
        public static bool Internal_Equals(Gradient g, IntPtr o) { var a = N(g); var b = Boxes.Get<G>(o); return a.mode == b.mode && a.c.SequenceEqual(b.c) && a.a.SequenceEqual(b.a); }
        public static GradientColorKey[] get_colorKeys(Gradient g) => (GradientColorKey[])N(g).c.Clone();
        public static void set_colorKeys(Gradient g, GradientColorKey[] v) => N(g).c = v.OrderBy(k => k.time).ToArray();
        public static GradientAlphaKey[] get_alphaKeys(Gradient g) => (GradientAlphaKey[])N(g).a.Clone();
        public static void set_alphaKeys(Gradient g, GradientAlphaKey[] v) => N(g).a = v.OrderBy(k => k.time).ToArray();
        public static GradientMode get_mode(Gradient g) => N(g).mode;
        public static void set_mode(Gradient g, GradientMode v) => N(g).mode = v;
        public static void SetKeys(Gradient g, GradientColorKey[] c, GradientAlphaKey[] a) { set_colorKeys(g, c); set_alphaKeys(g, a); }
        public static void Evaluate_Injected(Gradient g, float t, ref Color r) => r = Evaluate(N(g), t);
        internal static Color Evaluate(G n, float t)
        {
            Color c = Color.white; if (n.c.Length > 0) { int i = Array.FindIndex(n.c, k => k.time >= t); if (i < 0) c = n.c[^1].color; else if (i == 0 || n.mode == GradientMode.Fixed) c = n.c[i].color; else c = Color.LerpUnclamped(n.c[i - 1].color, n.c[i].color, (t - n.c[i - 1].time) / (n.c[i].time - n.c[i - 1].time)); }
            if (n.a.Length > 0) { int i = Array.FindIndex(n.a, k => k.time >= t); if (i < 0) c.a = n.a[^1].alpha; else if (i == 0 || n.mode == GradientMode.Fixed) c.a = n.a[i].alpha; else c.a = n.a[i - 1].alpha + (n.a[i].alpha - n.a[i - 1].alpha) * (t - n.a[i - 1].time) / (n.a[i].time - n.a[i - 1].time); }
            return c;
        }
    }
}
