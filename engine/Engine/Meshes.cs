using System; using System.Collections.Generic; using System.Linq; using System.Runtime.InteropServices; using UnityEngine; using UnityEngine.Rendering; using Object = UnityEngine.Object;
namespace Rcg
{
    /// <summary>Unity's packed vertex data: channels spread over several streams.</summary>
    public static unsafe class VertexData
    {
        public static int Size(int f) => f switch { 0 or 10 or 11 => 4, 1 or 4 or 5 or 8 or 9 => 2, _ => 1 };
        public static float Get(byte* p, int f) => f switch { 0 => *(float*)p, 1 => (float)*(Half*)p, 2 => *p / 255f, 3 => Math.Max(-1, *(sbyte*)p / 127f), 4 => *(ushort*)p / 65535f, 5 => Math.Max(-1, *(short*)p / 32767f), 6 => *p, 7 => *(sbyte*)p, 8 => *(ushort*)p, 9 => *(short*)p, 10 => *(uint*)p, _ => *(int*)p };
        static void Put(byte* p, int f, float v) { switch (f) { case 0: *(float*)p = v; break; case 1: *(Half*)p = (Half)v; break; case 2: *p = (byte)(Math.Clamp(v, 0, 1) * 255 + .5f); break; case 3: *(sbyte*)p = (sbyte)(v * 127); break; case 4: *(ushort*)p = (ushort)(Math.Clamp(v, 0, 1) * 65535 + .5f); break; case 5: *(short*)p = (short)(v * 32767); break; case 6: *p = (byte)v; break; case 8: *(ushort*)p = (ushort)v; break; case 10: *(uint*)p = (uint)v; break; case 11: *(int*)p = (int)v; break; } }
        public static Vector4[][] Read(ref Rd r, int[] dims, out int count, (byte[] b, int o)? outside = null)
        {
            count = r.I32(); int nch = r.Count(4); var c = new (int s, int o, int f, int d)[nch]; for (int i = 0; i < nch; i++) c[i] = (r.U8(), r.U8(), r.U8(), r.U8() & 15); int n = r.Count(); int at = r.o; r.o += n; r.Align(); var data = n > 0 ? r.b : outside?.b; if (n == 0 && outside is { } x) at = x.o;
            var res = new Vector4[14][]; if (data == null) return res; var stride = new int[8]; foreach (var k in c) if (k.d > 0) stride[k.s] = Math.Max(stride[k.s], k.o + (k.d * Size(k.f) + 3 & ~3)); var start = new int[8]; for (int i = 1; i < 8; i++) start[i] = start[i - 1] + stride[i - 1] * count + 15 & ~15;
            fixed (byte* p = data) for (int k = 0; k < nch && k < 14; k++) if (c[k].d > 0) { var v = res[k] = new Vector4[count]; dims[k] = c[k].d; int sz = Size(c[k].f); byte* q = p + at + start[c[k].s] + c[k].o; for (int i = 0; i < count; i++, q += stride[c[k].s]) { Vector4 e = k == 2 ? new(0, 0, 0, 1) : default; for (int d = 0; d < c[k].d; d++) e[d] = Get(q + d * sz, c[k].f); v[i] = e; } }
            return res;
        }
        public static void FromArray(Vector4[] dst, IntPtr src, int f, int dim, int start, int count) { int sz = Size(f), st = sz * dim; byte* p = (byte*)src + start * st; for (int i = 0; i < count && i < dst.Length; i++, p += st) { Vector4 e = default; for (int d = 0; d < dim; d++) e[d] = Get(p + d * sz, f); dst[i] = e; } }
        public static void ToArray(Vector4[] src, IntPtr dst, int f, int dim, int count) { int sz = Size(f), st = sz * dim; byte* p = (byte*)dst; for (int i = 0; i < count && i < src.Length; i++, p += st) for (int d = 0; d < dim; d++) Put(p + d * sz, f, src[i][d]); }
    }
    public sealed class NMesh : NAsset
    {
        public Vector4[][] ch = new Vector4[14][]; public int[] dims = new int[14]; public int count; public List<int[]> subs = new() { Array.Empty<int>() }; public List<MeshTopology> topo = new() { MeshTopology.Triangles }; public IndexFormat fmt; public Bounds bounds; public Matrix4x4[] bind = Array.Empty<Matrix4x4>(); public bool readable = true; public int version;
        public override void Parse(Rd r) { raw = r; lazy = true; }
        bool lazy;
        public NMesh Load()
        {
            if (!lazy) return this; lazy = false; var r = raw; raw = default; int ns = r.Count(); var sm = new (int first, int n, int topo, int basev)[ns]; for (int i = 0; i < ns; i++) { sm[i] = (r.I32(), r.I32(), r.I32(), r.I32()); r.o += 32; }
            r.o += 4 * 0; int nv = r.Count(40); r.o += nv * 40; int sh = r.Count(); for (int i = 0; i < sh; i++) { r.o += 8; r.Bool(); r.Bool(); r.Align(); } int nc = r.Count(); for (int i = 0; i < nc; i++) { r.Str(); r.o += 12; } r.Skip(4);
            bind = new Matrix4x4[r.Count(64)]; for (int i = 0; i < bind.Length; i++) { var m = new Matrix4x4(); for (int a = 0; a < 4; a++) for (int b = 0; b < 4; b++) m[a, b] = r.F(); bind[i] = m; }
            r.Skip(4); r.I32(); r.Skip(24); r.Skip(4); int comp = r.U8(); readable = r.Bool(); r.Bool(); r.Bool(); r.Align(); fmt = (IndexFormat)r.I32(); var ib = r.Bytes();
            // a big mesh keeps its vertices in a second file, named at the very end of the record
            (byte[], int)? outside = null; var t = r; for (int e = r.end; ;) { for (int q = e - 4; q > r.o && q > e - 200; q -= 4) { t.o = q; int n = t.I32(); if (n is > 4 and < 150 && (q + 4 + n + 3 & ~3) == e) { t.o = q - 12; long off = t.I64(); int size = t.I32(); string path = t.Str(); if (size > 0 && path.EndsWith(".resS")) { var b = new byte[size]; using var s = Assets.OpenFile(path); s.Position = off; s.ReadExactly(b); outside = (b, 0); } break; } } break; }
            ch = VertexData.Read(ref r, dims, out count, outside); if (comp != 0) Log.Info($"mesh {name} uses Unity's extra compression, which is not supported yet");
            subs.Clear(); topo.Clear(); foreach (var s in sm) { var a = new int[s.n]; for (int i = 0; i < s.n; i++) a[i] = s.basev + (fmt == IndexFormat.UInt16 ? BitConverter.ToUInt16(ib, s.first + 2 * i) : BitConverter.ToInt32(ib, s.first + 4 * i)); subs.Add(a); topo.Add((MeshTopology)s.topo); } Recalc(); return this;
        }
        public override Native Copy() { Load(); var n = (NMesh)base.Copy(); n.ch = ch.Select(c => (Vector4[])c?.Clone()).ToArray(); n.dims = (int[])dims.Clone(); n.subs = subs.Select(s => (int[])s.Clone()).ToList(); n.topo = new(topo); return n; }
        public void Recalc() { version++; var p = ch[0]; if (p == null || p.Length == 0) { bounds = default; return; } Vector3 a = p[0], b = a; foreach (Vector3 v in p) { a = Vector3.Min(a, v); b = Vector3.Max(b, v); } bounds = new Bounds((a + b) / 2, b - a); }
        public void Resize(int n) { count = n; for (int i = 0; i < 14; i++) if (ch[i] != null && ch[i].Length != n) Array.Resize(ref ch[i], n); }
        public static Color32 C(Vector4 v) => new((byte)(Math.Clamp(v.x, 0, 1) * 255 + .5f), (byte)(Math.Clamp(v.y, 0, 1) * 255 + .5f), (byte)(Math.Clamp(v.z, 0, 1) * 255 + .5f), (byte)(Math.Clamp(v.w, 0, 1) * 255 + .5f));
        /// <summary>Adds the mesh to the draw list. Vertices stay in object space unless a matrix is given.</summary>
        public void Emit(int sub, Matrix4x4? move = null, Color? tint = null)
        {
            Load(); if (sub >= subs.Count || topo[sub] != MeshTopology.Triangles || ch[0] == null) return; var idx = subs[sub]; int b = Draw.NV; Draw.Space(count, idx.Length); var V = Draw.V; Vector4[] p = ch[0], n = ch[1], t = ch[2], c = ch[3], u0 = ch[4], u1 = ch[5], u2 = ch[6]; var k = tint ?? new Color(1, 1, 1, 1);
            for (int i = 0; i < count; i++) { ref var d = ref V[b + i]; d.pos = p[i]; if (move is { } m) d.pos = Geo.Point(m, d.pos); Vector4 col = c != null ? c[i] : new(1, 1, 1, 1); if (tint != null) col = new(col.x * k.r, col.y * k.g, col.z * k.b, col.w * k.a); d.col = C(col); d.uv0 = u0 != null ? u0[i] : default; d.uv1 = u1 != null ? u1[i] : default; d.uv2 = u2 != null ? u2[i] : default; d.nor = n != null ? n[i] : new(0, 0, -1); d.tan = t != null ? t[i] : new(1, 0, 0, -1); }
            Draw.NV += count; var I = Draw.I; int o = Draw.NI; for (int i = 0; i < idx.Length; i++) I[o + i] = b + (idx[i] < count ? idx[i] : 0); Draw.NI += idx.Length;
        }
        /// <summary>The same data packed for a canvas, which keeps it after the game reuses the mesh.</summary>
        public (DV[] v, int[][] i) Pack() { int nv = Draw.NV, ni = Draw.NI; var r = new int[subs.Count][]; Emit(0); var v = new DV[count]; if (ch[0] != null) Array.Copy(Draw.V, nv, v, 0, Math.Min(count, Draw.NV - nv)); Draw.NV = nv; Draw.NI = ni; for (int s = 0; s < r.Length; s++) r[s] = (int[])subs[s].Clone(); return (v, r); }
    }
    [For("UnityEngine.Mesh")] public static unsafe class MeshCalls
    {
        static NMesh N(Mesh m) => Table.Get<NMesh>(m).Load();
        public static void Internal_Create(Mesh m) => Table.Add(m, new NMesh { cls = 43 });
        public static IndexFormat get_indexFormat(Mesh m) => N(m).fmt;
        public static void set_indexFormat(Mesh m, IndexFormat v) => N(m).fmt = v;
        public static uint GetIndexStartImpl(Mesh m, int sub) { uint n = 0; var s = N(m).subs; for (int i = 0; i < sub; i++) n += (uint)s[i].Length; return n; }
        public static uint GetIndexCountImpl(Mesh m, int sub) => (uint)N(m).subs[sub].Length;
        public static uint GetBaseVertexImpl(Mesh m, int sub) => 0;
        public static uint GetTotalIndexCount(Mesh m) => (uint)N(m).subs.Sum(s => s.Length);
        public static int[] GetTrianglesImpl(Mesh m, int sub, bool b) => (int[])N(m).subs[sub].Clone();
        public static int[] GetIndicesImpl(Mesh m, int sub, bool b) => (int[])N(m).subs[sub].Clone();
        public static void GetTrianglesNonAllocImpl(Mesh m, int[] v, int sub, bool b) => N(m).subs[sub].CopyTo(v, 0);
        public static void GetIndicesNonAllocImpl(Mesh m, int[] v, int sub, bool b) => N(m).subs[sub].CopyTo(v, 0);
        static void Sub(NMesh n, int c) { while (n.subs.Count < c) { n.subs.Add(Array.Empty<int>()); n.topo.Add(MeshTopology.Triangles); } if (n.subs.Count > c) { n.subs.RemoveRange(c, n.subs.Count - c); n.topo.RemoveRange(c, n.topo.Count - c); } }
        public static void SetIndicesImpl(Mesh m, int sub, MeshTopology t, IndexFormat f, Array a, int start, int size, bool bounds, int baseVertex)
        {
            var n = N(m); if (sub < 0) { Sub(n, 1); sub = 0; } if (n.subs.Count <= sub) Sub(n, sub + 1); var d = new int[size]; if (a is int[] q) for (int i = 0; i < size; i++) d[i] = q[start + i] + baseVertex; else if (a is ushort[] u) for (int i = 0; i < size; i++) d[i] = u[start + i] + baseVertex; n.subs[sub] = d; n.topo[sub] = t; n.version++; if (bounds) n.Recalc();
        }
        public static void SetIndicesNativeArrayImpl(Mesh m, int sub, MeshTopology t, IndexFormat f, IntPtr a, int start, int size, bool bounds, int baseVertex) { var n = N(m); if (n.subs.Count <= sub) Sub(n, sub + 1); var d = new int[size]; for (int i = 0; i < size; i++) d[i] = baseVertex + (f == IndexFormat.UInt16 ? ((ushort*)a)[start + i] : ((int*)a)[start + i]); n.subs[sub] = d; n.topo[sub] = t; if (bounds) n.Recalc(); }
        public static bool HasVertexAttribute(Mesh m, VertexAttribute a) => N(m).ch[(int)a] != null;
        public static int GetVertexAttributeDimension(Mesh m, VertexAttribute a) => N(m).dims[(int)a];
        public static VertexAttributeFormat GetVertexAttributeFormat(Mesh m, VertexAttribute a) => a == VertexAttribute.Color ? VertexAttributeFormat.UNorm8 : VertexAttributeFormat.Float32;
        static void Put(Mesh m, VertexAttribute a, VertexAttributeFormat f, int dim, IntPtr p, int start, int count)
        {
            var n = N(m); int c = (int)a; if (count == 0 && c != 0) { n.ch[c] = null; n.dims[c] = 0; return; } if (c == 0) n.Resize(count); else if (count != n.count) { if (n.count != 0) { Log.Info($"mesh {n.name}: {a} has {count} values for {n.count} vertices"); return; } n.Resize(count); }
            if (n.ch[c] == null || n.ch[c].Length != count) n.ch[c] = new Vector4[count]; n.dims[c] = dim; VertexData.FromArray(n.ch[c], p, (int)f, dim, start, count); n.version++; if (c == 0) n.Recalc();
        }
        public static void SetArrayForChannelImpl(Mesh m, VertexAttribute a, VertexAttributeFormat f, int dim, Array v, int size, int start, int count, MeshUpdateFlags flags) { if (v == null) { Put(m, a, f, dim, IntPtr.Zero, 0, 0); return; } var h = GCHandle.Alloc(v, GCHandleType.Pinned); try { Put(m, a, f, dim, h.AddrOfPinnedObject(), start, count); } finally { h.Free(); } }
        public static void SetNativeArrayForChannelImpl(Mesh m, VertexAttribute a, VertexAttributeFormat f, int dim, IntPtr v, int size, int start, int count, MeshUpdateFlags flags) => Put(m, a, f, dim, v, start, count);
        public static Array GetAllocArrayFromChannelImpl(Mesh m, VertexAttribute a, VertexAttributeFormat f, int dim)
        {
            var n = N(m); var s = n.ch[(int)a]; int c = s == null ? 0 : n.count; Array r = f == VertexAttributeFormat.UNorm8 ? new Color32[c] : a == VertexAttribute.Color ? new Color[c] : dim == 2 ? new Vector2[c] : dim == 3 ? new Vector3[c] : new Vector4[c]; if (c > 0) GetArrayFromChannelImpl(m, a, f, dim, r); return r;
        }
        public static void GetArrayFromChannelImpl(Mesh m, VertexAttribute a, VertexAttributeFormat f, int dim, Array v) { var n = N(m); if (n.ch[(int)a] == null) return; var h = GCHandle.Alloc(v, GCHandleType.Pinned); try { VertexData.ToArray(n.ch[(int)a], h.AddrOfPinnedObject(), (int)f, dim, Math.Min(n.count, v.Length)); } finally { h.Free(); } }
        public static bool get_isReadable(Mesh m) => true;
        public static bool get_canAccess(Mesh m) => true;
        public static int get_vertexCount(Mesh m) => N(m).count;
        public static int get_subMeshCount(Mesh m) => N(m).subs.Count;
        public static void set_subMeshCount(Mesh m, int v) => Sub(N(m), v);
        public static void ClearImpl(Mesh m, bool keep) { var n = N(m); Array.Clear(n.ch); Array.Clear(n.dims); n.count = 0; n.subs = new() { Array.Empty<int>() }; n.topo = new() { MeshTopology.Triangles }; n.version++; n.bounds = default; }
        public static void RecalculateBoundsImpl(Mesh m, MeshUpdateFlags f) => N(m).Recalc();
        public static void RecalculateNormalsImpl(Mesh m, MeshUpdateFlags f)
        {
            var n = N(m); if (n.ch[0] == null) return; var r = new Vector3[n.count]; var p = n.ch[0]; foreach (var s in n.subs) for (int i = 0; i + 2 < s.Length; i += 3) { Vector3 a = p[s[i]], b = p[s[i + 1]], c = p[s[i + 2]], x = Vector3.Cross(b - a, c - a); r[s[i]] += x; r[s[i + 1]] += x; r[s[i + 2]] += x; } n.ch[1] = r.Select(v => (Vector4)v.normalized).ToArray(); n.dims[1] = 3;
        }
        public static void get_bounds_Injected(Mesh m, ref Bounds r) => r = N(m).bounds;
        public static void set_bounds_Injected(Mesh m, ref Bounds v) => N(m).bounds = v;
        public static MeshTopology GetTopologyImpl(Mesh m, int sub) => N(m).topo[sub];
        public static Matrix4x4[] get_bindposes(Mesh m) => N(m).bind;
        public static void set_bindposes(Mesh m, Matrix4x4[] v) => N(m).bind = v;
        public static void CombineMeshesImpl(Mesh m, CombineInstance[] c, bool merge, bool useMatrices, bool light)
        {
            var n = N(m); var v = new List<Vector4>[14]; var s = new List<int[]>(); int b = 0; foreach (var x in c) { if (!Table.Alive(x.mesh)) continue; var o = N(x.mesh); for (int k = 0; k < 14; k++) if (o.ch[k] != null) { v[k] ??= new(); while (v[k].Count < b) v[k].Add(default); n.dims[k] = o.dims[k]; foreach (var e in o.ch[k]) v[k].Add(useMatrices && k == 0 ? (Vector4)Geo.Point(x.transform, e) : useMatrices && k == 1 ? (Vector4)Geo.Dir(x.transform, e).normalized : e); } s.Add(o.subs[x.subMeshIndex].Select(i => i + b).ToArray()); b += o.count; }
            n.count = b; for (int k = 0; k < 14; k++) { if (v[k] != null) while (v[k].Count < b) v[k].Add(default); n.ch[k] = v[k]?.ToArray(); } n.subs = merge ? new() { s.SelectMany(q => q).ToArray() } : s; n.topo = n.subs.Select(_ => MeshTopology.Triangles).ToList(); n.Recalc();
        }
    }

