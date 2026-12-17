using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    /// <summary>A 2D collider: outline data that the game reads, plus point tests and triggers.</summary>
    public sealed class NCollider2 : NComponent
    {
        public bool trigger, live; public Vector2 offset, size = new(1, 1); public float radius = .5f, density = 1; public List<Vector2[]> paths = new() { new Vector2[] { new(0, .5f), new(-.5f, -.5f), new(.5f, -.5f) } }; public Object mat;
        public override void Parse(Rd r)
        {
            r.o = 12; enabled = r.Bool(); r.Align(); density = r.F(); mat = r.Obj(); trigger = r.Bool(); r.Bool(); r.Bool(); r.Align(); offset = r.V2();
            switch (cls)
            {
                case 58: radius = r.F(); break;
                case 61: r.o = 100; size = r.V2(); radius = r.F(); break;
                case 60: r.o = 100; paths = new(); for (int i = r.Count(); i > 0; i--) { var p = new Vector2[r.Count(8)]; for (int k = 0; k < p.Length; k++) p[k] = r.V2(); paths.Add(p); } break;
                case 68: radius = r.F(); { var p = new Vector2[r.Count(8)]; for (int k = 0; k < p.Length; k++) p[k] = r.V2(); paths = new() { p }; } break;
                case 70: size = r.V2(); break;
            }
        }
        public override Native Copy() { var n = (NCollider2)base.Copy(); n.live = false; n.paths = new(); foreach (var p in paths) n.paths.Add((Vector2[])p.Clone()); return n; }
        public override void Switched(bool on) { if (on == live) return; live = on; if (on) Flat.All.Add(this); else Flat.Drop(this); }
        public override void Removed() => Switched(false);
        public override (Func<float> g, Action<float> s) Animate(string prop, int axis) => prop switch { "m_Size" => (() => size[axis], v => size[axis] = v), "m_Offset" => (() => offset[axis], v => offset[axis] = v), "m_Radius" => (() => radius, v => radius = v), "m_IsTrigger" => (() => trigger ? 1 : 0, v => trigger = v >= .5f), _ => default };
        public NBody2 Body { get { for (var t = go.tr; t != null; t = t.parent) foreach (var c in t.go.comps) if (c is NBody2 { enabled: true } b) return b; return null; } }
        public IEnumerable<Vector2[]> Outline()
        {
            switch (cls)
            {
                case 61: case 70: { var e = size * .5f; yield return new Vector2[] { new(-e.x, -e.y), new(-e.x, e.y), new(e.x, e.y), new(e.x, -e.y) }; break; }
                case 58: { var p = new Vector2[16]; for (int i = 0; i < 16; i++) p[i] = new(radius * MathF.Cos(i * MathF.PI / 8), radius * MathF.Sin(i * MathF.PI / 8)); yield return p; break; }
                default: foreach (var p in paths) yield return p; break;
            }
        }
        Vector2 W(in Matrix4x4 m, Vector2 p) { p += offset; return new(m.m00 * p.x + m.m01 * p.y + m.m03, m.m10 * p.x + m.m11 * p.y + m.m13); }
        public Bounds Box { get { var m = go.tr.World; float a = 1e30f, b = 1e30f, c = -1e30f, d = -1e30f; bool any = false; foreach (var o in Outline()) foreach (var q in o) { var p = W(m, q); any = true; a = Math.Min(a, p.x); b = Math.Min(b, p.y); c = Math.Max(c, p.x); d = Math.Max(d, p.y); } return any ? new Bounds(new((a + c) / 2, (b + d) / 2, m.m23), new(c - a, d - b, 0)) : default; } }
        public bool Holds(Vector2 at)
        {
            if (cls == 68) return false; var m = go.tr.World; bool inside = false;
            foreach (var o in Outline()) for (int i = 0, j = o.Length - 1; i < o.Length; j = i++) { var a = W(m, o[i]); var b = W(m, o[j]); if (a.y > at.y != b.y > at.y && at.x < (b.x - a.x) * (at.y - a.y) / (b.y - a.y) + a.x) inside = !inside; }
            return inside;
        }
        public Hull Solid() { var h = new Hull(16); int n = 0; var m = go.tr.World; foreach (var o in Outline()) n += o.Length; h.Set(Math.Max(1, n * 2)); n = 0; foreach (var o in Outline()) foreach (var q in o) { var p = W(m, q); h.p[n++] = new(p.x, p.y, -1); h.p[n++] = new(p.x, p.y, 1); } h.Done(); return h; }
    }
    public sealed class NBody2 : NComponent
    {
        public int type, interp, sleepMode, mode, locks; public bool sim = true, full, live; public float mass = 1, drag, angDrag = .05f, grav = 1, ang; public Vector2 vel, force; public Object mat;
        public override void Parse(Rd r) { r.o = 12; type = r.I32(); sim = r.Bool(); full = r.Bool(); r.Bool(); r.Align(); mass = r.F(); drag = r.F(); angDrag = r.F(); grav = r.F(); mat = r.Obj(); interp = r.I32(); sleepMode = r.I32(); mode = r.I32(); locks = r.I32(); }
        public override Native Copy() { var n = (NBody2)base.Copy(); n.live = false; return n; }
        public override void Switched(bool on) { if (on == live) return; live = on; if (on) Flat.Bodies.Add(this); else { Flat.Bodies.Remove(this); vel = default; } }
        public override void Removed() => Switched(false);
    }

    public static class Flat
    {
        public static readonly List<NCollider2> All = new(); public static readonly List<NBody2> Bodies = new(); public static Vector2 Gravity = new(0, -9.81f); public static readonly uint[] Matrix = new uint[32]; static readonly HashSet<(NCollider2, NCollider2)> touching = new();
        static Flat() { Array.Fill(Matrix, uint.MaxValue); }
        public static void ReadSettings(Rd r) { Gravity = r.V2(); r.o = 148; int n = r.I32(); if (n == 32) for (int i = 0; i < n; i++) Matrix[i] = (uint)r.I32(); }
        public static void Drop(NCollider2 c) { All.Remove(c); touching.RemoveWhere(x => x.Item1 == c || x.Item2 == c); }
        public static void Step(float dt)
        {
            if (Bodies.Count == 0) return; foreach (var b in Bodies)
            {
                if (!b.sim || b.type == 2) continue; if (b.type == 0) { b.vel += Gravity * b.grav * dt + b.force * dt; b.vel *= 1 / (1 + b.drag * dt); } b.force = default; var v = b.vel; if ((b.locks & 1) != 0) v.x = 0; if ((b.locks & 2) != 0) v.y = 0;
                if (v.x != 0 || v.y != 0) { var m = b.go.tr.World; b.go.tr.SetPosition(new(m.m03 + v.x * dt, m.m13 + v.y * dt, m.m23)); } if (b.ang != 0 && (b.locks & 4) == 0) b.go.tr.SetRotation(b.go.tr.Rotation * Geo.Axis(new(0, 0, 1), b.ang * dt * MathF.PI / 180));
            }
            var now = new HashSet<(NCollider2, NCollider2)>(); var mine = new List<(NCollider2 c, NBody2 b, Hull h)>(); foreach (var c in All) if (c.Body is { sim: true } b) mine.Add((c, b, c.Solid())); if (mine.Count == 0 && touching.Count == 0) return; var rest = new Dictionary<NCollider2, Hull>();
            for (int i = 0; i < mine.Count; i++)
            {
                foreach (var d in All)
                {
                    var (c, b, h) = mine[i]; if (d == c || !c.trigger && !d.trigger || (Matrix[c.go.layer] & 1u << d.go.layer) == 0) continue; int j = mine.FindIndex(x => x.c == d); if (j >= 0 && (j < i || mine[j].b == b)) continue;
                    if (b.type == 2 && (j < 0 || mine[j].b.type == 2)) continue; if (!rest.TryGetValue(d, out var q)) rest[d] = q = d.Solid(); if (Gjk.Overlap(h, q)) now.Add(touching.Contains((d, c)) ? (d, c) : (c, d));
                }
            }
            var gone = new List<(NCollider2, NCollider2)>(); foreach (var p in touching) if (!now.Contains(p)) gone.Add(p); var fresh = new List<(NCollider2, NCollider2)>(); var same = new List<(NCollider2, NCollider2)>(); foreach (var p in now) (touching.Contains(p) ? same : fresh).Add(p);
            foreach (var p in gone) touching.Remove(p); foreach (var p in fresh) touching.Add(p); foreach (var p in gone) Tell(p, "OnTriggerExit2D"); foreach (var p in fresh) Tell(p, "OnTriggerEnter2D"); foreach (var p in same) Tell(p, "OnTriggerStay2D");
        }
        static void Tell((NCollider2 a, NCollider2 b) p, string name) { One(p.a, p.b, name); One(p.b, p.a, name); }
        static void One(NCollider2 me, NCollider2 other, string name) { if (me.destroyed || other.destroyed) return; var b = me.Body; Phys.Send(me.go, name, other.obj); if (b != null && b.go != me.go && !other.destroyed) Phys.Send(b.go, name, other.obj); }
    }

    [For("UnityEngine.Collider2D")]
    public static class Collider2DCalls
    {
        static NCollider2 N(Collider2D c) => Table.Get<NCollider2>(c) ?? throw new NullReferenceException();
        public static bool get_isTrigger(Collider2D c) => N(c).trigger; public static void set_isTrigger(Collider2D c, bool v) => N(c).trigger = v;
        public static float get_density(Collider2D c) => N(c).density; public static void set_density(Collider2D c, float v) => N(c).density = v;
        public static Rigidbody2D get_attachedRigidbody(Collider2D c) => (Rigidbody2D)N(c).Body?.obj; public static int get_shapeCount(Collider2D c) => 1;
        public static void get_offset_Injected(Collider2D c, ref Vector2 r) => r = N(c).offset; public static void set_offset_Injected(Collider2D c, ref Vector2 v) => N(c).offset = v;
        public static void get_bounds_Injected(Collider2D c, ref Bounds r) => r = N(c).live ? N(c).Box : default;
        public static bool OverlapPoint_Injected(Collider2D c, ref Vector2 p) => N(c).live && N(c).Holds(p);
        public static bool IsTouching(Collider2D c, Collider2D o) { var (a, b) = (N(c), N(o)); return a.live && b.live && Gjk.Overlap(a.Solid(), b.Solid()); }
        public static bool IsTouchingLayers(Collider2D c, int mask) { var a = N(c); if (!a.live) return false; var h = a.Solid(); foreach (var b in Flat.All) if (b != a && (mask & 1 << b.go.layer) != 0 && Gjk.Overlap(h, b.Solid())) return true; return false; }
        public static PhysicsMaterial2D get_sharedMaterial(Collider2D c) => Table.Alive(N(c).mat) ? (PhysicsMaterial2D)N(c).mat : null; public static void set_sharedMaterial(Collider2D c, PhysicsMaterial2D v) => N(c).mat = v;
    }
    [For("UnityEngine.BoxCollider2D")]
    public static class BoxCollider2DCalls
    {
        static NCollider2 N(Collider2D c) => Table.Get<NCollider2>(c) ?? throw new NullReferenceException();
        public static void get_size_Injected(BoxCollider2D c, ref Vector2 r) => r = N(c).size; public static void set_size_Injected(BoxCollider2D c, ref Vector2 v) => N(c).size = v;
        public static float get_edgeRadius(BoxCollider2D c) => 0; public static void set_edgeRadius(BoxCollider2D c, float v) { } public static bool get_autoTiling(BoxCollider2D c) => false; public static void set_autoTiling(BoxCollider2D c, bool v) { }
    }
    [For("UnityEngine.CircleCollider2D")]
    public static class CircleCollider2DCalls { static NCollider2 N(Collider2D c) => Table.Get<NCollider2>(c) ?? throw new NullReferenceException(); public static float get_radius(CircleCollider2D c) => N(c).radius; public static void set_radius(CircleCollider2D c, float v) => N(c).radius = v; }
    [For("UnityEngine.EdgeCollider2D")]
    public static class EdgeCollider2DCalls { static NCollider2 N(Collider2D c) => Table.Get<NCollider2>(c) ?? throw new NullReferenceException(); public static Vector2[] get_points(EdgeCollider2D c) => (Vector2[])N(c).paths[0].Clone(); public static void set_points(EdgeCollider2D c, Vector2[] v) => N(c).paths = new() { (Vector2[])v.Clone() }; public static int get_pointCount(EdgeCollider2D c) => N(c).paths[0].Length; }
    [For("UnityEngine.PolygonCollider2D")]
    public static class PolygonCollider2DCalls
    {
        static NCollider2 N(Collider2D c) => Table.Get<NCollider2>(c) ?? throw new NullReferenceException();
        public static int GetTotalPointCount(PolygonCollider2D c) { int n = 0; foreach (var p in N(c).paths) n += p.Length; return n; }
        public static Vector2[] get_points(PolygonCollider2D c) => N(c).paths.Count > 0 ? (Vector2[])N(c).paths[0].Clone() : Array.Empty<Vector2>(); public static void set_points(PolygonCollider2D c, Vector2[] v) { var n = N(c); if (n.paths.Count == 0) n.paths.Add(null); n.paths[0] = (Vector2[])v.Clone(); }
        public static int get_pathCount(PolygonCollider2D c) => N(c).paths.Count; public static void set_pathCount(PolygonCollider2D c, int v) { var p = N(c).paths; while (p.Count > v) p.RemoveAt(p.Count - 1); while (p.Count < v) p.Add(Array.Empty<Vector2>()); }
        public static Vector2[] GetPath_Internal(PolygonCollider2D c, int i) => (Vector2[])N(c).paths[i].Clone(); public static void SetPath_Internal(PolygonCollider2D c, int i, Vector2[] v) => N(c).paths[i] = (Vector2[])v.Clone();
        public static int GetPathList_Internal(PolygonCollider2D c, int i, List<Vector2> l) { l.Clear(); l.AddRange(N(c).paths[i]); return l.Count; } public static void SetPathList_Internal(PolygonCollider2D c, int i, List<Vector2> l) => N(c).paths[i] = l.ToArray();
        public static bool get_autoTiling(PolygonCollider2D c) => false; public static void set_autoTiling(PolygonCollider2D c, bool v) { }
    }
    [For("UnityEngine.Rigidbody2D")]
    public static class Rigidbody2DCalls
    {
        static NBody2 N(Rigidbody2D b) => Table.Get<NBody2>(b) ?? throw new NullReferenceException();
        public static void get_velocity_Injected(Rigidbody2D b, ref Vector2 r) => r = N(b).vel; public static void set_velocity_Injected(Rigidbody2D b, ref Vector2 v) => N(b).vel = v;
        public static float get_angularVelocity(Rigidbody2D b) => N(b).ang; public static void set_angularVelocity(Rigidbody2D b, float v) => N(b).ang = v;
        public static void get_position_Injected(Rigidbody2D b, ref Vector2 r) { var m = N(b).go.tr.World; r = new(m.m03, m.m13); } public static void set_position_Injected(Rigidbody2D b, ref Vector2 v) { var t = N(b).go.tr; t.SetPosition(new(v.x, v.y, t.World.m23)); } public static void MovePosition_Injected(Rigidbody2D b, ref Vector2 v) => set_position_Injected(b, ref v);
        public static float get_rotation(Rigidbody2D b) => Geo.ToEuler(N(b).go.tr.Rotation).z * 180 / MathF.PI; public static void set_rotation(Rigidbody2D b, float v) => N(b).go.tr.SetRotation(Geo.Axis(new(0, 0, 1), v * MathF.PI / 180)); public static void SetRotation_Angle(Rigidbody2D b, float v) => set_rotation(b, v); public static void MoveRotation_Angle(Rigidbody2D b, float v) => set_rotation(b, v);
        public static RigidbodyType2D get_bodyType(Rigidbody2D b) => (RigidbodyType2D)N(b).type; public static void set_bodyType(Rigidbody2D b, RigidbodyType2D v) => N(b).type = (int)v;
        public static float get_gravityScale(Rigidbody2D b) => N(b).grav; public static void set_gravityScale(Rigidbody2D b, float v) => N(b).grav = v;
        public static float get_mass(Rigidbody2D b) => N(b).mass; public static void set_mass(Rigidbody2D b, float v) => N(b).mass = v; public static float get_drag(Rigidbody2D b) => N(b).drag; public static void set_drag(Rigidbody2D b, float v) => N(b).drag = v;
        public static bool get_simulated(Rigidbody2D b) => N(b).sim; public static void set_simulated(Rigidbody2D b, bool v) => N(b).sim = v;
        public static RigidbodyConstraints2D get_constraints(Rigidbody2D b) => (RigidbodyConstraints2D)N(b).locks; public static void set_constraints(Rigidbody2D b, RigidbodyConstraints2D v) => N(b).locks = (int)v;
        public static bool get_freezeRotation(Rigidbody2D b) => (N(b).locks & 4) != 0; public static void set_freezeRotation(Rigidbody2D b, bool v) => N(b).locks = v ? N(b).locks | 4 : N(b).locks & ~4;
        public static void AddForce_Injected(Rigidbody2D b, ref Vector2 f, ForceMode2D m) { var n = N(b); if (m == ForceMode2D.Impulse) n.vel += f / n.mass; else n.force += f / n.mass; }
        public static bool IsSleeping(Rigidbody2D b) => false; public static bool IsAwake(Rigidbody2D b) => true; public static void Sleep(Rigidbody2D b) => N(b).vel = default; public static void WakeUp(Rigidbody2D b) { }
    }
}
