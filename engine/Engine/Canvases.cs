using System; using System.Collections.Generic; using System.Linq; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    public sealed class NCanvas : NComponent
    {
        public override void Added() => All<NCanvas>.Add(this); public override void Removed() => All<NCanvas>.Remove(this);
        public RenderMode mode = RenderMode.ScreenSpaceOverlay; public Object cam; public float plane = 100, scale = 1, refPpu = 100, grid = .1f; public bool perfect, over, overPerfect; public int layerId, order, display; public AdditionalCanvasShaderChannels channels; public int renderOrder;
        public override void Parse(Rd r) { mode = (RenderMode)r.I32(); cam = r.Obj(); plane = r.F(); perfect = r.Bool(); r.Bool(); over = r.Bool(); overPerfect = r.Bool(); r.Align(); grid = r.F(); channels = (AdditionalCanvasShaderChannels)r.I32(); layerId = r.I32(); order = r.I16(); display = r.U8(); }
        public override void Remap(Cloner c) => cam = c.Map(cam);
        public NCanvas Root { get { NCanvas r = this; for (var t = go.tr.parent; t != null; t = t.parent) if (t.go.canvas is { enabled: true } c) r = c; return r; } }
        public bool IsRoot => Root == this;
        public RenderMode Mode => mode == RenderMode.ScreenSpaceCamera && !Table.Alive(cam) ? RenderMode.ScreenSpaceOverlay : mode;
        public NCam Cam => Table.Alive(cam) ? Table.Get<NCam>(cam) : null;
        public Rect Pixel { get { var r = Root; var (w, h) = Draw.ScreenSize; if (r.Mode == RenderMode.ScreenSpaceCamera) return r.Cam.Pixel; if (r.Mode == RenderMode.WorldSpace) { var q = r.go.tr.Rect; return new Rect(0, 0, q.width, q.height); } return new Rect(0, 0, w, h); } }
        /// <summary>Fits a screen-space canvas to the screen or its camera.</summary>
        public void Layout()
        {
            if (Mode == RenderMode.WorldSpace || !IsRoot) return; var t = go.tr; var p = Pixel; float s = Math.Max(scale, 1e-5f); Vector3 pos; Quaternion rot = new(0, 0, 0, 1); float k = s;
            if (Mode == RenderMode.ScreenSpaceCamera) { var c = Cam; float hgt = c.ortho ? 2 * c.size : 2 * plane * MathF.Tan(c.fov * MathF.PI / 360); k = hgt / Math.Max(1, p.height) * s; rot = c.go.tr.Rotation; pos = c.Pos + rot * new Vector3(0, 0, plane); } else pos = new(p.width / 2, p.height / 2, 0);
            var size = new Vector2(p.width / s, p.height / s); bool resized = (size - t.size).sqrMagnitude > 1e-6f || t.aMin != default || t.aMax != default || t.pivot != new Vector2(.5f, .5f); t.aMin = t.aMax = default; t.pivot = new(.5f, .5f); t.size = size; t.scale = new(k, k, k);
            if (t.parent != null) { var ls = t.parent.Lossy; t.scale = new(k / ls.x, k / ls.y, k / ls.z); } t.Dirty(); t.SetPosition(pos); t.SetRotation(rot); if (resized) RectTransformCalls.Changed(t, true);
        }
    }
    public sealed class NCanvasRend : NComponent
    {
        public Color color = new(1, 1, 1, 1); public List<Object> mats = new(), pops = new(); public Object tex; public DV[] v; public int[][] idx; public Rect? clip; public Vector2 soft; public bool cull, pop, cullTransparent; public int depth = -1; public float alpha = 1;
        public override void Parse(Rd r) => cullTransparent = r.Bool();
        public override Native Copy() { var n = (NCanvasRend)base.Copy(); n.mats = new(); n.pops = new(); n.v = null; n.idx = null; n.tex = null; n.depth = -1; n.clip = null; return n; }
    }
    public sealed class NGroup : NComponent { public float alpha = 1; public bool inter = true, block = true, ignore; public override void Parse(Rd r) { alpha = r.F(); inter = r.Bool(); block = r.Bool(); ignore = r.Bool(); } }

    public static class Canvases
    {
        static IEnumerable<NCanvas> Live() { foreach (var c in All<NCanvas>.L) if (c.Live) yield return c; }
        static List<NCanvas> tops = new(); static readonly int clipRect = Ids.Of("_ClipRect"), sx = Ids.Of("_UIMaskSoftnessX"), sy = Ids.Of("_UIMaskSoftnessY"), add = Ids.Of("_TextureSampleAdd"), mainTex = Ids.Of("_MainTex"); static readonly Vector4 noClip = new(-32767, -32767, 32767, 32767);
        public static void Update()
        {
            foreach (var c in Live().ToList()) c.Layout(); try { Canvas.SendPreWillRenderCanvases(); } catch (Exception e) { Log.Error("preWillRenderCanvases", e); } try { Canvas.SendWillRenderCanvases(); } catch (Exception e) { Log.Error("willRenderCanvases", e); }
            foreach (var c in Live().ToList()) c.Layout(); tops = Live().Where(c => c.IsRoot || c.over).ToList(); int n = 0; foreach (var c in tops.OrderBy(c => Layers.Value(c.layerId)).ThenBy(c => c.order)) c.renderOrder = n++;
        }
        public static void Collect(NCam cam, List<(int, int, int, float, int, object)> items, ref int seq)
        {
            foreach (var c in tops) { if (!c.Live || (cam.mask >> c.go.layer & 1) == 0) continue; var r = c.Root; if (r.Mode == RenderMode.ScreenSpaceOverlay || r.Mode == RenderMode.ScreenSpaceCamera && r.Cam != cam) continue; var w = c.go.tr.World; items.Add((Layers.Value(c.layerId), c.order, 3000, r.Mode == RenderMode.ScreenSpaceCamera ? r.plane : -Geo.Point(cam.ViewM, new(w.m03, w.m13, w.m23)).z, seq++, c)); }
        }
        public static void Overlay() { foreach (var c in tops.Where(c => c.Live && c.Root.Mode == RenderMode.ScreenSpaceOverlay).OrderBy(c => Layers.Value(c.layerId)).ThenBy(c => c.order).ToList()) try { Emit(c); } catch (Exception e) { Log.Error("canvas " + c.go?.name, e); } }

        static readonly Props own = New(); static Props New() { var p = new Props(); p.Set(clipRect, noClip); p.Set(sx, default(Vector4)); p.Set(sy, default(Vector4)); p.Set(add, default(Vector4)); return p; }
        static int depth; static Matrix4x4 toCanvas; static Vector4 curClip = noClip; static Vector2 curSoft;
        public static void Emit(NCanvas c)
        {
            var root = c.Root.go.tr; Draw.ObjectMatrix(root.World); toCanvas = root.Inverse; depth = 0; Draw.Over = own; float a = 1; for (var t = c.go.tr.parent; t != null; t = t.parent) if (Group(t.go) is { } g) { a *= g.alpha; if (g.ignore) break; } try { Walk(c.go.tr, a, c); } finally { Draw.Over = null; Draw.Stamp++; }
        }
        static NGroup Group(NGameObject g) { foreach (var c in g.comps) if (c is NGroup { enabled: true } x) return x; return null; }
        static void Clip(Vector4 r, Vector2 s) { if (r == curClip && s == curSoft) return; curClip = r; curSoft = s; var g = own; g.Set(clipRect, r); g.Set(sx, Vector4.one * s.x); g.Set(sy, Vector4.one * s.y); Draw.Stamp++; }
        static void Walk(NTransform t, float alpha, NCanvas top)
        {
            var g = t.go; if (!g.active) return; NCanvasRend r = null;
            foreach (var c in g.comps) { if (c is NCanvas n && n != top) { if (n.enabled && n.over) return; if (!n.enabled) return; } else if (c is NGroup { enabled: true } q) alpha = q.ignore ? q.alpha : alpha * q.alpha; else if (c is NCanvasRend x) r = x; }
            if (r != null) { r.alpha = alpha; r.depth = r.v != null && r.mats.Count > 0 && !r.cull ? depth++ : -1; if (r.depth >= 0) One(t, r, r.mats, alpha); }
            for (int i = 0; i < t.kids.Count; i++) Walk(t.kids[i], alpha, top); if (r is { pop: true, depth: >= 0 } && r.pops.Count > 0) One(t, r, r.pops, alpha);
        }
        static void One(NTransform t, NCanvasRend r, List<Object> mats, float alpha)
        {
            if (r.cullTransparent && r.color.a * alpha <= 0.002f) return; var main = NTex.Of(r.tex); if (r.clip is { } k) Clip(new(k.xMin, k.yMin, k.xMax, k.yMax), r.soft); else Clip(noClip, default); var m = toCanvas * t.World; int b = Draw.NV; Draw.Space(r.v.Length, 0); var V = Draw.V; Color c = r.color; c.a *= alpha; bool tint = c != Color.white; var c4 = Props.V(c);
            for (int i = 0; i < r.v.Length; i++) { ref var d = ref V[b + i]; d = r.v[i]; d.pos = Geo.Point(m, d.pos); if (tint) d.col = new((byte)(d.col.r * Math.Clamp(c4.x, 0, 1) + .5f), (byte)(d.col.g * Math.Clamp(c4.y, 0, 1) + .5f), (byte)(d.col.b * Math.Clamp(c4.z, 0, 1) + .5f), (byte)(d.col.a * Math.Clamp(c4.w, 0, 1) + .5f)); } Draw.NV += r.v.Length;
            for (int s = 0; s < mats.Count && s < r.idx.Length; s++) { var mt = NMat.Of(mats[s]); if (mt == null) continue; var x = r.idx[s]; Draw.Space(0, x.Length); int f = Draw.NI; for (int i = 0; i < x.Length; i++) Draw.I[f + i] = b + x[i]; Draw.NI += x.Length; var tx = main ?? NTex.Of(mt.Get(mainTex)?.tex); Alpha(tx is { format: 1 }); Draw.Add(f, mt, null, main, -1, r.clip != null ? "UNITY_UI_CLIP_RECT" : null); }
        }
        static bool curAlpha; static void Alpha(bool v) { if (v == curAlpha) return; curAlpha = v; own.Set(add, v ? new Vector4(1, 1, 1, 0) : default); Draw.Stamp++; }
    }
    [For("UnityEngine.Canvas")] public static class CanvasCalls
    {
        static NCanvas N(Canvas c) => Table.Get<NCanvas>(c);
        public static RenderMode get_renderMode(Canvas c) { var n = N(c); return n.IsRoot ? n.Mode : n.Root.Mode; }
        public static void set_renderMode(Canvas c, RenderMode v) => N(c).mode = v;
        public static bool get_isRootCanvas(Canvas c) => N(c).IsRoot;
        public static Canvas get_rootCanvas(Canvas c) => (Canvas)N(c).Root.obj;
        public static float get_scaleFactor(Canvas c) => N(c).Root.scale;
        public static void set_scaleFactor(Canvas c, float v) { var n = N(c); if (n.scale == v) return; n.scale = v; if (n.go.active) n.Layout(); }
        public static float get_referencePixelsPerUnit(Canvas c) => N(c).Root.refPpu;
        public static void set_referencePixelsPerUnit(Canvas c, float v) => N(c).refPpu = v;
        public static bool get_pixelPerfect(Canvas c) => N(c).perfect;
        public static void set_pixelPerfect(Canvas c, bool v) => N(c).perfect = v;
        public static bool get_overridePixelPerfect(Canvas c) => N(c).overPerfect;
        public static void set_overridePixelPerfect(Canvas c, bool v) => N(c).overPerfect = v;
        public static float get_planeDistance(Canvas c) => N(c).plane;
        public static void set_planeDistance(Canvas c, float v) => N(c).plane = v;
        public static int get_renderOrder(Canvas c) => N(c).renderOrder;
        public static bool get_overrideSorting(Canvas c) => N(c).over;
        public static void set_overrideSorting(Canvas c, bool v) => N(c).over = v;
        public static int get_sortingOrder(Canvas c) { var n = N(c); return n.over ? n.order : n.Root.order; }
        public static void set_sortingOrder(Canvas c, int v) => N(c).order = v;
        public static int get_targetDisplay(Canvas c) => N(c).display;
        public static void set_targetDisplay(Canvas c, int v) => N(c).display = v;
        public static int get_sortingLayerID(Canvas c) { var n = N(c); return n.over ? n.layerId : n.Root.layerId; }
        public static void set_sortingLayerID(Canvas c, int v) => N(c).layerId = v;
        public static int get_cachedSortingLayerValue(Canvas c) => Layers.Value(N(c).layerId);
        public static string get_sortingLayerName(Canvas c) => Layers.Name(N(c).layerId);
        public static void set_sortingLayerName(Canvas c, string v) => N(c).layerId = Layers.Id(v);
        public static AdditionalCanvasShaderChannels get_additionalShaderChannels(Canvas c) => N(c).channels;
        public static void set_additionalShaderChannels(Canvas c, AdditionalCanvasShaderChannels v) => N(c).channels = v;
        public static Camera get_worldCamera(Canvas c) => N(c).Root.cam as Camera;
        public static void set_worldCamera(Canvas c, Camera v) => N(c).cam = v;
        public static Material GetDefaultCanvasMaterial() => NMat.Builtin("Default UI Material", "UI/Default");
        public static Material GetDefaultCanvasTextMaterial() => GetDefaultCanvasMaterial();
        public static Material GetETC1SupportedCanvasMaterial() => GetDefaultCanvasMaterial();
        public static void UpdateCanvasRectTransform(Canvas c, bool align) => N(c).Layout();
        public static void get_pixelRect_Injected(Canvas c, ref Rect r) => r = N(c).Pixel;
        public static void get_renderingDisplaySize_Injected(Canvas c, ref Vector2 r) { var p = N(c).Pixel; r = new(p.width, p.height); }
    }
    [For("UnityEngine.CanvasRenderer")] public static class CanvasRendererCalls
    {
        static NCanvasRend N(CanvasRenderer c) => Table.Get<NCanvasRend>(c); static void Size(List<Object> l, int n) { while (l.Count < n) l.Add(null); if (l.Count > n) l.RemoveRange(n, l.Count - n); }
        public static bool get_hasPopInstruction(CanvasRenderer c) => N(c).pop;
        public static void set_hasPopInstruction(CanvasRenderer c, bool v) => N(c).pop = v;
        public static int get_materialCount(CanvasRenderer c) => N(c).mats.Count;
        public static void set_materialCount(CanvasRenderer c, int v) => Size(N(c).mats, v);
        public static int get_popMaterialCount(CanvasRenderer c) => N(c).pops.Count;
        public static void set_popMaterialCount(CanvasRenderer c, int v) => Size(N(c).pops, v);
        public static int get_absoluteDepth(CanvasRenderer c) => N(c).depth;
        public static int get_relativeDepth(CanvasRenderer c) => N(c).depth;
        public static bool get_hasMoved(CanvasRenderer c) => true;
        public static bool get_cullTransparentMesh(CanvasRenderer c) => N(c).cullTransparent;
        public static void set_cullTransparentMesh(CanvasRenderer c, bool v) => N(c).cullTransparent = v;
        public static bool get_hasRectClipping(CanvasRenderer c) => N(c).clip != null;
        public static bool get_cull(CanvasRenderer c) => N(c).cull;
        public static void set_cull(CanvasRenderer c, bool v) => N(c).cull = v;
        public static void DisableRectClipping(CanvasRenderer c) => N(c).clip = null;
        public static void EnableRectClipping_Injected(CanvasRenderer c, ref Rect r) => N(c).clip = r;
        public static void get_clippingSoftness_Injected(CanvasRenderer c, ref Vector2 r) => r = N(c).soft;
        public static void set_clippingSoftness_Injected(CanvasRenderer c, ref Vector2 v) => N(c).soft = v;
        public static void SetMaterial(CanvasRenderer c, Material m, int i) { var l = N(c).mats; if (l.Count <= i) Size(l, i + 1); l[i] = m; }
        public static Material GetMaterial(CanvasRenderer c, int i) { var l = N(c).mats; return i < l.Count ? l[i] as Material : null; }
        public static void SetPopMaterial(CanvasRenderer c, Material m, int i) { var l = N(c).pops; if (l.Count <= i) Size(l, i + 1); l[i] = m; }
        public static Material GetPopMaterial(CanvasRenderer c, int i) { var l = N(c).pops; return i < l.Count ? l[i] as Material : null; }
        public static void SetTexture(CanvasRenderer c, Texture t) => N(c).tex = t;
        public static void SetMesh(CanvasRenderer c, Mesh m) { var n = N(c); if (!Table.Alive(m)) { n.v = null; return; } (n.v, n.idx) = Table.Get<NMesh>(m).Load().Pack(); if (n.v.Length == 0) n.v = null; }
        public static void Clear(CanvasRenderer c) { var n = N(c); n.v = null; n.idx = null; n.mats.Clear(); n.pops.Clear(); n.tex = null; n.pop = false; }
        public static float GetInheritedAlpha(CanvasRenderer c) => N(c).alpha;
        public static void SetColor_Injected(CanvasRenderer c, ref Color v) => N(c).color = v;
        public static void GetColor_Injected(CanvasRenderer c, ref Color r) => r = N(c).color;
        public static void SplitIndicesStreamsInternal(object verts, object indices) { var n = ((System.Collections.ICollection)verts).Count; var l = (List<int>)indices; l.Clear(); for (int i = 0; i < n; i++) l.Add(i); }
        public static void SplitUIVertexStreamsInternal(object verts, object pos, object col, object u0, object u1, object u2, object u3, object nor, object tan) { foreach (var v in (List<UIVertex>)verts) { ((List<Vector3>)pos).Add(v.position); ((List<Color32>)col).Add(v.color); ((List<Vector4>)u0).Add(v.uv0); ((List<Vector4>)u1).Add(v.uv1); ((List<Vector4>)u2).Add(v.uv2); ((List<Vector4>)u3).Add(v.uv3); ((List<Vector3>)nor).Add(v.normal); ((List<Vector4>)tan).Add(v.tangent); } }
        public static void CreateUIVertexStreamInternal(object verts, object pos, object col, object u0, object u1, object u2, object u3, object nor, object tan, object indices) { var o = (List<UIVertex>)verts; o.Clear(); foreach (int i in (List<int>)indices) o.Add(new UIVertex { position = ((List<Vector3>)pos)[i], color = ((List<Color32>)col)[i], uv0 = ((List<Vector4>)u0)[i], uv1 = ((List<Vector4>)u1)[i], uv2 = ((List<Vector4>)u2)[i], uv3 = ((List<Vector4>)u3)[i], normal = ((List<Vector3>)nor)[i], tangent = ((List<Vector4>)tan)[i] }); }
    }
    [For("UnityEngine.CanvasGroup")] public static class GroupCalls
    {
        static NGroup N(CanvasGroup c) => Table.Get<NGroup>(c); static void Tell(NGroup n) { if (n.go is { active: true } g) All(g); } static void All(NGameObject g) { foreach (var c in g.comps.ToArray()) if (c is NScript { on: true } s && s.msg.Find("OnCanvasGroupChanged") is { } m) Life.Call(s.obj, m, "OnCanvasGroupChanged"); foreach (var k in g.tr.kids.ToArray()) if (k.go.active) All(k.go); }
        public static float get_alpha(CanvasGroup c) => N(c).alpha;
        public static void set_alpha(CanvasGroup c, float v) => N(c).alpha = Math.Clamp(v, 0, 1);
        public static bool get_interactable(CanvasGroup c) => N(c).inter;
        public static void set_interactable(CanvasGroup c, bool v) { var n = N(c); if (n.inter == v) return; n.inter = v; Tell(n); }
        public static bool get_blocksRaycasts(CanvasGroup c) => N(c).block;
        public static void set_blocksRaycasts(CanvasGroup c, bool v) => N(c).block = v;
        public static bool get_ignoreParentGroups(CanvasGroup c) => N(c).ignore;
        public static void set_ignoreParentGroups(CanvasGroup c, bool v) { var n = N(c); if (n.ignore == v) return; n.ignore = v; Tell(n); }
    }
    [For("UnityEngine.RectTransformUtility")] public static class RectUtilityCalls
    {
        public static void PixelAdjustPoint_Injected(ref Vector2 p, Transform t, Canvas c, ref Vector2 r) => r = p;
        public static void PixelAdjustRect_Injected(RectTransform t, Canvas c, ref Rect r) => r = Table.Get<NTransform>(t).Rect;
        public static bool PointInRectangle_Injected(ref Vector2 s, RectTransform rect, Camera cam, ref Vector4 off)
        {
            var t = Table.Get<NTransform>(rect); var r = t.Rect; r = new Rect(r.x + off.x, r.y + off.y, r.width - off.x - off.z, r.height - off.y - off.w); Vector3 l; if (Table.Alive(cam)) { var c = Table.Get<NCam>(cam); var ray = c.Ray(c.FromScreen(s)); var m = t.Inverse; var o = Geo.Point(m, ray.origin); var d = Geo.Dir(m, ray.direction); if (Math.Abs(d.z) < 1e-9f) return false; l = o + d * (-o.z / d.z); } else l = Geo.Point(t.Inverse, new(s.x, s.y, 0)); return l.x >= r.xMin && l.x < r.xMax && l.y >= r.yMin && l.y < r.yMax;
        }
    }
}
