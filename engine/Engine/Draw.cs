using System; using System.Collections.Generic; using System.Linq; using System.Runtime.CompilerServices; using System.Runtime.InteropServices; using UnityEngine; using UnityEngine.Rendering; using Object = UnityEngine.Object;
namespace Rcg
{
    [StructLayout(LayoutKind.Sequential)] public struct DV { public Vector3 pos; public Color32 col; public Vector4 uv0, uv1, uv2; public Vector3 nor; public Vector4 tan; public const int Size = 92; }

    /// <summary>One translated shader variant with its constant buffer layout.</summary>
    public sealed class Program
    {
        public struct Item { public int id, off, bytes, count; public bool matrix, isInt, texel; }
        public sealed class Block { public uint bind; public int size; public Item[] items; }
        public uint gl; public ShaderFile.Pass pass; public Block[] blocks; public (int loc, int id, string def)[] tex; public bool failed;
        static Params Local(ShaderFile s, uint rec)
        {
            var q = new Params(); var r = s.Record(rec); var b = r.Array; int o = r.Offset + 4; int I() { o += 4; return BitConverter.ToInt32(b, o - 4); } string S() { int n = I(); var t = System.Text.Encoding.UTF8.GetString(b, o, n); o += n + 3 & ~3; return t; }
            ShaderFile.Var V() { var v = new ShaderFile.Var { name = S(), type = I(), rows = I(), cols = I(), matrix = I() != 0, array = I(), index = I() }; return v; }
            for (int g = I(); g > 0; g--) { var c = new ShaderFile.CB { name = S(), size = I() }; for (int n = I(); n > 0; n--) c.vars.Add(V()); for (int n = I(); n > 0; n--) { S(); I(); I(); I(); for (int k = I(); k > 0; k--) V(); } if (c.name.Length > 0) q.cbs.Add(c); }
            for (int n = I(); n > 0; n--) { string name = S(); int type = I(), index = I(), extra = I(); if (type == 0) { I(); q.tex.Add(new ShaderFile.Tex { name = name, index = index, sampler = extra }); } else if (type == 1) q.binds.Add((name, index)); } return q;
        }
        sealed class Params { public List<ShaderFile.CB> cbs = new(); public List<ShaderFile.Tex> tex = new(); public List<(string name, int index)> binds = new(); }
        static ReadOnlySpan<byte> Code(ShaderFile s, uint i) { var r = s.Record(i).AsSpan(); int at = r.IndexOf("DXBC"u8); return at < 0 ? default : r[at..]; }
        static ShaderFile.Sub Pick(ShaderFile s, ShaderFile.Prog g, HashSet<string> kw)
        {
            ShaderFile.Sub best = null; int score = int.MinValue; foreach (var u in g.subs) { int v = 0; foreach (int k in u.keywords) v += kw.Contains(s.keywords[k]) ? 1 : -100; if (v > score) { score = v; best = u; } } return best;
        }
        public static Program Make(ShaderFile s, ShaderFile.Pass p, HashSet<string> kw)
        {
            var r = new Program { pass = p }; var vs = Pick(s, p.progs[0], kw); var fs = Pick(s, p.progs[1], kw);
            try
            {
                var x = new Dxbc(Code(s, vs.blob), false); var y = new Dxbc(Code(s, fs.blob), true); string ft = y.Translate(null), vt = x.Translate(y.flat); r.gl = Gl.Link(Gl.Compile(0x8B31, vt), Gl.Compile(0x8B30, ft)); var bl = new List<Block>(); var tx = new List<(int, int, string)>();
                Gl.UseProgram(r.gl);
                foreach (var (code, sub, prog, stage, at) in new[] { (x, vs, p.progs[0], "V", 0u), (y, fs, p.progs[1], "P", 8u) })
                {
                    var l = Local(s, sub.paramBlob); var binds = prog.common.binds.Concat(l.binds).ToList(); if (binds.Count == 0) for (int i = 0; i < l.cbs.Count; i++) binds.Add((l.cbs[i].name, i));
                    foreach (var (slot, regs) in code.cbs)
                    {
                        uint bi = Gl.GetUniformBlockIndex(r.gl, $"{stage}CB{slot}"); if (bi == 0xFFFFFFFF) continue; Gl.UniformBlockBinding(r.gl, bi, at + (uint)slot); string cb = binds.Find(b => b.index == slot).name; var items = new Dictionary<int, Item>();
                        foreach (var c in prog.common.cbs.Concat(l.cbs).Where(c => c.name == cb)) foreach (var v in c.vars) { int n = Math.Max(1, v.array), el = v.matrix ? 64 : v.cols * 4; if (v.index >= regs * 16) continue; bool texel = v.name.EndsWith("_TexelSize"); items[v.index] = new Item { id = Ids.Of(texel ? v.name[..^10] : v.name), off = v.index, bytes = Math.Min(el, regs * 16 - v.index), count = n, matrix = v.matrix, isInt = v.type == 1, texel = texel }; }
                        if (cb == null) Log.Info($"[shader] {s.name}: constant buffer {slot} has no name"); bl.Add(new Block { bind = at + (uint)slot, size = regs * 16, items = items.Values.ToArray() });
                    }
                    foreach (var (t, sm, c) in code.samplers)
                    {
                        string un = $"t{t}s{(sm < 0 ? "x" : sm.ToString())}{(c ? "c" : "")}"; int loc = Gl.GetUniformLocation(r.gl, un); if (loc < 0) continue; var m = prog.common.tex.Concat(l.tex).FirstOrDefault(q => q.index == t); string tn = m?.name ?? ""; Gl.Uniform1i(loc, tx.Count); tx.Add((loc, Ids.Of(tn), s.props.Find(q => q.name == tn)?.tex ?? ""));
                    }
                }
                r.blocks = bl.ToArray(); r.tex = tx.ToArray();
            }
            catch (Exception e) { Log.Error($"shader {s.name} {string.Join(" ", kw)}", e); r.failed = true; }
            return r;
        }
    }

