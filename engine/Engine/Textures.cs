using System; using System.Collections.Generic; using System.Runtime.InteropServices; using UnityEngine; using UnityEngine.Experimental.Rendering; using UnityEngine.Rendering; using Object = UnityEngine.Object;
namespace Rcg
{
    /// <summary>A texture or render target. Row 0 is the bottom of the picture, as in Unity's own data.</summary>
    public sealed class NTex : NAsset
    {
        public int w, h, mips = 1, depthBits, format = 4; public TextureDimension dim = TextureDimension.Tex2D; public bool readable = true, target, created; public FilterMode filter = FilterMode.Bilinear; public int aniso = 1; public float bias; public TextureWrapMode wu, wv, ww;
        public byte[] data; (string file, long off, int size) stream; public uint gl, fbo, depthGl; public bool dirty = true, makeMips; bool paramsDirty = true; public GraphicsFormat gf = GraphicsFormat.R8G8B8A8_UNorm; public RenderTextureDescriptor desc;
        public override void Parse(Rd r)
        {
            if (cls == 84)
            {
                r.I32(); r.Bool(); r.Bool(); r.Align(); w = r.I32(); h = r.I32(); r.I32(); r.I32(); gf = (GraphicsFormat)r.I32(); depthBits = 24; target = true; return;
            }
            r.I32(); r.Bool(); r.Bool(); r.Align(); if (cls != 28) { raw = r; w = h = 1; data = new byte[] { 255, 255, 255, 255 }; return; }
            w = r.I32(); h = r.I32(); r.I32(); r.I32(); format = r.I32(); mips = r.I32(); readable = r.Bool(); r.Bool(); r.Bool(); r.Bool(); r.Align(); r.I32(); r.I32(); r.I32();
            filter = (FilterMode)r.I32(); aniso = r.I32(); bias = r.F(); wu = (TextureWrapMode)r.I32(); wv = (TextureWrapMode)r.I32(); ww = (TextureWrapMode)r.I32(); r.I32(); r.I32(); r.Bytes(); int n = r.Count(); if (n > 0) { data = new byte[n]; Array.Copy(r.b, r.o, data, 0, n); } r.o += n; r.Align();
            long off = r.I64(); int size = r.I32(); string path = r.Str(); if (size > 0) stream = (path, off, size);
        }
        public byte[] Data()
        {
            if (data != null || stream.file == null) return data ??= new byte[Math.Max(4, Size(format, w, h, mips))];
            var b = new byte[stream.size]; using (var s = Assets.OpenFile(stream.file)) { s.Position = stream.off; s.ReadExactly(b); } if (readable) data = b; return b;
        }
        public static int Size(int f, int w, int h) => f switch { 10 or 26 or 28 => Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * 8, 12 or 24 or 25 or 27 or 29 => Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * 16, 1 or 63 => w * h, 2 or 7 or 9 or 13 or 15 => w * h * 2, 3 => w * h * 3, 17 => w * h * 8, 20 => w * h * 16, _ => w * h * 4 };
        public static int Size(int f, int w, int h, int mips) { int n = 0; for (int i = 0; i < mips; i++) n += Size(f, Math.Max(1, w >> i), Math.Max(1, h >> i)); return n; }
        public static bool S3tc, Bptc, Rgtc;
        public unsafe uint Bind(uint unit)
        {
            Gl.ActiveTexture(0x84C0 + unit); if (target) Create(); bool fresh = gl == 0; if (fresh) { gl = Gl.Gen(1); dirty = true; } Gl.BindTexture(0xDE1, gl); if (dirty && !target) Upload(); if (paramsDirty) Params(); return gl;
        }
        public void Changed() => paramsDirty = true;
        static int Wrap(TextureWrapMode m) => m switch { TextureWrapMode.Clamp => 0x812F, TextureWrapMode.Mirror => 0x8370, _ => 0x2901 };
        void Params()
        {
            paramsDirty = false; bool mm = mips > 1; Gl.TexParameteri(0xDE1, 0x2800, filter == FilterMode.Point ? 0x2600 : 0x2601); Gl.TexParameteri(0xDE1, 0x2801, filter == FilterMode.Point ? mm ? 0x2700 : 0x2600 : mm ? filter == FilterMode.Trilinear ? 0x2703 : 0x2701 : 0x2601);
            Gl.TexParameteri(0xDE1, 0x2802, Wrap(wu)); Gl.TexParameteri(0xDE1, 0x2803, Wrap(wv)); Gl.TexParameteri(0xDE1, 0x813D, mips - 1);
        }
        void Swizzle(int r, int g, int b, int a) { Gl.TexParameteri(0xDE1, 0x8E42, r); Gl.TexParameteri(0xDE1, 0x8E43, g); Gl.TexParameteri(0xDE1, 0x8E44, b); Gl.TexParameteri(0xDE1, 0x8E45, a); }
        unsafe void Upload()
        {
            dirty = false; paramsDirty = true; var d = Data(); int f = format, off = 0; const int R = 0x1903, G = 0x1904, B = 0x1905, A = 0x1906; Gl.PixelStorei(0xCF5, 1);
            if (f is 28 or 29) { try { d = Crunch.Decode(d, out int cm); f = f == 28 ? 10 : 12; mips = Math.Min(mips, cm); } catch (Exception e) { Log.Error("texture " + name, e); d = new byte[w * h * 4]; f = 4; mips = 1; } }
            if (f is 10 or 12 && !S3tc || f == 25 && !Bptc || f is 26 or 27 && !Rgtc) { d = Blocks.Decode(d, f, w, h, ref mips); f = 4; }
            int sized, fmt, type = 0x1401; bool packed = false;
            switch (f)
            {
                case 1: sized = 0x8229; fmt = R; Swizzle(0, 0, 0, R); break;
                case 63: sized = 0x8229; fmt = R; break;
                case 3: sized = 0x8051; fmt = 0x1907; break;
                case 5: sized = 0x8058; fmt = 0x1908; Swizzle(G, B, A, R); break;
                case 14: sized = 0x8058; fmt = 0x1908; Swizzle(B, G, R, A); break;
                case 7: sized = 0x8D62; fmt = 0x1907; type = 0x8363; break;
                case 13: sized = 0x8056; fmt = 0x1908; type = 0x8033; break;
                case 17: sized = 0x881A; fmt = 0x1908; type = 0x140B; break;
                case 20: sized = 0x8814; fmt = 0x1908; type = 0x1406; break;
                case 10: sized = 0x83F1; fmt = 0; packed = true; break;
                case 12: sized = 0x83F3; fmt = 0; packed = true; break;
                case 25: sized = 0x8E8C; fmt = 0; packed = true; break;
                case 26: sized = 0x8DBB; fmt = 0; packed = true; break;
                case 27: sized = 0x8DBD; fmt = 0; packed = true; break;
                default: if (f != 4) Log.Info($"texture {name}: format {f} is not supported yet"); sized = 0x8058; fmt = 0x1908; break;
            }
            fixed (byte* p = d)
                for (int i = 0; i < mips; i++)
                {
                    int mw = Math.Max(1, w >> i), mh = Math.Max(1, h >> i), n = Size(f, mw, mh); if (off + n > d.Length) { mips = Math.Max(1, i); break; }
                    if (packed) Gl.CompressedTexImage2D(0xDE1, i, (uint)sized, mw, mh, 0, n, p + off); else Gl.TexImage2D(0xDE1, i, sized, mw, mh, 0, (uint)fmt, (uint)type, p + off); off += n;
                }
        }
        public unsafe void Create()
        {
            if (created) return; created = true; w = Math.Max(1, w); h = Math.Max(1, h); mips = 1; gl = Gl.Gen(1); Gl.BindTexture(0xDE1, gl); bool hdr = gf is GraphicsFormat.R16G16B16A16_SFloat or GraphicsFormat.B10G11R11_UFloatPack32 or GraphicsFormat.R32G32B32A32_SFloat;
            Gl.TexImage2D(0xDE1, 0, hdr ? 0x881A : 0x8058, w, h, 0, 0x1908, hdr ? 0x140Bu : 0x1401u, null); Params(); fbo = Gl.Gen(2); Gl.BindFramebuffer(0x8D40, fbo); Gl.FramebufferTexture2D(0x8D40, 0x8CE0, 0xDE1, gl, 0);
            if (depthBits > 0) { depthGl = Gl.Gen(1); Gl.BindTexture(0xDE1, depthGl); Gl.TexImage2D(0xDE1, 0, 0x88F0, w, h, 0, 0x84F9, 0x84FA, null); Gl.TexParameteri(0xDE1, 0x2800, 0x2600); Gl.TexParameteri(0xDE1, 0x2801, 0x2600); Gl.FramebufferTexture2D(0x8D40, 0x821A, 0xDE1, depthGl, 0); }
            uint st = Gl.CheckFramebufferStatus(0x8D40); if (st != 0x8CD5) Log.Info($"render target {name} {w}x{h} {gf} is not usable: {st:X}"); Gl.Disable(0xC11); Gl.ColorMask(1, 1, 1, 1); Gl.DepthMask(1); Gl.StencilMask(255); Gl.ClearColor(0, 0, 0, 0); Gl.Clear(0x4500); Draw.TargetChanged();
        }
        public unsafe void Release() { uint a = gl, b = depthGl, c = fbo; if (a != 0) Gl.DeleteTextures(1, &a); if (b != 0) Gl.DeleteTextures(1, &b); if (c != 0) Gl.DeleteFramebuffers(1, &c); gl = depthGl = fbo = 0; created = false; dirty = paramsDirty = true; }
        public override Native Copy() { var n = (NTex)base.Copy(); n.gl = n.fbo = n.depthGl = 0; n.created = false; n.dirty = n.paramsDirty = true; n.data = target ? null : (byte[])Data().Clone(); n.stream = default; return n; }
        public override void Removed() { if (gl != 0) Draw.Later(Release); }
        public static NTex Of(Object o) => Table.Alive(o) ? Table.Get(o) as NTex : null;
        public Color32 Get(int x, int y)
        {
            x = Math.Clamp(x, 0, w - 1); y = Math.Clamp(y, 0, h - 1); var d = Data(); int i = y * w + x; switch (format) { case 1: return new(255, 255, 255, d[i]); case 63: return new(d[i], 0, 0, 255); case 3: return new(d[3 * i], d[3 * i + 1], d[3 * i + 2], 255); case 5: return new(d[4 * i + 1], d[4 * i + 2], d[4 * i + 3], d[4 * i]); case 14: return new(d[4 * i + 2], d[4 * i + 1], d[4 * i], d[4 * i + 3]); case 4: return new(d[4 * i], d[4 * i + 1], d[4 * i + 2], d[4 * i + 3]); }
            return new(255, 255, 255, 255);
        }
        public void Set(int x, int y, Color32 c)
        {
            if ((uint)x >= w || (uint)y >= h) return; var d = Data(); int i = y * w + x; dirty = true; switch (format) { case 1: d[i] = c.a; break; case 63: d[i] = c.r; break; case 3: d[3 * i] = c.r; d[3 * i + 1] = c.g; d[3 * i + 2] = c.b; break; case 5: d[4 * i] = c.a; d[4 * i + 1] = c.r; d[4 * i + 2] = c.g; d[4 * i + 3] = c.b; break; case 14: d[4 * i] = c.b; d[4 * i + 1] = c.g; d[4 * i + 2] = c.r; d[4 * i + 3] = c.a; break; case 4: d[4 * i] = c.r; d[4 * i + 1] = c.g; d[4 * i + 2] = c.b; d[4 * i + 3] = c.a; break; }
        }
    }

