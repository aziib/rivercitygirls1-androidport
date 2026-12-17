using System; using System.Collections.Generic; using System.Linq; using UnityEngine; using UnityEngine.Rendering; using Object = UnityEngine.Object;
namespace Rcg
{
    public sealed class NCam : NComponent
    {
        public override void Added() => All<NCam>.Add(this); public override void Removed() => All<NCam>.Remove(this);
        public CameraClearFlags clear = CameraClearFlags.Skybox; public Color back = new(.19f, .3f, .47f, 0); public Rect rect = new(0, 0, 1, 1); public float near = .3f, far = 1000, fov = 60, size = 5, depth, aspect; public bool ortho, hdr, msaa, occl; public int mask = -1, display, eventMask = -1; public Object target; public Matrix4x4? proj, view; public DepthTextureMode depthMode; public TransparencySortMode sortMode; public Vector2 sensor = new(36, 24), shift; public float focal = 50; public RenderingPath path = RenderingPath.UsePlayerSettings;
        public override void Parse(Rd r)
        {
            clear = (CameraClearFlags)r.I32(); back = r.C(); r.I32(); r.I32(); sensor = r.V2(); shift = r.V2(); focal = r.F(); rect = new Rect(r.F(), r.F(), r.F(), r.F()); near = r.F(); far = r.F(); fov = r.F(); ortho = r.Bool(); r.Align(); size = r.F(); depth = r.F(); mask = r.I32(); path = (RenderingPath)r.I32(); target = r.Obj(); display = r.I32(); r.I32(); hdr = r.Bool(); msaa = r.Bool();
            if (r.end - r.o != 14) Log.Info($"[camera] {go?.name}: {r.end - r.o} bytes left");
        }
        public (int w, int h) Full => NTex.Of(target) is { } t ? (t.w, t.h) : Draw.ScreenSize;
        public Rect Pixel { get { var (w, h) = Full; float x0 = Math.Max(0, rect.xMin), y0 = Math.Max(0, rect.yMin); return new Rect(x0 * w, y0 * h, (Math.Min(1, rect.xMax) - x0) * w, (Math.Min(1, rect.yMax) - y0) * h); } }
        public float Aspect { get { if (aspect > 0) return aspect; var p = Pixel; return p.height > 0 ? p.width / p.height : 1; } }
        public Matrix4x4 Proj { get { if (proj is { } m) return m; m = default; if (ortho) MatrixCalls.Ortho_Injected(-size * Aspect, size * Aspect, -size, size, near, far, ref m); else MatrixCalls.Perspective_Injected(fov, Aspect, near, far, ref m); return m; } }
        public Matrix4x4 ViewM { get { if (view is { } v) return v; var m = Geo.Inverse(Geo.TRS(Pos, go.tr.Rotation, new(1, 1, 1))); m.m20 = -m.m20; m.m21 = -m.m21; m.m22 = -m.m22; m.m23 = -m.m23; return m; } }
        public Vector3 Pos { get { var w = go.tr.World; return new(w.m03, w.m13, w.m23); } }
        public Matrix4x4 VP => Proj * ViewM;
        static Vector3 Div(in Matrix4x4 m, Vector3 p) { var v = m * new Vector4(p.x, p.y, p.z, 1); return new(v.x / v.w, v.y / v.w, v.z / v.w); }
        public Vector3 ToView(Vector3 w) { var v = VP * new Vector4(w.x, w.y, w.z, 1); float k = v.w == 0 ? 1 : v.w, d = -Geo.Point(ViewM, w).z; return new(v.x / k / 2 + .5f, v.y / k / 2 + .5f, d); }
        public Vector3 FromView(Vector3 p) { var P = Proj; float z = -p.z; var cz = P.m22 * z + P.m23; var cw = P.m32 * z + P.m33; var c = new Vector4((p.x * 2 - 1) * cw, (p.y * 2 - 1) * cw, cz, cw); var w = Geo.Inverse(VP) * c; return new(w.x / w.w, w.y / w.w, w.z / w.w); }
        public Vector3 ToScreen(Vector3 v) { var r = Pixel; return new(r.x + v.x * r.width, r.y + v.y * r.height, v.z); }
        public Vector3 FromScreen(Vector3 s) { var r = Pixel; return new((s.x - r.x) / r.width, (s.y - r.y) / r.height, s.z); }
        public Ray Ray(Vector2 v) { var a = FromView(new(v.x, v.y, near)); var b = FromView(new(v.x, v.y, far)); return new Ray(a, b - a); }
        public static NCam Main { get { foreach (var c in Cameras.Live()) if (c.go.tag == 5) return c; return null; } }
    }
    /// <summary>Draws a frame: every camera from back to front, then the screen-space menus.</summary>
    public static class Cameras
    {
        public static readonly List<(NMesh mesh, int sub, Matrix4x4 m, NMat mat, int layer, Object cam, Props p)> Extra = new(); public static NCam Current;
        static readonly int vp = Ids.Of("unity_MatrixVP"), v = Ids.Of("unity_MatrixV"), iv = Ids.Of("unity_MatrixInvV"), pj = Ids.Of("glstate_matrix_projection"), cp = Ids.Of("_WorldSpaceCameraPos"), sp = Ids.Of("_ScreenParams"), pp = Ids.Of("_ProjectionParams"), op = Ids.Of("unity_OrthoParams"), zb = Ids.Of("_ZBufferParams"), time = Ids.Of("_Time"), sn = Ids.Of("_SinTime"), cs = Ids.Of("_CosTime"), dt = Ids.Of("unity_DeltaTime"), cpj = Ids.Of("unity_CameraProjection");
        public static IEnumerable<NCam> Live() { foreach (var c in All<NCam>.L.ToArray()) if (c.Live) yield return c; }
        static readonly List<(int layer, int order, int queue, float dist, int seq, object what)> items = new(); public static int Drawn; public static readonly double[] Split = new double[7]; static long mark; static void Lap(int i) { long n = System.Diagnostics.Stopwatch.GetTimestamp(); if (i >= 0) Split[i] += (n - mark) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; mark = n; }
        public static string Parts(int frames) { var q = Split.Select(x => (x / Math.Max(1, frames)).ToString("0.00")).ToArray(); Array.Clear(Split); return $"draw parts: menus {q[0]} cull {q[1]} sort {q[2]} build {q[3]} send {q[4]} overlay {q[5]} overlay send {q[6]}, {Draw.Calls} calls, {Draw.Verts} indices, {Drawn} things, {All<NRend>.L.Count} renderers"; }
        /// <summary>Unity's matrix in the form Direct3D shaders expect: upside-down target, depth from 1 (near) to 0.</summary>
        public static Matrix4x4 Gpu(Matrix4x4 p, bool flip) { if (flip) { p.m10 = -p.m10; p.m11 = -p.m11; p.m12 = -p.m12; p.m13 = -p.m13; } p.m20 = (p.m30 - p.m20) / 2; p.m21 = (p.m31 - p.m21) / 2; p.m22 = (p.m32 - p.m22) / 2; p.m23 = (p.m33 - p.m23) / 2; return p; }
        static void Matrices(in Matrix4x4 view, in Matrix4x4 proj, Vector3 pos, float w, float h, float near, float far, bool ortho, float size)
        {
            var g = ShaderCalls.Global; var p = Gpu(proj, true); g.Set(v, view); g.Set(pj, p); g.Set(cpj, proj); g.Set(vp, p * view); g.Set(iv, Geo.Inverse(view)); g.Set(cp, new Vector4(pos.x, pos.y, pos.z, 1)); g.Set(sp, new Vector4(w, h, 1 + 1 / w, 1 + 1 / h)); g.Set(pp, new Vector4(-1, near, far, 1 / far)); g.Set(op, new Vector4(size * w / h, size, 0, ortho ? 1 : 0)); float q = far / near; g.Set(zb, new Vector4(q - 1, 1, (q - 1) / far, 1 / far)); Draw.Stamp++;
        }
        static void Message(NGameObject g, string m) { foreach (var c in g.comps.ToArray()) if (c is NScript { on: true } s && s.msg.Find(m) is { } x) Life.Call(s.obj, x, m); }
        public static void Frame()
        {
            if (!Draw.Ready) return; Draw.Calls = Draw.Verts = Drawn = 0; var g = ShaderCalls.Global; float t = (float)Player.Time; g.Set(time, new Vector4(t / 20, t, t * 2, t * 3)); g.Set(sn, new Vector4(MathF.Sin(t / 8), MathF.Sin(t / 4), MathF.Sin(t / 2), MathF.Sin(t))); g.Set(cs, new Vector4(MathF.Cos(t / 8), MathF.Cos(t / 4), MathF.Cos(t / 2), MathF.Cos(t))); g.Set(dt, new Vector4(Player.Delta, 1 / Math.Max(Player.Delta, 1e-5f), Player.Delta, 1 / Math.Max(Player.Delta, 1e-5f)));
            Lap(-1); Canvases.Update(); Lap(0); var cams = Live().OrderBy(c => c.depth).ToList(); if (!cams.Exists(c => !Table.Alive(c.target))) { Draw.SetTarget(null); Draw.SetView(null); Draw.Clear(true, true, Color.black); }
            foreach (var c in cams) if (c.Live) try { Render(c); } catch (Exception e) { Log.Error("camera " + c.go?.name, e); }
            Draw.SetTarget(null); Draw.SetView(null); var (w, h) = Draw.ScreenSize; Matrix4x4 p = default; MatrixCalls.Ortho_Injected(0, w, 0, h, -1000, 1000, ref p); Matrices(Geo.TRS(default, new(0, 0, 0, 1), new(1, 1, -1)), p, default, w, h, -1000, 1000, true, h / 2f); g.Set(Ids.Of("unity_GUIZTestMode"), Vector4.one * 8); Draw.Clear(false, true, default); Lap(-1); Canvases.Overlay(); Lap(5); Draw.Flush(); Lap(6); g.Set(Ids.Of("unity_GUIZTestMode"), Vector4.one * 4); Extra.Clear();
        }
        public static void Render(NCam c)
        {
            Current = c; var cam = (Camera)c.obj; try { Camera.FireOnPreCull(cam); } catch (Exception e) { Log.Error("onPreCull", e); } Message(c.go, "OnPreCull"); if (!c.Live) return; var tg = NTex.Of(c.target); var px = c.Pixel; if (px.width < 1 || px.height < 1) return;
            Draw.SetTarget(tg); var (fw, fh) = c.Full; Draw.SetView(px.width >= fw && px.height >= fh ? null : px); if (c.clear != CameraClearFlags.Nothing) Draw.Clear(c.clear != CameraClearFlags.Depth, true, c.back);
            var view = c.ViewM; var proj = c.Proj; Matrices(view, proj, c.Pos, px.width, px.height, c.near, c.far, c.ortho, c.size); try { Camera.FireOnPreRender(cam); } catch (Exception e) { Log.Error("onPreRender", e); } Message(c.go, "OnPreRender");
            var m = proj * view; items.Clear(); Lap(-1); int seq = 1 << 30; var masks = new List<NMask>();
            foreach (var r in All<NRend>.L)
            {
                if (!r.Live || r.forceOff || (c.mask >> r.go.layer & 1) == 0 || !r.Ready) continue; var b = r.World; bool see = Sees(m, b); r.visible = see; if (!see) continue; if (r is NMask k) { masks.Add(k); continue; }
                items.Add((Layers.Value(r.layerId), r.order, r.Queue, -Geo.Point(view, b.center).z, r.id, r));
            }
            Canvases.Collect(c, items, ref seq); foreach (var e in Extra) if ((e.cam == null || ReferenceEquals(e.cam, c.obj)) && (c.mask >> e.layer & 1) != 0) items.Add((0, 0, e.mat?.Queue ?? 2000, -Geo.Point(view, new(e.m.m03, e.m.m13, e.m.m23)).z, seq++, e));
            Lap(1); items.Sort((a, b) => a.layer != b.layer ? a.layer.CompareTo(b.layer) : a.order != b.order ? a.order.CompareTo(b.order) : a.queue != b.queue ? a.queue.CompareTo(b.queue) : Math.Abs(a.dist - b.dist) > 1e-5f ? (a.queue <= 2500 ? a.dist.CompareTo(b.dist) : b.dist.CompareTo(a.dist)) : a.seq.CompareTo(b.seq));
            Lap(2); foreach (var k in masks) k.Emit(c);
            foreach (var i in items)
                try { if (i.what is NRend r) r.Emit(c); else if (i.what is NCanvas cv) Canvases.Emit(cv); else if (i.what is ValueTuple<NMesh, int, Matrix4x4, NMat, int, Object, Props> e) { Draw.ObjectMatrix(e.Item3); int f = Draw.NI; e.Item1.Emit(e.Item2); Draw.Add(f, e.Item4, e.Item7); } Drawn++; } catch (Exception e) { Log.Error("drawing " + (i.what as NComponent)?.go?.name, e); }
            Lap(3); Draw.Flush(); Lap(4); NVideo.Near(c); try { Camera.FireOnPostRender(cam); } catch (Exception e) { Log.Error("onPostRender", e); } Message(c.go, "OnPostRender"); Draw.SetTarget(null); Draw.SetView(null); Current = null;
        }
        static bool Sees(in Matrix4x4 m, in Bounds b)
        {
            var c = b.center; var e = b.extents; var p = m * new Vector4(c.x, c.y, c.z, 1); float R(float x, float y, float z, float a, float s, float d) => Math.Abs(x + s * a) * e.x + Math.Abs(y + s * d) * e.y; for (int k = 0; k < 3; k++) for (int s = -1; s <= 1; s += 2) { float d = p.w + s * p[k], r = Math.Abs(m.m30 + s * m[k, 0]) * e.x + Math.Abs(m.m31 + s * m[k, 1]) * e.y + Math.Abs(m.m32 + s * m[k, 2]) * e.z; if (d + r < 0) return false; } return true;
        }
    }
    [For("UnityEngine.Camera")] public static class CameraCalls
    {
        static NCam N(Camera c) => Table.Get<NCam>(c);
        public static float get_nearClipPlane(Camera c) => N(c).near;
        public static void set_nearClipPlane(Camera c, float v) => N(c).near = v;
        public static float get_farClipPlane(Camera c) => N(c).far;
        public static void set_farClipPlane(Camera c, float v) => N(c).far = v;
        public static float get_fieldOfView(Camera c) => N(c).fov;
        public static void set_fieldOfView(Camera c, float v) => N(c).fov = v;
        public static bool get_orthographic(Camera c) => N(c).ortho;
        public static void set_orthographic(Camera c, bool v) => N(c).ortho = v;
        public static float get_orthographicSize(Camera c) => N(c).size;
        public static void set_orthographicSize(Camera c, float v) => N(c).size = v;
        public static float get_depth(Camera c) => N(c).depth;
        public static void set_depth(Camera c, float v) => N(c).depth = v;
        public static float get_aspect(Camera c) => N(c).Aspect;
        public static void set_aspect(Camera c, float v) => N(c).aspect = v;
        public static void ResetAspect(Camera c) => N(c).aspect = 0;
        public static int get_cullingMask(Camera c) => N(c).mask;
        public static void set_cullingMask(Camera c, int v) => N(c).mask = v;
        public static int get_eventMask(Camera c) => N(c).eventMask;
        public static void set_eventMask(Camera c, int v) => N(c).eventMask = v;
        public static CameraType get_cameraType(Camera c) => CameraType.Game;
        public static CameraClearFlags get_clearFlags(Camera c) => N(c).clear;
        public static void set_clearFlags(Camera c, CameraClearFlags v) => N(c).clear = v;
        public static DepthTextureMode get_depthTextureMode(Camera c) => N(c).depthMode;
        public static void set_depthTextureMode(Camera c, DepthTextureMode v) => N(c).depthMode = v;
        public static bool get_allowHDR(Camera c) => N(c).hdr;
        public static void set_allowHDR(Camera c, bool v) => N(c).hdr = v;
        public static TransparencySortMode get_transparencySortMode(Camera c) => N(c).sortMode;
        public static void set_transparencySortMode(Camera c, TransparencySortMode v) => N(c).sortMode = v;
        public static int get_pixelWidth(Camera c) => (int)N(c).Pixel.width;
        public static int get_pixelHeight(Camera c) => (int)N(c).Pixel.height;
        public static int get_scaledPixelWidth(Camera c) => (int)N(c).Pixel.width;
        public static int get_scaledPixelHeight(Camera c) => (int)N(c).Pixel.height;
        public static RenderTexture get_targetTexture(Camera c) => N(c).target as RenderTexture;
        public static void set_targetTexture(Camera c, RenderTexture v) => N(c).target = v;
        public static int get_targetDisplay(Camera c) => N(c).display;
        public static void set_targetDisplay(Camera c, int v) => N(c).display = v;
        public static void ResetWorldToCameraMatrix(Camera c) => N(c).view = null;
        public static void ResetProjectionMatrix(Camera c) => N(c).proj = null;
        public static Camera get_main() => (Camera)NCam.Main?.obj;
        public static Camera get_current() => (Camera)Cameras.Current?.obj;
        public static int GetAllCamerasCount() => Cameras.Live().Count();
        public static int GetAllCamerasImpl(Camera[] r) { int n = 0; foreach (var c in Cameras.Live()) if (n < r.Length) r[n++] = (Camera)c.obj; return n; }
        public static void Render(Camera c) { if (Draw.Ready) Cameras.Render(N(c)); }
        public static float FocalLengthToFieldOfView(float f, float s) => f <= 0 ? 0 : 2 * MathF.Atan(s / 2 / f) * 180 / MathF.PI;
        public static float FieldOfViewToFocalLength(float v, float s) => s / 2 / MathF.Tan(v * MathF.PI / 360);
        public static void get_backgroundColor_Injected(Camera c, ref Color r) => r = N(c).back;
        public static void set_backgroundColor_Injected(Camera c, ref Color v) => N(c).back = v;
        public static void get_sensorSize_Injected(Camera c, ref Vector2 r) => r = N(c).sensor;
        public static void set_sensorSize_Injected(Camera c, ref Vector2 v) => N(c).sensor = v;
        public static void get_lensShift_Injected(Camera c, ref Vector2 r) => r = N(c).shift;
        public static void set_lensShift_Injected(Camera c, ref Vector2 v) => N(c).shift = v;
        public static void get_rect_Injected(Camera c, ref Rect r) => r = N(c).rect;
        public static void set_rect_Injected(Camera c, ref Rect v) => N(c).rect = v;
        public static void get_pixelRect_Injected(Camera c, ref Rect r) => r = N(c).Pixel;
        public static void set_pixelRect_Injected(Camera c, ref Rect v) { var n = N(c); var (w, h) = n.Full; n.rect = new Rect(v.x / w, v.y / h, v.width / w, v.height / h); }
        public static void get_cameraToWorldMatrix_Injected(Camera c, ref Matrix4x4 r) => r = Geo.Inverse(N(c).ViewM);
        public static void get_worldToCameraMatrix_Injected(Camera c, ref Matrix4x4 r) => r = N(c).ViewM;
        public static void set_worldToCameraMatrix_Injected(Camera c, ref Matrix4x4 v) => N(c).view = v;
        public static void get_projectionMatrix_Injected(Camera c, ref Matrix4x4 r) => r = N(c).Proj;
        public static void set_projectionMatrix_Injected(Camera c, ref Matrix4x4 v) => N(c).proj = v;
        public static void get_nonJitteredProjectionMatrix_Injected(Camera c, ref Matrix4x4 r) => r = N(c).Proj;
        public static void WorldToScreenPoint_Injected(Camera c, ref Vector3 p, Camera.MonoOrStereoscopicEye e, ref Vector3 r) { var n = N(c); r = n.ToScreen(n.ToView(p)); }
        public static void WorldToViewportPoint_Injected(Camera c, ref Vector3 p, Camera.MonoOrStereoscopicEye e, ref Vector3 r) => r = N(c).ToView(p);
        public static void ViewportToWorldPoint_Injected(Camera c, ref Vector3 p, Camera.MonoOrStereoscopicEye e, ref Vector3 r) => r = N(c).FromView(p);
        public static void ScreenToWorldPoint_Injected(Camera c, ref Vector3 p, Camera.MonoOrStereoscopicEye e, ref Vector3 r) { var n = N(c); r = n.FromView(n.FromScreen(p)); }
        public static void ScreenToViewportPoint_Injected(Camera c, ref Vector3 p, ref Vector3 r) => r = N(c).FromScreen(p);
        public static void ViewportToScreenPoint_Injected(Camera c, ref Vector3 p, ref Vector3 r) => r = N(c).ToScreen(p);
        public static void ViewportPointToRay_Injected(Camera c, ref Vector2 p, Camera.MonoOrStereoscopicEye e, ref Ray r) => r = N(c).Ray(p);
        public static void ScreenPointToRay_Injected(Camera c, ref Vector2 p, Camera.MonoOrStereoscopicEye e, ref Ray r) { var n = N(c); r = n.Ray(n.FromScreen(p)); }
        public static void CopyFrom(Camera c, Camera o) { var a = N(c); var b = N(o); a.clear = b.clear; a.back = b.back; a.rect = b.rect; a.near = b.near; a.far = b.far; a.fov = b.fov; a.size = b.size; a.depth = b.depth; a.ortho = b.ortho; a.mask = b.mask; a.target = b.target; }
    }
    [For("UnityEngine.Screen")] public static class ScreenCalls
    {
        public static int get_width() => Draw.ScreenSize.w;
        public static int get_height() => Draw.ScreenSize.h;
        public static float get_dpi() => 96;
        public static bool get_fullScreen() => true;
        public static FullScreenMode get_fullScreenMode() => FullScreenMode.FullScreenWindow;
        public static Resolution[] get_resolutions() { var r = new Resolution[1]; get_currentResolution_Injected(ref r[0]); return r; }
        public static void get_currentResolution_Injected(ref Resolution r) { r = new Resolution { width = Draw.ScreenSize.w, height = Draw.ScreenSize.h, refreshRate = 60 }; }
        public static void get_safeArea_Injected(ref Rect r) => r = new Rect(0, 0, Draw.ScreenSize.w, Draw.ScreenSize.h);
        public static ScreenOrientation GetScreenOrientation() => ScreenOrientation.LandscapeLeft;
        public static int get_sleepTimeout() => -1;
    }
    [For("UnityEngine.Cursor")] public static class CursorCalls { static bool v; static CursorLockMode l; public static bool get_visible() => v; public static void set_visible(bool x) => v = x; public static CursorLockMode get_lockState() => l; public static void set_lockState(CursorLockMode x) => l = x; }
    [For("UnityEngine.SystemInfo")] public static class SystemCalls
    {
        public static string GetOperatingSystem() => "Windows 10"; public static OperatingSystemFamily GetOperatingSystemFamily() => OperatingSystemFamily.Windows; public static string GetProcessorType() => "ARM64"; public static int GetProcessorCount() => Environment.ProcessorCount; public static int GetPhysicalMemoryMB() => 8192; public static string GetDeviceUniqueIdentifier() => "rcg1-android"; public static string GetDeviceName() => "Android"; public static string GetDeviceModel() => "Android";
        public static DeviceType GetDeviceType() => DeviceType.Desktop; public static int GetGraphicsMemorySize() => 4096; public static string GetGraphicsDeviceName() => Draw.Ready ? Gl.Str(0x1F01) : ""; public static string GetGraphicsDeviceVendor() => ""; public static string GetGraphicsDeviceVersion() => "Direct3D 11.0"; public static GraphicsDeviceType GetGraphicsDeviceType() => GraphicsDeviceType.Direct3D11; public static bool GetGraphicsUVStartsAtTop() => true; public static int GetGraphicsShaderLevel() => 50;
        public static bool SupportsAudio() => true; public static bool SupportsVibration() => true; public static bool UsesReversedZBuffer() => true; public static bool Supports32bitsIndexBuffer() => true; public static int SupportedRenderTargetCount() => 4; public static NPOTSupport GetNPOTSupport() => NPOTSupport.Full; public static int GetMaxTextureSize() => 8192; public static int GetMaxRenderTextureSize() => 8192; public static int GetMaxCubemapSize() => 4096; public static bool Supports3DTextures() => true; public static bool SupportsTextureFormatNative(TextureFormat f) => (int)f is 1 or 3 or 4 or 5 or 7 or 10 or 12 or 13 or 14 or 17 or 20 or 25 or 26 or 27 or 63; public static bool HasRenderTextureNative(RenderTextureFormat f) => f is RenderTextureFormat.ARGB32 or RenderTextureFormat.Default or RenderTextureFormat.ARGBHalf or RenderTextureFormat.DefaultHDR or RenderTextureFormat.Depth;
        public static bool IsFormatSupported(UnityEngine.Experimental.Rendering.GraphicsFormat f, UnityEngine.Experimental.Rendering.FormatUsage u) => true; public static UnityEngine.Experimental.Rendering.GraphicsFormat GetCompatibleFormat(UnityEngine.Experimental.Rendering.GraphicsFormat f, UnityEngine.Experimental.Rendering.FormatUsage u) => f; public static UnityEngine.Experimental.Rendering.GraphicsFormat GetGraphicsFormat(UnityEngine.Experimental.Rendering.DefaultFormat f) => UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm;
    }
    [For("UnityEngine.QualitySettings")] public static class QualityCalls
    {
        static int vs = 1, aa; public static ColorSpace Space = ColorSpace.Gamma; public static ColorSpace get_activeColorSpace() => Space; public static ColorSpace get_desiredColorSpace() => Space; public static int get_vSyncCount() => vs; public static void set_vSyncCount(int v) => vs = v; public static int get_antiAliasing() => aa; public static void set_antiAliasing(int v) => aa = v; public static int GetQualityLevel() => 0; public static string[] get_names() => new[] { "Default" }; public static int get_pixelLightCount() => 4; public static float get_lodBias() => 1; public static int get_maxQueuedFrames() => 2;
    }
}