    public struct State { public bool blend; public uint src, dst, srcA, dstA, op, opA; public byte mask; public int cull; public uint ztest; public bool zwrite; public float offF, offU; public bool stencil; public uint sComp, sPass, sFail, sZ; public int sRef; public uint sRead, sWrite; }

    /// <summary>Collects everything to draw, then sends it to the graphics chip in one go.</summary>
    public static unsafe class Draw
    {
        struct Cmd { public Program prog; public State st; public int first, count, ub, texAt; public NMat mat; public Props mpb; public NTex main; public int stamp; public Rect clip; public bool scissor; }
        public static DV[] V = new DV[65536]; public static int[] I = new int[131072]; public static int NV, NI; static byte[] ub = new byte[1 << 20]; static int nub; static NTex[] texs = new NTex[4096]; static int ntex; static Cmd[] cmds = new Cmd[2048]; static int nc;
        static uint vao, vbo, ibo, ubo; static int align = 256; public static NTex Screen, Active; static NTex bound; public static int Stamp, Calls, Verts; public static NMat NowMaterial; public static int NowPass; static readonly List<Action> later = new();
        public static Rect? View; public static Props Over; public static Dictionary<string, int> Skipped = new();
        static readonly int o2w = Ids.Of("unity_ObjectToWorld"), w2o = Ids.Of("unity_WorldToObject"), mainTex = Ids.Of("_MainTex"), rendererColor = Ids.Of("_RendererColor"), flip = Ids.Of("_Flip");
        public static void Later(Action a) => later.Add(a);
        public static void Init(int w, int h)
        {
            string ext = ""; int n = Gl.Int(0x821D); for (uint i = 0; i < n; i++) ext += Gl.Ext(i) + " "; NTex.S3tc = ext.Contains("texture_compression_s3tc"); NTex.Bptc = ext.Contains("texture_compression_bptc"); NTex.Rgtc = ext.Contains("texture_compression_rgtc"); Log.Info($"[graphics] {Gl.Str(0x1F01)}, {Gl.Str(0x1F02)}, {w}x{h}, BC1/3 {NTex.S3tc}, BC7 {NTex.Bptc}");
            align = Math.Max(16, Gl.Int(0x8A34)); vao = Gl.Gen(3); vbo = Gl.Gen(0); ibo = Gl.Gen(0); ubo = Gl.Gen(0); Gl.BindVertexArray(vao); Gl.BindBuffer(0x8892, vbo); Gl.BindBuffer(0x8893, ibo);
            void A(uint i, int c, uint t, byte nrm, int o) { Gl.EnableVertexAttribArray(i); Gl.VertexAttribPointer(i, c, t, nrm, DV.Size, o); } A(0, 3, 0x1406, 0, 0); A(3, 4, 0x1401, 1, 12); A(4, 4, 0x1406, 0, 16); A(5, 4, 0x1406, 0, 32); A(6, 4, 0x1406, 0, 48); A(1, 3, 0x1406, 0, 64); A(2, 4, 0x1406, 0, 76);
            Gl.Enable(0x8D69); Resize(w, h); var g = ShaderCalls.Global; g.Set(rendererColor, Vector4.one); g.Set(flip, Vector4.one); g.Set(Ids.Of("unity_LODFade"), Vector4.one); g.Set(Ids.Of("unity_WorldTransformParams"), new Vector4(0, 0, 0, 1)); g.Set(Ids.Of("_ClipRect"), new Vector4(-32767, -32767, 32767, 32767)); g.Set(Ids.Of("unity_FogParams"), new Vector4(0, 0, 0, 1)); g.Set(Ids.Of("unity_GUIZTestMode"), new Vector4(4, 4, 4, 4));
        }
        public static void Resize(int w, int h) { Screen?.Release(); if (Screen == null) { var t = (RenderTexture)Life.Blank(typeof(RenderTexture)); RenderTextureCalls.Internal_Create(t); Screen = Table.Get<NTex>(t); Screen.name = "Screen"; } Screen.w = w; Screen.h = h; Screen.depthBits = 24; ScreenSize = (w, h); }
        public static (int w, int h) ScreenSize = (1920, 1080);
        public static bool Ready => vao != 0;
        public static void SetTarget(NTex t) { if (t == Active) return; Flush(); Active = t; bound = null; }
        public static void TargetChanged() => bound = null;
        static void BindTarget() { var t = Active ?? Screen; if (bound == t) return; t.Create(); bound = t; Gl.BindFramebuffer(0x8D40, t.fbo); var v = View ?? new Rect(0, 0, t.w, t.h); Gl.Viewport((int)v.x, (int)v.y, (int)v.width, (int)v.height); }
        public static void SetView(Rect? v) { if (Nullable.Equals(v, View)) return; Flush(); View = v; bound = null; }
        public static void Clear(bool color, bool depth, Color c)
        {
            Flush(); BindTarget(); uint m = 0; if (color) { Gl.ColorMask(1, 1, 1, 1); Gl.ClearColor(c.r, c.g, c.b, c.a); m |= 0x4000; } if (depth) { Gl.DepthMask(1); Gl.ClearDepthf(0); Gl.StencilMask(255); Gl.ClearStencil(0); m |= 0x500; }
            if (View is { } v) { Gl.Enable(0xC11); Gl.Scissor((int)v.x, (int)v.y, (int)v.width, (int)v.height); } else Gl.Disable(0xC11); if (m != 0) Gl.Clear(m);
        }
        public static void Space(int v, int i) { if (NV + v > V.Length) Array.Resize(ref V, Math.Max(V.Length * 2, NV + v)); if (NI + i > I.Length) Array.Resize(ref I, Math.Max(I.Length * 2, NI + i)); }
        public static void ObjectMatrix(in Matrix4x4 m, bool identity = false) { if (identity && wasIdentity) return; wasIdentity = identity; var g = ShaderCalls.Global; g.Set(o2w, m); g.Set(w2o, identity ? m : Geo.Inverse(m)); Stamp++; }
        static bool wasIdentity;
        static readonly HashSet<string> skip = new(StringComparer.OrdinalIgnoreCase) { "ForwardAdd", "ShadowCaster", "Deferred", "PrePassBase", "PrePassFinal", "Meta", "MotionVectors", "Vertex", "VertexLM", "VertexLMRGBM", "VertexLit", "Picking", "SceneSelectionPass" };
        static readonly HashSet<string> kwTemp = new(); static readonly Dictionary<string, string> joined = new();
        static float F(in ShaderFile.FV v, NMat m, Props mpb) { int id = v.id; if (id == 0) return v.v; return (mpb?.Get(id) ?? m.Get(id) ?? ShaderCalls.Global.Get(id))?.v.x ?? v.v; }

