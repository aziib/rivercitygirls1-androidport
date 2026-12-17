using System; using System.Collections.Generic; using UnityEngine; using UnityEngine.AI; using Object = UnityEngine.Object;
namespace Rcg
{
    public sealed class NNavData : NAsset
    {
        public List<byte[]> tiles = new(); public Bounds src; public Vector3 pos; public Quaternion rot = new(0, 0, 0, 1); public int agent;
        public override void Parse(Rd r)
        {
            for (int i = r.Count(); i > 0; i--) { tiles.Add(r.Bytes()); r.Align(); r.o += 16; }
            r.o = r.end - 56; src = new Bounds(r.V3(), default); src.extents = r.V3(); rot = new(r.F(), r.F(), r.F(), r.F()); pos = r.V3(); agent = r.I32();
        }
    }
    public sealed class NOffLink : NComponent
    {
        public int area; public Object start, end; public float cost = -1; public bool both = true, active = true, auto; public Nav.Link link;
        public override void Parse(Rd r) { r.o = 12; enabled = r.Bool(); r.Align(); r.I32(); area = r.I32(); start = r.Obj(); end = r.Obj(); cost = r.F(); both = r.Bool(); active = r.Bool(); auto = r.Bool(); }
        public override Native Copy() { var n = (NOffLink)base.Copy(); n.link = null; return n; }
        public override void Remap(Cloner c) { start = c.Map(start); end = c.Map(end); }
        public override void Switched(bool on) { if (link != null) { Nav.Drop(link); link = null; } if (on) Refresh(); }
        public override void Removed() => Switched(false);
        public void Refresh() { if (link != null) Nav.Drop(link); link = null; if (!active || !Table.Alive(start) || !Table.Alive(end)) return; Vector3 P(Object o) { var m = Table.Get<NTransform>(o).World; return new(m.m03, m.m13, m.m23); } link = Nav.AddLink(P(start), P(end), both, area, cost, 0); }
    }

    /// <summary>Ways across the level: walkable polygons, jumps and ladders.</summary>
    public static class Nav
    {
        public sealed class Poly { public Vector3[] v; public int area; public List<Gate> gates = new(); public int owner; public Vector3 min, max; public float g; public Poly from; public Gate by; public int run; public bool shut; }
        /// <summary>A way out of a polygon: through part of an edge, or along a link.</summary>
        public sealed class Gate { public Poly to; public Vector3 a, b; public Link link; public bool back; }
        public sealed class Link { public Vector3 a, b; public bool both; public int area, id; public float cost; public Poly pa, pb; public Object owner; }
        public static readonly List<Poly> Polys = new(); public static readonly List<Link> Links = new(); public static readonly float[] Cost = new float[32]; public static readonly string[] Areas = new string[32]; static int next = 1, run; public static readonly Dictionary<int, Object> Owners = new();
        static Nav() { Array.Fill(Cost, 1); Areas[0] = "Walkable"; Areas[1] = "Not Walkable"; Areas[2] = "Jump"; Cost[2] = 2; }
        public static void ReadSettings(Rd r) { int n = r.I32(); for (int i = 0; i < Math.Min(n, 32); i++) { Areas[i] = r.Str(); Cost[i] = r.F(); } }

