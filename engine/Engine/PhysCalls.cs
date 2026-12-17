using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object; using QT = UnityEngine.QueryTriggerInteraction;
namespace Rcg
{
    [For("UnityEngine.Physics")]
    public static class PhysicsCalls
    {
        static Phys.Q Q(int m, QT t) => new() { mask = m, trig = (int)t };
        public static float get_defaultContactOffset() => Phys.Offset; public static void set_defaultContactOffset(float v) => Phys.Offset = v;
        public static float get_sleepThreshold() => Phys.Sleep; public static void set_sleepThreshold(float v) => Phys.Sleep = v;
        public static bool get_queriesHitTriggers() => Phys.HitTriggers; public static void set_queriesHitTriggers(bool v) => Phys.HitTriggers = v;
        public static bool get_queriesHitBackfaces() => Phys.HitBack; public static void set_queriesHitBackfaces(bool v) => Phys.HitBack = v;
        public static float get_bounceThreshold() => Phys.Bounce; public static void set_bounceThreshold(float v) => Phys.Bounce = v;
        public static float get_defaultMaxDepenetrationVelocity() => Phys.MaxDep; public static void set_defaultMaxDepenetrationVelocity(float v) => Phys.MaxDep = v;
        public static int get_defaultSolverIterations() => Phys.Iter; public static void set_defaultSolverIterations(int v) => Phys.Iter = v;
        public static int get_defaultSolverVelocityIterations() => Phys.VIter; public static void set_defaultSolverVelocityIterations(int v) => Phys.VIter = v;
        public static float get_defaultMaxAngularSpeed() => Phys.MaxAng; public static void set_defaultMaxAngularSpeed(float v) => Phys.MaxAng = v;
        public static bool get_autoSimulation() => Phys.Auto; public static void set_autoSimulation(bool v) => Phys.Auto = v;
        public static void SyncTransforms() => Phys.Sync(); public static bool get_autoSyncTransforms() => Phys.AutoSync; public static void set_autoSyncTransforms(bool v) => Phys.AutoSync = v;
        public static bool get_reuseCollisionCallbacks() => Phys.Reuse; public static void set_reuseCollisionCallbacks(bool v) => Phys.Reuse = v;
        static (int, int) Key(Collider a, Collider b) { int x = Table.Get(a).id, y = Table.Get(b).id; return x < y ? (x, y) : (y, x); }
        public static void IgnoreCollision(Collider collider1, Collider collider2, bool ignore) { if (!Table.Alive(collider1) || !Table.Alive(collider2)) return; if (ignore) Phys.Ignored.Add(Key(collider1, collider2)); else Phys.Ignored.Remove(Key(collider1, collider2)); }
        public static bool GetIgnoreCollision(Collider collider1, Collider collider2) => Phys.Ignored.Contains(Key(collider1, collider2));
        public static void IgnoreLayerCollision(int a, int b, bool ignore) { if (ignore) { Phys.Matrix[a] &= ~(1u << b); Phys.Matrix[b] &= ~(1u << a); } else { Phys.Matrix[a] |= 1u << b; Phys.Matrix[b] |= 1u << a; } }
        public static bool GetIgnoreLayerCollision(int a, int b) => (Phys.Matrix[a] & 1u << b) == 0;
        public static void BakeMesh(int meshID, bool convex) { }
        public static void get_gravity_Injected(ref Vector3 ret) => ret = Phys.Gravity; public static void set_gravity_Injected(ref Vector3 value) => Phys.Gravity = value;
        public static void get_defaultPhysicsScene_Injected(ref PhysicsScene ret) => ret = default;
        public static void Simulate_Internal_Injected(ref PhysicsScene s, float step) => Phys.Step(step);
        public static RaycastHit[] Internal_RaycastAll_Injected(ref PhysicsScene s, ref Ray ray, float d, int mask, QT t) { Phys.Query(null, ray.origin, ray.direction, d, Q(mask, t), true, out _); return Phys.Hits.ToArray(); }
        public static RaycastHit[] Query_CapsuleCastAll_Injected(ref PhysicsScene s, ref Vector3 p0, ref Vector3 p1, float r, ref Vector3 dir, float d, int mask, QT t) { Phys.Query(Phys.BallOf(p0, p1, r), default, dir, d, Q(mask, t), true, out _); return Phys.Hits.ToArray(); }
        public static RaycastHit[] Query_SphereCastAll_Injected(ref PhysicsScene s, ref Vector3 o, float r, ref Vector3 dir, float d, int mask, QT t) { Phys.Query(Phys.BallOf(o, o, r), default, dir, d, Q(mask, t), true, out _); return Phys.Hits.ToArray(); }
        public static RaycastHit[] Internal_BoxCastAll_Injected(ref PhysicsScene s, ref Vector3 c, ref Vector3 e, ref Vector3 dir, ref Quaternion o, float d, int mask, QT t) { Phys.Query(Phys.BoxOf(c, e, o), default, dir, d, Q(mask, t), true, out _); return Phys.Hits.ToArray(); }
        static Collider[] Got(bool _) { var r = new Collider[Phys.Found.Count]; for (int i = 0; i < r.Length; i++) r[i] = (Collider)Phys.Found[i].obj; return r; }
        public static Collider[] OverlapCapsule_Internal_Injected(ref PhysicsScene s, ref Vector3 a, ref Vector3 b, float r, int mask, QT t) => Got(Phys.Overlap(Phys.BallOf(a, b, r), Q(mask, t)));
        public static Collider[] OverlapSphere_Internal_Injected(ref PhysicsScene s, ref Vector3 a, float r, int mask, QT t) => Got(Phys.Overlap(Phys.BallOf(a, a, r), Q(mask, t)));
        public static Collider[] OverlapBox_Internal_Injected(ref PhysicsScene s, ref Vector3 c, ref Vector3 e, ref Quaternion o, int mask, QT t) => Got(Phys.Overlap(Phys.BoxOf(c, e, o), Q(mask, t)));
        public static bool CheckSphere_Internal_Injected(ref PhysicsScene s, ref Vector3 a, float r, int mask, QT t) => Phys.Overlap(Phys.BallOf(a, a, r), Q(mask, t), true);
        public static bool CheckCapsule_Internal_Injected(ref PhysicsScene s, ref Vector3 a, ref Vector3 b, float r, int mask, QT t) => Phys.Overlap(Phys.BallOf(a, b, r), Q(mask, t), true);
        public static bool CheckBox_Internal_Injected(ref PhysicsScene s, ref Vector3 c, ref Vector3 e, ref Quaternion o, int mask, QT t) => Phys.Overlap(Phys.BoxOf(c, e, o), Q(mask, t), true);
        static Hull Posed(Collider c, Vector3 p, Quaternion q) { var n = Table.Get<NCollider>(c); if (n == null) return null; var k = (NCollider)n.Copy(); k.Build(Geo.TRS(p, q, n.go.tr.Lossy)); return k.hull; }
        public static bool Query_ComputePenetration_Injected(Collider a, ref Vector3 pa, ref Quaternion qa, Collider b, ref Vector3 pb, ref Quaternion qb, ref Vector3 direction, ref float distance)
        {
            direction = default; distance = 0; var x = Posed(a, pa, qa); var y = Posed(b, pb, qb); if (x == null || y == null || !Gjk.Overlap(x, y)) return false; double d = Gjk.Distance(x, default, y, out var n, out _, out _), R = x.r + y.r; if (d > 1e-7) { direction = n.V; distance = (float)(R - d); return R > d; }
            if (!Gjk.Depth(x, y, out n, out double dep)) return false; direction = n.V; distance = (float)(dep + R); return true;
        }
        public static void Query_ClosestPoint_Injected(Collider c, ref Vector3 p, ref Quaternion q, ref Vector3 point, ref Vector3 ret) => ret = Near(Posed(c, p, q), point);
        internal static Vector3 Near(Hull h, Vector3 p) { if (h == null) return p; var k = new Hull(1); k.Set(1); k.p[0] = p; k.Done(); double d = Gjk.Distance(k, default, h, out var n, out _, out var pb); return d <= h.r + 1e-7 ? p : (pb + n * h.r).V; }
    }