        /// <summary>Queues the indices added since <paramref name="first"/> with a material. Neighbours that share everything become one draw call.</summary>
        public static void Add(int first, NMat mat, Props mpb = null, NTex main = null, int onlyPass = -1, string extraKey = null, int mask = 0)
        {
            int count = NI - first; if (count <= 0) return; if (mat == null || mat.Sh is not { } sh) { NI = first; return; }
            if (nc > 0 && onlyPass < 0) { ref var l = ref cmds[nc - 1]; if (l.mat == mat && l.mpb == mpb && mpb == null && l.main == main && l.stamp == Stamp && l.first + l.count == first && l.st.sRef == (l.st.sRef) && lastKey == extraKey && lastMask == mask && single) { l.count += count; return; } }
            lastKey = extraKey; lastMask = mask; var f = sh.File; if (f.subs.Count == 0) { NI = first; return; } var sub = f.subs[0]; int drawn = 0;
            for (int i = 0; i < sub.passes.Count; i++)
            {
                var p = sub.passes[i]; if (p.type != 0) continue; if (onlyPass >= 0 ? i != onlyPass : p.tags.TryGetValue("LIGHTMODE", out var lm) && skip.Contains(lm) || p.tags.TryGetValue("LightMode", out lm) && skip.Contains(lm)) continue;
                if (mat.progs == null || mat.progs.Length != sub.passes.Count || !ReferenceEquals(mat.progSh, sh) || mat.progExtra != extraKey) { mat.progs = new Program[sub.passes.Count]; mat.vals = null; mat.progSh = sh; mat.progExtra = extraKey; } var prog = mat.progs[i]; if (prog == null) { var key = (i, mat.Key + "|" + extraKey); if (!sh.programs.TryGetValue(key, out prog)) { kwTemp.Clear(); foreach (var k in mat.kw) kwTemp.Add(k); if (extraKey != null) foreach (var k in extraKey.Split(' ')) kwTemp.Add(k); foreach (var k in ShaderCalls.Keywords) kwTemp.Add(k); kwTemp.Add("DIRECTIONAL"); sh.programs[key] = prog = Program.Make(f, p, kwTemp); } mat.progs[i] = prog; } if (prog.failed) continue; var vals = Values(mat, prog, i, sub.passes.Count); int vi = 0;
                if (nc == cmds.Length) Array.Resize(ref cmds, nc * 2); ref var c = ref cmds[nc++]; c = new Cmd { prog = prog, first = first, count = count, mat = mat, mpb = mpb, main = main, stamp = Stamp, texAt = ntex, ub = nub }; c.st = mpb == null ? Keep(p.state, mat, i) : Resolve(p.state, mat, mpb); if (mask != 0) Mask(ref c.st, mask);
                foreach (var (_, id, def) in prog.tex) { var val = vals[vi++]; if (ntex == texs.Length) Array.Resize(ref texs, ntex * 2); NTex t = id == mainTex && main != null ? (mpb != null && NTex.Of(mpb.Get(id)?.tex) is { name: "Film" } film ? film : main) : NTex.Of(mpb?.Get(id)?.tex) ?? NTex.Of(val?.tex) ?? NTex.Of(ShaderCalls.Global.Get(id)?.tex) ?? Default(def); texs[ntex++] = t; }
                foreach (var b in prog.blocks) { int at = nub; nub += b.size + align - 1 & -align; if (nub > ub.Length) Array.Resize(ref ub, Math.Max(ub.Length * 2, nub)); Array.Clear(ub, at, b.size); Fill(b, at, mat, mpb, main, vals, ref vi); } drawn++;
            }
            single = drawn == 1; if (drawn == 0) NI = first;
        }
        static bool single; static string lastKey; static int lastMask;
        static void Mask(ref State s, int m) { s.stencil = true; s.sRead = 255; s.sWrite = 255; s.sZ = 0; s.sFail = 0; switch (m) { case 1: s.sRef = 1; s.sComp = 4; s.sPass = 0; break; case 2: s.sRef = 1; s.sComp = 5; s.sPass = 0; break; case 3: s.sRef = 1; s.sComp = 8; s.sPass = 3; s.mask = 0; break; case 4: s.sRef = 1; s.sComp = 8; s.sPass = 4; s.mask = 0; break; } }
        static NTex Default(string d) => NTex.Of(d switch { "black" => Texture2DCalls.get_blackTexture(), "gray" or "grey" => Texture2DCalls.get_grayTexture(), "bump" => Texture2DCalls.get_normalTexture(), "red" => Texture2DCalls.get_redTexture(), _ => Texture2DCalls.get_whiteTexture() });
        public sealed class Kept { public State st; public Props.Val[] from; public float[] was; }
        /// <summary>A pass's blend and depth state for a material, worked out again only when a value it was made from has changed.</summary>
        static State Keep(ShaderFile.State s, NMat m, int pass)
        {
            var k = m.kept[pass]; if (k != null) { int n = 0; while (n < k.from.Length && k.from[n].v.x == k.was[n]) n++; if (n == k.from.Length) return k.st; }
            var l = new List<Props.Val>(); void A(in ShaderFile.FV v) { if (v.id != 0 && (m.Get(v.id) ?? ShaderCalls.Global.Get(v.id)) is { } e) l.Add(e); } var r = s.blend[0]; A(r.src); A(r.dst); A(r.srcA); A(r.dstA); A(r.op); A(r.opA); A(r.mask); A(s.cull); A(s.ztest); A(s.zwrite); A(s.offF); A(s.offU); A(s.sRef); A(s.sRead); A(s.sWrite); A(s.op.comp); A(s.op.pass); A(s.op.fail); A(s.op.zfail);
            k = new Kept { st = Resolve(s, m, null), from = l.ToArray(), was = l.ConvertAll(v => v.v.x).ToArray() }; m.kept[pass] = k; return k.st;
        }
        static State Resolve(ShaderFile.State s, NMat m, Props b)
        {
            float G(in ShaderFile.FV v) => F(v, m, b); var r = s.blend[0]; var o = new State { src = (uint)G(r.src), dst = (uint)G(r.dst), srcA = (uint)G(r.srcA), dstA = (uint)G(r.dstA), op = (uint)G(r.op), opA = (uint)G(r.opA), mask = (byte)G(r.mask), cull = (int)G(s.cull), ztest = (uint)G(s.ztest), zwrite = G(s.zwrite) != 0, offF = G(s.offF), offU = G(s.offU), sRef = (int)G(s.sRef), sRead = (uint)G(s.sRead), sWrite = (uint)G(s.sWrite), sComp = (uint)G(s.op.comp), sPass = (uint)G(s.op.pass), sFail = (uint)G(s.op.fail), sZ = (uint)G(s.op.zfail) };
            o.blend = o.src != 1 || o.dst != 0 || o.srcA != 1 || o.dstA != 0 || o.op != 0; o.stencil = o.sComp != 8 && o.sComp != 0 || o.sPass != 0 || o.sFail != 0 || o.sZ != 0; return o;
        }
        /// <summary>The stored values a program reads from a material or from the shared settings. They are looked up once and again only when either gets a new name.</summary>
        static Props.Val[] Values(NMat m, Program prog, int pass, int passes)
        {
            var g = ShaderCalls.Global; if (m.vals == null || m.valP != m.p || m.valA != m.p.adds || m.valG != g.adds) { m.vals = new Props.Val[passes][]; m.kept = new Kept[passes]; m.valP = m.p; m.valA = m.p.adds; m.valG = g.adds; } if (m.vals[pass] is { } q) return q; var l = new List<Props.Val>();
            foreach (var (_, id, _) in prog.tex) l.Add(m.Get(id) ?? g.Get(id)); foreach (var b in prog.blocks) foreach (var i in b.items) l.Add(m.Get(i.id) ?? g.Get(i.id)); return m.vals[pass] = l.ToArray();
        }
        static void Fill(Program.Block b, int at, NMat mat, Props mpb, NTex main, Props.Val[] vals, ref int vi)
        {
            fixed (byte* p = &ub[at])
                foreach (ref readonly var i in b.items.AsSpan())
                {
                    var val = vals[vi++]; if (i.texel) { var t = i.id == mainTex && main != null ? main : NTex.Of(mpb?.Get(i.id)?.tex) ?? NTex.Of(mat.Get(i.id)?.tex); var v = t == null ? new Vector4(.25f, .25f, 4, 4) : new Vector4(1f / t.w, 1f / t.h, t.w, t.h); Unsafe.CopyBlockUnaligned(p + i.off, &v, (uint)i.bytes); continue; }
                    var e = Over?.Get(i.id) ?? mpb?.Get(i.id) ?? val; if (e == null) { var n = Ids.Name(i.id); if (Skipped.TryAdd(n, 1)) { } continue; }
                    if (e.arr is Matrix4x4[] ms) { for (int k = 0; k < Math.Min(i.count, ms.Length); k++) { var q = ms[k]; int room = b.size - i.off - 64 * k; if (room > 0) Unsafe.CopyBlockUnaligned(p + i.off + 64 * k, &q, (uint)Math.Min(64, room)); } }
                    else if (e.arr is Vector4[] vs) { for (int k = 0; k < Math.Min(i.count, vs.Length); k++) { var q = vs[k]; Unsafe.CopyBlockUnaligned(p + i.off + 16 * k, &q, 16); } }
                    else if (e.arr is float[] fs) { for (int k = 0; k < Math.Min(i.count, fs.Length); k++) *(float*)(p + i.off + 16 * k) = fs[k]; }
                    else if (i.isInt) { var v = e.v; for (int k = 0; k < i.bytes / 4; k++) *(int*)(p + i.off + 4 * k) = (int)v[k]; }
                    else { var v = e.v; Unsafe.CopyBlockUnaligned(p + i.off, &v, (uint)Math.Min(16, i.bytes)); }
                }
        }
        static uint Bl(uint m) => m switch { 0 => 0, 1 => 1, 2 => 0x306, 3 => 0x300, 4 => 0x307, 5 => 0x302, 6 => 0x301, 7 => 0x304, 8 => 0x305, 9 => 0x308, 10 => 0x303, _ => 1 };
        static uint BlA(uint m) => m switch { 2 => 0x304, 3 => 0x302, 4 => 0x305, 6 => 0x303, _ => Bl(m) };
        static uint Eq(uint o) => o switch { 1 => 0x800A, 2 => 0x800B, 3 => 0x8007, 4 => 0x8008, _ => 0x8006 };
        static uint Cmp(uint c) => c switch { 1 => 0x200, 2 => 0x201, 3 => 0x202, 4 => 0x203, 5 => 0x204, 6 => 0x205, 7 => 0x206, _ => 0x207 };
        static uint CmpZ(uint c) => Cmp(c switch { 2 => 5, 4 => 7, 5 => 2, 7 => 4, _ => c });
        static uint SOp(uint o) => o switch { 1 => 0, 2 => 0x1E01, 3 => 0x1E02, 4 => 0x1E03, 5 => 0x150A, 6 => 0x8507, 7 => 0x8508, _ => 0x1E00 };
        static void On(uint cap, bool v) { if (v) Gl.Enable(cap); else Gl.Disable(cap); }
        public static void Flush()
        {
            if (nc > 0)
            {
                var keep = new List<(NTex, uint)>(); BindTarget(); Gl.Disable(0xC11); Gl.BindVertexArray(vao); Gl.BindBuffer(0x8892, vbo); fixed (DV* p = V) Gl.BufferData(0x8892, (nint)NV * DV.Size, p, 0x88E0); fixed (int* p = I) Gl.BufferData(0x8893, (nint)NI * 4, p, 0x88E0); Gl.BindBuffer(0x8A11, ubo); fixed (byte* p = ub) Gl.BufferData(0x8A11, nub, p, 0x88E0); Gl.FrontFace(0x900);
                Program last = null; State st = default; bool any = false; var cur = new NTex[16];
                for (int i = 0; i < nc; i++)
                {
                    ref var c = ref cmds[i]; if (c.prog != last) { Gl.UseProgram(c.prog.gl); last = c.prog; } int at = c.ub; foreach (var b in c.prog.blocks) { Gl.BindBufferRange(0x8A11, b.bind, ubo, at, b.size); at += b.size + align - 1 & -align; }
                    for (int t = 0; t < c.prog.tex.Length; t++) { var x = texs[c.texAt + t]; if (x.target && x == (Active ?? Screen)) x = Default("black"); if (cur[t] == x && !x.dirty) continue; x.Bind((uint)t); cur[t] = x; if (bound == null) { BindTarget(); } }
                    if (!any || !Same(c.st, st)) { Apply(c.st); st = c.st; any = true; } Gl.DrawElements(4, c.count, 0x1405, (nint)c.first * 4); Calls++; Verts += c.count;
                }
            }
            NV = NI = nub = ntex = nc = 0; if (later.Count > 0) { foreach (var a in later) a(); later.Clear(); }
        }
        static bool Same(in State a, in State b) => MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in a), 1)).SequenceEqual(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in b), 1)));
        static void Apply(in State s)
        {
            On(0xBE2, s.blend); if (s.blend) { Gl.BlendFuncSeparate(Bl(s.src), Bl(s.dst), BlA(s.srcA), BlA(s.dstA)); Gl.BlendEquationSeparate(Eq(s.op), Eq(s.opA)); } Gl.ColorMask((byte)(s.mask >> 3 & 1), (byte)(s.mask >> 2 & 1), (byte)(s.mask >> 1 & 1), (byte)(s.mask & 1));
            On(0xB44, s.cull != 0); if (s.cull != 0) Gl.CullFace(s.cull == 1 ? 0x404u : 0x405u); On(0xB71, s.ztest != 0 && (s.ztest != 8 || s.zwrite)); Gl.DepthFunc(CmpZ(s.ztest)); Gl.DepthMask((byte)(s.zwrite ? 1 : 0)); On(0x8037, s.offF != 0 || s.offU != 0); if (s.offF != 0 || s.offU != 0) Gl.PolygonOffset(-s.offF, -s.offU);
            On(0xB90, s.stencil); if (s.stencil) { Gl.StencilFuncSeparate(0x408, Cmp(s.sComp), s.sRef, s.sRead); Gl.StencilOpSeparate(0x408, SOp(s.sFail), SOp(s.sZ), SOp(s.sPass)); Gl.StencilMask(s.sWrite); }
        }
        /// <summary>Copies a texture over the whole target through a material, as Graphics.Blit does.</summary>
        public static void Blit(NTex src, NTex dst, NMat mat, int pass, Vector2 scale, Vector2 offset)
        {
            SetTarget(dst); SetView(null); mat ??= NMat.Of(BlitMat); var g = ShaderCalls.Global; int vp = Ids.Of("unity_MatrixVP"); var old = g.Mat(vp); var m = Geo.TRS(new(-1, 1, 0), new(0, 0, 0, 1), new(2, -2, 1)); g.Set(vp, m); ObjectMatrix(Matrix4x4.identity, true); Stamp++; Space(4, 6); int v = NV, i = NI;
            for (int k = 0; k < 4; k++) { float x = k & 1, y = k >> 1; V[NV++] = new DV { pos = new(x, y, 0.1f), uv0 = new(x * scale.x + offset.x, y * scale.y + offset.y, 0, 0), col = new(255, 255, 255, 255) }; } foreach (int k in new[] { 0, 2, 1, 1, 2, 3 }) I[NI++] = v + k;
            Add(i, mat, null, src ?? NTex.Of(Texture2DCalls.get_whiteTexture()), pass < 0 ? -1 : pass); Flush(); g.Set(vp, old); Stamp++;
        }
        /// <summary>Puts a film's picture over what the camera drew.</summary>
        public static void Film(NTex t, float sx, float sy)
        {
            var mat = NMat.Of(BlitMat); var g = ShaderCalls.Global; int vp = Ids.Of("unity_MatrixVP"); var old = g.Mat(vp); g.Set(vp, Geo.TRS(new(-sx, sy, 0), new(0, 0, 0, 1), new(2 * sx, -2 * sy, 1))); ObjectMatrix(Matrix4x4.identity, true); Stamp++; Space(4, 6); int v = NV, i = NI;
            for (int k = 0; k < 4; k++) { float x = k & 1, y = k >> 1; V[NV++] = new DV { pos = new(x, y, 0.1f), uv0 = new(x, y, 0, 0), col = new(255, 255, 255, 255) }; } foreach (int k in new[] { 0, 2, 1, 1, 2, 3 }) I[NI++] = v + k; Add(i, mat, null, t, -1); Flush(); g.Set(vp, old); Stamp++;
        }
        static Material blit; static Material BlitMat => Table.Alive(blit) ? blit : blit = NMat.New(NShader.Find("Hidden/BlitCopy"), "BlitCopy");
        /// <summary>Shows the finished frame in the app's window.</summary>
        public static void Present(int w, int h)
        {
            SetTarget(null); Flush(); Screen.Create(); int vw = Math.Min(w, (int)((long)h * Screen.w / Screen.h)), vh = Math.Min(h, (int)((long)w * Screen.h / Screen.w)), x = (w - vw) / 2, y = (h - vh) / 2; Gl.BindFramebuffer(0x8CA8, Screen.fbo); Gl.BindFramebuffer(0x8CA9, 0); Gl.Disable(0xC11);
            if (vw < w || vh < h) { Gl.ColorMask(1, 1, 1, 1); Gl.ClearColor(0, 0, 0, 1); Gl.Clear(0x4000); } Gl.BlitFramebuffer(0, 0, Screen.w, Screen.h, x, y, x + vw, y + vh, 0x4000, (uint)(vw == Screen.w ? 0x2600 : 0x2601)); bound = null;
        }
        public static byte[] Read() { SetTarget(null); Flush(); Screen.Create(); Gl.BindFramebuffer(0x8D40, Screen.fbo); bound = null; var b = new byte[Screen.w * Screen.h * 4]; fixed (byte* p = b) Gl.ReadPixels(0, 0, Screen.w, Screen.h, 0x1908, 0x1401, p); return b; }
    }
    [For("UnityEngine.Graphics")] public static class GraphicsCalls
    {
        static readonly Vector2 one = new(1, 1), zero = default;
        static void B(Texture s, RenderTexture d, Material m, int pass, Vector2 sc, Vector2 of) { if (Draw.Ready) { var old = Draw.Active; Draw.Blit(NTex.Of(s), NTex.Of(d), NMat.Of(m), pass, sc, of); if (d == null) Draw.SetTarget(old); } }
        public static void Blit2(Texture s, RenderTexture d) => B(s, d, null, -1, one, zero);
        public static void Blit4_Injected(Texture s, RenderTexture d, ref Vector2 sc, ref Vector2 of) => B(s, d, null, -1, sc, of);
        public static void Internal_BlitMaterial5(Texture s, RenderTexture d, Material m, int pass, bool setRT) => B(s, d, m, pass, one, zero);
        public static void Internal_SetNullRT() => Draw.SetTarget(null);
        public static void Internal_SetRTSimple_Injected(ref RenderBuffer c, ref RenderBuffer d, int mip, CubemapFace face, int slice) => Draw.SetTarget(Table.At(c.m_RenderTextureInstanceID) as NTex);
        public static void Internal_DrawMesh_Injected(Mesh mesh, int sub, ref Matrix4x4 m, Material mat, int layer, Camera cam, MaterialPropertyBlock p, ShadowCastingMode cs, bool rs, Transform anchor, LightProbeUsage u, LightProbeProxyVolume v) { if (Table.Alive(mesh) && Table.Alive(mat)) Cameras.Extra.Add((Table.Get<NMesh>(mesh), sub, m, NMat.Of(mat), layer, cam, p == null ? null : Boxes.Get<Props>(p.m_Ptr).Clone())); }
        public static void Internal_DrawMeshNow2_Injected(Mesh mesh, int sub, ref Matrix4x4 m) { if (!Draw.Ready || Draw.NowMaterial == null) return; Draw.ObjectMatrix(m); int f = Draw.NI; Table.Get<NMesh>(mesh).Emit(sub); Draw.Add(f, Draw.NowMaterial, null, null, Draw.NowPass); }
        public static void CopyTexture_Full(Texture s, Texture d) { var a = NTex.Of(s); var b = NTex.Of(d); if (b.target) B(s, (RenderTexture)d, null, -1, one, zero); else { b.data = (byte[])a.Data().Clone(); b.format = a.format; b.dirty = true; } }
    }
}