        public static int Add(NNavData d, Vector3 p, Quaternion q)
        {
            int id = next++; Owners[id] = null; var m = Geo.TRS(p, q, new(1, 1, 1)); var loose = new List<(Poly p, Vector3 a, Vector3 b, int tile)>(); int tile = 0;
            foreach (var t in d.tiles)
            {
                tile++; if (t.Length < 72 || BitConverter.ToInt32(t, 0) != 0x444E4156) continue; int np = BitConverter.ToInt32(t, 20), nv = BitConverter.ToInt32(t, 24); if (np == 0) continue;
                var v = new Vector3[nv]; for (int i = 0; i < nv; i++) v[i] = Geo.Point(m, new(BitConverter.ToSingle(t, 72 + i * 12), BitConverter.ToSingle(t, 76 + i * 12), BitConverter.ToSingle(t, 80 + i * 12))); int o = 72 + nv * 12; var ps = new Poly[np];
                for (int i = 0; i < np; i++) { int b = o + i * 32, n = t[b + 28]; var y = ps[i] = new Poly { owner = id, v = new Vector3[n], area = t[b + 29] & 31 }; y.min = new(1e9f, 1e9f, 1e9f); y.max = -y.min; for (int k = 0; k < n; k++) { var x = y.v[k] = v[BitConverter.ToUInt16(t, b + k * 2)]; y.min = Vector3.Min(y.min, x); y.max = Vector3.Max(y.max, x); } Polys.Add(y); }
                for (int i = 0; i < np; i++) { int b = o + i * 32; var y = ps[i]; for (int k = 0; k < y.v.Length; k++) { int e = BitConverter.ToUInt16(t, b + 12 + k * 2); var a = y.v[k]; var c = y.v[(k + 1) % y.v.Length]; if ((e & 0x8000) != 0) loose.Add((y, a, c, tile)); else if (e > 0 && e <= np) y.gates.Add(new Gate { to = ps[e - 1], a = a, b = c }); } }
            }
            // edges on tile borders join where they lie along each other
            for (int i = 0; i < loose.Count; i++) for (int j = 0; j < loose.Count; j++)
                {
                    var (x, a, b, ti) = loose[i]; var (y, c, e, tj) = loose[j]; if (ti == tj) continue; float dx = b.x - a.x, dz = b.z - a.z, l2 = dx * dx + dz * dz; if (l2 < 1e-8f) continue; float l = MathF.Sqrt(l2);
                    float off(Vector3 w) => Math.Abs((w.x - a.x) * dz - (w.z - a.z) * dx) / l; if (off(c) > .02f || off(e) > .02f) continue; float T(Vector3 w) => ((w.x - a.x) * dx + (w.z - a.z) * dz) / l2; float s = T(c), u = T(e); if (s <= u) continue; float t0 = Math.Max(0, u), t1 = Math.Min(1, s); if (t1 - t0 < 1e-4f) continue;
                    var g0 = Vector3.LerpUnclamped(a, b, t0); var g1 = Vector3.LerpUnclamped(a, b, t1); float H(float t) => e.y + (c.y - e.y) * (t - u) / (s - u); if (Math.Abs(g0.y - H(t0)) > .5f && Math.Abs(g1.y - H(t1)) > .5f) continue; x.gates.Add(new Gate { to = y, a = g0, b = g1 });
                }
            foreach (var k in Links) Attach(k); return id;
        }
        public static void Remove(int id) { Owners.Remove(id); foreach (var l in Links) Detach(l); Polys.RemoveAll(p => p.owner == id); foreach (var l in Links) Attach(l); }
        public static Link AddLink(Vector3 a, Vector3 b, bool both, int area, float cost, float width) { var l = new Link { a = a, b = b, both = both, area = area, cost = cost, id = next++ }; Links.Add(l); Attach(l); return l; }
        public static void Drop(Link l) { Detach(l); Links.Remove(l); }
        static void Detach(Link l) { l.pa?.gates.RemoveAll(g => g.link == l); l.pb?.gates.RemoveAll(g => g.link == l); l.pa = l.pb = null; }
        static void Attach(Link l)
        {
            if (l.pa != null) return; l.pa = Nearest(l.a, 1, -1, out _); l.pb = Nearest(l.b, 1, -1, out _); if (l.pa == null || l.pb == null) { l.pa = l.pb = null; return; }
            l.pa.gates.Add(new Gate { to = l.pb, a = l.a, b = l.b, link = l }); if (l.both) l.pb.gates.Add(new Gate { to = l.pa, a = l.b, b = l.a, link = l, back = true });
        }