    [For("UnityEngine.PhysicsScene")]
    public static class PhysicsSceneCalls
    {
        static Phys.Q Q(int m, QT t) => new() { mask = m, trig = (int)t };
        public static bool IsValid_Internal_Injected(ref PhysicsScene s) => true; public static bool IsEmpty_Internal_Injected(ref PhysicsScene s) => Phys.Count == 0;
        static int Fill(RaycastHit[] r) { int n = Math.Min(r.Length, Phys.Hits.Count); for (int i = 0; i < n; i++) r[i] = Phys.Hits[i]; return n; }
        static int Fill(Collider[] r) { int n = Math.Min(r.Length, Phys.Found.Count); for (int i = 0; i < n; i++) r[i] = (Collider)Phys.Found[i].obj; return n; }
        public static bool Internal_RaycastTest_Injected(ref PhysicsScene s, ref Ray ray, float d, int mask, QT t) => Phys.Query(null, ray.origin, ray.direction, d, Q(mask, t), false, out _);
        public static bool Internal_Raycast_Injected(ref PhysicsScene s, ref Ray ray, float d, ref RaycastHit hit, int mask, QT t) => Phys.Query(null, ray.origin, ray.direction, d, Q(mask, t), false, out hit);
        public static int Internal_RaycastNonAlloc_Injected(ref PhysicsScene s, ref Ray ray, RaycastHit[] r, float d, int mask, QT t) { Phys.Query(null, ray.origin, ray.direction, d, Q(mask, t), true, out _); return Fill(r); }
        public static bool Query_CapsuleCast_Injected(ref PhysicsScene s, ref Vector3 a, ref Vector3 b, float r, ref Vector3 dir, float d, ref RaycastHit hit, int mask, QT t) => Phys.Query(Phys.BallOf(a, b, r), default, dir, d, Q(mask, t), false, out hit);
        public static int Internal_CapsuleCastNonAlloc_Injected(ref PhysicsScene s, ref Vector3 a, ref Vector3 b, float r, ref Vector3 dir, RaycastHit[] res, float d, int mask, QT t) { Phys.Query(Phys.BallOf(a, b, r), default, dir, d, Q(mask, t), true, out _); return Fill(res); }
        public static bool Query_SphereCast_Injected(ref PhysicsScene s, ref Vector3 o, float r, ref Vector3 dir, float d, ref RaycastHit hit, int mask, QT t) => Phys.Query(Phys.BallOf(o, o, r), default, dir, d, Q(mask, t), false, out hit);
        public static int Internal_SphereCastNonAlloc_Injected(ref PhysicsScene s, ref Vector3 o, float r, ref Vector3 dir, RaycastHit[] res, float d, int mask, QT t) { Phys.Query(Phys.BallOf(o, o, r), default, dir, d, Q(mask, t), true, out _); return Fill(res); }
        public static bool Query_BoxCast_Injected(ref PhysicsScene s, ref Vector3 c, ref Vector3 e, ref Vector3 dir, ref Quaternion o, float d, ref RaycastHit hit, int mask, QT t) => Phys.Query(Phys.BoxOf(c, e, o), default, dir, d, Q(mask, t), false, out hit);
        public static int Internal_BoxCastNonAlloc_Injected(ref PhysicsScene s, ref Vector3 c, ref Vector3 e, ref Vector3 dir, RaycastHit[] res, ref Quaternion o, float d, int mask, QT t) { Phys.Query(Phys.BoxOf(c, e, o), default, dir, d, Q(mask, t), true, out _); return Fill(res); }
        public static int OverlapCapsuleNonAlloc_Internal_Injected(ref PhysicsScene s, ref Vector3 a, ref Vector3 b, float r, Collider[] res, int mask, QT t) { Phys.Overlap(Phys.BallOf(a, b, r), Q(mask, t)); return Fill(res); }
        public static int OverlapSphereNonAlloc_Internal_Injected(ref PhysicsScene s, ref Vector3 o, float r, Collider[] res, int mask, QT t) { Phys.Overlap(Phys.BallOf(o, o, r), Q(mask, t)); return Fill(res); }
        public static int OverlapBoxNonAlloc_Internal_Injected(ref PhysicsScene s, ref Vector3 c, ref Vector3 e, Collider[] res, ref Quaternion o, int mask, QT t) { Phys.Overlap(Phys.BoxOf(c, e, o), Q(mask, t)); return Fill(res); }
    }

