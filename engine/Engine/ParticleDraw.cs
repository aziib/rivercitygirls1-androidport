using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    public sealed class NParticleRend : NRend
    {
        public int mode, sort, align; public float minSize, maxSize = .5f, velScale, lenScale = 2, fudge; public Vector3 pivot, flip; public bool ownStreams; public byte[] streams = { 0, 1, 3, 4 }; public Object[] meshes = new Object[4]; public SpriteMaskInteraction mask; NParticles sys; static readonly HashSet<int> odd = new();
        protected override void More(Rd r)
        {
            mode = r.I16(); sort = r.I16(); minSize = r.F(); maxSize = r.F(); r.F(); velScale = r.F(); lenScale = r.F(); fudge = r.F(); r.F(); r.F(); align = r.I32(); pivot = r.V3(); flip = r.V3(); ownStreams = r.Bool(); r.o += 5; r.Align(); var st = r.Bytes(); if (ownStreams) streams = st; for (int i = 0; i < 4; i++) meshes[i] = r.Obj(); r.o += 16; mask = (SpriteMaskInteraction)r.I32(); if (r.o != r.end) Log.Error("particles", new Exception($"renderer off by {r.end - r.o}"));
        }
        public override Native Copy() { var n = (NParticleRend)base.Copy(); n.sys = null; n.order = new int[8]; n.keys = new float[8]; return n; }
        public NParticles S { get { if (sys == null || sys.destroyed) { sys = null; foreach (var c in go.comps) if (c is NParticles q) { sys = q; break; } } return sys; } }
        public override bool Ready => mode != 5 && mats.Length > 0 && Table.Alive(mats[0]) && S is { n: > 0 };
        public override Bounds World
        {
            get
            {
                var q = S; Vector3 a = new(1e9f, 1e9f, 1e9f), b = -a; float big = 0; for (int i = 0; i < q.n; i++) { a = Vector3.Min(a, q.p[i].pos); b = Vector3.Max(b, q.p[i].pos); var z = q.p[i].size; big = Math.Max(big, Math.Max(Math.Abs(z.x), Math.Max(Math.Abs(z.y), Math.Abs(z.z)))); }
                if (q.s.sizeOn) big *= Math.Max(1, Math.Max(q.s.lx.Biggest, q.s.sizeSep ? q.s.ly.Biggest : 0)); if (q.s.uvOn && q.s.uvMode == 1) big *= 3; if (mode == 1) big *= 1 + Math.Abs(lenScale) + Math.Abs(velScale) * 20; if (mode == 4 && Table.Alive(meshes[0])) { var mb = Table.Get<NMesh>(meshes[0]).Load().bounds; big *= Math.Max(.5f, mb.center.magnitude + mb.extents.magnitude); }
                var e = new Vector3(big, big, big); a -= e; b += e; var c = (a + b) / 2; var h = (b - a) / 2; if (q.s.space != 0) return new Bounds(c, h * 2); var m = q.Sys;
                return new Bounds(Geo.Point(m, c), 2 * new Vector3(Math.Abs(m.m00) * h.x + Math.Abs(m.m01) * h.y + Math.Abs(m.m02) * h.z, Math.Abs(m.m10) * h.x + Math.Abs(m.m11) * h.y + Math.Abs(m.m12) * h.z, Math.Abs(m.m20) * h.x + Math.Abs(m.m21) * h.y + Math.Abs(m.m22) * h.z));
            }
        }
        int[] order = new int[8]; float[] keys = new float[8];
        public override void Emit(NCam cam)
        {
            var q = S; var s = q.s; bool local = s.space == 0; var m = q.Sys; var rot = q.go.tr.Rotation; var sc = local ? q.Scale : new Vector3(1, 1, 1); var view = cam.go.tr.Rotation; Vector3 right = view * new Vector3(1, 0, 0), up = view * new Vector3(0, 1, 0), fwd = view * new Vector3(0, 0, 1), eye = cam.Pos; NTex main = null; Draw.ObjectMatrix(Matrix4x4.identity, true); int f = Draw.NI, n = q.n;
            if (order.Length < n) { order = new int[q.p.Length]; keys = new float[q.p.Length]; } for (int i = 0; i < n; i++) { order[i] = i; keys[i] = sort switch { 1 => -Vector3.Dot(local ? Geo.Point(m, q.p[i].pos) : q.p[i].pos, fwd), 2 => q.p[i].total - q.p[i].life, 3 => q.p[i].life - q.p[i].total, _ => 0 }; } if (sort is 1 or 2 or 3) Array.Sort(keys, order, 0, n);
            for (int oi = 0; oi < n; oi++)
            {
                ref var a = ref q.p[order[oi]]; float t = 1 - a.life / a.total; var pos = local ? Geo.Point(m, a.pos) : a.pos; var size = Vector3.Scale(q.Size(a, t), sc); var col = q.Tint(a, t); var cell = q.Cell(a, t, out var tx, out int frame); main ??= tx; var r = a.rot; int b = Draw.NV; bool fx = flip.x > 0 && NParticles.R(a.seed, 30) < flip.x, fy = flip.y > 0 && NParticles.R(a.seed, 31) < flip.y;
                if (mode == 4)
                {
                    if (!Table.Alive(meshes[0])) return; var pr = Quaternion.Euler(r * Mathf.Rad2Deg); var wr = align == 0 ? view * pr : align == 1 ? pr : rot * pr; if (pivot != default) pos += wr * Vector3.Scale(pivot, size); Table.Get<NMesh>(meshes[0]).Emit(0, Geo.TRS(pos, wr, new(fx ? -size.x : size.x, fy ? -size.y : size.y, size.z)), col);
                    for (int k = b; k < Draw.NV; k++) { ref var d = ref Draw.V[k]; Pack(ref d, q, a, t, new(cell.x + d.uv0.x * cell.z, cell.y + d.uv0.y * cell.w), new(d.uv1.x, d.uv1.y), pos, size, frame, k - b); } continue;
                }
                if (cam.ortho && mode == 0) { float big = Math.Max(Math.Abs(size.x), Math.Abs(size.y)), hi = maxSize * cam.size * 2, lo = minSize * cam.size * 2; if (big > hi && big > 0) size *= hi / big; else if (big < lo && big > 0) size *= lo / big; } Vector3 X, Y, nor = -fwd;
                if (mode == 1)
                {
                    var v = local ? rot * Vector3.Scale(a.move, sc) : a.move; var flat = v - fwd * Vector3.Dot(v, fwd); float speed = flat.magnitude; var d = speed > 1e-5f ? flat / speed : up; float len = size.y * lenScale + speed * velScale; X = d * len; Y = Vector3.Cross(fwd, d) * size.x; pos -= X * .5f - d * (size.y * .5f);
                }
                else
                {
                    // A particle drawn from a sprite is as wide as its size says, keeps the picture's proportions, and hangs from the sprite's own anchor point.
                    var anchor = new Vector2(.5f, .5f); if (s.uvOn && s.uvMode == 1 && tx != null && cell.z > 0 && NSprite.Of(s.sprites[frame]) is { } pic) { size.y *= cell.w * tx.h / (cell.z * tx.w); anchor = pic.pivot; }
                    Vector3 R = right, U = up; if (mode == 2) { R = new(1, 0, 0); U = new(0, 0, 1); nor = new(0, 1, 0); } else if (mode == 3) { U = new(0, 1, 0); R = Vector3.Cross(U, fwd).normalized; } else if (align == 1) { R = new(1, 0, 0); U = new(0, 1, 0); } else if (align == 2) { R = rot * new Vector3(1, 0, 0); U = rot * new Vector3(0, 1, 0); }
                    else if (align == 3) { var e = (pos - eye).normalized; R = Vector3.Cross(up, e).normalized; U = Vector3.Cross(e, R); } else if (align == 4 && a.move.sqrMagnitude > 0) { var e = (local ? rot * a.move : a.move).normalized; R = Vector3.Cross(new(0, 1, 0), e).normalized; if (R.sqrMagnitude < .5f) R = right; U = Vector3.Cross(e, R); }
                    if (s.rot3) { var e = Quaternion.Euler(r * Mathf.Rad2Deg); var N = Vector3.Cross(R, U); var x = e * new Vector3(size.x, 0, 0); var y = e * new Vector3(0, size.y, 0); X = R * x.x + U * x.y + N * x.z; Y = R * y.x + U * y.y + N * y.z; } else { float c = MathF.Cos(r.z), z = MathF.Sin(r.z); X = (R * c - U * z) * size.x; Y = (R * z + U * c) * size.y; }
                    if (anchor.x != .5f || anchor.y != .5f) pos += X * (.5f - anchor.x) + Y * (.5f - anchor.y);
                }
                if (pivot != default) pos += X * pivot.x + Y * pivot.y; Draw.Space(4, 6); float u0 = cell.x, u1 = cell.x + cell.z, v0 = cell.y, v1 = cell.y + cell.w; if (fx) (u0, u1) = (u1, u0); if (fy) (v0, v1) = (v1, v0); var c32 = NMesh.C(Props.V(col));
                for (int k = 0; k < 4; k++) { bool rt = (k & 1) != 0, tp = k > 1; ref var d = ref Draw.V[b + k]; d = new DV { pos = pos + X * (rt ? .5f : -.5f) + Y * (tp ? .5f : -.5f), col = c32, nor = nor, tan = new(right.x, right.y, right.z, -1) }; var uv = new Vector2(rt ? u1 : u0, tp ? v1 : v0); Pack(ref d, q, a, t, uv, uv, pos, size, frame, k); }
                Draw.NV += 4; var I = Draw.I; int o = Draw.NI; I[o] = b; I[o + 1] = b + 2; I[o + 2] = b + 1; I[o + 3] = b + 1; I[o + 4] = b + 2; I[o + 5] = b + 3; Draw.NI += 6;
            }
            Draw.Add(f, NMat.Of(mats[0]), mpb, main, -1, null, mask switch { SpriteMaskInteraction.VisibleInsideMask => 1, SpriteMaskInteraction.VisibleOutsideMask => 2, _ => 0 });
        }
        /// <summary>Puts the values the effect's shader asked for behind each other in the texture coordinates.</summary>
        void Pack(ref DV d, NParticles q, in Pt a, float t, Vector2 uv, Vector2 uv2, Vector3 pos, Vector3 size, int frame, int vert)
        {
            int o = 0; Span<float> f = stackalloc float[16]; f.Clear();
            foreach (int k in streams)
            {
                Vector4 v = default; int c = 0; switch (k)
                {
                    case 0: case 1: case 2: case 3: break; case 4: v = uv; c = 2; break; case 5: v = uv2; c = 2; break; case 6: case 7: c = 2; break; case 8: c = 1; break; case 9: v.x = frame; c = 1; break; case 10: v = pos; c = 3; break; case 11: v.x = vert; c = 1; break; case 12: case 13: case 14: v = size; c = k - 11; break; case 15: v.x = a.rot.z; c = 1; break; case 16: v = a.rot; c = 3; break;
                    case 17: c = 1; break; case 18: c = 3; break; case 19: v = a.move; c = 3; break; case 20: v.x = a.move.magnitude; c = 1; break; case 21: v.x = t; c = 1; break; case 22: v.x = 1 / a.total; c = 1; break; case >= 23 and <= 26: c = k - 22; for (int i = 0; i < c; i++) v[i] = NParticles.R(a.seed, 40 + (uint)i); break; case >= 27 and <= 30: c = k - 26; for (int i = 0; i < c; i++) v[i] = NParticles.R(a.seed ^ (uint)Player.Frame, 50 + (uint)i); break;
                    case >= 31 and <= 34: v = q.Custom(a, 0, t); c = k - 30; break; case >= 35 and <= 38: v = q.Custom(a, 1, t); c = k - 34; break; default: if (odd.Add(k)) Log.Info($"[particles] no value for stream {k}"); c = 1; break;
                }
                for (int i = 0; i < c && o < 12; i++) f[o++] = v[i];
            }
            d.uv0 = new(f[0], f[1], f[2], f[3]); d.uv1 = new(f[4], f[5], f[6], f[7]); d.uv2 = new(f[8], f[9], f[10], f[11]);
        }
    }
    [For("UnityEngine.ParticleSystemRenderer")]
    public static class ParticleRendCalls
    {
        static NParticleRend N(ParticleSystemRenderer r) => Table.Get<NParticleRend>(r) ?? throw new NullReferenceException();
        public static ParticleSystemRenderMode get_renderMode(ParticleSystemRenderer r) => (ParticleSystemRenderMode)N(r).mode; public static void set_renderMode(ParticleSystemRenderer r, ParticleSystemRenderMode v) => N(r).mode = (int)v; public static Mesh get_mesh(ParticleSystemRenderer r) => Table.Alive(N(r).meshes[0]) ? (Mesh)N(r).meshes[0] : null; public static void set_mesh(ParticleSystemRenderer r, Mesh v) => N(r).meshes[0] = v;
        public static float get_lengthScale(ParticleSystemRenderer r) => N(r).lenScale; public static void set_lengthScale(ParticleSystemRenderer r, float v) => N(r).lenScale = v; public static float get_velocityScale(ParticleSystemRenderer r) => N(r).velScale; public static void set_velocityScale(ParticleSystemRenderer r, float v) => N(r).velScale = v; public static float get_sortingFudge(ParticleSystemRenderer r) => N(r).fudge; public static void set_sortingFudge(ParticleSystemRenderer r, float v) => N(r).fudge = v;
        public static SpriteMaskInteraction get_maskInteraction(ParticleSystemRenderer r) => N(r).mask; public static void set_maskInteraction(ParticleSystemRenderer r, SpriteMaskInteraction v) => N(r).mask = v; public static Material get_trailMaterial(ParticleSystemRenderer r) => N(r).mats.Length > 1 && Table.Alive(N(r).mats[1]) ? (Material)N(r).mats[1] : null;
    }
}
