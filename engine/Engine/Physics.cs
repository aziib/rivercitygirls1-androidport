using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    public sealed class NPhysMat : NAsset { public float dyn = .6f, stat = .6f, bounce; public int fc, bc; public override void Parse(Rd r) { dyn = r.F(); stat = r.F(); bounce = r.F(); fc = r.I32(); bc = r.I32(); } }

    public sealed class NCollider : NComponent
    {
        public bool trigger, convex; public Vector3 center, size = new(1, 1, 1); public float radius = .5f, height = 1; public int dir = 1; public Object mesh, mat; public NBody body; public int at = -1; public float offset = Phys.Offset;
        public Hull hull; public D3[] tri; public D3[] triN; public int kind => cls; // 64 mesh, 65 box, 135 sphere, 136 capsule, 143 character
        public override void Parse(Rd r)
        {
            r.o = 12; mat = r.Obj(); trigger = r.Bool(); enabled = r.Bool(); r.Align();
            switch (cls) { case 65: size = r.V3(); center = r.V3(); break; case 135: radius = r.F(); center = r.V3(); break; case 136: radius = r.F(); height = r.F(); dir = r.I32(); center = r.V3(); break; case 64: convex = r.Bool(); r.Align(); r.I32(); mesh = r.Obj(); break; }
        }
        public override Native Copy() { var n = (NCollider)base.Copy(); n.body = null; n.at = -1; n.hull = null; n.tri = n.triN = null; return n; }
        public override void Switched(bool on) { if (on) Phys.Add(this); else Phys.Remove(this); }
        public override void Removed() => Phys.Remove(this);
        public bool Solid => tri != null;
        public void Changed() { if (at >= 0) Phys.Place(this); }
        public override (Func<float> g, Action<float> s) Animate(string prop, int axis)
        {
            switch (prop)
            {
                case "m_Size": return (() => size[axis], v => { if (size[axis] != v) { size[axis] = v; Changed(); } });
                case "m_Center": return (() => center[axis], v => { if (center[axis] != v) { center[axis] = v; Changed(); } });
                case "m_Radius": return (() => radius, v => { if (radius != v) { radius = v; Changed(); } });
                case "m_Height": return (() => height, v => { if (height != v) { height = v; Changed(); } });
                case "m_IsTrigger": return (() => trigger ? 1 : 0, v => trigger = v >= .5f);
            }
            return default;
        }
        /// <summary>Builds the world shape for a pose.</summary>
        public void Build(Matrix4x4 m)
        {
            hull ??= new Hull(8); hull.r = 0; tri = null;
            D3 P(float x, float y, float z) => new((double)m.m00 * x + (double)m.m01 * y + (double)m.m02 * z + m.m03, (double)m.m10 * x + (double)m.m11 * y + (double)m.m12 * z + m.m13, (double)m.m20 * x + (double)m.m21 * y + (double)m.m22 * z + m.m23);
            switch (cls)
            {
                case 65: { var e = size * .5f; hull.Set(8); for (int i = 0; i < 8; i++) hull.p[i] = P(center.x + ((i & 1) != 0 ? e.x : -e.x), center.y + ((i & 2) != 0 ? e.y : -e.y), center.z + ((i & 4) != 0 ? e.z : -e.z)); hull.Done(true); break; }
                case 135: { hull.Set(1); hull.p[0] = P(center.x, center.y, center.z); hull.r = Math.Abs(radius) * Math.Max(Axis(m, 0), Math.Max(Axis(m, 1), Axis(m, 2))); hull.Done(); break; }
                case 136:
                case 143:
                    {
                        int d = Math.Clamp(dir, 0, 2); float sd = Axis(m, d), so = Math.Max(Axis(m, (d + 1) % 3), Axis(m, (d + 2) % 3)); double r = Math.Abs(radius) * so, half = Math.Max(0, height * sd * .5 - r); float l = sd > 0 ? (float)(half / sd) : 0;
                        var a = center; var b = center; a[d] -= l; b[d] += l; hull.Set(half > 1e-9 ? 2 : 1); hull.p[0] = P(a.x, a.y, a.z); if (hull.n == 2) hull.p[1] = P(b.x, b.y, b.z); hull.r = r; hull.Done(); break;
                    }
                default:
                    {
                        var g = Table.Alive(mesh) ? MeshShape.Of(mesh) : null; if (g == null || g.v.Length == 0) { hull.Set(1); hull.p[0] = P(0, 0, 0); hull.Done(); hull.min = new(1e30, 1e30, 1e30); hull.max = new(-1e30, -1e30, -1e30); break; }
                        var src = convex ? g.Outer : g.v; hull.Set(src.Length); for (int i = 0; i < src.Length; i++) hull.p[i] = P(src[i].x, src[i].y, src[i].z); hull.Done(convex && src.Length == 8);
                        if (!convex)
                        {
                            int n = g.t.Length / 3; tri = new D3[n * 3]; triN = new D3[n]; bool flip = Geo.Det(m) < 0;
                            for (int i = 0; i < n; i++) { tri[i * 3] = hull.p[g.t[i * 3]]; tri[i * 3 + 1] = hull.p[g.t[i * 3 + (flip ? 2 : 1)]]; tri[i * 3 + 2] = hull.p[g.t[i * 3 + (flip ? 1 : 2)]]; triN[i] = D3.Cross(tri[i * 3 + 1] - tri[i * 3], tri[i * 3 + 2] - tri[i * 3]).Unit; }
                        }
                        break;
                    }
            }
        }
        static float Axis(in Matrix4x4 m, int c) => MathF.Sqrt(m[0, c] * m[0, c] + m[1, c] * m[1, c] + m[2, c] * m[2, c]);
    }

    /// <summary>The points and triangles of a mesh, prepared once for collisions.</summary>
    public sealed class MeshShape
    {
        public Vector3[] v; public int[] t; Vector3[] outer; static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NMesh, MeshShape> cache = new();
        public static MeshShape Of(Object o)
        {
            var m = Table.Get<NMesh>(o)?.Load(); if (m == null) return null; if (cache.TryGetValue(m, out var s) && s.v.Length == m.count) return s; cache.Remove(m); s = new MeshShape { v = new Vector3[m.count] };
            var p = m.ch[0]; for (int i = 0; p != null && i < s.v.Length; i++) s.v[i] = new(p[i].x, p[i].y, p[i].z); var l = new List<int>(); for (int k = 0; k < m.subs.Count; k++) if (m.topo[k] == MeshTopology.Triangles) l.AddRange(m.subs[k]); s.t = l.ToArray(); cache.Add(m, s); return s;
        }
        /// <summary>The points that can be furthest out in some direction; the inner ones never matter to a convex shape.</summary>
        public Vector3[] Outer
        {
            get
            {
                if (outer != null) return outer; var u = new HashSet<Vector3>(v); if (u.Count <= 24) return outer = new List<Vector3>(u).ToArray(); var all = new List<Vector3>(u).ToArray(); var keep = new HashSet<Vector3>();
                void Dir(float x, float y, float z) { float b = float.MinValue; int k = 0; for (int i = 0; i < all.Length; i++) { float d = all[i].x * x + all[i].y * y + all[i].z * z; if (d > b) { b = d; k = i; } } keep.Add(all[k]); }
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) if ((x | y | z) != 0) Dir(x, y, z);
                for (int i = 0; i < 600; i++) { float z = 1 - 2 * (i + .5f) / 600, r = MathF.Sqrt(1 - z * z), a = i * 2.39996323f; Dir(r * MathF.Cos(a), r * MathF.Sin(a), z); }
                // the face directions matter most: flat sides have to stay exactly flat
                for (int i = 0; i + 2 < t.Length; i += 3) { var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]); if (n.sqrMagnitude < 1e-20f) continue; n = n.normalized; float b = float.MinValue; foreach (var q in all) b = Math.Max(b, Vector3.Dot(q, n)); foreach (var q in all) if (Vector3.Dot(q, n) > b - 1e-5f) keep.Add(q); if (keep.Count == all.Length) break; }
                return outer = new List<Vector3>(keep).ToArray();
            }
        }
    }

    public sealed class NBody : NComponent
    {
        public float mass = 1, drag, angDrag = .05f, maxDep = 10, maxAng = 7, sleep = .005f; public bool gravity = true, kinematic, detect = true, live; public int interp, lockBits, mode, iter = 6, viter = 1; public D3 vel, ang, force, torque, dv, dw; public D3 pos, prev; public Quaternion rot = new(0, 0, 0, 1), prevRot = new(0, 0, 0, 1);
        public Vector3 shown; public Quaternion shownRot; public Vector3? goal; public Quaternion? goalRot; public List<NCollider> shapes = new(); public D3 im, ii, com; public bool moved, asleep; public D3 pv, pw;
        public override void Parse(Rd r) { r.o = 12; mass = r.F(); drag = r.F(); angDrag = r.F(); gravity = r.Bool(); kinematic = r.Bool(); interp = r.U8(); r.Align(); lockBits = r.I32(); mode = r.I32(); }
        public override Native Copy() { var n = (NBody)base.Copy(); n.live = false; n.shapes = new(); n.vel = n.ang = n.force = n.torque = n.dv = n.dw = default; n.goal = null; n.goalRot = null; return n; }
        public override void Switched(bool on) { if (on == live) return; live = on; if (on) Phys.AddBody(this); else Phys.RemoveBody(this); }
        public override void Removed() => Switched(false);
        public override (Func<float> g, Action<float> s) Animate(string prop, int axis) => prop switch { "m_IsKinematic" => (() => kinematic ? 1 : 0, v => SetKinematic(v >= .5f)), "m_UseGravity" => (() => gravity ? 1 : 0, v => gravity = v >= .5f), _ => default };
        public void SetKinematic(bool v) { if (kinematic == v) return; kinematic = v; if (v) { vel = ang = default; } goal = null; goalRot = null; }
        /// <summary>Follows the transform if something other than the physics moved it.</summary>
        public void Pull()
        {
            var p = go.tr.World; var t = new Vector3(p.m03, p.m13, p.m23); var q = go.tr.Rotation; bool a = t != shown, b = !Near(q, shownRot); if (!a && !b) return;
            if (a) { pos = prev = t; } if (b) { rot = prevRot = q; } shown = t; shownRot = q; moved = true;
        }
        static bool Near(Quaternion a, Quaternion b) => Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w) > .9999999f;
        public void Show(Vector3 p, Quaternion q)
        {
            if (!Near(q, shownRot)) go.tr.SetRotation(q); var w = go.tr.World; if (p.x != w.m03 || p.y != w.m13 || p.z != w.m23) go.tr.SetPosition(p); w = go.tr.World; shown = new(w.m03, w.m13, w.m23); shownRot = go.tr.Rotation;
        }
        public bool AtPose => shown == pos.V && Near(shownRot, rot);
        public void Placed() { foreach (var s in shapes) Phys.Place(s); }
        public D3 At(in D3 p) => vel + D3.Cross(ang, p - com);
        public void Force(in D3 f, int kind) { if (kinematic) return; switch (kind) { case 0: force += f * (1.0 / mass); break; case 1: vel += f * (1.0 / mass); break; case 2: vel += f; break; default: force += f; break; } }
        public void Turn(in D3 f, int kind) { if (kinematic) return; Mass(); switch (kind) { case 0: torque += D3.Times(f, ii); break; case 1: ang += D3.Times(f, ii); break; case 2: ang += f; break; default: torque += f; break; } }
        /// <summary>Mass and turning resistance along the world axes.</summary>
        public void Mass()
        {
            double m = kinematic ? 0 : 1.0 / Math.Max(mass, 1e-7f); im = new((lockBits & 2) != 0 ? 0 : m, (lockBits & 4) != 0 ? 0 : m, (lockBits & 8) != 0 ? 0 : m); D3 a = new(1e30, 1e30, 1e30), b = new(-1e30, -1e30, -1e30); bool any = false;
            foreach (var s in shapes) if (!s.trigger && s.hull.min.x < 1e29) { any = true; for (int k = 0; k < 3; k++) { a[k] = Math.Min(a[k], s.hull.min[k]); b[k] = Math.Max(b[k], s.hull.max[k]); } }
            if (!any) { com = pos; a = pos - new D3(.5, .5, .5); b = pos + new D3(.5, .5, .5); } else com = (a + b) * .5; var e = b - a; D3 q = new(e.y * e.y + e.z * e.z, e.x * e.x + e.z * e.z, e.x * e.x + e.y * e.y);
            for (int k = 0; k < 3; k++) ii[k] = (lockBits & 16 << k) != 0 || kinematic ? 0 : m * 12 / Math.Max(q[k], 1e-6);
        }
    }

    public sealed class Pair { public NCollider a, b; public bool trigger; public int seen, born; public List<Touch> pts = new(); public D3 rel, impulse; public double jn; public bool soft; }

    /// <summary>The physics world.</summary>
    public static class Phys
    {
        public struct Cell { public double x0, y0, z0, x1, y1, z1; public NCollider c; }
        public static float Offset = .01f, Bounce = 2, MaxDep = 10, Sleep = .005f, MaxAng = 7; public static Vector3 Gravity = new(0, -9.81f, 0); public static bool HitTriggers = true, HitBack, Auto = true, AutoSync = true, Reuse; public static int Iter = 6, VIter = 1; public static Object DefMat;
        public static readonly uint[] Matrix = new uint[32]; public static Cell[] Cells = new Cell[256]; public static int Count; public static readonly List<NBody> Bodies = new(); public static readonly List<NTransform> Moved = new(); public static readonly HashSet<(int, int)> Ignored = new();
        static readonly Dictionary<(int, int), Pair> pairs = new(); static readonly List<Pair> list = new(), begin = new(), stay = new(), end = new(); static int tick; public static bool Busy;
        static Phys() { Array.Fill(Matrix, uint.MaxValue); }
        public static void ReadSettings(Rd r)
        {
            Gravity = r.V3(); DefMat = r.Obj(); Bounce = r.F(); MaxDep = r.F(); Sleep = r.F(); Offset = r.F(); Iter = r.I32(); VIter = r.I32(); HitBack = r.Bool(); HitTriggers = r.Bool(); r.Align(); r.F(); r.F(); r.I32(); int n = r.I32(); for (int i = 0; i < n; i++) Matrix[i] = (uint)r.I32(); Auto = r.Bool(); AutoSync = r.Bool();
        }

        #region membership
        static NBody Find(NGameObject g) { for (var t = g.tr; t != null; t = t.parent) if (t.go.body is { live: true } b) return b; return null; }
        public static void Add(NCollider c)
        {
            if (c.at >= 0) return; if (Count == Cells.Length) Array.Resize(ref Cells, Count * 2); c.at = Count; Cells[Count++].c = c; c.go.tr.watched = true; c.body = Find(c.go); c.body?.shapes.Add(c); Place(c);
        }
        public static void Remove(NCollider c)
        {
            if (c.at < 0) return; int i = c.at; Cells[i] = Cells[--Count]; Cells[i].c.at = i; Cells[Count] = default; c.at = -1; c.body?.shapes.Remove(c); c.body = null;
            for (int k = list.Count - 1; k >= 0; k--) { var p = list[k]; if (p.a == c || p.b == c) { pairs.Remove(Key(p.a, p.b)); list.RemoveAt(k); } }
        }
        public static void AddBody(NBody b)
        {
            b.go.body = b; b.go.tr.watched = true; b.maxDep = MaxDep; b.iter = Iter; b.viter = VIter; Bodies.Add(b); var w = b.go.tr.World; b.shown = new(w.m03, w.m13, w.m23); b.shownRot = b.go.tr.Rotation; b.pos = b.prev = b.shown; b.rot = b.prevRot = b.shownRot; Rehome(b.go);
        }
        public static void RemoveBody(NBody b) { Bodies.Remove(b); if (b.go.body == b) b.go.body = null; foreach (var s in b.shapes.ToArray()) Home(s); b.vel = b.ang = default; }
        static void Rehome(NGameObject g) { foreach (var c in g.comps) if (c is NCollider { at: >= 0 } k) Home(k); foreach (var t in g.tr.kids) Rehome(t.go); }
        static void Home(NCollider c) { var b = Find(c.go); if (b == c.body) return; c.body?.shapes.Remove(c); c.body = b; b?.shapes.Add(c); Place(c); }
        public static void Place(NCollider c)
        {
            var m = c.go.tr.World; var b = c.body; if (b != null && !b.AtPose) { var one = new Vector3(1, 1, 1); m = Geo.Mul(Geo.TRS(b.pos.V, b.rot, one), Geo.Mul(Geo.Inverse(Geo.TRS(b.shown, b.shownRot, one)), m)); }
            c.Build(m); Bound(c);
        }
        static void Bound(NCollider c) { ref var k = ref Cells[c.at]; var h = c.hull; k.x0 = h.min.x; k.y0 = h.min.y; k.z0 = h.min.z; k.x1 = h.max.x; k.y1 = h.max.y; k.z1 = h.max.z; }
        /// <summary>Brings the shapes up to date with everything that moved.</summary>
        public static void Sync()
        {
            if (Moved.Count == 0) return;
            for (int i = 0; i < Moved.Count; i++) { var g = Moved[i].go; if (g.body is { live: true } b) { _ = g.tr.World; b.Pull(); } }
            for (int i = 0; i < Moved.Count; i++)
            {
                var t = Moved[i]; t.queued = false; if (t.go.destroyed) continue; foreach (var c in t.go.comps) if (c is NCollider { at: >= 0 } k) { var b = Find(t.go); if (b != k.body) { k.body?.shapes.Remove(k); k.body = b; b?.shapes.Add(k); } Place(k); }
                if (t.go.body is { live: true, moved: true } q) { q.moved = false; q.Placed(); }
            }
            Moved.Clear();
        }
        #endregion

        #region questions
        public struct Q { public int mask; public int trig; public bool Takes(NCollider c) => (mask & 1 << c.go.layer) != 0 && (!c.trigger || (trig == 0 ? HitTriggers : trig == 2)) && (c.body == null || c.body.detect); }
        public static bool RayOne(NCollider c, in D3 o, in D3 d, double max, out Hit h, out int face)
        {
            h = default; face = -1; var u = c.hull; if (!Gjk.Slab(o, d, max, u.min, u.max, out double t, out int ax)) return false;
            if (c.tri != null)
            {
                double best = max; bool any = false; for (int i = 0; i < c.triN.Length; i++) { if (Gjk.RayTri(o, d, best, c.tri[i * 3], c.tri[i * 3 + 1], c.tri[i * 3 + 2], out double x) || HitBack && Gjk.RayTri(o, d, best, c.tri[i * 3], c.tri[i * 3 + 2], c.tri[i * 3 + 1], out x)) { best = x; any = true; face = i; } }
                if (!any) return false; h.t = best; h.point = o + d * best; h.normal = c.triN[face]; return true;
            }
            if (u.box) { if (ax < 0) return false; h.t = t; h.point = o + d * t; h.normal[ax] = d[ax] > 0 ? -1 : 1; return true; }
            dot.p[0] = o; dot.n = 1; dot.r = 0; dot.min = dot.max = dot.c = o; if (!Gjk.Cast(dot, d, max, u, out h) || h.inside) return false; h.point = o + d * h.t; return true;
        }
        static readonly Hull dot = new(1), tv = new(3);
        static void Tri(NCollider c, int i) { tv.n = 3; tv.p[0] = c.tri[i * 3]; tv.p[1] = c.tri[i * 3 + 1]; tv.p[2] = c.tri[i * 3 + 2]; tv.r = 0; tv.Done(); }
        public static bool CastOne(NCollider c, Hull a, in D3 d, double max, out Hit h, out int face)
        {
            face = -1; if (c.tri == null) return Gjk.Cast(a, d, max, c.hull, out h); h = default; var half = (a.max - a.min) * .5; var mid = (a.max + a.min) * .5; if (!Gjk.Slab(mid, d, max, c.hull.min - half, c.hull.max + half, out _, out _)) return false; double best = max; bool any = false;
            for (int i = 0; i < c.triN.Length; i++) { if (D3.Dot(c.triN[i], d) >= 0) continue; Tri(c, i); if (Gjk.Cast(a, d, best, tv, out var x)) { if (x.inside) { h = x; return true; } best = x.t; h = x; any = true; face = i; } } return any;
        }
        public static bool OverlapOne(NCollider c, Hull a)
        {
            if (c.tri == null) return Gjk.Overlap(a, c.hull); var h = c.hull; if (a.max.x < h.min.x || a.min.x > h.max.x || a.max.y < h.min.y || a.min.y > h.max.y || a.max.z < h.min.z || a.min.z > h.max.z) return false; for (int i = 0; i < c.triN.Length; i++) { Tri(c, i); if (Gjk.Overlap(a, tv)) return true; } return false;
        }
        public static RaycastHit Report(NCollider c, in Hit h, int face) => new() { m_Collider = c.id, m_Distance = (float)h.t, m_Point = h.inside ? default : h.point.V, m_Normal = h.normal.V, m_FaceID = (uint)face };
        public static readonly List<RaycastHit> Hits = new();
        /// <summary>Ray (a null) or shape sweep. all: every hit in the list; otherwise only the nearest one, skipping what it starts in.</summary>
        public static bool Query(Hull a, D3 o, D3 d, double max, Q q, bool all, out RaycastHit best, NBody skip = null)
        {
            best = default; Hits.Clear(); double l = d.Len; if (l < 1e-12) return false; d = d * (1 / l); if (double.IsNaN(max)) return false; max = Math.Min(max, 1e7); if (max <= 0 && !all) return false; Sync(); bool any = false; D3 lo, hi; if (a == null) { lo = hi = o; } else { lo = a.min; hi = a.max; }
            double m2 = max; D3 e0 = new(Math.Min(lo.x, lo.x + d.x * max), Math.Min(lo.y, lo.y + d.y * max), Math.Min(lo.z, lo.z + d.z * max)), e1 = new(Math.Max(hi.x, hi.x + d.x * max), Math.Max(hi.y, hi.y + d.y * max), Math.Max(hi.z, hi.z + d.z * max));
            for (int i = 0; i < Count; i++)
            {
                ref var k = ref Cells[i]; if (k.x0 > e1.x || k.x1 < e0.x || k.y0 > e1.y || k.y1 < e0.y || k.z0 > e1.z || k.z1 < e0.z) continue; var c = k.c; if (!q.Takes(c) || skip != null && c.body == skip) continue;
                Hit h; int f; if (a == null ? !RayOne(c, o, d, m2, out h, out f) : !CastOne(c, a, d, m2, out h, out f)) continue;
                if (all) Hits.Add(Report(c, h, f)); else if (!h.inside) { if (any && h.t >= m2) continue; m2 = h.t; best = Report(c, h, f); any = true; }
            }
            return all ? Hits.Count > 0 : any;
        }
        public static readonly List<NCollider> Found = new();
        public static bool Overlap(Hull a, Q q, bool first = false) { Found.Clear(); Sync(); for (int i = 0; i < Count; i++) { ref var k = ref Cells[i]; if (k.x0 > a.max.x || k.x1 < a.min.x || k.y0 > a.max.y || k.y1 < a.min.y || k.z0 > a.max.z || k.z1 < a.min.z || !q.Takes(k.c) || !OverlapOne(k.c, a)) continue; Found.Add(k.c); if (first) return true; } return Found.Count > 0; }
        static readonly Hull qh = new(8);
        public static Hull BoxOf(Vector3 c, Vector3 e, Quaternion r) { var m = Geo.TRS(c, Geo.Norm(r), new(1, 1, 1)); qh.Set(8); qh.r = 0; e = new(Math.Abs(e.x), Math.Abs(e.y), Math.Abs(e.z)); for (int i = 0; i < 8; i++) { D3 p = new((i & 1) != 0 ? e.x : -e.x, (i & 2) != 0 ? e.y : -e.y, (i & 4) != 0 ? e.z : -e.z); qh.p[i] = new(m.m00 * p.x + m.m01 * p.y + m.m02 * p.z + m.m03, m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13, m.m20 * p.x + m.m21 * p.y + m.m22 * p.z + m.m23); } qh.Done(true); return qh; }
        public static Hull BallOf(Vector3 a, Vector3 b, float r) { qh.Set(a == b ? 1 : 2); qh.p[0] = a; if (qh.n == 2) qh.p[1] = b; qh.r = Math.Max(r, 0); qh.Done(); return qh; }
        #endregion

        #region step
        static (int, int) Key(NCollider a, NCollider b) => a.id < b.id ? (a.id, b.id) : (b.id, a.id);
        static bool Meets(NCollider a, NCollider b) => (Matrix[a.go.layer] & 1u << b.go.layer) != 0 && (a.body == null || a.body.detect) && (b.body == null || b.body.detect) && (Ignored.Count == 0 || !Ignored.Contains(Key(a, b)));
        static Pair See(NCollider a, NCollider b, bool trig)
        {
            var k = Key(a, b); if (!pairs.TryGetValue(k, out var p) || p.trigger != trig) { if (p != null) list.Remove(p); p = new Pair { a = a, b = b, trigger = trig, born = tick }; pairs[k] = p; list.Add(p); } if (p.seen != tick) { p.seen = tick; p.pts.Clear(); p.impulse = default; } p.soft = false; return p;
        }
        sealed class Con { public NBody a, b; public D3 n, t1, t2, ra, rb; public double sep, jn, j1, j2, kn, k1, k2, mu, want; public Pair p; }
        static readonly List<Con> cons = new(); static int nc; static readonly List<Touch> tc = new(); static readonly List<NBody> active = new();
        static double K(Con c, in D3 d)
        {
            double k = 0; if (c.a != null) { k += D3.Dot(D3.Times(d, c.a.im), d); var r = D3.Cross(c.ra, d); k += D3.Dot(D3.Times(r, c.a.ii), r); } if (c.b != null) { k += D3.Dot(D3.Times(d, c.b.im), d); var r = D3.Cross(c.rb, d); k += D3.Dot(D3.Times(r, c.b.ii), r); } return k;
        }
        static void Push(Con c, in D3 d, double j)
        {
            if (c.a != null) { c.a.vel += D3.Times(d, c.a.im) * j; c.a.ang += D3.Times(D3.Cross(c.ra, d), c.a.ii) * j; } if (c.b != null) { c.b.vel -= D3.Times(d, c.b.im) * j; c.b.ang -= D3.Times(D3.Cross(c.rb, d), c.b.ii) * j; }
        }
        static D3 Rel(Con c) { D3 v = default; if (c.a != null) v += c.a.vel + D3.Cross(c.a.ang, c.ra); if (c.b != null) v -= c.b.vel + D3.Cross(c.b.ang, c.rb); return v; }
        static NPhysMat Mat(NCollider c) => Table.Alive(c.mat) ? Table.Get<NPhysMat>(c.mat) : Table.Alive(DefMat) ? Table.Get<NPhysMat>(DefMat) : null;
        static double Mix(double a, double b, int ca, int cb) => Math.Max(ca, cb) switch { 0 => (a + b) * .5, 1 => a * b, 2 => Math.Min(a, b), _ => Math.Max(a, b) };
        static void Lock(NBody b) { for (int k = 0; k < 3; k++) { if ((b.lockBits & 2 << k) != 0) b.vel[k] = 0; if ((b.lockBits & 16 << k) != 0) b.ang[k] = 0; } }

        public static void Step(float dtf)
        {
            double dt = dtf; tick++; Busy = true; Sync(); nc = 0; active.Clear();
            foreach (var b in Bodies)
            {
                b.prev = b.pos; b.prevRot = b.rot; if (b.kinematic) { b.im = b.ii = default; b.com = b.pos; b.vel = b.goal is { } g ? ((D3)g - b.pos) * (1 / dt) : default; b.ang = default; b.force = b.torque = default; continue; }
                active.Add(b); b.Mass(); b.goal = null; if (b.gravity) b.vel += (D3)Gravity * dt; b.vel += b.force * dt; b.ang += b.torque * dt; b.force = b.torque = default; b.vel = b.vel * Math.Max(0, 1 - b.drag * dt); b.ang = b.ang * Math.Max(0, 1 - b.angDrag * dt); Lock(b); if (b.ang.Len > b.maxAng) b.ang = b.ang.Unit * b.maxAng;
            }
            FindPairs(); Solve(dt);
            foreach (var b in active) Advance(b, dt);
            foreach (var b in Bodies) if (b.kinematic) { if (b.goal is { } g) { b.pos = g; b.goal = null; } if (b.goalRot is { } q) { b.rot = q; b.goalRot = null; } b.vel = default; }
            WriteBack(); Busy = false; Tell();
        }
        static void FindPairs()
        {
            for (int i = 0; i < Count; i++)
            {
                ref var p = ref Cells[i]; var a = p.c; var ba = a.body; if (ba == null) continue; double m = a.offset + Offset;
                double x0 = p.x0 - m, y0 = p.y0 - m, z0 = p.z0 - m, x1 = p.x1 + m, y1 = p.y1 + m, z1 = p.z1 + m; bool still = ba.kinematic;
                for (int j = 0; j < Count; j++)
                {
                    ref var q = ref Cells[j]; if (q.x0 > x1 || q.x1 < x0 || q.y0 > y1 || q.y1 < y0 || q.z0 > z1 || q.z1 < z0) continue; var b = q.c; var bb = b.body; if (j == i || bb != null && (j < i || bb == ba)) continue;
                    bool trig = a.trigger || b.trigger; if (!trig && still && (bb == null || bb.kinematic)) continue; if (!Meets(a, b)) continue;
                    if (trig) { if (a.tri != null ? b.tri == null && OverlapOne(a, b.hull) : OverlapOne(b, a.hull)) See(a, b, true); continue; }
                    tc.Clear(); Touching(a, b, a.offset + b.offset, tc); if (tc.Count == 0) continue; var pr = See(a, b, false); if (pr.a != a) { pr.a = a; pr.b = b; } pr.pts.AddRange(tc); pr.rel = (bb?.vel ?? default) - ba.vel; var ma = Mat(a); var mb = Mat(b);
                    double mu = ma == null && mb == null ? .6 : Mix(ma?.dyn ?? .6, mb?.dyn ?? .6, ma?.fc ?? 0, mb?.fc ?? 0), e = Mix(ma?.bounce ?? 0, mb?.bounce ?? 0, ma?.bc ?? 0, mb?.bc ?? 0);
                    foreach (var t in tc)
                    {
                        if (nc == cons.Count) cons.Add(new Con()); var c = cons[nc]; c.a = ba; c.b = bb; c.n = t.normal; c.t1 = D3.Cross(t.normal, Math.Abs(t.normal.x) < .7 ? new D3(1, 0, 0) : new D3(0, 1, 0)).Unit; c.t2 = D3.Cross(t.normal, c.t1); c.ra = t.point - ba.com; c.rb = bb == null ? default : t.point - bb.com; c.sep = t.sep; c.jn = c.j1 = c.j2 = 0; c.mu = mu; c.p = pr;
                        c.kn = K(c, c.n); if (c.kn < 1e-12) continue; c.k1 = K(c, c.t1); c.k2 = K(c, c.t2); double vn = D3.Dot(Rel(c), c.n); c.want = e > 0 && vn < -Bounce ? -e * vn : 0; nc++;
                    }
                }
            }
        }
        static void Touching(NCollider a, NCollider b, double m, List<Touch> res)
        {
            if (a.tri == null && b.tri == null) { Gjk.Contacts(a.hull, b.hull, m, res); return; } if (a.tri != null && b.tri != null) return; bool f = a.tri != null; var h = f ? b.hull : a.hull; var t = f ? a : b; int s = res.Count;
            for (int i = 0; i < t.triN.Length && res.Count < s + 24; i++) { Tri(t, i); Gjk.TriContacts(h, tv, t.triN[i], m, res); } if (f) for (int i = s; i < res.Count; i++) { var x = res[i]; x.normal = -x.normal; res[i] = x; }
        }
        static void Solve(double dt)
        {
            for (int pass = 0; pass < Iter + 1; pass++)
            {
                bool last = pass == Iter; if (last) foreach (var b in active) { b.pv = b.vel; b.pw = b.ang; }
                for (int i = 0; i < nc; i++)
                {
                    var c = cons[i]; double vn = D3.Dot(Rel(c), c.n), bias = c.sep > 0 ? -c.sep / dt : last ? 0 : Math.Min(-c.sep / dt * .8, Math.Min(c.a.maxDep, c.b?.maxDep ?? 1e9)); double want = Math.Max(c.want, bias), j = (want - vn) / c.kn, o = c.jn; if (last) { if (vn >= want && c.sep <= 0 && c.jn > 0) { j = Math.Max(j, -c.jn); } }
                    c.jn = Math.Max(0, o + j); Push(c, c.n, c.jn - o); double lim = c.mu * c.jn; if (lim <= 0 && c.j1 == 0 && c.j2 == 0) continue; var v = Rel(c);
                    if (c.k1 > 1e-12) { o = c.j1; c.j1 = Math.Clamp(o - D3.Dot(v, c.t1) / c.k1, -lim, lim); Push(c, c.t1, c.j1 - o); } if (c.k2 > 1e-12) { o = c.j2; c.j2 = Math.Clamp(o - D3.Dot(v, c.t2) / c.k2, -lim, lim); Push(c, c.t2, c.j2 - o); }
                }
            }
            for (int i = 0; i < nc; i++) { var c = cons[i]; c.p.impulse += c.n * c.jn; }
        }
        static readonly Hull sweep = new(8);
        static void Advance(NBody b, double dt)
        {
            Lock(b); var v = b.pv; var w = b.pw; for (int k = 0; k < 3; k++) { if ((b.lockBits & 2 << k) != 0) v[k] = 0; if ((b.lockBits & 16 << k) != 0) w[k] = 0; } var move = v * dt; if (b.mode > 0 && b.detect && move.Len2 > 1e-12) move = Slide(b, move); b.pos += move; double wl = w.Len;
            if (wl > 1e-6) { var q = Geo.Axis(w.V, (float)(wl * dt)) * b.rot; if (b.com.x != b.pos.x - move.x || b.com.y != b.pos.y - move.y || b.com.z != b.pos.z - move.z) { var r = b.pos - move - b.com; var r2 = (Geo.Axis(w.V, (float)(wl * dt)) * r.V); b.pos += (D3)r2 - r; } b.rot = Geo.Norm(q); }
        }
        /// <summary>Continuous motion: stops at the first wall in the way and goes on along it.</summary>
        static D3 Slide(NBody b, D3 move)
        {
            D3 done = default; foreach (var s in b.shapes.ToArray()) if (s.tri != null) return move;
            for (int round = 0; round < 4; round++)
            {
                double l = move.Len; if (l < 1e-7) break; var d = move * (1 / l); double best = l; Hit bh = default; NCollider hit = null, mine = null;
                foreach (var s in b.shapes)
                {
                    if (s.trigger) continue; var h = s.hull; sweep.Set(h.n); for (int i = 0; i < h.n; i++) sweep.p[i] = h.p[i] + done; sweep.r = h.r; sweep.box = h.box; sweep.min = h.min + done; sweep.max = h.max + done; sweep.c = h.c + done;
                    D3 e0 = new(Math.Min(sweep.min.x, sweep.min.x + d.x * best), Math.Min(sweep.min.y, sweep.min.y + d.y * best), Math.Min(sweep.min.z, sweep.min.z + d.z * best)), e1 = new(Math.Max(sweep.max.x, sweep.max.x + d.x * best), Math.Max(sweep.max.y, sweep.max.y + d.y * best), Math.Max(sweep.max.z, sweep.max.z + d.z * best));
                    for (int j = 0; j < Count; j++)
                    {
                        ref var k = ref Cells[j]; if (k.x0 > e1.x || k.x1 < e0.x || k.y0 > e1.y || k.y1 < e0.y || k.z0 > e1.z || k.z1 < e0.z) continue; var c = k.c; if (c.trigger || c.body == b || c.body is { kinematic: false } o && !(b.mode == 2 && o.mode > 0) || !Meets(s, c)) continue;
                        if (CastOne(c, sweep, d, best, out var x, out _) && !x.inside && D3.Dot(x.normal, d) < -1e-6 && x.t < best) { best = x.t; bh = x; hit = c; mine = s; }
                    }
                }
                if (hit == null) { done += move; break; } double back = Math.Max(0, best - 1e-5); done += d * back; var rest = move - d * back; rest -= bh.normal * Math.Min(0, D3.Dot(rest, bh.normal)); double vn = D3.Dot(b.vel, bh.normal);
                var p = See(mine, hit, false); if (p.pts.Count == 0) { p.pts.Add(new Touch { point = bh.point, normal = p.a == mine ? bh.normal : -bh.normal, sep = 0 }); p.rel = p.a == mine ? (hit.body?.vel ?? default) - b.vel : b.vel - (hit.body?.vel ?? default); }
                if (vn < 0) { var ma = Mat(mine); var mb = Mat(hit); double e = vn < -Bounce ? Mix(ma?.bounce ?? 0, mb?.bounce ?? 0, ma?.bc ?? 0, mb?.bc ?? 0) : 0; b.vel -= bh.normal * (vn * (1 + e)); Lock(b); if (e > 0) break; }
                for (int k = 0; k < 3; k++) if ((b.lockBits & 2 << k) != 0) rest[k] = 0; move = rest;
            }
            return done;
        }
        static readonly List<(int, NBody)> order = new();
        static void WriteBack()
        {
            order.Clear(); foreach (var b in Bodies) { if (b.AtPose) continue; int n = 0; for (var t = b.go.tr.parent; t != null; t = t.parent) n++; order.Add((n, b)); }
            if (order.Count == 0) return; order.Sort((x, y) => x.Item1.CompareTo(y.Item1)); foreach (var (_, b) in order) b.Show(b.pos.V, b.rot);
            // a loose body under a moved one keeps its own place; a kinematic one goes along
            foreach (var b in Bodies) if (!b.kinematic) { var w = b.go.tr.World; if (w.m03 != b.shown.x || w.m13 != b.shown.y || w.m23 != b.shown.z) b.Show(b.pos.V, b.rot); } Sync();
        }
        /// <summary>Between two steps, shows the bodies that ask for it at an in-between place.</summary>
        public static void Smooth(double t)
        {
            t = Math.Clamp(t, 0, 1); foreach (var b in Bodies)
            {
                if (b.interp != 1 || b.kinematic && b.prev.x == b.pos.x && b.prev.y == b.pos.y && b.prev.z == b.pos.z) continue; if (b.go.tr.queued) { _ = b.go.tr.World; b.Pull(); } var p = (b.prev + (b.pos - b.prev) * t).V; var q = b.prevRot == b.rot ? b.rot : Geo.Slerp(b.prevRot, b.rot, (float)t); if (p == b.shown && q == b.shownRot) continue; b.Show(p, q);
            }
        }
        public static void Unsmooth() { foreach (var b in Bodies) { if (b.interp != 1) continue; if (b.go.tr.queued) { _ = b.go.tr.World; b.Pull(); } if (!b.AtPose) b.Show(b.pos.V, b.rot); } }
        #endregion

        #region messages
        static readonly object[] arg = new object[1];
        public static void Send(NGameObject g, string name, Object col)
        {
            if (g.destroyed || !g.active) return; for (int i = 0; i < g.comps.Count; i++) if (g.comps[i] is NScript { destroyed: false } s && (s.msg ??= Messages.Of(s.obj.GetType())).Find(name) is { } m) { var r = Life.Call(s.obj, m, name, col); if (r is System.Collections.IEnumerator e && !s.destroyed) Player.StartCo(s, e, name); }
        }
        static bool Hears(NGameObject g, string name) { foreach (var c in g.comps) if (c is NScript s && s.obj is { } && (s.msg ??= Messages.Of(s.obj.GetType())).Find(name) != null) return true; return false; }
        static void Trigger(Pair p, string name)
        {
            void One(NCollider me, NBody mb, NCollider other) { if (me.destroyed || other.destroyed) return; Send(me.go, name, other.obj); if (mb != null && !mb.destroyed && mb.go != me.go && !other.destroyed) Send(mb.go, name, other.obj); }
            var (a, b, ba, bb) = (p.a, p.b, p.a.body, p.b.body); One(a, ba, b); One(b, bb, a);
        }
        static void Collide(Pair p, string name) { var (a, b, ba, bb) = (p.a, p.b, p.a.body, p.b.body); One(p, a, b, ba, bb, 1, name); One(p, b, a, bb, ba, -1, name); }
        static void One(Pair p, NCollider me, NCollider other, NBody mb, NBody ob, int sign, string name)
        {
            if (me.destroyed || other.destroyed) return; var g = mb?.go ?? me.go; if (g.destroyed || !Hears(g, name)) return; var c = new Collision { m_Body = ob?.obj as Component, m_Collider = (Collider)other.obj, m_ContactCount = p.pts.Count, m_ReusedContacts = new ContactPoint[p.pts.Count], m_RelativeVelocity = (p.rel * sign).V, m_Impulse = (p.impulse * sign).V };
            for (int i = 0; i < p.pts.Count; i++) { var t = p.pts[i]; c.m_ReusedContacts[i] = new ContactPoint { m_Point = t.point.V, m_Normal = (t.normal * sign).V, m_ThisColliderInstanceID = me.id, m_OtherColliderInstanceID = other.id, m_Separation = (float)t.sep }; }
            if (g.destroyed || !g.active) return; for (int i = 0; i < g.comps.Count; i++) if (g.comps[i] is NScript { destroyed: false } s && s.msg.Find(name) is { } m) Life.Call(s.obj, m, name, c);
        }
        static void Tell()
        {
            begin.Clear(); stay.Clear(); end.Clear(); for (int i = list.Count - 1; i >= 0; i--) { var p = list[i]; if (p.seen == tick) (p.born == tick ? begin : stay).Add(p); else { end.Add(p); pairs.Remove(Key(p.a, p.b)); list.RemoveAt(i); } }
            var (bb, ss, ee) = (begin.ToArray(), stay.ToArray(), end.ToArray());
            foreach (var p in ee) if (p.trigger) Trigger(p, "OnTriggerExit"); foreach (var p in bb) if (p.trigger) Trigger(p, "OnTriggerEnter"); foreach (var p in ss) if (p.trigger && Alive(p)) Trigger(p, "OnTriggerStay");
            foreach (var p in ee) if (!p.trigger) { p.pts.Clear(); Collide(p, "OnCollisionExit"); } foreach (var p in bb) if (!p.trigger) Collide(p, "OnCollisionEnter"); foreach (var p in ss) if (!p.trigger && Alive(p)) Collide(p, "OnCollisionStay");
        }
        static bool Alive(Pair p) => p.a.at >= 0 && p.b.at >= 0;
        #endregion
    }
}