        static float Cross(Vector3 a, Vector3 b, Vector3 c) => (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
        static bool Inside(Poly p, Vector3 q, float tol = 1e-4f) { int s = 0; for (int i = 0; i < p.v.Length; i++) { float c = Cross(p.v[i], p.v[(i + 1) % p.v.Length], q); if (Math.Abs(c) <= tol) continue; int k = c > 0 ? 1 : -1; if (s == 0) s = k; else if (s != k) return false; } return true; }
        static float Height(Poly p, Vector3 q)
        {
            var a = p.v[0]; float best = float.MaxValue, y = a.y; for (int i = 2; i < p.v.Length; i++)
            {
                var b = p.v[i - 1]; var c = p.v[i]; float d = Cross(a, b, c); if (Math.Abs(d) < 1e-9f) continue; float u = Cross(q, b, c) / d, v = Cross(q, c, a) / d, w = 1 - u - v, bad = Math.Max(0, -Math.Min(u, Math.Min(v, w))); if (bad < best) { best = bad; y = a.y * u + b.y * v + c.y * w; if (bad <= 1e-5f) break; }
            }
            return Math.Clamp(y, p.min.y, p.max.y);
        }
        static Vector3 Closest(Poly p, Vector3 q)
        {
            if (Inside(p, q)) return new(q.x, Height(p, q), q.z); float best = float.MaxValue; Vector3 r = p.v[0];
            for (int i = 0; i < p.v.Length; i++) { var a = p.v[i]; var b = p.v[(i + 1) % p.v.Length]; float dx = b.x - a.x, dz = b.z - a.z, l = dx * dx + dz * dz, t = l < 1e-12f ? 0 : Math.Clamp(((q.x - a.x) * dx + (q.z - a.z) * dz) / l, 0, 1); var c = Vector3.LerpUnclamped(a, b, t); float d = (c.x - q.x) * (c.x - q.x) + (c.z - q.z) * (c.z - q.z); if (d < best) { best = d; r = c; } } return r;
        }
        public static Poly Nearest(Vector3 q, float max, int mask, out Vector3 at)
        {
            Poly best = null; at = q; float bd = max * max; foreach (var p in Polys)
            {
                if ((mask & 1 << p.area) == 0 || q.x < p.min.x - max || q.x > p.max.x + max || q.y < p.min.y - max || q.y > p.max.y + max || q.z < p.min.z - max || q.z > p.max.z + max) continue; var c = Closest(p, q); float d = (c - q).sqrMagnitude; if (d <= bd) { bd = d; best = p; at = c; }
            }
            return best;
        }

        public sealed class Path { public Vector3[] pts = Array.Empty<Vector3>(); public NavMeshPathStatus status = NavMeshPathStatus.PathInvalid; }
        public static bool Find(Vector3 from, Vector3 to, int mask, Path res, float[] costs = null)
        {
            res.pts = Array.Empty<Vector3>(); res.status = NavMeshPathStatus.PathInvalid; costs ??= Cost; var s = Nearest(from, 2, mask, out var sp); if (s == null) return false; var e = Nearest(to, 2, mask, out var ep); if (e == null) return false;
            run++; s.run = run; s.g = 0; s.from = null; s.by = null; s.shut = false; var open = new PriorityQueue<Poly, float>(); var at = new Dictionary<Poly, Vector3> { [s] = sp }; open.Enqueue(s, (ep - sp).magnitude); Poly near = s; float nd = (ep - sp).sqrMagnitude; bool done = false;
            while (open.TryDequeue(out var p, out _))
            {
                if (p.shut && p.run == run) continue; p.shut = true; var pos = at[p]; float h = (Closest(p, ep) - ep).sqrMagnitude; if (h < nd) { nd = h; near = p; } if (p == e) { done = true; break; }
                foreach (var g in p.gates)
                {
                    var q = g.to; if ((mask & 1 << q.area) == 0 || g.link != null && (mask & 1 << g.link.area) == 0) continue; Vector3 w; float c;
                    if (g.link != null) { w = g.b; float lc = g.link.cost >= 0 ? g.link.cost : costs[g.link.area]; c = (g.a - pos).magnitude * costs[p.area] + (g.b - g.a).magnitude * lc; }
                    else { var ab = g.b - g.a; float l = ab.sqrMagnitude, t = l < 1e-9f ? 0 : Toward(pos, ep, g.a, g.b, l); w = g.a + ab * t; c = (w - pos).magnitude * costs[p.area]; }
                    float n = p.g + c; if (q.run == run && (q.shut || q.g <= n)) continue; q.run = run; q.shut = false; q.g = n; q.from = p; q.by = g; at[q] = w; open.Enqueue(q, n + (ep - w).magnitude);
                }
            }
            if (!done) { e = near; ep = Closest(e, ep); } var gates = new List<Gate>(); for (var p = e; p.from != null; p = p.from) gates.Add(p.by); gates.Reverse();
            var pts = new List<Vector3> { sp }; int i0 = 0; var cur = sp; for (int i = 0; i <= gates.Count; i++) { if (i < gates.Count && gates[i].link == null) continue; var goal = i < gates.Count ? gates[i].a : ep; int first = pts.Count - 1; Pull(cur, goal, gates, i0, i, pts); for (int k = first; k + 2 < pts.Count;) { int far = -1; for (int z = pts.Count - 1; z > k + 1; z--) if (!Ray(pts[k], pts[z], mask, out var rh) && (rh.m_Position - pts[z]).sqrMagnitude < .0025f) { far = z; break; } if (far > 0) pts.RemoveRange(k + 1, far - k - 1); k++; } if (i < gates.Count) { Put(pts, gates[i].b, true); cur = gates[i].b; i0 = i + 1; } }
            if (pts.Count == 1) pts.Add(ep); res.pts = pts.ToArray(); res.status = done ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial; return true;
        }
        /// <summary>Where the straight line to the goal passes through a gate, or the nearest end of it.</summary>
        static float Toward(Vector3 p, Vector3 e, Vector3 a, Vector3 b, float l)
        {
            float dx = e.x - p.x, dz = e.z - p.z, ex = b.x - a.x, ez = b.z - a.z, den = dx * ez - dz * ex; if (Math.Abs(den) > 1e-6f) { float t = ((a.x - p.x) * ez - (a.z - p.z) * ex) / den, u = ((a.x - p.x) * dz - (a.z - p.z) * dx) / den; if (t >= 0) return Math.Clamp(u, 0, 1); } return Math.Clamp(Vector3.Dot(p - a, b - a) / l, 0, 1);
        }
        static void Put(List<Vector3> l, Vector3 p, bool always = false) { if (always || (l[^1] - p).sqrMagnitude > 1e-6f) l.Add(p); }
        /// <summary>Pulls the route tight through the gates, leaving only the corners.</summary>
        static void Pull(Vector3 s, Vector3 e, List<Gate> g, int i0, int i1, List<Vector3> pts)
        {
            var L = new List<Vector3>(); var R = new List<Vector3>(); var from = s; for (int i = i0; i < i1; i++) { var a = g[i].a; var b = g[i].b; var c = Cross(a, b, Mid(g[i].to)) > 0; L.Add(c ? a : b); R.Add(c ? b : a); } L.Add(e); R.Add(e);
            // orientation: L is the side where Cross(apex, L, R) keeps one sign
            var apex = s; var l = L[0]; var r = R[0]; int li = 0, ri = 0; float sg = 0; for (int i = 0; i < L.Count - 1 && sg == 0; i++) { float c = Cross(s, L[i], R[i]); if (Math.Abs(c) > 1e-6f) sg = Math.Sign(c); } if (sg == 0) sg = 1; int guard = 0;
            for (int i = 1; i < L.Count && guard++ < 5000; i++)
            {
                var nl = L[i]; var nr = R[i];
                if (sg * Cross(apex, r, nr) <= 0) { if (Same(apex, r) || sg * Cross(apex, l, nr) > 0) { r = nr; ri = i; } else { Put(pts, l); apex = l; i = li; l = r = apex; ri = li; continue; } }
                if (sg * Cross(apex, l, nl) >= 0) { if (Same(apex, l) || sg * Cross(apex, r, nl) < 0) { l = nl; li = i; } else { Put(pts, r); apex = r; i = ri; l = r = apex; li = ri; continue; } }
            }
            Put(pts, e);
        }
        static bool Same(Vector3 a, Vector3 b) => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z) < 1e-8f;
        static Vector3 Mid(Poly p) { Vector3 m = default; foreach (var v in p.v) m += v; return m / p.v.Length; }