    /// <summary>Pictures packed together by the game's build: where each sprite sits in the shared texture.</summary>
    public static class Atlas
    {
        public sealed class Entry { public (SFile f, long p) tex; public Rect rect; public Vector2 offset; public Vector4 ut; public uint settings; }
        static readonly Dictionary<(SFile, long), Dictionary<(long, long, long), Entry>> all = new();
        public static Entry Find((SFile f, long p) a, (long, long, long) key)
        {
            if (!all.TryGetValue(a, out var d))
            {
                all[a] = d = new(); if (!a.f.Has(a.p)) return null; var r = a.f.Read(a.p); string name = r.Str(); r.Skip(12); for (int i = r.Count(); i > 0; i--) r.Str();
                for (int i = r.Count(); i > 0; i--) { var k = (r.I64(), r.I64(), r.I64()); var e = new Entry { tex = r.Ref() }; r.Ref(); e.rect = new(r.F(), r.F(), r.F(), r.F()); e.offset = r.V2(); r.V2(); e.ut = r.V4(); r.F(); e.settings = (uint)r.I32(); for (int j = r.Count(); j > 0; j--) { r.Ref(); r.Str(); } d[k] = e; if ((e.settings >> 2 & 15) != 0) Log.Info($"[atlas] {name}: a picture is turned by {e.settings >> 2 & 15}"); }
                r.Str(); r.Bool(); r.Align(); if (r.o != r.end) Log.Info($"[atlas] {name}: {r.end - r.o} bytes left");
            }
            return d.GetValueOrDefault(key);
        }
    }
    public sealed class NSprite : NAsset
    {
        public Rect rect, texRect; public Vector2 pivot, offset; public Vector4 border; public float ppu = 100; public Object tex; public Vector2[] v = Array.Empty<Vector2>(), uv = Array.Empty<Vector2>(); public ushort[] idx = Array.Empty<ushort>(); public List<Vector2[]> physics = new(); public Bounds bounds; (SFile f, long p) atlas; Rd lazy; bool pending; (long, long, long) key;
        public override void Parse(Rd r)
        {
            rect = R(ref r); offset = r.V2(); border = r.V4(); ppu = r.F(); pivot = r.V2(); r.I32(); r.Bool(); r.Align(); key = (r.I64(), r.I64(), r.I64()); for (int i = r.Count(); i > 0; i--) r.Str(); atlas = r.Ref(); tex = r.Obj(); r.Obj(); for (int i = r.Count(); i > 0; i--) { r.o += 12; r.Str(); } lazy = r; pending = true;
        }
        static Rect R(ref Rd r) => new(r.F(), r.F(), r.F(), r.F());
        public NSprite Load()
        {
            if (!pending) return this; pending = false; var r = lazy; lazy = default; int ns = r.Count(); r.o += ns * 48; var ib = r.Bytes(); idx = new ushort[ib.Length / 2]; Buffer.BlockCopy(ib, 0, idx, 0, idx.Length * 2); var c = VertexData.Read(ref r, new int[14], out int n); r.Skip(64); texRect = R(ref r); offset = r.V2(); r.V2(); r.I32(); var ut = r.V4(); r.F();
            if (tex is null && atlas.p != 0 && Atlas.Find(atlas, key) is { } e) { tex = Assets.Get(e.tex.f, e.tex.p); texRect = e.rect; offset = e.offset; ut = e.ut; }
            for (int i = r.Count(4); i > 0; i--) { var p = new Vector2[r.Count(8)]; for (int k = 0; k < p.Length; k++) p[k] = r.V2(); physics.Add(p); } v = c[0]?.Select(x => (Vector2)x).ToArray() ?? v; uv = new Vector2[v.Length]; if (Tex is { } tx) for (int i = 0; i < v.Length; i++) uv[i] = new((v[i].x * ut.x + ut.y) / tx.w, (v[i].y * ut.z + ut.w) / tx.h); Measure(); return this;
        }
        public void Measure() { if (v.Length == 0) return; Vector2 a = v[0], b = a; foreach (var p in v) { a = Vector2.Min(a, p); b = Vector2.Max(b, p); } bounds = new Bounds((a + b) / 2, (Vector3)(b - a) + new Vector3(0, 0, .2f)); }
        public NTex Tex => NTex.Of(tex);
        public static NSprite Of(Object o) => Table.Alive(o) ? Table.Get<NSprite>(o).Load() : null;
        public void Quad() { var t = Tex; float x0 = -pivot.x * rect.width / ppu, y0 = -pivot.y * rect.height / ppu, x1 = x0 + rect.width / ppu, y1 = y0 + rect.height / ppu; v = new Vector2[] { new(x0, y1), new(x1, y1), new(x0, y0), new(x1, y0) }; uv = new Vector2[] { new(rect.xMin / t.w, rect.yMax / t.h), new(rect.xMax / t.w, rect.yMax / t.h), new(rect.xMin / t.w, rect.yMin / t.h), new(rect.xMax / t.w, rect.yMin / t.h) }; idx = new ushort[] { 0, 1, 2, 2, 1, 3 }; texRect = rect; Measure(); }
    }
    [For("UnityEngine.Sprite")] public static class SpriteCalls
    {
        static NSprite N(Sprite s) => Table.Get<NSprite>(s).Load();
        public static int GetPackingMode(Sprite s) => 1;
        public static int GetPacked(Sprite s) => 0;
        public static int GetPackingRotation(Sprite s) => 0;
        public static Texture2D get_texture(Sprite s) => N(s).tex as Texture2D;
        public static Texture2D get_associatedAlphaSplitTexture(Sprite s) => null;
        public static float get_pixelsPerUnit(Sprite s) => N(s).ppu;
        public static float get_spriteAtlasTextureScale(Sprite s) => 1;
        public static Vector2[] get_vertices(Sprite s) => (Vector2[])N(s).v.Clone();
        public static ushort[] get_triangles(Sprite s) => (ushort[])N(s).idx.Clone();
        public static Vector2[] get_uv(Sprite s) => (Vector2[])N(s).uv.Clone();
        public static int GetPhysicsShapeCount(Sprite s) => N(s).physics.Count;
        public static int Internal_GetPhysicsShapePointCount(Sprite s, int i) => N(s).physics[i].Length;
        public static void GetPhysicsShapeImpl(Sprite s, int i, List<Vector2> l) { l.Clear(); l.AddRange(N(s).physics[i]); }
        public static void GetTextureRect_Injected(Sprite s, ref Rect r) => r = N(s).texRect;
        public static void GetTextureRectOffset_Injected(Sprite s, ref Vector2 r) => r = N(s).offset;
        public static void GetOuterUVs_Injected(Sprite s, ref Vector4 r) { var n = N(s); var t = n.Tex; if (t == null) return; r = new(n.texRect.xMin / t.w, n.texRect.yMin / t.h, n.texRect.xMax / t.w, n.texRect.yMax / t.h); }
        public static void GetInnerUVs_Injected(Sprite s, ref Vector4 r) { var n = N(s); var t = n.Tex; if (t == null) return; var p = Pad(n); r = new((n.texRect.xMin + Math.Max(0, n.border.x - p.x)) / t.w, (n.texRect.yMin + Math.Max(0, n.border.y - p.y)) / t.h, (n.texRect.xMax - Math.Max(0, n.border.z - p.z)) / t.w, (n.texRect.yMax - Math.Max(0, n.border.w - p.w)) / t.h); }
        static Vector4 Pad(NSprite n) => new(n.offset.x, n.offset.y, n.rect.width - n.texRect.width - n.offset.x, n.rect.height - n.texRect.height - n.offset.y);
        public static void GetPadding_Injected(Sprite s, ref Vector4 r) => r = Pad(N(s));
        public static void get_bounds_Injected(Sprite s, ref Bounds r) => r = N(s).bounds;
        public static void get_rect_Injected(Sprite s, ref Rect r) => r = N(s).rect;
        public static void get_border_Injected(Sprite s, ref Vector4 r) => r = N(s).border;
        public static void get_pivot_Injected(Sprite s, ref Vector2 r) { var n = N(s); r = new(n.rect.width * n.pivot.x, n.rect.height * n.pivot.y); }
        public static Sprite CreateSprite_Injected(Texture2D t, ref Rect rect, ref Vector2 pivot, float ppu, uint extrude, SpriteMeshType type, ref Vector4 border, bool shape) { var o = (Sprite)Life.Blank(typeof(Sprite)); var n = Table.Add(o, new NSprite { cls = 213, tex = t, rect = rect, pivot = pivot, ppu = ppu, border = border }); n.Quad(); return o; }
    }
    [For("UnityEngine.MeshFilter")] public static class MeshFilterCalls
    {
        static NFilter N(MeshFilter f) => Table.Get<NFilter>(f);
        public static Mesh get_sharedMesh(MeshFilter f) => N(f).mesh as Mesh;
        public static void set_sharedMesh(MeshFilter f, Mesh m) { N(f).mesh = m; N(f).own = false; }
        public static Mesh get_mesh(MeshFilter f) { var n = N(f); if (n.own && Table.Alive(n.mesh)) return (Mesh)n.mesh; Mesh m; if (Table.Alive(n.mesh)) { m = (Mesh)Life.Blank(typeof(Mesh)); var c = Table.Get<NMesh>(n.mesh).Copy(); c.name = Table.Get(n.mesh).name + " Instance"; Table.Add(m, c); } else { m = (Mesh)Life.Blank(typeof(Mesh)); Table.Add(m, new NMesh { cls = 43 }); } n.mesh = m; n.own = true; return m; }
        public static void set_mesh(MeshFilter f, Mesh m) { N(f).mesh = m; N(f).own = true; }
    }
    public sealed class NFilter : NComponent { public Object mesh; public bool own; public override void Parse(Rd r) => mesh = r.Obj(); }
}
