using System; using System.Collections.Generic; using UnityEngine;
namespace Rcg
{
    public struct D3
    {
        public double x, y, z; public D3(double a, double b, double c) { x = a; y = b; z = c; }
        public static D3 operator +(in D3 a, in D3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static D3 operator -(in D3 a, in D3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static D3 operator -(in D3 a) => new(-a.x, -a.y, -a.z);
        public static D3 operator *(in D3 a, double s) => new(a.x * s, a.y * s, a.z * s);
        public static double Dot(in D3 a, in D3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static D3 Cross(in D3 a, in D3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static D3 Times(in D3 a, in D3 b) => new(a.x * b.x, a.y * b.y, a.z * b.z);
        public double Len2 => x * x + y * y + z * z; public double Len => Math.Sqrt(Len2);
        public D3 Unit { get { double l = Len; return l < 1e-30 ? default : this * (1 / l); } }
        public double this[int i] { get => i == 0 ? x : i == 1 ? y : z; set { if (i == 0) x = value; else if (i == 1) y = value; else z = value; } }
        public static implicit operator D3(Vector3 v) => new(v.x, v.y, v.z); public Vector3 V => new((float)x, (float)y, (float)z);
    }

    /// <summary>A convex shape in the world: the hull of some points, grown by a radius. One point is a sphere, two are a capsule.</summary>
    public sealed class Hull
    {
        public D3[] p; public int n; public double r; public bool box; public D3 min, max, c;
        public Hull(int cap) { p = new D3[cap]; }
        public void Set(int count) { if (p.Length < count) p = new D3[count]; n = count; }
        public void Done(bool maybeBox = false)
        {
            var a = p[0]; var b = a; for (int i = 1; i < n; i++) { ref var q = ref p[i]; if (q.x < a.x) a.x = q.x; if (q.y < a.y) a.y = q.y; if (q.z < a.z) a.z = q.z; if (q.x > b.x) b.x = q.x; if (q.y > b.y) b.y = q.y; if (q.z > b.z) b.z = q.z; }
            c = (a + b) * .5; box = false;
            if (maybeBox)
            {
                box = true; double e = 1e-6 * (1 + (b - a).Len); for (int i = 0; i < n && box; i++) for (int k = 0; k < 3; k++) { double v = p[i][k]; if (v - a[k] > e && b[k] - v > e) { box = false; break; } }
                if (box) for (int i = 0; i < 8; i++) p[i] = new((i & 1) != 0 ? b.x : a.x, (i & 2) != 0 ? b.y : a.y, (i & 4) != 0 ? b.z : a.z);
            }
            var g = new D3(r, r, r); min = a - g; max = b + g;
        }
        public void Box(in D3 a, in D3 b) { Set(8); r = 0; box = true; min = a; max = b; c = (a + b) * .5; for (int i = 0; i < 8; i++) p[i] = new((i & 1) != 0 ? b.x : a.x, (i & 2) != 0 ? b.y : a.y, (i & 4) != 0 ? b.z : a.z); }
        public D3 Sup(in D3 d)
        {
            if (box) return new(d.x > 0 ? max.x : min.x, d.y > 0 ? max.y : min.y, d.z > 0 ? max.z : min.z);
            int k = 0; double best = D3.Dot(p[0], d); for (int i = 1; i < n; i++) { double v = D3.Dot(p[i], d); if (v > best) { best = v; k = i; } } return p[k];
        }
        public void Move(in D3 d) { for (int i = 0; i < n; i++) p[i] += d; min += d; max += d; c += d; }
    }

    public struct Hit { public double t; public D3 point, normal; public bool inside; }
    public struct Touch { public D3 point, normal; public double sep; }

    /// <summary>Distance, sweep and overlap between two convex shapes.</summary>
    public static class Gjk
    {
        static readonly D3[] w = new D3[4], wa = new D3[4], wb = new D3[4]; static readonly double[] bar = new double[4]; static int n;
        /// <summary>Distance from A (shifted by off) to B without their radii; 0 when they overlap. The normal points from B to A.</summary>
        public static double Distance(Hull A, in D3 off, Hull B, out D3 normal, out D3 pa, out D3 pb)
        {
            n = 0; var v = A.c + off - B.c; if (v.Len2 < 1e-20) v = new(0, 1, 0); bool any = false; D3 prev = v;
            for (int it = 0; it < 64; it++)
            {
                var sa = A.Sup(-v) + off; var sb = B.Sup(v); var s = sa - sb; double vv = v.Len2;
                if (any && vv - D3.Dot(v, s) <= 1e-10 * vv + 1e-16) break;
                bool dup = false; for (int i = 0; i < n; i++) if ((w[i] - s).Len2 < 1e-24) { dup = true; break; } if (dup) break;
                w[n] = s; wa[n] = sa; wb[n] = sb; n++; if (!Closest(out var nv) || nv.Len2 < 1e-20) { normal = prev.Unit; pa = pb = default; for (int i = 0; i < n; i++) { pa += wa[i] * bar[i]; pb += wb[i] * bar[i]; } return 0; }
                if (any && nv.Len2 >= vv) { break; } v = nv; prev = v; any = true;
            }
            double d = v.Len; normal = v * (1 / d); pa = pb = default; for (int i = 0; i < n; i++) { pa += wa[i] * bar[i]; pb += wb[i] * bar[i]; } return d;
        }
        static void Keep(int a) { w[0] = w[a]; wa[0] = wa[a]; wb[0] = wb[a]; bar[0] = 1; n = 1; }
        static void Keep(int a, int b, double s) { var (p, q, r) = (w[b], wa[b], wb[b]); w[0] = w[a]; wa[0] = wa[a]; wb[0] = wb[a]; w[1] = p; wa[1] = q; wb[1] = r; bar[0] = 1 - s; bar[1] = s; n = 2; }
        /// <summary>Reduces the simplex to the part nearest to the origin. False: the origin is inside.</summary>
        static bool Closest(out D3 v)
        {
            switch (n)
            {
                case 1: bar[0] = 1; v = w[0]; return true;
                case 2:
                    { var d = w[1] - w[0]; double l = d.Len2, s = l < 1e-30 ? 0 : -D3.Dot(w[0], d) / l; if (s <= 0) Keep(0); else if (s >= 1) Keep(1); else { bar[0] = 1 - s; bar[1] = s; v = w[0] + d * s; return true; } v = w[0]; return true; }
                case 3:
                    { Tri(w[0], w[1], w[2], out double a, out double b, out double c); v = w[0] * a + w[1] * b + w[2] * c; Shrink(a, b, c); return true; }
                default:
                    {
                        double best = double.MaxValue; int bf = -1; double ba = 0, bb = 0, bc = 0; v = default; bool flat = true;
                        for (int f = 0; f < 4; f++)
                        {
                            var (i, j, k, o) = f switch { 0 => (0, 1, 2, 3), 1 => (0, 1, 3, 2), 2 => (0, 2, 3, 1), _ => (1, 2, 3, 0) };
                            var nn = D3.Cross(w[j] - w[i], w[k] - w[i]); double so = D3.Dot(w[o] - w[i], nn), s0 = -D3.Dot(w[i], nn); bool deg = so * so < 1e-22 * nn.Len2 * (w[o] - w[i]).Len2; if (!deg) flat = false;
                            if (!deg && so * s0 > 0) continue;
                            Tri(w[i], w[j], w[k], out double a, out double b, out double c); var q = w[i] * a + w[j] * b + w[k] * c; double l = q.Len2; if (l < best) { best = l; bf = f; ba = a; bb = b; bc = c; v = q; }
                        }
                        if (bf < 0) { bar[0] = bar[1] = bar[2] = bar[3] = .25; return false; }
                        var (x, y, z) = bf switch { 0 => (0, 1, 2), 1 => (0, 1, 3), 2 => (0, 2, 3), _ => (1, 2, 3) };
                        w[0] = w[x]; wa[0] = wa[x]; wb[0] = wb[x]; w[1] = w[y]; wa[1] = wa[y]; wb[1] = wb[y]; w[2] = w[z]; wa[2] = wa[z]; wb[2] = wb[z]; n = 3; Shrink(ba, bb, bc); return true;
                    }
            }
        }
        static void Shrink(double a, double b, double c)
        {
            int m = 0; Span<double> s = stackalloc double[3] { a, b, c }; for (int i = 0; i < 3; i++) if (s[i] > 0) { w[m] = w[i]; wa[m] = wa[i]; wb[m] = wb[i]; bar[m] = s[i]; m++; } n = m;
        }
        /// <summary>Weights of the point of a triangle nearest to the origin.</summary>
        static void Tri(in D3 a, in D3 b, in D3 c, out double u, out double v, out double w)
        {
            var ab = b - a; var ac = c - a; double d1 = -D3.Dot(ab, a), d2 = -D3.Dot(ac, a); u = 1; v = w = 0; if (d1 <= 0 && d2 <= 0) return;
            double d3 = -D3.Dot(ab, b), d4 = -D3.Dot(ac, b); if (d3 >= 0 && d4 <= d3) { u = 0; v = 1; return; }
            double vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) { v = d1 / (d1 - d3); u = 1 - v; return; }
            double d5 = -D3.Dot(ab, c), d6 = -D3.Dot(ac, c); if (d6 >= 0 && d5 <= d6) { u = 0; w = 1; return; }
            double vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) { w = d2 / (d2 - d6); u = 1 - w; return; }
            double va = d3 * d6 - d5 * d4; if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { w = (d4 - d3) / (d4 - d3 + (d5 - d6)); v = 1 - w; u = 0; return; }
            double s = va + vb + vc; if (s <= 0) return; v = vb / s; w = vc / s; u = 1 - v - w;
        }

        public static bool Overlap(Hull a, Hull b)
        {
            if (a.max.x < b.min.x || a.min.x > b.max.x || a.max.y < b.min.y || a.min.y > b.max.y || a.max.z < b.min.z || a.min.z > b.max.z) return false; if (a.box && b.box) return true;
            return Distance(a, default, b, out _, out _, out _) <= a.r + b.r;
        }

        /// <summary>Where a ray first enters a box; axis -1 means it starts inside.</summary>
        public static bool Slab(in D3 o, in D3 d, double max, in D3 a, in D3 b, out double t, out int axis)
        {
            double t0 = double.NegativeInfinity, t1 = max; axis = -1; t = 0;
            for (int k = 0; k < 3; k++)
            {
                double p = o[k], q = d[k]; if (Math.Abs(q) < 1e-12) { if (p < a[k] || p > b[k]) return false; continue; }
                double u = (a[k] - p) / q, v = (b[k] - p) / q; if (u > v) (u, v) = (v, u); if (u > t0) { t0 = u; axis = k; } if (v < t1) t1 = v; if (t0 > t1) return false;
            }
            if (t1 < 0) return false; if (t0 < 0) { axis = -1; t = 0; } else t = t0; return true;
        }

        /// <summary>Moves A along a unit direction until it meets B.</summary>
        public static bool Cast(Hull A, in D3 dir, double max, Hull B, out Hit h)
        {
            h = default; var half = (A.max - A.min) * .5; var mid = (A.max + A.min) * .5; if (!Slab(mid, dir, max, B.min - half, B.max + half, out double t, out int axis)) return false;
            if (A.box && B.box)
            {
                if (axis < 0) { if (max > 0 || true) { var pen = new D3(Math.Min(A.max.x, B.max.x) - Math.Max(A.min.x, B.min.x), Math.Min(A.max.y, B.max.y) - Math.Max(A.min.y, B.min.y), Math.Min(A.max.z, B.max.z) - Math.Max(A.min.z, B.min.z)); if (pen.x <= 1e-9 || pen.y <= 1e-9 || pen.z <= 1e-9) return false; } h.inside = true; h.normal = -dir; return true; }
                h.t = t; var m = dir * t; for (int k = 0; k < 3; k++) h.point[k] = (Math.Max(A.min[k] + m[k], B.min[k]) + Math.Min(A.max[k] + m[k], B.max[k])) * .5;
                h.normal[axis] = dir[axis] > 0 ? -1 : 1; h.point[axis] = dir[axis] > 0 ? B.min[axis] : B.max[axis]; return true;
            }
            double R = A.r + B.r, s = 0; const double tol = 1e-6;
            for (int it = 0; it < 48; it++)
            {
                double d = Distance(A, dir * s, B, out var nn, out _, out var pb);
                if (d - R <= tol)
                {
                    if (it == 0) { if (d - R < -1e-6 || d == 0) { h.inside = true; h.normal = -dir; return true; } if (D3.Dot(nn, dir) >= -1e-9) return false; h.normal = nn; h.point = pb + nn * B.r; return true; }
                    if (d > 1e-9) { h.normal = nn; h.point = pb + nn * B.r; } h.t = s; return true;
                }
                h.normal = nn; h.point = pb + nn * B.r; double close = -D3.Dot(nn, dir); if (close <= 1e-9) return false; s += (d - R + tol * .5) / close; if (s > max) return false;
            }
            h.t = s; return true;
        }

        #region depth
        struct Face { public int a, b, c; public D3 n; public double d; public bool dead; }
        static D3[] q = new D3[160]; static int qn; static readonly List<Face> faces = new(); static readonly List<(int, int)> rim = new(); static Hull eA, eB;
        static D3 S(in D3 d) => eA.Sup(d) - eB.Sup(-d);
        static void AddFace(int a, int b, int c)
        {
            var nn = D3.Cross(q[b] - q[a], q[c] - q[a]); double l = nn.Len; if (l < 1e-18) return; nn = nn * (1 / l); faces.Add(new Face { a = a, b = b, c = c, n = nn, d = D3.Dot(nn, q[a]) });
        }
        /// <summary>The shortest way to push A out of B, ignoring radii. The normal is the direction A has to go.</summary>
        public static bool Depth(Hull A, Hull B, out D3 normal, out double depth)
        {
            normal = new(0, 1, 0); depth = 0;
            if (A.box && B.box)
            {
                depth = double.MaxValue; for (int k = 0; k < 3; k++) { double u = B.max[k] - A.min[k], v = A.max[k] - B.min[k]; if (u <= 0 || v <= 0) return false; if (u < depth) { depth = u; normal = default; normal[k] = 1; } if (v < depth) { depth = v; normal = default; normal[k] = -1; } }
                return true;
            }
            eA = A; eB = B; faces.Clear(); q[0] = S(new(1, 0, 0)); double best = 0; D3 p = default;
            void Try(in D3 d, Func<D3, double> f) { var s = S(d); double v = f(s); if (v > best) { best = v; p = s; } }
            for (int k = 0; k < 6; k++) { D3 d = default; d[k / 2] = (k & 1) != 0 ? 1 : -1; Try(d, s => (s - q[0]).Len2); } if (best < 1e-16) return false; q[1] = p; best = 0; var e = (q[1] - q[0]).Unit;
            var t1 = D3.Cross(e, Math.Abs(e.x) < .7 ? new D3(1, 0, 0) : new D3(0, 1, 0)).Unit; var t2 = D3.Cross(e, t1); foreach (var d in new[] { t1, -t1, t2, -t2, (t1 + t2), -(t1 + t2) }) Try(d, s => { var x = s - q[0]; return (x - e * D3.Dot(x, e)).Len2; }); if (best < 1e-16) return false; q[2] = p; best = 0;
            var fn = D3.Cross(q[1] - q[0], q[2] - q[0]).Unit; Try(fn, s => Math.Abs(D3.Dot(s - q[0], fn))); Try(-fn, s => Math.Abs(D3.Dot(s - q[0], fn))); if (best < 1e-9) return false; q[3] = p; qn = 4;
            if (D3.Dot(q[3] - q[0], fn) > 0) (q[1], q[2]) = (q[2], q[1]); AddFace(0, 1, 2); AddFace(0, 3, 1); AddFace(1, 3, 2); AddFace(2, 3, 0);
            for (int it = 0; it < 120; it++)
            {
                int bi = -1; double bd = double.MaxValue; for (int i = 0; i < faces.Count; i++) if (faces[i].d < bd) { bd = faces[i].d; bi = i; } if (bi < 0) return false; var f = faces[bi];
                var s = S(f.n); double g = D3.Dot(s, f.n); if (g - f.d < 1e-7 || qn >= 158) { if (f.d < -1e-7) return false; normal = -f.n; depth = Math.Max(f.d, 0); return true; }
                rim.Clear(); for (int i = faces.Count - 1; i >= 0; i--) { var x = faces[i]; if (D3.Dot(x.n, s) - x.d <= 1e-12) continue; Edge(x.a, x.b); Edge(x.b, x.c); Edge(x.c, x.a); faces[i] = faces[^1]; faces.RemoveAt(faces.Count - 1); }
                int id = qn++; q[id] = s; foreach (var (a, b) in rim) AddFace(a, b, id);
            }
            return false;
            static void Edge(int a, int b) { int i = rim.IndexOf((b, a)); if (i >= 0) rim.RemoveAt(i); else rim.Add((a, b)); }
        }
        #endregion

        #region contact patch
        struct P2 { public double u, v, h; }
        static List<P2> polyA = new(), polyB = new(), tmp = new(); static readonly List<P2> scratch = new();
        static void Feature(Hull s, in D3 n, in D3 u, in D3 v, double sign, List<P2> res)
        {
            double best = double.MaxValue; for (int i = 0; i < s.n; i++) { double h = D3.Dot(s.p[i], n) * sign; if (h < best) best = h; } scratch.Clear(); double tol = .004;
            for (int i = 0; i < s.n; i++) { double h = D3.Dot(s.p[i], n); if (h * sign - best <= tol) scratch.Add(new P2 { u = D3.Dot(s.p[i], u), v = D3.Dot(s.p[i], v), h = h + (sign > 0 ? -s.r : s.r) }); }
            // outline of the points, in order
            res.Clear(); scratch.Sort((a, b) => a.u != b.u ? a.u.CompareTo(b.u) : a.v.CompareTo(b.v)); for (int i = scratch.Count - 1; i > 0; i--) if (Math.Abs(scratch[i].u - scratch[i - 1].u) < 1e-7 && Math.Abs(scratch[i].v - scratch[i - 1].v) < 1e-7) scratch.RemoveAt(i);
            if (scratch.Count < 3) { res.AddRange(scratch); return; }
            for (int pass = 0; pass < 2; pass++)
            {
                int b0 = res.Count; for (int i = 0; i < scratch.Count; i++) { var p = scratch[pass == 0 ? i : scratch.Count - 1 - i]; while (res.Count >= b0 + 2 && Side(res[^2], res[^1], p) <= 1e-12) res.RemoveAt(res.Count - 1); res.Add(p); }
                res.RemoveAt(res.Count - 1);
            }
        }
        static double Side(in P2 a, in P2 b, in P2 c) => (b.u - a.u) * (c.v - a.v) - (b.v - a.v) * (c.u - a.u);
        /// <summary>Adds the touching points between two shapes, given the direction from B to A.</summary>
        static bool Patch(Hull A, Hull B, in D3 n, List<Touch> res, double margin, bool needPoints, in D3 at, double sep)
        {
            var u = D3.Cross(n, Math.Abs(n.x) < .7 ? new D3(1, 0, 0) : new D3(0, 1, 0)).Unit; var v = D3.Cross(n, u);
            Feature(A, n, u, v, 1, polyA); Feature(B, n, u, v, -1, polyB); bool swap = polyB.Count < polyA.Count; var sub = swap ? polyB : polyA; var clip = swap ? polyA : polyB;
            if (clip.Count >= 3)
            {
                tmp.Clear(); tmp.AddRange(sub); bool closed = tmp.Count > 2;
                for (int i = 0; i < clip.Count && tmp.Count > 0; i++)
                {
                    var a = clip[i]; var b = clip[(i + 1) % clip.Count]; scratch.Clear();
                    for (int k = 0; k < tmp.Count; k++)
                    {
                        var p = tmp[k]; double sp = Side(a, b, p) + 1e-9; if (sp >= 0) scratch.Add(p); if (k + 1 == tmp.Count && !closed) break;
                        var q2 = tmp[(k + 1) % tmp.Count]; double sq = Side(a, b, q2) + 1e-9; if ((sp >= 0) != (sq >= 0)) { double t = sp / (sp - sq); scratch.Add(new P2 { u = p.u + (q2.u - p.u) * t, v = p.v + (q2.v - p.v) * t, h = p.h + (q2.h - p.h) * t }); }
                    }
                    tmp.Clear(); tmp.AddRange(scratch);
                }
                // height of the clipping face, as a plane
                double gu = 0, gv = 0; var o = clip[0]; for (int i = 2; i < clip.Count; i++) { double d = Side(o, clip[1], clip[i]); if (d < 1e-9) continue; double h1 = clip[1].h - o.h, h2 = clip[i].h - o.h, u1 = clip[1].u - o.u, v1 = clip[1].v - o.v, u2 = clip[i].u - o.u, v2 = clip[i].v - o.v; gu = (h1 * v2 - h2 * v1) / d; gv = (u1 * h2 - u2 * h1) / d; break; }
                int step = Math.Max(1, (tmp.Count + 7) / 8), added = 0;
                for (int i = 0; i < tmp.Count; i += step) { var p = tmp[i]; double hc = o.h + (p.u - o.u) * gu + (p.v - o.v) * gv, ha = swap ? hc : p.h, hb = swap ? p.h : hc, s = ha - hb; if (s > margin) continue; res.Add(new Touch { point = u * p.u + v * p.v + n * ((ha + hb) * .5), normal = n, sep = s }); added++; }
                if (added > 0) return true;
            }
            if (needPoints) return false; res.Add(new Touch { point = at, normal = n, sep = sep }); return true;
        }
        /// <summary>Adds the contacts between two shapes that are closer than the margin.</summary>
        public static bool Contacts(Hull A, Hull B, double margin, List<Touch> res)
        {
            if (A.min.x > B.max.x + margin || B.min.x > A.max.x + margin || A.min.y > B.max.y + margin || B.min.y > A.max.y + margin || A.min.z > B.max.z + margin || B.min.z > A.max.z + margin) return false;
            if (A.box && B.box) return Boxes(A, B, margin, res);
            double R = A.r + B.r, d = Distance(A, default, B, out var n, out var pa, out var pb); if (d - R > margin) return false;
            if (d <= 1e-7) { if (!Depth(A, B, out n, out double dep)) return false; d = -dep; return Patch(A, B, n, res, margin, false, (pa + pb) * .5, d - R); }
            return Patch(A, B, n, res, margin, false, pb + n * (B.r + (d - R) * .5), d - R);
        }
        static bool Boxes(Hull A, Hull B, double margin, List<Touch> res)
        {
            double best = double.MinValue; int ax = 0; double sg = 1; for (int k = 0; k < 3; k++) { double u = A.min[k] - B.max[k], v = B.min[k] - A.max[k]; if (u > best) { best = u; ax = k; sg = 1; } if (v > best) { best = v; ax = k; sg = -1; } } if (best > margin) return false;
            int i = (ax + 1) % 3, j = (ax + 2) % 3; double i0 = Math.Max(A.min[i], B.min[i]), i1 = Math.Min(A.max[i], B.max[i]), j0 = Math.Max(A.min[j], B.min[j]), j1 = Math.Min(A.max[j], B.max[j]); D3 n = default; n[ax] = sg; double h = sg > 0 ? (A.min[ax] + B.max[ax]) * .5 : (A.max[ax] + B.min[ax]) * .5;
            for (int k = 0; k < 4; k++) { D3 p = default; p[ax] = h; p[i] = (k & 1) != 0 ? i1 : i0; p[j] = (k & 2) != 0 ? j1 : j0; res.Add(new Touch { point = p, normal = n, sep = best }); } return true;
        }
        /// <summary>Contacts with one triangle of a mesh, which is solid from its front only.</summary>
        public static bool TriContacts(Hull A, Hull T, in D3 tn, double margin, List<Touch> res)
        {
            if (A.min.x > T.max.x + margin || T.min.x > A.max.x + margin || A.min.y > T.max.y + margin || T.min.y > A.max.y + margin || A.min.z > T.max.z + margin || T.min.z > A.max.z + margin) return false;
            double d = Distance(A, default, T, out var n, out _, out var pb); if (d - A.r > margin) return false;
            if (d > 1e-7) { if (D3.Dot(n, tn) < .05) return false; return Patch(A, T, n, res, margin, false, pb, d - A.r); }
            double low = D3.Dot(A.Sup(-tn) - T.p[0], tn) - A.r; if (D3.Dot(A.c - T.p[0], tn) < 0 && low < -.5) return false; return Patch(A, T, tn, res, margin, true, default, low);
        }
        #endregion

        /// <summary>Ray against one triangle, front side only.</summary>
        public static bool RayTri(in D3 o, in D3 d, double max, in D3 a, in D3 b, in D3 c, out double t)
        {
            t = 0; var e1 = b - a; var e2 = c - a; var p = D3.Cross(d, e2); double det = D3.Dot(e1, p); if (det < 1e-14) return false; var s = o - a; double u = D3.Dot(s, p); if (u < -1e-9 * det || u > det * (1 + 1e-9)) return false;
            var qq = D3.Cross(s, e1); double v = D3.Dot(d, qq); if (v < -1e-9 * det || u + v > det * (1 + 1e-9)) return false; t = D3.Dot(e2, qq) / det; return t >= 0 && t <= max;
        }
    }
}