        /// <summary>Walks straight from one place to another. True: something is in the way.</summary>
        public static bool Ray(Vector3 from, Vector3 to, int mask, out NavMeshHit hit)
        {
            hit = default; var p = Nearest(from, 2, mask, out var s); if (p == null) { hit.m_Position = from; hit.m_Distance = float.PositiveInfinity; return true; } var d = to - s; d.y = 0; float at = 0; Poly last = null; hit.m_Mask = 1 << p.area;
            for (int step = 0; step < 400; step++)
            {
                if (Inside(p, to)) { hit.m_Position = new(to.x, Height(p, to), to.z); hit.m_Distance = float.PositiveInfinity; return false; } float best = float.MaxValue; int edge = -1;
                for (int i = 0; i < p.v.Length; i++)
                {
                    var a = p.v[i]; var b = p.v[(i + 1) % p.v.Length]; float ex = b.x - a.x, ez = b.z - a.z, den = d.x * ez - d.z * ex; if (Math.Abs(den) < 1e-9f) continue; float t = ((a.x - s.x) * ez - (a.z - s.z) * ex) / den, u = ((a.x - s.x) * d.z - (a.z - s.z) * d.x) / den; if (u < -1e-3f || u > 1 + 1e-3f || t < at - 1e-4f) continue;
                    var mid = Mid(p); float side = Cross(a, b, mid), go = ex * d.z - ez * d.x; if (Math.Sign(side) == Math.Sign(go)) continue; if (t < best) { best = t; edge = i; }
                }
                if (edge < 0 || best > 1) { var w = best > 1 && edge >= 0 ? to : s + d * at; hit.m_Position = new(w.x, Height(p, w), w.z); hit.m_Distance = float.PositiveInfinity; return false; } var q = s + d * Math.Max(best, at); Gate found = null;
                foreach (var g in p.gates) { if (g.link != null || g.to == last || (mask & 1 << g.to.area) == 0) continue; var ab = g.b - g.a; float l = ab.x * ab.x + ab.z * ab.z; if (l < 1e-12f) continue; float u = ((q.x - g.a.x) * ab.x + (q.z - g.a.z) * ab.z) / l; if (u < -1e-3f || u > 1 + 1e-3f) continue; var c = g.a + ab * u; if ((c.x - q.x) * (c.x - q.x) + (c.z - q.z) * (c.z - q.z) < 1e-5f) { found = g; break; } }
                if (found == null) { var a = p.v[edge]; var b = p.v[(edge + 1) % p.v.Length]; var n = new Vector3(b.z - a.z, 0, a.x - b.x).normalized; if (Vector3.Dot(n, d) > 0) n = -n; hit.m_Position = new(q.x, Height(p, q), q.z); hit.m_Normal = n; hit.m_Distance = (hit.m_Position - s).magnitude; hit.m_Hit = 1; return true; } last = p; p = found.to; at = Math.Max(best, at);
            }
            return true;
        }
        public static bool Edge(Vector3 from, int mask, out NavMeshHit hit)
        {
            hit = default; var p = Nearest(from, 2, mask, out var s); if (p == null) return false; float best = float.MaxValue; foreach (var q in Polys) { if ((s - Vector3.Max(q.min, Vector3.Min(q.max, s))).sqrMagnitude > best) continue; for (int i = 0; i < q.v.Length; i++) { var a = q.v[i]; var b = q.v[(i + 1) % q.v.Length]; bool open = false; foreach (var g in q.gates) if (g.link == null && Math.Abs(Cross(a, b, g.a)) < 1e-3f && Math.Abs(Cross(a, b, g.b)) < 1e-3f) open = true; if (open) continue; var ab = b - a; float t = Math.Clamp(Vector3.Dot(s - a, ab) / Math.Max(1e-9f, ab.sqrMagnitude), 0, 1); var c = a + ab * t; float d = (c - s).sqrMagnitude; if (d < best) { best = d; hit.m_Position = c; hit.m_Normal = (s - c).normalized; } } }
            hit.m_Distance = MathF.Sqrt(best); hit.m_Hit = 1; hit.m_Mask = 1 << p.area; return best < float.MaxValue;
        }
    }