    [For("UnityEngine.ContactPoint")]
    public static class ContactPointCalls { public static Collider GetColliderByInstanceID(int id) => Table.At(id)?.obj as Collider; }

    [For("UnityEngine.Collider")]
    public static class ColliderCalls
    {
        static NCollider N(Collider c) => Table.Get<NCollider>(c) ?? throw new NullReferenceException();
        public static bool get_enabled(Collider c) => N(c).enabled; public static void set_enabled(Collider c, bool v) => Life.SetEnabled(N(c), v);
        public static Rigidbody get_attachedRigidbody(Collider c) { var n = N(c); if (n.at >= 0) { Phys.Sync(); return (Rigidbody)n.body?.obj; } return null; }
        public static bool get_isTrigger(Collider c) => N(c).trigger; public static void set_isTrigger(Collider c, bool v) => N(c).trigger = v;
        public static float get_contactOffset(Collider c) => N(c).offset; public static void set_contactOffset(Collider c, float v) => N(c).offset = Math.Max(v, 0);
        public static bool get_hasModifiableContacts(Collider c) => false; public static void set_hasModifiableContacts(Collider c, bool v) { }
        public static PhysicMaterial get_sharedMaterial(Collider c) { var m = N(c).mat; return Table.Alive(m) ? (PhysicMaterial)m : null; } public static void set_sharedMaterial(Collider c, PhysicMaterial v) => N(c).mat = v;
        public static PhysicMaterial get_material(Collider c)
        {
            var n = N(c); if (Table.Alive(n.mat) && Table.Get(n.mat).name.EndsWith(" (Instance)")) return (PhysicMaterial)n.mat; var s = Table.Alive(n.mat) ? Table.Get<NPhysMat>(n.mat) : null; var m = (PhysicMaterial)Life.Blank(typeof(PhysicMaterial)); var k = s != null ? (NPhysMat)s.Copy() : new NPhysMat(); k.name = (s?.name ?? "") + " (Instance)"; Table.Add(m, k); n.mat = m; return m;
        }
        public static void set_material(Collider c, PhysicMaterial v) => N(c).mat = v;
        public static void ClosestPoint_Injected(Collider c, ref Vector3 p, ref Vector3 ret) { var n = N(c); if (n.at < 0) { ret = p; return; } Phys.Sync(); ret = PhysicsCalls.Near(n.hull, p); }
        internal static Bounds Box(NCollider n) { if (n.at < 0) return default; Phys.Sync(); var h = n.hull; if (h.min.x > h.max.x) return default; var b = new Bounds(); b.SetMinMax(h.min.V, h.max.V); return b; }
        public static void get_bounds_Injected(Collider c, ref Bounds ret) => ret = Box(N(c));
        public static void Raycast_Injected(Collider c, ref Ray ray, float max, ref bool has, ref RaycastHit ret) { var n = N(c); has = false; ret = default; if (n.at < 0) return; Phys.Sync(); if (Phys.RayOne(n, ray.origin, ((D3)ray.direction).Unit, Math.Min(max, 1e7), out var h, out int f)) { has = true; ret = Phys.Report(n, h, f); } }
        public static void Internal_ClosestPointOnBounds_Injected(Collider c, ref Vector3 p, ref Vector3 o, ref float d) { var b = Box(N(c)); o = new(Math.Clamp(p.x, b.min.x, b.max.x), Math.Clamp(p.y, b.min.y, b.max.y), Math.Clamp(p.z, b.min.z, b.max.z)); d = (o - p).sqrMagnitude; }
    }
    [For("UnityEngine.BoxCollider")]
    public static class BoxColliderCalls
    {
        static NCollider N(Collider c) => Table.Get<NCollider>(c) ?? throw new NullReferenceException();
        public static void get_center_Injected(BoxCollider c, ref Vector3 r) => r = N(c).center; public static void set_center_Injected(BoxCollider c, ref Vector3 v) { N(c).center = v; N(c).Changed(); }
        public static void get_size_Injected(BoxCollider c, ref Vector3 r) => r = N(c).size; public static void set_size_Injected(BoxCollider c, ref Vector3 v) { N(c).size = v; N(c).Changed(); }
    }
    [For("UnityEngine.SphereCollider")]
    public static class SphereColliderCalls
    {
        static NCollider N(Collider c) => Table.Get<NCollider>(c) ?? throw new NullReferenceException();
        public static void get_center_Injected(SphereCollider c, ref Vector3 r) => r = N(c).center; public static void set_center_Injected(SphereCollider c, ref Vector3 v) { N(c).center = v; N(c).Changed(); }
        public static float get_radius(SphereCollider c) => N(c).radius; public static void set_radius(SphereCollider c, float v) { N(c).radius = v; N(c).Changed(); }
    }
    [For("UnityEngine.CapsuleCollider")]
    public static class CapsuleColliderCalls
    {
        static NCollider N(Collider c) => Table.Get<NCollider>(c) ?? throw new NullReferenceException();
        public static void get_center_Injected(CapsuleCollider c, ref Vector3 r) => r = N(c).center; public static void set_center_Injected(CapsuleCollider c, ref Vector3 v) { N(c).center = v; N(c).Changed(); }
        public static float get_radius(CapsuleCollider c) => N(c).radius; public static void set_radius(CapsuleCollider c, float v) { N(c).radius = v; N(c).Changed(); }
        public static float get_height(CapsuleCollider c) => N(c).height; public static void set_height(CapsuleCollider c, float v) { N(c).height = v; N(c).Changed(); }
        public static int get_direction(CapsuleCollider c) => N(c).dir; public static void set_direction(CapsuleCollider c, int v) { N(c).dir = v; N(c).Changed(); }
    }
    [For("UnityEngine.MeshCollider")]
    public static class MeshColliderCalls
    {
        static NCollider N(Collider c) => Table.Get<NCollider>(c) ?? throw new NullReferenceException();
        public static Mesh get_sharedMesh(MeshCollider c) { var m = N(c).mesh; return Table.Alive(m) ? (Mesh)m : null; } public static void set_sharedMesh(MeshCollider c, Mesh v) { N(c).mesh = v; N(c).Changed(); }
        public static bool get_convex(MeshCollider c) => N(c).convex; public static void set_convex(MeshCollider c, bool v) { N(c).convex = v; N(c).Changed(); }
        public static MeshColliderCookingOptions get_cookingOptions(MeshCollider c) => (MeshColliderCookingOptions)30; public static void set_cookingOptions(MeshCollider c, MeshColliderCookingOptions v) { }
    }
    [For("UnityEngine.PhysicMaterial")]
    public static class PhysicMaterialCalls
    {
        static NPhysMat N(PhysicMaterial m) => Table.Get<NPhysMat>(m) ?? throw new NullReferenceException();
        public static void Internal_CreateDynamicsMaterial(PhysicMaterial m, string name) => Table.Add(m, new NPhysMat { name = name ?? "" });
        public static float get_bounciness(PhysicMaterial m) => N(m).bounce; public static void set_bounciness(PhysicMaterial m, float v) => N(m).bounce = v;
        public static float get_dynamicFriction(PhysicMaterial m) => N(m).dyn; public static void set_dynamicFriction(PhysicMaterial m, float v) => N(m).dyn = v;
        public static float get_staticFriction(PhysicMaterial m) => N(m).stat; public static void set_staticFriction(PhysicMaterial m, float v) => N(m).stat = v;
        public static PhysicMaterialCombine get_frictionCombine(PhysicMaterial m) => (PhysicMaterialCombine)N(m).fc; public static void set_frictionCombine(PhysicMaterial m, PhysicMaterialCombine v) => N(m).fc = (int)v;
        public static PhysicMaterialCombine get_bounceCombine(PhysicMaterial m) => (PhysicMaterialCombine)N(m).bc; public static void set_bounceCombine(PhysicMaterial m, PhysicMaterialCombine v) => N(m).bc = (int)v;
    }

