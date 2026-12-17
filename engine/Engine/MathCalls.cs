using System; using System.Collections.Generic; using System.Linq; using System.Runtime.InteropServices; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    [For("UnityEngine.Quaternion")] public static class QuaternionCalls
    {
        public static void FromToRotation_Injected(ref Vector3 a, ref Vector3 b, ref Quaternion r) => r = Geo.FromTo(a, b);
        public static void Inverse_Injected(ref Quaternion q, ref Quaternion r) => r = Geo.Conj(q);
        public static void Slerp_Injected(ref Quaternion a, ref Quaternion b, float t, ref Quaternion r) => r = Geo.Slerp(a, b, Math.Clamp(t, 0, 1));
        public static void SlerpUnclamped_Injected(ref Quaternion a, ref Quaternion b, float t, ref Quaternion r) => r = Geo.Slerp(a, b, t);
        public static void Lerp_Injected(ref Quaternion a, ref Quaternion b, float t, ref Quaternion r) => r = Geo.Lerp(a, b, Math.Clamp(t, 0, 1));
        public static void LerpUnclamped_Injected(ref Quaternion a, ref Quaternion b, float t, ref Quaternion r) => r = Geo.Lerp(a, b, t);
        public static void Internal_FromEulerRad_Injected(ref Vector3 e, ref Quaternion r) => r = Geo.Euler(e);
        public static void Internal_ToEulerRad_Injected(ref Quaternion q, ref Vector3 r) => r = Geo.ToEuler(q);
        public static void Internal_ToAxisAngleRad_Injected(ref Quaternion q, ref Vector3 axis, ref float angle) { var n = Geo.Norm(q); angle = 2 * MathF.Acos(Math.Clamp(n.w, -1, 1)); float s = MathF.Sqrt(Math.Max(0, 1 - n.w * n.w)); axis = s < 1e-5f ? new(1, 0, 0) : new(n.x / s, n.y / s, n.z / s); }
        /// <summary>Unlike the other calls here, this one takes degrees.</summary>
        public static void AngleAxis_Injected(float angle, ref Vector3 axis, ref Quaternion r) => r = Geo.Axis(axis, angle * MathF.PI / 180);
        public static void LookRotation_Injected(ref Vector3 f, ref Vector3 u, ref Quaternion r) => r = Geo.Look(f, u);
    }
    [For("UnityEngine.Matrix4x4")] public static class MatrixCalls
    {
        public static void TRS_Injected(ref Vector3 p, ref Quaternion q, ref Vector3 s, ref Matrix4x4 r) => r = Geo.TRS(p, q, s);
        public static void Inverse_Injected(ref Matrix4x4 m, ref Matrix4x4 r) => r = Geo.Inverse(m);
        public static bool Inverse3DAffine_Injected(ref Matrix4x4 m, ref Matrix4x4 r) { r = Geo.Inverse(m); return r.m33 != 0; }
        public static void Transpose_Injected(ref Matrix4x4 m, ref Matrix4x4 r) { var t = new Matrix4x4(); for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) t[i, j] = m[j, i]; r = t; }
        public static float GetDeterminant_Injected(ref Matrix4x4 m) => Geo.Det(m);
        public static bool IsIdentity_Injected(ref Matrix4x4 m) => m == Matrix4x4.identity;
        public static void GetLossyScale_Injected(ref Matrix4x4 m, ref Vector3 r) { r = new(new Vector3(m.m00, m.m10, m.m20).magnitude, new Vector3(m.m01, m.m11, m.m21).magnitude, new Vector3(m.m02, m.m12, m.m22).magnitude); if (Geo.Det(m) < 0) r.x = -r.x; }
        public static void GetRotation_Injected(ref Matrix4x4 m, ref Quaternion r) { Vector3 s = default; GetLossyScale_Injected(ref m, ref s); r = s.x == 0 || s.y == 0 || s.z == 0 ? new(0, 0, 0, 1) : Geo.FromAxes(new Vector3(m.m00, m.m10, m.m20) / s.x, new Vector3(m.m01, m.m11, m.m21) / s.y, new Vector3(m.m02, m.m12, m.m22) / s.z); }
        public static void Ortho_Injected(float l, float r, float b, float t, float n, float f, ref Matrix4x4 m) => m = new Matrix4x4 { m00 = 2 / (r - l), m11 = 2 / (t - b), m22 = -2 / (f - n), m03 = -(r + l) / (r - l), m13 = -(t + b) / (t - b), m23 = -(f + n) / (f - n), m33 = 1 };
        public static void Perspective_Injected(float fov, float aspect, float n, float f, ref Matrix4x4 m) { float c = 1 / MathF.Tan(fov * MathF.PI / 360); m = new Matrix4x4 { m00 = c / aspect, m11 = c, m22 = -(f + n) / (f - n), m23 = -2 * f * n / (f - n), m32 = -1 }; }
        public static void LookAt_Injected(ref Vector3 from, ref Vector3 to, ref Vector3 up, ref Matrix4x4 r) => r = Geo.TRS(from, Geo.Look(to - from, up), new(1, 1, 1));
    }
    [For("UnityEngine.Vector3")] public static class Vector3Calls
    {
        public static void Slerp_Injected(ref Vector3 a, ref Vector3 b, float t, ref Vector3 r) => SlerpUnclamped_Injected(ref a, ref b, Math.Clamp(t, 0, 1), ref r);
        public static void SlerpUnclamped_Injected(ref Vector3 a, ref Vector3 b, float t, ref Vector3 r)
        {
            float la = a.magnitude, lb = b.magnitude; if (la < 1e-6f || lb < 1e-6f) { r = a + (b - a) * t; return; }
            float d = Math.Clamp(Vector3.Dot(a, b) / (la * lb), -1, 1), o = MathF.Acos(d); if (o < 1e-3f || o > MathF.PI - 1e-3f) { r = a + (b - a) * t; return; }
            r = (a / la * MathF.Sin((1 - t) * o) + b / lb * MathF.Sin(t * o)) / MathF.Sin(o) * (la + (lb - la) * t);
        }
        public static void RotateTowards_Injected(ref Vector3 a, ref Vector3 b, float rad, float mag, ref Vector3 r)
        {
            float la = a.magnitude, lb = b.magnitude; if (la < 1e-6f || lb < 1e-6f) { r = Vector3.MoveTowards(a, b, mag); return; }
            float o = MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / (la * lb), -1, 1)), l = la + Math.Clamp(lb - la, -mag, mag); r = (o < 1e-5f ? b / lb : Geo.Axis(Vector3.Cross(a, b), Math.Min(rad, o)) * (a / la)) * l;
        }
    }
    [For("UnityEngine.Mathf")] public static class MathfCalls
    {
        public static bool IsPowerOfTwo(int v) => (v & (v - 1)) == 0;
        public static int NextPowerOfTwo(int v) => (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)v);
        public static int ClosestPowerOfTwo(int v) { int n = NextPowerOfTwo(v), p = n >> 1; return v - p < n - v ? p : n; }
        public static float GammaToLinearSpace(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
        public static float LinearToGammaSpace(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;
        static readonly int[] perm = new int[512];
        static MathfCalls() { var p = Enumerable.Range(0, 256).ToArray(); var r = new System.Random(1); for (int i = 255; i > 0; i--) { int j = r.Next(i + 1); (p[i], p[j]) = (p[j], p[i]); } for (int i = 0; i < 512; i++) perm[i] = p[i & 255]; }
        /// <summary>Same kind of noise as Unity, with a different permutation table.</summary>
        public static float PerlinNoise(float x, float y)
        {
            x = Math.Abs(x); y = Math.Abs(y); int xi = (int)x & 255, yi = (int)y & 255; x -= (int)x; y -= (int)y; float u = x * x * x * (x * (x * 6 - 15) + 10), v = y * y * y * (y * (y * 6 - 15) + 10); int a = perm[xi] + yi, b = perm[xi + 1] + yi;
            static float G(int h, float x, float y) { h &= 7; float p = h < 4 ? x : y, q = h < 4 ? y : x; return ((h & 1) != 0 ? -p : p) + ((h & 2) != 0 ? -2 * q : 2 * q); }
            static float L(float a, float b, float t) => a + (b - a) * t;
            return Math.Clamp((L(L(G(perm[a], x, y), G(perm[b], x - 1, y), u), L(G(perm[a + 1], x, y - 1), G(perm[b + 1], x - 1, y - 1), u), v) * 0.507f + 1) / 2, 0, 1);
        }
    }
    [For("UnityEngine.Random")] public static class RandomCalls
    {
        static uint a = 1, b = 1812433254, c = 1900727105, d = 1208447044;
        public static void InitState(int seed) { a = (uint)seed; b = a * 1812433253 + 1; c = b * 1812433253 + 1; d = c * 1812433253 + 1; }
        static uint Next() { uint t = a ^ (a << 11); a = b; b = c; c = d; return d = d ^ (d >> 19) ^ t ^ (t >> 8); }
        public static float get_value() => (Next() & 0x7fffff) / 8388607f;
        public static float Range(float lo, float hi) { float t = get_value(); return t * lo + (1 - t) * hi; }
        public static int RandomRangeInt(int lo, int hi) => lo == hi ? lo : hi > lo ? (int)(lo + Next() % (uint)(hi - (long)lo)) : (int)(lo - Next() % (uint)(lo - (long)hi));
        public static void GetRandomUnitCircle(ref Vector2 r) { float t = Range(0, 2 * MathF.PI), m = MathF.Sqrt(get_value()); r = new(MathF.Cos(t) * m, MathF.Sin(t) * m); }
        public static void get_onUnitSphere_Injected(ref Vector3 r) { float z = Range(-1f, 1f), t = Range(0, 2 * MathF.PI), m = MathF.Sqrt(Math.Max(0, 1 - z * z)); r = new(m * MathF.Cos(t), m * MathF.Sin(t), z); }
        public static void get_insideUnitSphere_Injected(ref Vector3 r) { get_onUnitSphere_Injected(ref r); r *= MathF.Cbrt(get_value()); }
        public static void get_rotation_Injected(ref Quaternion r) => r = Geo.Norm(new(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)));
        public static void get_state_Injected(ref UnityEngine.Random.State r) { r.s0 = (int)a; r.s1 = (int)b; r.s2 = (int)c; r.s3 = (int)d; }
        public static void set_state_Injected(ref UnityEngine.Random.State r) { a = (uint)r.s0; b = (uint)r.s1; c = (uint)r.s2; d = (uint)r.s3; }
    }

    /// <summary>Plain engine data behind a small C# wrapper that frees it from its finalizer.</summary>
    public static class Boxes
    {
        static readonly Dictionary<IntPtr, object> all = new(); static long next = 16;
        public static IntPtr Add(object o) { lock (all) { var p = (IntPtr)(next += 16); all[p] = o; return p; } }
        public static T Get<T>(IntPtr p) where T : class { lock (all) return all.TryGetValue(p, out var o) ? (T)o : throw new NullReferenceException(); }
        public static void Free(IntPtr p) { lock (all) all.Remove(p); }
    }
    [For("UnityEngine.AnimationCurve")] public static class CurveCalls
    {
        public sealed class Curve { public List<Keyframe> k = new(); public WrapMode pre = WrapMode.ClampForever, post = WrapMode.ClampForever; }
        static Curve N(AnimationCurve c) => Boxes.Get<Curve>(c.m_Ptr);
        public static IntPtr Internal_Create(Keyframe[] keys) => Boxes.Add(new Curve { k = (keys ?? Array.Empty<Keyframe>()).OrderBy(k => k.time).ToList() });
        public static void Internal_Destroy(IntPtr p) => Boxes.Free(p);
        public static bool Internal_Equals(AnimationCurve c, IntPtr o) { var a = N(c); var b = Boxes.Get<Curve>(o); return a.k.SequenceEqual(b.k); }
        public static int get_length(AnimationCurve c) => N(c).k.Count;
        public static void SetKeys(AnimationCurve c, Keyframe[] keys) => N(c).k = keys.OrderBy(k => k.time).ToList();
        public static Keyframe[] GetKeys(AnimationCurve c) => N(c).k.ToArray();
        public static WrapMode get_preWrapMode(AnimationCurve c) => N(c).pre;
        public static void set_preWrapMode(AnimationCurve c, WrapMode v) => N(c).pre = v;
        public static WrapMode get_postWrapMode(AnimationCurve c) => N(c).post;
        public static void set_postWrapMode(AnimationCurve c, WrapMode v) => N(c).post = v;
        static int Add(Curve c, Keyframe f) { int i = c.k.FindIndex(x => x.time >= f.time); if (i >= 0 && c.k[i].time == f.time) return -1; if (i < 0) i = c.k.Count; c.k.Insert(i, f); return i; }
        public static int AddKey_Internal_Injected(AnimationCurve c, ref Keyframe f) => Add(N(c), f);
        public static int AddKey(AnimationCurve c, float t, float v) { var n = N(c); int i = Add(n, new Keyframe(t, v)); if (i >= 0) for (int j = i - 1; j <= i + 1; j++) SmoothTangents(c, j, 0); return i; }
        public static void RemoveKey(AnimationCurve c, int i) => N(c).k.RemoveAt(i);
        public static int MoveKey_Injected(AnimationCurve c, int i, ref Keyframe f) { var n = N(c); n.k.RemoveAt(i); return Add(n, f); }
        public static void GetKey_Injected(AnimationCurve c, int i, ref Keyframe r) => r = N(c).k[i];
        public static void SmoothTangents(AnimationCurve c, int i, float w)
        {
            var k = N(c).k; if (i < 0 || i >= k.Count || k.Count < 2) return; float S(int a, int b) => (k[b].value - k[a].value) / (k[b].time - k[a].time); var f = k[i];
            float l = i > 0 ? S(i - 1, i) : S(i, i + 1), r = i < k.Count - 1 ? S(i, i + 1) : l; f.inTangent = f.outTangent = l * (1 + w) / 2 + r * (1 - w) / 2; k[i] = f;
        }
        static float Wrap(float t, float a, float b, WrapMode m) { float l = b - a; if (l <= 0) return a; if (m == WrapMode.Loop) return a + (t - a) - MathF.Floor((t - a) / l) * l; if (m == WrapMode.PingPong) { float q = (t - a) - MathF.Floor((t - a) / (2 * l)) * 2 * l; return a + (q > l ? 2 * l - q : q); } return Math.Clamp(t, a, b); }
        public static float Evaluate(AnimationCurve c, float t) => Evaluate(N(c), t);
        internal static float Evaluate(Curve c, float t)
        {
            var k = c.k; int n = k.Count; if (n == 0) return 0; if (n == 1) return k[0].value;
            if (t < k[0].time) t = Wrap(t, k[0].time, k[n - 1].time, c.pre); else if (t > k[n - 1].time) t = Wrap(t, k[0].time, k[n - 1].time, c.post);
            int lo = 0, hi = n - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (k[m].time <= t) lo = m; else hi = m; }
            return Segment(k[lo], k[hi], t);
        }
        internal static float Segment(in Keyframe a, in Keyframe b, float t)
        {
            if (float.IsInfinity(a.outTangent) || float.IsInfinity(b.inTangent)) return t >= b.time ? b.value : a.value;
            float d = b.time - a.time; if (d <= 0) return b.value; float u = (t - a.time) / d; bool wa = (a.weightedMode & WeightedMode.Out) != 0, wb = (b.weightedMode & WeightedMode.In) != 0;
            if (wa || wb)
            {
                float p = wa ? a.outWeight : 1f / 3, q = wb ? b.inWeight : 1f / 3, lo = 0, hi = 1, s = u, y1 = a.value + a.outTangent * p * d, y2 = b.value - b.inTangent * q * d;
                for (int i = 0; i < 24; i++) { s = (lo + hi) / 2; float r = 1 - s, x = 3 * r * r * s * p + 3 * r * s * s * (1 - q) + s * s * s; if (x < u) lo = s; else hi = s; }
                { float r = 1 - s; return r * r * r * a.value + 3 * r * r * s * y1 + 3 * r * s * s * y2 + s * s * s * b.value; }
            }
            float u2 = u * u, u3 = u2 * u; return (2 * u3 - 3 * u2 + 1) * a.value + (u3 - 2 * u2 + u) * a.outTangent * d + (3 * u2 - 2 * u3) * b.value + (u3 - u2) * b.inTangent * d;
        }
    }
}
