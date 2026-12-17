using System; using System.Collections.Generic; using System.Linq; using UnityEngine; using UnityEngine.Rendering; using Object = UnityEngine.Object;
namespace Rcg
{
    public static class Layers
    {
        public static List<(string name, int id)> All = new() { ("Default", 0) };
        static int lastId; static int lastValue; static object lastAll; static int lastCount = -1; public static int Value(int id) { if (id == lastId && lastCount == All.Count && ReferenceEquals(lastAll, All)) return lastValue; int at = -1, z = 0; for (int k = 0; k < All.Count; k++) { if (All[k].id == id) at = k; if (All[k].id == 0) z = k; } lastId = id; lastAll = All; lastCount = All.Count; return lastValue = at < 0 ? 0 : at - z; }
        public static int Id(string n) => All.Find(l => l.name == n).id;
        public static string Name(int id) => All.Find(l => l.id == id).name ?? "";
    }
    public abstract class NRend : NComponent
    {
        public override void Added() => All<NRend>.Add(this); public override void Removed() => All<NRend>.Remove(this);
        public Object[] mats = Array.Empty<Object>(); public HashSet<int> owned = new(); public Props mpb; public Props[] mpbs; public int layerId, order, priority; public bool forceOff; public uint layerMask = 1; public Bounds? custom; public bool visible; public ShadowCastingMode shadows; public bool receive;
        public override void Parse(Rd r)
        {
            r.o = 13; shadows = (ShadowCastingMode)r.U8(); receive = r.U8() != 0; r.o += 6; r.U8(); r.Align(); layerMask = (uint)r.I32(); priority = r.I32(); r.I16(); r.I16(); r.o += 32; mats = new Object[r.Count(12)]; for (int i = 0; i < mats.Length; i++) mats[i] = r.Obj(); r.I32(); r.o += 36; layerId = r.I32(); r.I16(); order = r.I16(); r.Align(); More(r);
        }
        protected virtual void More(Rd r) { }
        public override Native Copy() { var n = (NRend)base.Copy(); n.mats = (Object[])mats.Clone(); n.owned = new(); n.mpb = mpb?.Clone(); n.mpbs = null; n.custom = null; return n; }
        public Material Own(int i)
        {
            if (i >= mats.Length || !Table.Alive(mats[i])) return null; if (owned.Contains(i)) return (Material)mats[i]; var s = NMat.Of(mats[i]); var m = (Material)Life.Blank(typeof(Material)); var c = (NMat)s.Copy(); c.name = s.name.EndsWith(" (Instance)") ? s.name : s.name + " (Instance)"; Table.Add(m, c); mats[i] = m; owned.Add(i); return m;
        }
        public virtual Bounds Local => default;
        public virtual Bounds World
        {
            get
            {
                if (custom is { } cb) return cb; var l = Local; var m = go.tr.World; var c = Geo.Point(m, l.center); var e = l.extents; return new Bounds(c, 2 * new Vector3(Math.Abs(m.m00) * e.x + Math.Abs(m.m01) * e.y + Math.Abs(m.m02) * e.z, Math.Abs(m.m10) * e.x + Math.Abs(m.m11) * e.y + Math.Abs(m.m12) * e.z, Math.Abs(m.m20) * e.x + Math.Abs(m.m21) * e.y + Math.Abs(m.m22) * e.z));
            }
        }
        public virtual bool Ready => true;
        public abstract void Emit(NCam cam);
        protected Props Block(int i) => mpbs != null && i < mpbs.Length && mpbs[i] != null ? mpbs[i] : mpb;
        public int Queue => mats.Length > 0 && NMat.Of(mats[0]) is { } m ? m.Queue : 3000;
    }
    public class NMeshRend : NRend
    {
        NFilter filter; NMesh Mesh { get { if (filter == null || filter.destroyed) { filter = null; foreach (var c in go.comps) if (c is NFilter f) { filter = f; break; } } return filter != null && Table.Alive(filter.mesh) ? Table.Get<NMesh>(filter.mesh).Load() : null; } }
        public override Native Copy() { var n = (NMeshRend)base.Copy(); n.filter = null; return n; }
        public override Bounds Local => Mesh?.bounds ?? default;
        public override bool Ready => Mesh is { count: > 0 };
        public override void Emit(NCam cam) { var m = Mesh; Draw.ObjectMatrix(go.tr.World); for (int i = 0; i < m.subs.Count; i++) { if (mats.Length == 0) return; var t = NMat.Of(mats[Math.Min(i, mats.Length - 1)]); if (t == null) continue; int f = Draw.NI; m.Emit(i); Draw.Add(f, t, Block(i)); } }
    }
    public sealed class NSkin : NMeshRend { public override bool Ready => false; }
    public sealed class NSpriteRend : NRend
    {
        public Object sprite; public Color color = new(1, 1, 1, 1); public bool fx, fy; public SpriteDrawMode mode; public Vector2 size = new(1, 1); public float adaptive = .5f; public SpriteTileMode tile; public SpriteMaskInteraction mask; public SpriteSortPoint sort;
        protected override void More(Rd r) { sprite = r.Obj(); color = r.C(); fx = r.Bool(); fy = r.Bool(); r.Align(); mode = (SpriteDrawMode)r.I32(); size = r.V2(); adaptive = r.F(); tile = (SpriteTileMode)r.I32(); r.Bool(); r.Align(); mask = (SpriteMaskInteraction)r.I32(); sort = (SpriteSortPoint)r.I32(); }
        public override bool Ready => Table.Alive(sprite) && color.a > 0;
        public override Bounds Local { get { var s = NSprite.Of(sprite); if (s == null) return default; Bounds b; if (mode == SpriteDrawMode.Simple) b = s.bounds; else { var c = new Vector3((.5f - s.pivot.x) * size.x, (.5f - s.pivot.y) * size.y); b = new Bounds(c, new Vector3(size.x, size.y, .2f)); } var k = b.center; if (fx) k.x = -k.x; if (fy) k.y = -k.y; b.center = k; return b; } }
        public override void Emit(NCam cam)
        {
            var s = NSprite.Of(sprite); var t = s.Tex; if (t == null) return; Draw.ObjectMatrix(Matrix4x4.identity, true); var m = go.tr.World; if (fx) { m.m00 = -m.m00; m.m10 = -m.m10; m.m20 = -m.m20; } if (fy) { m.m01 = -m.m01; m.m11 = -m.m11; m.m21 = -m.m21; }
            int f = Draw.NI, b = Draw.NV; var c = NMesh.C(Props.V(color)); var nor = new Vector3(-m.m02, -m.m12, -m.m22);
            if (mode == SpriteDrawMode.Simple) { int n = s.v.Length; Draw.Space(n, s.idx.Length); var V = Draw.V; for (int i = 0; i < n; i++) { var p = s.v[i]; V[b + i] = new DV { pos = new(m.m00 * p.x + m.m01 * p.y + m.m03, m.m10 * p.x + m.m11 * p.y + m.m13, m.m20 * p.x + m.m21 * p.y + m.m23), col = c, uv0 = s.uv[i], nor = nor }; } Draw.NV += n; var I = Draw.I; for (int i = 0; i < s.idx.Length; i++) I[f + i] = b + s.idx[i]; Draw.NI += s.idx.Length; }
            else Grid(s, t, m, c);
            Draw.Add(f, NMat.Of(mats.Length > 0 ? mats[0] : null) ?? NMat.Of(SpriteCallsR.Default), mpb, t, -1, null, mask switch { SpriteMaskInteraction.VisibleInsideMask => 1, SpriteMaskInteraction.VisibleOutsideMask => 2, _ => 0 });
        }
        /// <summary>Nine-slice and tiled sprites.</summary>
        void Grid(NSprite s, NTex t, in Matrix4x4 m, Color32 c)
        {
            float sw = s.rect.width / s.ppu, sh = s.rect.height / s.ppu, x0 = -s.pivot.x * size.x, y0 = -s.pivot.y * size.y; Vector4 bd = s.border / s.ppu; float kx = bd.x + bd.z > size.x && size.x > 0 ? size.x / (bd.x + bd.z) : 1, ky = bd.y + bd.w > size.y && size.y > 0 ? size.y / (bd.y + bd.w) : 1;
            List<(float a, float b, float u, float v)> Axis(float o, float len, float lo, float hi, float full, float k) { var l = new List<(float, float, float, float)>(); float a = o, e = o + len - hi * k, mid = full - lo - hi; if (lo > 0) { l.Add((a, a + lo * k, 0, lo / full)); a += lo * k; } if (mode == SpriteDrawMode.Tiled && mid > 1e-4f) { for (int n = 0; a < e - 1e-5f && n < 2000; n++) { float q = Math.Min(mid, e - a); l.Add((a, a + q, lo / full, (lo + q) / full)); a += q; } } else if (e > a) l.Add((a, e, lo / full, 1 - hi / full)); if (hi > 0) l.Add((e, e + hi * k, 1 - hi / full, 1)); return l; }
            foreach (var y in Axis(y0, size.y, bd.y, bd.w, sh, ky)) foreach (var x in Axis(x0, size.x, bd.x, bd.z, sw, kx))
            {
                Draw.Space(4, 6); int b = Draw.NV; for (int i = 0; i < 4; i++) { bool r = (i & 1) != 0, u = i > 1; Draw.V[Draw.NV++] = new DV { pos = Geo.Point(m, new(r ? x.b : x.a, u ? y.b : y.a)), col = c, uv0 = new((s.rect.x + (r ? x.v : x.u) * s.rect.width) / t.w, (s.rect.y + (u ? y.v : y.u) * s.rect.height) / t.h, 0, 0) }; }
                foreach (int i in new[] { 0, 2, 1, 1, 2, 3 }) Draw.I[Draw.NI++] = b + i;
            }
        }
    }
    public sealed class NMask : NRend
    {
        public Object sprite; public float cutoff = .2f; public bool custom2; public int fl, fo, bl, bo;
        protected override void More(Rd r) { sprite = r.Obj(); cutoff = r.F(); fl = r.I32(); bl = r.I32(); r.I16(); r.I16(); fo = r.I16(); bo = r.I16(); custom2 = r.Bool(); }
        public override bool Ready => Table.Alive(sprite); public override Bounds Local => NSprite.Of(sprite)?.bounds ?? default;
        static Object mat; public override void Emit(NCam cam)
        {
            var s = NSprite.Of(sprite); if (!Table.Alive(mat)) mat = NMat.Builtin("Sprites-Mask", "Sprites/Mask"); Draw.ObjectMatrix(Matrix4x4.identity, true); int f = Draw.NI, b = Draw.NV; var m = go.tr.World; Draw.Space(s.v.Length, s.idx.Length); for (int i = 0; i < s.v.Length; i++) Draw.V[Draw.NV++] = new DV { pos = Geo.Point(m, s.v[i]), col = new(255, 255, 255, 255), uv0 = s.uv[i] }; foreach (int i in s.idx) Draw.I[Draw.NI++] = b + i; var k = NMat.Of(mat); k.p.Set(Ids.Of("_Cutoff"), Vector4.one * cutoff); Draw.Add(f, k, null, s.Tex, -1, null, 3);
        }
    }
    public sealed class NTrail : NRend { public override bool Ready => false; public override void Emit(NCam cam) { } }
    public class NLine : NRend
    {
        public List<Vector3> pts = new(); public CurveCalls.Curve width; public float mult = 1; public GradientCalls.G grad = new(); public bool world = true, loop; public int caps, corners; public LineTextureMode tex; public LineAlignment align;
        public override Native Copy() { var n = (NLine)base.Copy(); n.pts = new(pts); return n; }
        protected override void More(Rd r) { try { for (int i = r.Count(12); i > 0; i--) pts.Add(r.V3()); mult = r.F(); width = Serial.Curve(ref r); grad = Serial.Grad(ref r); corners = r.I32(); caps = r.I32(); align = (LineAlignment)r.I32(); tex = (LineTextureMode)r.I32(); r.F(); r.Bool(); r.Align(); world = r.Bool(); loop = r.Bool(); } catch (Exception e) { Log.Error("line " + go?.name, e); } }
        public override bool Ready => pts.Count > 1; float W(float t) => mult * (width == null || width.k.Count == 0 ? 1 : CurveCalls.Evaluate(width, t));
        public override Bounds World { get { if (pts.Count == 0) return default; var m = world ? Matrix4x4.identity : go.tr.World; var a = Geo.Point(m, pts[0]); var b = a; foreach (var p in pts) { var q = Geo.Point(m, p); a = Vector3.Min(a, q); b = Vector3.Max(b, q); } var r = new Bounds((a + b) / 2, b - a); r.Expand(Math.Max(W(0), W(1))); return r; } }
        public override void Emit(NCam cam)
        {
            var m = world ? Matrix4x4.identity : go.tr.World; Draw.ObjectMatrix(Matrix4x4.identity, true); int n = pts.Count + (loop ? 1 : 0), f = Draw.NI, b = Draw.NV; Draw.Space(n * 2, n * 6); float total = 0, at = 0; var p = new Vector3[n]; for (int i = 0; i < n; i++) { p[i] = Geo.Point(m, pts[i % pts.Count]); if (i > 0) total += (p[i] - p[i - 1]).magnitude; } var fw = cam.go.tr.Rotation * new Vector3(0, 0, 1);
            for (int i = 0; i < n; i++) { if (i > 0) at += (p[i] - p[i - 1]).magnitude; float t = total > 0 ? at / total : 0; var d = (i + 1 < n ? p[i + 1] - p[i] : Vector3.zero).normalized + (i > 0 ? p[i] - p[i - 1] : Vector3.zero).normalized; var side = Vector3.Cross(fw, d.normalized).normalized * (W(t) / 2); var c = NMesh.C(Props.V(GradientCalls.Evaluate(grad, t))); float u = tex == LineTextureMode.Tile ? at : t; Draw.V[Draw.NV++] = new DV { pos = p[i] + side, col = c, uv0 = new(u, 1, 0, 0) }; Draw.V[Draw.NV++] = new DV { pos = p[i] - side, col = c, uv0 = new(u, 0, 0, 0) }; if (i > 0) foreach (int k in new[] { -2, 0, -1, -1, 0, 1 }) Draw.I[Draw.NI++] = b + 2 * i + k; }
            Draw.Add(f, NMat.Of(mats.Length > 0 ? mats[0] : null), mpb);
        }
    }