    [For("UnityEngine.Rigidbody")]
    public static class RigidbodyCalls
    {
        static NBody N(Rigidbody b) => Table.Get<NBody>(b) ?? throw new NullReferenceException();
        static NBody S(Rigidbody b) { var n = N(b); if (n.live) Phys.Sync(); else { var w = n.go.tr.World; n.pos = new(w.m03, w.m13, w.m23); n.rot = n.go.tr.Rotation; } return n; }
        public static float get_drag(Rigidbody b) => N(b).drag; public static void set_drag(Rigidbody b, float v) => N(b).drag = v;
        public static float get_angularDrag(Rigidbody b) => N(b).angDrag; public static void set_angularDrag(Rigidbody b, float v) => N(b).angDrag = v;
        public static float get_mass(Rigidbody b) => N(b).mass; public static void set_mass(Rigidbody b, float v) => N(b).mass = Math.Max(v, 1e-7f);
        public static void SetDensity(Rigidbody b, float v) { }
        public static bool get_useGravity(Rigidbody b) => N(b).gravity; public static void set_useGravity(Rigidbody b, bool v) => N(b).gravity = v;
        public static float get_maxDepenetrationVelocity(Rigidbody b) => N(b).maxDep; public static void set_maxDepenetrationVelocity(Rigidbody b, float v) => N(b).maxDep = v;
        public static bool get_isKinematic(Rigidbody b) => N(b).kinematic; public static void set_isKinematic(Rigidbody b, bool v) => N(b).SetKinematic(v);
        public static bool get_freezeRotation(Rigidbody b) => (N(b).lockBits & 112) == 112; public static void set_freezeRotation(Rigidbody b, bool v) => N(b).lockBits = v ? N(b).lockBits | 112 : N(b).lockBits & ~112;
        public static RigidbodyConstraints get_constraints(Rigidbody b) => (RigidbodyConstraints)N(b).lockBits; public static void set_constraints(Rigidbody b, RigidbodyConstraints v) => N(b).lockBits = (int)v;
        public static CollisionDetectionMode get_collisionDetectionMode(Rigidbody b) => (CollisionDetectionMode)N(b).mode; public static void set_collisionDetectionMode(Rigidbody b, CollisionDetectionMode v) => N(b).mode = (int)v;
        public static bool get_detectCollisions(Rigidbody b) => N(b).detect; public static void set_detectCollisions(Rigidbody b, bool v) => N(b).detect = v;
        public static RigidbodyInterpolation get_interpolation(Rigidbody b) => (RigidbodyInterpolation)N(b).interp; public static void set_interpolation(Rigidbody b, RigidbodyInterpolation v) { var n = N(b); if (n.interp == 1 && v != RigidbodyInterpolation.Interpolate && n.live && !n.AtPose) n.Show(n.pos.V, n.rot); n.interp = (int)v; }
        public static int get_solverIterations(Rigidbody b) => N(b).iter; public static void set_solverIterations(Rigidbody b, int v) => N(b).iter = v;
        public static int get_solverVelocityIterations(Rigidbody b) => N(b).viter; public static void set_solverVelocityIterations(Rigidbody b, int v) => N(b).viter = v;
        public static float get_sleepThreshold(Rigidbody b) => N(b).sleep; public static void set_sleepThreshold(Rigidbody b, float v) => N(b).sleep = v;
        public static float get_maxAngularVelocity(Rigidbody b) => N(b).maxAng; public static void set_maxAngularVelocity(Rigidbody b, float v) => N(b).maxAng = v;
        public static void Sleep(Rigidbody b) { var n = N(b); n.vel = n.ang = default; } public static bool IsSleeping(Rigidbody b) => false; public static void WakeUp(Rigidbody b) { }
        public static void ResetCenterOfMass(Rigidbody b) { } public static void ResetInertiaTensor(Rigidbody b) { }
        public static void get_velocity_Injected(Rigidbody b, ref Vector3 r) => r = N(b).vel.V; public static void set_velocity_Injected(Rigidbody b, ref Vector3 v) { var n = N(b); if (!n.kinematic && !float.IsNaN(v.x + v.y + v.z)) n.vel = v; }
        public static void get_angularVelocity_Injected(Rigidbody b, ref Vector3 r) => r = N(b).ang.V; public static void set_angularVelocity_Injected(Rigidbody b, ref Vector3 v) { var n = N(b); if (!n.kinematic && !float.IsNaN(v.x + v.y + v.z)) n.ang = v; }
        public static void get_centerOfMass_Injected(Rigidbody b, ref Vector3 r) { var n = S(b); n.Mass(); r = Geo.Conj(n.rot) * (n.com - n.pos).V; } public static void set_centerOfMass_Injected(Rigidbody b, ref Vector3 v) { }
        public static void get_worldCenterOfMass_Injected(Rigidbody b, ref Vector3 r) { var n = S(b); n.Mass(); r = n.com.V; }
        public static void get_position_Injected(Rigidbody b, ref Vector3 r) => r = S(b).pos.V;
        public static void set_position_Injected(Rigidbody b, ref Vector3 v) { var n = S(b); if (!n.live) { n.go.tr.SetPosition(v); return; } if (float.IsNaN(v.x + v.y + v.z)) return; n.pos = v; n.Placed(); }
        public static void get_rotation_Injected(Rigidbody b, ref Quaternion r) => r = S(b).rot;
        public static void set_rotation_Injected(Rigidbody b, ref Quaternion v) { var n = S(b); if (!n.live) { n.go.tr.SetRotation(v); return; } n.rot = Geo.Norm(v); n.Placed(); }
        public static void MovePosition_Injected(Rigidbody b, ref Vector3 v) { var n = S(b); if (n.kinematic && n.live) n.goal = v; else set_position_Injected(b, ref v); }
        public static void MoveRotation_Injected(Rigidbody b, ref Quaternion v) { var n = S(b); if (n.kinematic && n.live) n.goalRot = Geo.Norm(v); else set_rotation_Injected(b, ref v); }
        public static void GetPointVelocity_Injected(Rigidbody b, ref Vector3 p, ref Vector3 r) => r = S(b).At(p).V;
        public static void GetRelativePointVelocity_Injected(Rigidbody b, ref Vector3 p, ref Vector3 r) { var n = S(b); r = n.At(n.pos + (D3)(n.rot * p)).V; }
        public static void AddForce_Injected(Rigidbody b, ref Vector3 f, ForceMode m) => N(b).Force(f, Kind(m));
        public static void AddRelativeForce_Injected(Rigidbody b, ref Vector3 f, ForceMode m) { var n = S(b); n.Force(n.rot * f, Kind(m)); }
        public static void AddTorque_Injected(Rigidbody b, ref Vector3 f, ForceMode m) => S(b).Turn(f, Kind(m));
        public static void AddRelativeTorque_Injected(Rigidbody b, ref Vector3 f, ForceMode m) { var n = S(b); n.Turn(n.rot * f, Kind(m)); }
        public static void AddForceAtPosition_Injected(Rigidbody b, ref Vector3 f, ref Vector3 p, ForceMode m) { var n = S(b); n.Mass(); n.Force(f, Kind(m)); n.Turn(D3.Cross((D3)p - n.com, f), Kind(m)); }
        public static void AddExplosionForce_Injected(Rigidbody b, float force, ref Vector3 at, float radius, float up, ForceMode m)
        {
            var n = S(b); n.Mass(); var d = n.com - (D3)at; double l = d.Len; if (radius > 0 && l > radius) return; double k = radius > 0 ? 1 - l / radius : 1; d.y += up; n.Force(d.Unit * (force * k), Kind(m));
        }
        static int Kind(ForceMode m) => m switch { ForceMode.Force => 0, ForceMode.Impulse => 1, ForceMode.VelocityChange => 2, _ => 3 };
        public static void SweepTest_Injected(Rigidbody b, ref Vector3 dir, float max, QT t, ref bool has, ref RaycastHit ret)
        {
            var n = S(b); has = false; ret = default; float best = float.MaxValue; foreach (var s in n.shapes.ToArray()) if (!s.trigger && s.tri == null && Phys.Query(s.hull, default, dir, Math.Min(max, best), new() { mask = -1, trig = (int)t }, false, out var h, n) && h.distance < best) { best = h.distance; ret = h; has = true; }
        }
    }
}