    [For("UnityEngine.AI.NavMesh")]
    public static class NavMeshCalls
    {
        public static int GetAreaFromName(string n) => Math.Max(-1, Array.IndexOf(Nav.Areas, n)); public static int GetNavMeshLayerFromName(string n) => GetAreaFromName(n);
        public static void SetAreaCost(int i, float c) => Nav.Cost[i] = c; public static float GetAreaCost(int i) => Nav.Cost[i]; public static void SetLayerCost(int i, float c) => Nav.Cost[i] = c; public static float GetLayerCost(int i) => Nav.Cost[i];
        public static bool IsValidNavMeshDataHandle(int h) => Nav.Owners.ContainsKey(h); public static bool IsValidLinkHandle(int h) => Nav.Links.Exists(l => l.id == h);
        public static Object InternalGetOwner(int id) => Nav.Owners.TryGetValue(id, out var o) ? o : null; public static bool InternalSetOwner(int id, int owner) { if (!Nav.Owners.ContainsKey(id)) return false; Nav.Owners[id] = Table.At(owner)?.obj; return true; }
        public static Object InternalGetLinkOwner(int id) => Nav.Links.Find(l => l.id == id)?.owner; public static bool InternalSetLinkOwner(int id, int owner) { var l = Nav.Links.Find(x => x.id == id); if (l == null) return false; l.owner = Table.At(owner)?.obj; return true; }
        public static int AddNavMeshDataInternal(NavMeshData d) { var n = Table.Get<NNavData>(d); return n == null ? 0 : Nav.Add(n, n.pos, n.rot); }
        public static int AddNavMeshDataTransformedInternal_Injected(NavMeshData d, ref Vector3 p, ref Quaternion q) { var n = Table.Get<NNavData>(d); return n == null ? 0 : Nav.Add(n, p, q); }
        public static void RemoveNavMeshDataInternal(int h) => Nav.Remove(h); public static void RemoveLinkInternal(int h) { if (Nav.Links.Find(l => l.id == h) is { } l) Nav.Drop(l); }
        public static int AddLinkInternal_Injected(ref NavMeshLinkData l, ref Vector3 p, ref Quaternion q) { var m = Geo.TRS(p, q, new(1, 1, 1)); return Nav.AddLink(Geo.Point(m, l.startPosition), Geo.Point(m, l.endPosition), l.bidirectional, l.area, l.costModifier, l.width).id; }
        public static bool Raycast_Injected(ref Vector3 a, ref Vector3 b, ref NavMeshHit hit, int mask) => Nav.Ray(a, b, mask, out hit);
        public static bool SamplePosition_Injected(ref Vector3 a, ref NavMeshHit hit, float max, int mask) { hit = default; var p = Nav.Nearest(a, max, mask, out var at); if (p == null) { hit.m_Position = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity); hit.m_Distance = float.PositiveInfinity; return false; } hit.m_Position = at; hit.m_Distance = (at - a).magnitude; hit.m_Mask = 1 << p.area; hit.m_Hit = 1; return true; }
        public static bool FindClosestEdge_Injected(ref Vector3 a, ref NavMeshHit hit, int mask) => Nav.Edge(a, mask, out hit);
        public static bool CalculatePathInternal_Injected(ref Vector3 a, ref Vector3 b, int mask, NavMeshPath path) => Nav.Find(a, b, mask, NavMeshPathCalls.P(path));
        public static int GetSettingsCount() => 1; public static string GetSettingsNameFromID(int id) => "Humanoid"; public static void RemoveAllNavMeshData() { foreach (int k in new List<int>(Nav.Owners.Keys)) Nav.Remove(k); }
    }
    [For("UnityEngine.AI.NavMeshPath")]
    public static class NavMeshPathCalls
    {
        static readonly Dictionary<IntPtr, Nav.Path> all = new(); static int next = 1; internal static Nav.Path P(NavMeshPath p) => all[p.m_Ptr];
        public static IntPtr InitializeNavMeshPath() { lock (all) { var h = (IntPtr)next++; all[h] = new(); return h; } }
        public static void DestroyNavMeshPath(IntPtr p) { lock (all) all.Remove(p); }
        public static int GetCornersNonAlloc(NavMeshPath p, Vector3[] r) { var c = P(p).pts; int n = Math.Min(c.Length, r.Length); Array.Copy(c, r, n); return n; }
        public static Vector3[] CalculateCornersInternal(NavMeshPath p) => (Vector3[])P(p).pts.Clone();
        public static void ClearCornersInternal(NavMeshPath p) { var x = P(p); x.pts = Array.Empty<Vector3>(); x.status = NavMeshPathStatus.PathInvalid; }
        public static NavMeshPathStatus get_status(NavMeshPath p) => P(p).status;
    }
    [For("UnityEngine.AI.OffMeshLink")]
    public static class OffMeshLinkCalls
    {
        static NOffLink N(OffMeshLink l) => Table.Get<NOffLink>(l) ?? throw new NullReferenceException();
        public static Transform get_startTransform(OffMeshLink l) => Table.Alive(N(l).start) ? (Transform)N(l).start : null; public static void set_startTransform(OffMeshLink l, Transform t) { N(l).start = t; N(l).Refresh(); }
        public static Transform get_endTransform(OffMeshLink l) => Table.Alive(N(l).end) ? (Transform)N(l).end : null; public static void set_endTransform(OffMeshLink l, Transform t) { N(l).end = t; N(l).Refresh(); }
        public static int get_area(OffMeshLink l) => N(l).area; public static void set_area(OffMeshLink l, int v) { N(l).area = v; N(l).Refresh(); } public static bool get_activated(OffMeshLink l) => N(l).active; public static void set_activated(OffMeshLink l, bool v) { N(l).active = v; N(l).Refresh(); }
        public static bool get_occupied(OffMeshLink l) => false; public static float get_costOverride(OffMeshLink l) => N(l).cost; public static void set_costOverride(OffMeshLink l, float v) { N(l).cost = v; N(l).Refresh(); } public static bool get_biDirectional(OffMeshLink l) => N(l).both; public static void set_biDirectional(OffMeshLink l, bool v) { N(l).both = v; N(l).Refresh(); }
        public static void UpdatePositions(OffMeshLink l) => N(l).Refresh(); public static bool get_autoUpdatePositions(OffMeshLink l) => N(l).auto; public static void set_autoUpdatePositions(OffMeshLink l, bool v) => N(l).auto = v;
    }
    [For("UnityEngine.AI.NavMeshData")]
    public static class NavMeshDataCalls
    {
        static NNavData N(NavMeshData d) => Table.Get<NNavData>(d) ?? throw new NullReferenceException();
        public static void Internal_Create(NavMeshData m, int agent) => Table.Add(m, new NNavData { agent = agent }); public static void get_sourceBounds_Injected(NavMeshData d, ref Bounds r) => r = N(d).src;
        public static void get_position_Injected(NavMeshData d, ref Vector3 r) => r = N(d).pos; public static void set_position_Injected(NavMeshData d, ref Vector3 v) => N(d).pos = v; public static void get_rotation_Injected(NavMeshData d, ref Quaternion r) => r = N(d).rot; public static void set_rotation_Injected(NavMeshData d, ref Quaternion v) => N(d).rot = v;
    }
}