    [For("UnityEngine.SortingLayer")] public static class SortingCalls
    {
        public static int[] GetSortingLayerIDsInternal() => Layers.All.Select(l => l.id).ToArray();
        public static int GetLayerValueFromID(int id) => Layers.Value(id);
        public static int GetLayerValueFromName(string n) => Layers.Value(Layers.Id(n));
        public static int NameToID(string n) => Layers.Id(n);
        public static string IDToName(int id) => Layers.Name(id);
        public static bool IsValid(int id) => Layers.All.Exists(l => l.id == id);
    }
    [For("UnityEngine.Renderer")] public static class RendererCalls
    {
        static NRend N(Renderer r) => Table.Get<NRend>(r);
        public static Material GetMaterial(Renderer r) => N(r).Own(0);
        public static Material GetSharedMaterial(Renderer r) { var m = N(r).mats; return m.Length > 0 ? m[0] as Material : null; }
        public static void SetMaterial(Renderer r, Material m) { var n = N(r); if (n.mats.Length == 0) n.mats = new Object[1]; n.mats[0] = m; n.owned.Remove(0); }
        public static Material[] GetMaterialArray(Renderer r) { var n = N(r); return n.mats.Select((_, i) => n.Own(i)).ToArray(); }
        public static Material[] GetSharedMaterialArray(Renderer r) => N(r).mats.Select(m => m as Material).ToArray();
        public static void CopyMaterialArray(Renderer r, Material[] m) { var a = GetMaterialArray(r); Array.Copy(a, m, Math.Min(a.Length, m.Length)); }
        public static void CopySharedMaterialArray(Renderer r, Material[] m) { var a = GetSharedMaterialArray(r); Array.Copy(a, m, Math.Min(a.Length, m.Length)); }
        public static void SetMaterialArray(Renderer r, Material[] m) { var n = N(r); n.mats = m.ToArray<Object>(); n.owned.Clear(); }
        public static int GetMaterialCount(Renderer r) => N(r).mats.Length;
        public static void Internal_SetPropertyBlock(Renderer r, MaterialPropertyBlock p) => N(r).mpb = p == null || Boxes.Get<Props>(p.m_Ptr) is not { d.Count: > 0 } q ? null : q.Clone();
        public static void Internal_GetPropertyBlock(Renderer r, MaterialPropertyBlock p) { var q = Boxes.Get<Props>(p.m_Ptr); q.d.Clear(); if (N(r).mpb is { } s) q.CopyFrom(s); }
        public static void Internal_SetPropertyBlockMaterialIndex(Renderer r, MaterialPropertyBlock p, int i) { var n = N(r); n.mpbs ??= new Props[Math.Max(n.mats.Length, i + 1)]; n.mpbs[i] = p == null ? null : Boxes.Get<Props>(p.m_Ptr).Clone(); }
        public static bool HasPropertyBlock(Renderer r) => N(r).mpb != null;
        public static bool get_enabled(Renderer r) => N(r).enabled;
        public static void set_enabled(Renderer r, bool v) => N(r).enabled = v;
        public static bool get_isVisible(Renderer r) => N(r).visible;
        public static bool get_forceRenderingOff(Renderer r) => N(r).forceOff;
        public static void set_forceRenderingOff(Renderer r, bool v) => N(r).forceOff = v;
        public static ShadowCastingMode get_shadowCastingMode(Renderer r) => N(r).shadows;
        public static void set_shadowCastingMode(Renderer r, ShadowCastingMode v) => N(r).shadows = v;
        public static bool get_receiveShadows(Renderer r) => N(r).receive;
        public static void set_receiveShadows(Renderer r, bool v) => N(r).receive = v;
        public static string get_sortingLayerName(Renderer r) => Layers.Name(N(r).layerId);
        public static void set_sortingLayerName(Renderer r, string v) => N(r).layerId = Layers.Id(v);
        public static int get_sortingLayerID(Renderer r) => N(r).layerId;
        public static void set_sortingLayerID(Renderer r, int v) => N(r).layerId = v;
        public static int get_sortingOrder(Renderer r) => N(r).order;
        public static void set_sortingOrder(Renderer r, int v) => N(r).order = Math.Clamp(v, -32768, 32767);
        public static void get_bounds_Injected(Renderer r, ref Bounds b) => b = N(r).World;
        public static void set_bounds_Injected(Renderer r, ref Bounds b) => N(r).custom = b;
        public static void ResetBounds(Renderer r) => N(r).custom = null;
        public static void get_localBounds_Injected(Renderer r, ref Bounds b) => b = N(r).Local;
        public static void get_worldToLocalMatrix_Injected(Renderer r, ref Matrix4x4 m) => m = N(r).go.tr.Inverse;
        public static void get_localToWorldMatrix_Injected(Renderer r, ref Matrix4x4 m) => m = N(r).go.tr.World;
    }
    [For("UnityEngine.SpriteRenderer")] public static class SpriteCallsR
    {
        static NSpriteRend N(SpriteRenderer r) => Table.Get<NSpriteRend>(r);
        internal static Material Default => NMat.Builtin("Sprites-Default", "Sprites/Default");
        public static Sprite get_sprite(SpriteRenderer r) => N(r).sprite as Sprite;
        public static void set_sprite(SpriteRenderer r, Sprite v) => N(r).sprite = v;
        public static SpriteDrawMode get_drawMode(SpriteRenderer r) => N(r).mode;
        public static void set_drawMode(SpriteRenderer r, SpriteDrawMode v) => N(r).mode = v;
        public static SpriteTileMode get_tileMode(SpriteRenderer r) => N(r).tile;
        public static void set_tileMode(SpriteRenderer r, SpriteTileMode v) => N(r).tile = v;
        public static SpriteMaskInteraction get_maskInteraction(SpriteRenderer r) => N(r).mask;
        public static void set_maskInteraction(SpriteRenderer r, SpriteMaskInteraction v) => N(r).mask = v;
        public static bool get_flipX(SpriteRenderer r) => N(r).fx;
        public static void set_flipX(SpriteRenderer r, bool v) => N(r).fx = v;
        public static bool get_flipY(SpriteRenderer r) => N(r).fy;
        public static void set_flipY(SpriteRenderer r, bool v) => N(r).fy = v;
        public static SpriteSortPoint get_spriteSortPoint(SpriteRenderer r) => N(r).sort;
        public static void set_spriteSortPoint(SpriteRenderer r, SpriteSortPoint v) => N(r).sort = v;
        public static void get_size_Injected(SpriteRenderer r, ref Vector2 v) => v = N(r).size;
        public static void set_size_Injected(SpriteRenderer r, ref Vector2 v) => N(r).size = v;
        public static void get_color_Injected(SpriteRenderer r, ref Color v) => v = N(r).color;
        public static void set_color_Injected(SpriteRenderer r, ref Color v) => N(r).color = v;
    }
    [For("UnityEngine.SpriteMask")] public static class SpriteMaskCalls
    {
        static NMask N(SpriteMask r) => Table.Get<NMask>(r);
        public static Sprite get_sprite(SpriteMask r) => N(r).sprite as Sprite;
        public static void set_sprite(SpriteMask r, Sprite v) => N(r).sprite = v;
        public static float get_alphaCutoff(SpriteMask r) => N(r).cutoff;
        public static void set_alphaCutoff(SpriteMask r, float v) => N(r).cutoff = v;
    }
    [For("UnityEngine.LineRenderer")] public static class LineCalls
    {
        static NLine N(LineRenderer r) => Table.Get<NLine>(r);
        static CurveCalls.Curve Flat(float a, float b) => new() { k = new() { new Keyframe(0, a, b - a, b - a), new Keyframe(1, b, b - a, b - a) } };
        public static float get_startWidth(LineRenderer r) => N(r).width == null ? 1 : CurveCalls.Evaluate(N(r).width, 0);
        public static float get_endWidth(LineRenderer r) => N(r).width == null ? 1 : CurveCalls.Evaluate(N(r).width, 1);
        public static void set_startWidth(LineRenderer r, float v) => N(r).width = Flat(v, get_endWidth(r));
        public static void set_endWidth(LineRenderer r, float v) => N(r).width = Flat(get_startWidth(r), v);
        public static float get_widthMultiplier(LineRenderer r) => N(r).mult;
        public static void set_widthMultiplier(LineRenderer r, float v) => N(r).mult = v;
        public static bool get_useWorldSpace(LineRenderer r) => N(r).world;
        public static void set_useWorldSpace(LineRenderer r, bool v) => N(r).world = v;
        public static bool get_loop(LineRenderer r) => N(r).loop;
        public static void set_loop(LineRenderer r, bool v) => N(r).loop = v;
        public static int get_positionCount(LineRenderer r) => N(r).pts.Count;
        public static void set_positionCount(LineRenderer r, int v) { var p = N(r).pts; while (p.Count < v) p.Add(default); if (p.Count > v) p.RemoveRange(v, p.Count - v); }
        public static void SetPosition_Injected(LineRenderer r, int i, ref Vector3 v) { var p = N(r).pts; if (i < p.Count) p[i] = v; }
        public static void GetPosition_Injected(LineRenderer r, int i, ref Vector3 v) => v = N(r).pts[i];
        public static void SetPositions(LineRenderer r, Vector3[] v) { var p = N(r).pts; for (int i = 0; i < p.Count && i < v.Length; i++) p[i] = v[i]; }
        public static int GetPositions(LineRenderer r, Vector3[] v) { var p = N(r).pts; int n = Math.Min(p.Count, v.Length); for (int i = 0; i < n; i++) v[i] = p[i]; return n; }
        static void End(NLine n, bool first, Color c) { var a = GradientCalls.Evaluate(n.grad, 0); var b = GradientCalls.Evaluate(n.grad, 1); if (first) a = c; else b = c; n.grad = new() { c = new[] { new GradientColorKey(a, 0), new GradientColorKey(b, 1) }, a = new[] { new GradientAlphaKey(a.a, 0), new GradientAlphaKey(b.a, 1) } }; }
        public static void get_startColor_Injected(LineRenderer r, ref Color v) => v = GradientCalls.Evaluate(N(r).grad, 0);
        public static void set_startColor_Injected(LineRenderer r, ref Color v) => End(N(r), true, v);
        public static void get_endColor_Injected(LineRenderer r, ref Color v) => v = GradientCalls.Evaluate(N(r).grad, 1);
        public static void set_endColor_Injected(LineRenderer r, ref Color v) => End(N(r), false, v);
    }
}