    [For("UnityEngine.Texture")] public static class TextureCalls
    {
        static NTex N(Texture t) => Table.Get<NTex>(t);
        public static int get_mipmapCount(Texture t) => N(t).mips;
        public static int GetDataWidth(Texture t) => N(t).w;
        public static int GetDataHeight(Texture t) => N(t).h;
        public static TextureDimension GetDimension(Texture t) => N(t).dim;
        public static bool get_isReadable(Texture t) => N(t).readable;
        public static TextureWrapMode get_wrapMode(Texture t) => N(t).wu;
        public static void set_wrapMode(Texture t, TextureWrapMode v) { var n = N(t); n.wu = n.wv = n.ww = v; n.Changed(); }
        public static TextureWrapMode get_wrapModeU(Texture t) => N(t).wu;
        public static void set_wrapModeU(Texture t, TextureWrapMode v) { var n = N(t); n.wu = v; n.Changed(); }
        public static TextureWrapMode get_wrapModeV(Texture t) => N(t).wv;
        public static void set_wrapModeV(Texture t, TextureWrapMode v) { var n = N(t); n.wv = v; n.Changed(); }
        public static FilterMode get_filterMode(Texture t) => N(t).filter;
        public static void set_filterMode(Texture t, FilterMode v) { var n = N(t); n.filter = v; n.Changed(); }
        public static int get_anisoLevel(Texture t) => N(t).aniso;
        public static void set_anisoLevel(Texture t, int v) => N(t).aniso = v;
        public static float get_mipMapBias(Texture t) => N(t).bias;
        public static void set_mipMapBias(Texture t, float v) => N(t).bias = v;
        public static void get_texelSize_Injected(Texture t, ref Vector2 r) { var n = N(t); r = new(1f / n.w, 1f / n.h); }
    }
    [For("UnityEngine.Texture2D")] public static unsafe class Texture2DCalls
    {
        static NTex N(Texture2D t) => Table.Get<NTex>(t); static readonly Dictionary<uint, Texture2D> solid = new();
        public static TextureFormat get_format(Texture2D t) => (TextureFormat)N(t).format;
        internal static Texture2D Solid(string name, Color32 c)
        {
            uint k = (uint)(c.r | c.g << 8 | c.b << 16 | c.a << 24); if (solid.TryGetValue(k, out var t) && Table.Alive(t)) return t; t = (Texture2D)Life.Blank(typeof(Texture2D)); var d = new byte[64]; for (int i = 0; i < 64; i += 4) { d[i] = c.r; d[i + 1] = c.g; d[i + 2] = c.b; d[i + 3] = c.a; }
            Table.Add(t, new NTex { cls = 28, name = name, w = 4, h = 4, data = d }); return solid[k] = t;
        }
        public static Texture2D get_whiteTexture() => Solid("UnityWhite", new(255, 255, 255, 255));
        public static Texture2D get_blackTexture() => Solid("UnityBlack", new(0, 0, 0, 0));
        public static Texture2D get_redTexture() => Solid("UnityRed", new(255, 0, 0, 255));
        public static Texture2D get_grayTexture() => Solid("UnityGrey", new(127, 127, 127, 127));
        public static Texture2D get_linearGrayTexture() => Solid("UnityLinearGrey", new(128, 128, 128, 128));
        public static Texture2D get_normalTexture() => Solid("UnityNormalMap", new(255, 128, 128, 128));
        static int Format(GraphicsFormat f) => f switch { GraphicsFormat.R8_UNorm or GraphicsFormat.R8_SRGB => 63, GraphicsFormat.R8G8B8_UNorm or GraphicsFormat.R8G8B8_SRGB => 3, GraphicsFormat.B8G8R8A8_UNorm or GraphicsFormat.B8G8R8A8_SRGB => 14, GraphicsFormat.R16G16B16A16_SFloat => 17, GraphicsFormat.R32G32B32A32_SFloat => 20, GraphicsFormat.RGBA_DXT1_UNorm or GraphicsFormat.RGBA_DXT1_SRGB => 10, GraphicsFormat.RGBA_DXT5_UNorm or GraphicsFormat.RGBA_DXT5_SRGB => 12, GraphicsFormat.RGBA_BC7_UNorm or GraphicsFormat.RGBA_BC7_SRGB => 25, (GraphicsFormat)54 => 1, _ => 4 };
        public static bool Internal_CreateImpl(Texture2D mono, int w, int h, int mipCount, GraphicsFormat format, TextureCreationFlags flags, IntPtr nativeTex) { int full = 1 + (int)Math.Log2(Math.Max(Math.Max(w, h), 1)); Table.Add(mono, new NTex { cls = 28, w = w, h = h, mips = mipCount < 0 ? full : Math.Max(1, Math.Min(mipCount, full)), format = Format(format), gf = format }); return true; }
        public static bool get_isReadable(Texture2D t) => N(t).readable;
        public static void ApplyImpl(Texture2D t, bool updateMipmaps, bool makeNoLongerReadable) { var n = N(t); if (updateMipmaps && n.mips > 1 && n.format == 4) Mips(n); n.dirty = true; if (makeNoLongerReadable) n.readable = false; }
        static void Mips(NTex n)
        {
            var d = n.Data(); int src = 0, w = n.w, h = n.h; for (int m = 1; m < n.mips; m++) { int dst = src + w * h * 4, nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2); if (dst + nw * nh * 4 > d.Length) return; for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++) for (int c = 0; c < 4; c++) { int x1 = Math.Min(2 * x + 1, w - 1), y1 = Math.Min(2 * y + 1, h - 1), x0 = Math.Min(2 * x, w - 1), y0 = Math.Min(2 * y, h - 1); d[dst + (y * nw + x) * 4 + c] = (byte)((d[src + (y0 * w + x0) * 4 + c] + d[src + (y0 * w + x1) * 4 + c] + d[src + (y1 * w + x0) * 4 + c] + d[src + (y1 * w + x1) * 4 + c] + 2) / 4); } src = dst; w = nw; h = nh; }
        }
        static bool Resize(NTex n, int w, int h) { n.w = w; n.h = h; n.data = new byte[NTex.Size(n.format, w, h, n.mips)]; n.dirty = true; return true; }
        public static bool ReinitializeImpl(Texture2D t, int width, int height) => Resize(N(t), width, height);
        public static bool ReinitializeWithFormatImpl(Texture2D t, int width, int height, GraphicsFormat format, bool hasMipMap) { var n = N(t); n.format = Format(format); n.mips = hasMipMap ? 1 + (int)Math.Log2(Math.Max(width, height)) : 1; return Resize(n, width, height); }
        public static void SetPixelsImpl(Texture2D t, int x, int y, int w, int h, Color[] pixel, int miplevel, int frame) { var n = N(t); if (miplevel == 0) for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) n.Set(x + i, y + j, pixel[j * w + i]); }
        public static void SetAllPixels32(Texture2D t, Color32[] c, int miplevel) { var n = N(t); if (miplevel == 0) for (int i = 0; i < c.Length; i++) n.Set(i % n.w, i / n.w, c[i]); }
        public static void SetBlockOfPixels32(Texture2D t, int x, int y, int w, int h, Color32[] c, int miplevel) { var n = N(t); if (miplevel == 0) for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) n.Set(x + i, y + j, c[j * w + i]); }
        public static bool LoadRawTextureDataImplArray(Texture2D t, byte[] data) { var n = N(t); var d = n.Data(); Array.Copy(data, d, Math.Min(data.Length, d.Length)); n.dirty = true; return true; }
        public static bool LoadRawTextureDataImpl(Texture2D t, IntPtr data, ulong size) { var n = N(t); var d = n.Data(); Marshal.Copy(data, d, 0, (int)Math.Min((long)size, d.Length)); n.dirty = true; return true; }
        public static IntPtr GetWritableImageData(Texture2D t, int frame) { var n = N(t); if (n.gf != GraphicsFormat.None && GCHandles.TryGetValue(n, out var h) && h.Target == n.Data()) return h.AddrOfPinnedObject(); var g = GCHandle.Alloc(n.Data(), GCHandleType.Pinned); GCHandles[n] = g; return g.AddrOfPinnedObject(); }
        static readonly Dictionary<NTex, GCHandle> GCHandles = new();
        public static ulong GetRawImageDataSize(Texture2D t) => (ulong)N(t).Data().Length;
        public static byte[] GetRawTextureData(Texture2D t) => (byte[])N(t).Data().Clone();
        public static Color[] GetPixels(Texture2D t, int x, int y, int w, int h, int miplevel) { var n = N(t); var r = new Color[w * h]; for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) r[j * w + i] = n.Get(x + i, y + j); return r; }
        public static Color32[] GetPixels32(Texture2D t, int miplevel) { var n = N(t); var r = new Color32[n.w * n.h]; for (int i = 0; i < r.Length; i++) r[i] = n.Get(i % n.w, i / n.w); return r; }
        public static void SetPixelImpl_Injected(Texture2D t, int image, int mip, int x, int y, ref Color c) { if (mip == 0) N(t).Set(x, y, c); }
        public static void GetPixelImpl_Injected(Texture2D t, int image, int mip, int x, int y, ref Color r) => r = N(t).Get(x, y);
        public static void GetPixelBilinearImpl_Injected(Texture2D t, int image, int mip, float u, float v, ref Color r) { var n = N(t); float x = u * n.w - .5f, y = v * n.h - .5f; int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); r = Color.Lerp(Color.Lerp(n.Get(xi, yi), n.Get(xi + 1, yi), x - xi), Color.Lerp(n.Get(xi, yi + 1), n.Get(xi + 1, yi + 1), x - xi), y - yi); }
        public static void ReadPixelsImpl_Injected(Texture2D t, ref Rect src, int dx, int dy, bool mips)
        {
            Draw.Flush(); var n = N(t); int w = (int)src.width, h = (int)src.height; var b = new byte[w * h * 4]; var a = Draw.Active ?? Draw.Screen; a.Create(); Gl.BindFramebuffer(0x8D40, a.fbo); Gl.PixelStorei(0xD05, 1); fixed (byte* p = b) Gl.ReadPixels((int)src.x, (int)src.y, w, h, 0x1908, 0x1401, p); Draw.TargetChanged();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; n.Set(dx + x, dy + y, new Color32(b[i], b[i + 1], b[i + 2], b[i + 3])); }
        }
    }
    [For("UnityEngine.RenderTexture")] public static class RenderTextureCalls
    {
        static NTex N(RenderTexture t) => Table.Get<NTex>(t); static readonly List<RenderTexture> pool = new();
        public static void Internal_Create(RenderTexture rt) => Table.Add(rt, new NTex { cls = 84, target = true, w = 256, h = 256, wu = TextureWrapMode.Clamp, wv = TextureWrapMode.Clamp, ww = TextureWrapMode.Clamp, readable = false });
        public static int get_width(RenderTexture t) => N(t).w;
        public static void set_width(RenderTexture t, int v) => N(t).w = v;
        public static int get_height(RenderTexture t) => N(t).h;
        public static void set_height(RenderTexture t, int v) => N(t).h = v;
        public static int get_depth(RenderTexture t) => N(t).depthBits;
        public static void set_depth(RenderTexture t, int v) => N(t).depthBits = v;
        public static TextureDimension get_dimension(RenderTexture t) => N(t).dim;
        public static void set_dimension(RenderTexture t, TextureDimension v) => N(t).dim = v;
        public static GraphicsFormat get_graphicsFormat(RenderTexture t) => N(t).gf;
        public static void set_graphicsFormat(RenderTexture t, GraphicsFormat v) => N(t).gf = v;
        public static int get_antiAliasing(RenderTexture t) => 1;
        public static int get_volumeDepth(RenderTexture t) => 1;
        public static RenderTexture GetActive() => (RenderTexture)Draw.Active?.obj;
        public static void SetActive(RenderTexture rt) => Draw.SetTarget(NTex.Of(rt));
        public static bool Create(RenderTexture t) { N(t).Create(); return true; }
        public static bool IsCreated(RenderTexture t) => N(t).created;
        public static void Release(RenderTexture t) { var n = N(t); Draw.Flush(); if (Draw.Active == n) Draw.SetTarget(null); n.Release(); }
        static void Set(NTex n, in RenderTextureDescriptor d) { n.w = d.width; n.h = d.height; n.depthBits = d.depthBufferBits; n.gf = d.graphicsFormat == GraphicsFormat.None ? GraphicsFormat.R8G8B8A8_UNorm : d.graphicsFormat; n.desc = d; }
        public static void SetRenderTextureDescriptor_Injected(RenderTexture t, ref RenderTextureDescriptor d) => Set(N(t), d);
        public static void GetDescriptor_Injected(RenderTexture t, ref RenderTextureDescriptor r) { var n = N(t); r = n.desc; r.width = n.w; r.height = n.h; r.msaaSamples = 1; r.volumeDepth = 1; r.dimension = TextureDimension.Tex2D; r.graphicsFormat = n.gf; }
        public static RenderTexture GetTemporary_Internal_Injected(ref RenderTextureDescriptor d)
        {
            foreach (var p in pool) { if (!Table.Alive(p)) continue; var n = N(p); if (n.w == d.width && n.h == d.height && n.depthBits == d.depthBufferBits) { pool.Remove(p); return p; } }
            var t = (RenderTexture)Life.Blank(typeof(RenderTexture)); Internal_Create(t); Set(N(t), d); N(t).name = "TempBuffer"; return t;
        }
        public static void ReleaseTemporary(RenderTexture t) { if (Table.Alive(t)) pool.Add(t); }
        public static bool SupportsStencil(RenderTexture rt) => true;
        public static void GetColorBuffer_Injected(RenderTexture t, ref RenderBuffer r) => r = new RenderBuffer { m_RenderTextureInstanceID = N(t).id, m_BufferPtr = IntPtr.Zero };
        public static void GetDepthBuffer_Injected(RenderTexture t, ref RenderBuffer r) => r = new RenderBuffer { m_RenderTextureInstanceID = N(t).id, m_BufferPtr = (IntPtr)1 };
    }

    /// <summary>Unpacks BC1, BC3, BC4, BC5 and BC7 blocks to RGBA, for graphics chips without those formats.</summary>
    public static class Blocks
    {
        public static byte[] Decode(byte[] d, int f, int w, int h, ref int mips)
        {
            int total = 0, src = 0, dst = 0; for (int i = 0; i < mips; i++) total += Math.Max(1, w >> i) * Math.Max(1, h >> i) * 4; var o = new byte[total]; int bs = f is 10 or 26 ? 8 : 16;
            for (int m = 0; m < mips; m++)
            {
                int mw = Math.Max(1, w >> m), mh = Math.Max(1, h >> m), bw = (mw + 3) / 4, bh = (mh + 3) / 4; if (src + bw * bh * bs > d.Length) { mips = m; break; } int s0 = src, d0 = dst;
                System.Threading.Tasks.Parallel.For(0, bh, by =>
                {
                    Span<byte> px = stackalloc byte[64];
                    for (int bx = 0; bx < bw; bx++)
                    {
                        Block(d.AsSpan(s0 + (by * bw + bx) * bs, bs), f, px);
                        for (int y = 0; y < 4 && by * 4 + y < mh; y++) { int n = Math.Min(4, mw - bx * 4); px.Slice(y * 16, n * 4).CopyTo(o.AsSpan(d0 + ((by * 4 + y) * mw + bx * 4) * 4)); }
                    }
                });
                src += bw * bh * bs; dst += mw * mh * 4;
            }
            return o;
        }
        static void Block(ReadOnlySpan<byte> b, int f, Span<byte> o)
        {
            switch (f) { case 10: Bc1(b, o, true); break; case 12: Bc1(b[8..], o, false); Bc4(b, o, 3); break; case 26: for (int i = 0; i < 64; i++) o[i] = (byte)((i & 3) == 3 ? 255 : 0); Bc4(b, o, 0); break; case 27: for (int i = 0; i < 64; i++) o[i] = (byte)((i & 3) == 3 ? 255 : 0); Bc4(b, o, 0); Bc4(b[8..], o, 1); break; default: Bc7(b, o); break; }
        }
        static void Bc1(ReadOnlySpan<byte> b, Span<byte> o, bool alpha)
        {
            int c0 = b[0] | b[1] << 8, c1 = b[2] | b[3] << 8; Span<int> p = stackalloc int[16]; void E(Span<int> p, int i, int c) { int r = c >> 11, g = c >> 5 & 63, l = c & 31; p[i] = r << 3 | r >> 2; p[i + 1] = g << 2 | g >> 4; p[i + 2] = l << 3 | l >> 2; p[i + 3] = 255; } E(p, 0, c0); E(p, 4, c1);
            for (int k = 0; k < 3; k++) if (c0 > c1 || !alpha) { p[8 + k] = (2 * p[k] + p[4 + k]) / 3; p[12 + k] = (p[k] + 2 * p[4 + k]) / 3; } else { p[8 + k] = (p[k] + p[4 + k]) / 2; p[12 + k] = 0; } p[11] = 255; p[15] = c0 > c1 || !alpha ? 255 : 0;
            uint x = BitConverter.ToUInt32(b[4..]); for (int i = 0; i < 16; i++, x >>= 2) { int q = (int)(x & 3) * 4; for (int k = 0; k < 4; k++) o[4 * i + k] = (byte)p[q + k]; }
        }
        static void Bc4(ReadOnlySpan<byte> b, Span<byte> o, int ch)
        {
            int a = b[0], c = b[1]; Span<int> p = stackalloc int[8]; p[0] = a; p[1] = c; if (a > c) for (int i = 1; i < 7; i++) p[i + 1] = ((7 - i) * a + i * c) / 7; else { for (int i = 1; i < 5; i++) p[i + 1] = ((5 - i) * a + i * c) / 5; p[6] = 0; p[7] = 255; }
            ulong x = 0; for (int i = 5; i >= 0; i--) x = x << 8 | b[2 + i]; for (int i = 0; i < 16; i++, x >>= 3) o[4 * i + ch] = (byte)p[(int)(x & 7)];
        }
        // mode: subsets, partition bits, rotation bits, index mode bits, colour bits, alpha bits, p-bits per endpoint, shared p-bits, index bits, second index bits
        static readonly int[,] M = { { 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 }, { 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 }, { 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 }, { 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 }, { 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 }, { 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 }, { 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 }, { 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 } };
        static readonly int[][] W = { null, null, new[] { 0, 21, 43, 64 }, new[] { 0, 9, 18, 27, 37, 46, 55, 64 }, new[] { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 } };
        static readonly ushort[] P2 = { 0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80, 0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000, 0xF710, 0x008E, 0x7100, 0x08CE, 0x008C, 0x7310, 0x3100, 0x8CCE, 0x088C, 0x3110, 0x6666, 0x366C, 0x17E8, 0x0FF0, 0x718E, 0x399C, 0xAAAA, 0xF0F0, 0x5A5A, 0x33CC, 0x3C3C, 0x55AA, 0x9696, 0xA55A, 0x73CE, 0x13C8, 0x324C, 0x3BDC, 0x6996, 0xC33C, 0x9966, 0x0660, 0x0272, 0x04E4, 0x4E40, 0x2720, 0xC936, 0x936C, 0x39C6, 0x639C, 0x9336, 0x9CC6, 0x817E, 0xE718, 0xCCF0, 0x0FCC, 0x7744, 0xEE22 };
        static readonly uint[] P3 = { 0xaa685050, 0x6a5a5040, 0x5a5a4200, 0x5450a0a8, 0xa5a50000, 0xa0a05050, 0x5555a0a0, 0x5a5a5050, 0xaa550000, 0xaa555500, 0xaaaa5500, 0x90909090, 0x94949494, 0xa4a4a4a4, 0xa9a59450, 0x2a0a4250, 0xa5945040, 0x0a425054, 0xa5a5a500, 0x55a0a0a0, 0xa8a85454, 0x6a6a4040, 0xa4a45000, 0x1a1a0500, 0x0050a4a4, 0xaaa59090, 0x14696914, 0x69691400, 0xa08585a0, 0xaa821414, 0x50a4a450, 0x6a5a0200, 0xa9a58000, 0x5090a0a8, 0xa8a09050, 0x24242424, 0x00aa5500, 0x24924924, 0x24499224, 0x50a50a50, 0x500aa550, 0xaaaa4444, 0x66660000, 0xa5a0a5a0, 0x50a050a0, 0x69286928, 0x44aaaa44, 0x66666600, 0xaa444444, 0x54a854a8, 0x95809580, 0x96969600, 0xa85454a8, 0x80959580, 0xaa141414, 0x96960000, 0xaaaa1414, 0xa05050a0, 0xa0a5a5a0, 0x96000000, 0x40804080, 0xa9a8a9a8, 0xaaaaaa44, 0x2a4a5254 };
        static readonly byte[] A2 = { 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2, 15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15 };
        static readonly byte[] A3a = { 3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15, 8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3 };
        static readonly byte[] A3b = { 15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8, 15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8 };
        ref struct BitsOf { ulong lo, hi; int at; public BitsOf(ReadOnlySpan<byte> b) { lo = BitConverter.ToUInt64(b); hi = BitConverter.ToUInt64(b[8..]); at = 0; } public int Get(int n) { if (n == 0) return 0; ulong v = at >= 64 ? hi >> at - 64 : at == 0 ? lo : lo >> at | hi << 64 - at; at += n; return (int)(v & (1ul << n) - 1); } }
        static void Bc7(ReadOnlySpan<byte> b, Span<byte> o)
        {
            int mode = 0; while (mode < 8 && (b[0] >> mode & 1) == 0) mode++; if (mode == 8) { o.Clear(); return; } var r = new BitsOf(b); r.Get(mode + 1);
            int ns = M[mode, 0], part = r.Get(M[mode, 1]), rot = r.Get(M[mode, 2]), im = r.Get(M[mode, 3]), cb = M[mode, 4], ab = M[mode, 5], ib = M[mode, 8], ib2 = M[mode, 9]; Span<int> e = stackalloc int[24];
            for (int c = 0; c < 3; c++) for (int i = 0; i < ns * 2; i++) e[4 * i + c] = r.Get(cb); for (int i = 0; i < ns * 2; i++) e[4 * i + 3] = ab > 0 ? r.Get(ab) : 255;
            int cbt = cb, abt = ab; if (M[mode, 6] != 0) { for (int i = 0; i < ns * 2; i++) { int p = r.Get(1); for (int c = 0; c < (ab > 0 ? 4 : 3); c++) e[4 * i + c] = e[4 * i + c] << 1 | p; } cbt++; if (ab > 0) abt++; } else if (M[mode, 7] != 0) { for (int s = 0; s < ns; s++) { int p = r.Get(1); for (int i = 0; i < 2; i++) for (int c = 0; c < 3; c++) e[8 * s + 4 * i + c] = e[8 * s + 4 * i + c] << 1 | p; } cbt++; }
            for (int i = 0; i < ns * 2; i++) { for (int c = 0; c < 3; c++) { int v = e[4 * i + c] << 8 - cbt; e[4 * i + c] = v | v >> cbt; } if (ab > 0) { int v = e[4 * i + 3] << 8 - abt; e[4 * i + 3] = v | v >> abt; } }
            Span<int> i1 = stackalloc int[16], i2 = stackalloc int[16]; int Sub(int i) => ns == 1 ? 0 : ns == 2 ? P2[part] >> i & 1 : (int)(P3[part] >> 2 * i & 3);
            for (int i = 0; i < 16; i++) { bool anchor = i == 0 || ns == 2 && i == A2[part] || ns == 3 && (i == A3a[part] || i == A3b[part]); i1[i] = r.Get(anchor ? ib - 1 : ib); } if (ib2 > 0) for (int i = 0; i < 16; i++) i2[i] = r.Get(i == 0 ? ib2 - 1 : ib2);
            for (int i = 0; i < 16; i++)
            {
                int s = Sub(i) * 8, wc = W[ib][i1[i]], wa = wc; if (ib2 > 0) { int w2 = W[ib2][i2[i]]; if (im == 0) wa = w2; else { wa = wc; wc = w2; } } for (int c = 0; c < 3; c++) o[4 * i + c] = (byte)((64 - wc) * e[s + c] + wc * e[s + 4 + c] + 32 >> 6); o[4 * i + 3] = ab > 0 ? (byte)((64 - wa) * e[s + 3] + wa * e[s + 7] + 32 >> 6) : (byte)255;
                if (rot > 0) (o[4 * i + rot - 1], o[4 * i + 3]) = (o[4 * i + 3], o[4 * i + rot - 1]);
            }
        }
    }
}
