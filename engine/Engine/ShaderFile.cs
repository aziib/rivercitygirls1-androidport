using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text;
namespace Rcg
{
    /// <summary>A compiled shader asset: its passes, render states and the Direct3D 11 programs of every variant.</summary>
    public sealed class ShaderFile
    {
        public struct FV { public float v; public string name; public int id; public override string ToString() => string.IsNullOrEmpty(name) || name == "<noninit>" ? v.ToString() : "[" + name + "]"; }
        public sealed class Prop { public string name, tex; public int type, dim; public uint flags; public float[] def; }
        public sealed class Blend { public FV src, dst, srcA, dstA, op, opA, mask; }
        public sealed class Stencil { public FV pass, fail, zfail, comp; }
        public sealed class State { public Blend[] blend = new Blend[8]; public bool separate; public FV zclip, ztest, zwrite, cull, conservative, offF, offU, a2m, sRead, sWrite, sRef; public Stencil op, front, back; public Dictionary<string, string> tags; public int lod; }
        public sealed class Var { public string name; public int index, array, type, rows, cols, buffer = -1; public bool matrix; }
        public sealed class Tex { public string name; public int index, sampler, dim; public bool ms; }
        public sealed class CB { public string name; public int size; public List<Var> vars = new(); public bool partial; }
        public sealed class Params { public List<Var> vars = new(); public List<Tex> tex = new(); public List<CB> cbs = new(); public List<(string name, int index)> binds = new(); public List<(uint sampler, int bind)> samplers = new(); }
        public sealed class Sub { public uint blob, paramBlob; public int[] keywords; public int type; public List<(int src, int dst)> channels = new(); }
        public sealed class Prog { public List<Sub> subs = new(); public Params common; }
        public sealed class Pass { public Dictionary<string, int> names = new(); public int type; public State state; public uint mask; public Prog[] progs = new Prog[6]; public string use, name, texture; public Dictionary<string, string> tags; public int[] stateMask; }
        public sealed class SubShader { public List<Pass> passes = new(); public Dictionary<string, string> tags; public int lod; }
        public string name, fallback; public List<Prop> props = new(); public List<SubShader> subs = new(); public string[] keywords; public byte[] keywordFlags; public List<(string, string)> deps = new();
        public uint[] platforms; uint[][] offs, clen, dlen; byte[] blob; public int Left;
        readonly Dictionary<int, byte[]> segs = new(); (int off, int len, int seg)[] entries;

        static FV F(ref Rd r) { var f = new FV { v = r.F() }; f.name = r.Str(); f.id = string.IsNullOrEmpty(f.name) || f.name == "<noninit>" ? 0 : Ids.Of(f.name); return f; }
        static void Vec(ref Rd r) { for (int i = 0; i < 4; i++) F(ref r); r.Str(); }
        static Dictionary<string, string> Tags(ref Rd r) { var d = new Dictionary<string, string>(); for (int i = r.Count(); i > 0; i--) { var k = r.Str(); d[k] = r.Str(); } return d; }
        static int[] U16s(ref Rd r) { var a = new int[r.Count(2)]; for (int i = 0; i < a.Length; i++) a[i] = (ushort)r.I16(); r.Align(); return a; }
        static uint[] U32s(ref Rd r) { var a = new uint[r.Count(4)]; for (int i = 0; i < a.Length; i++) a[i] = (uint)r.I32(); return a; }
        static uint[][] U32ss(ref Rd r) { var a = new uint[r.Count(4)][]; for (int i = 0; i < a.Length; i++) a[i] = U32s(ref r); return a; }
        static Stencil St(ref Rd r) => new() { pass = F(ref r), fail = F(ref r), zfail = F(ref r), comp = F(ref r) };
        static State ReadState(ref Rd r)
        {
            var s = new State(); r.Str(); for (int i = 0; i < 8; i++) s.blend[i] = new Blend { src = F(ref r), dst = F(ref r), srcA = F(ref r), dstA = F(ref r), op = F(ref r), opA = F(ref r), mask = F(ref r) };
            s.separate = r.Bool(); r.Align(); s.zclip = F(ref r); s.ztest = F(ref r); s.zwrite = F(ref r); s.cull = F(ref r); s.conservative = F(ref r); s.offF = F(ref r); s.offU = F(ref r); s.a2m = F(ref r);
            s.op = St(ref r); s.front = St(ref r); s.back = St(ref r); s.sRead = F(ref r); s.sWrite = F(ref r); s.sRef = F(ref r); F(ref r); F(ref r); F(ref r); Vec(ref r); r.I32(); r.I32(); s.tags = Tags(ref r); s.lod = r.I32(); r.Bool(); r.Align(); return s;
        }
        static string N(Pass p, int i) => p.names.FirstOrDefault(k => k.Value == i).Key ?? "#" + i;
        static Var V(ref Rd r, Pass p, bool m) { var v = new Var { name = N(p, r.I32()), index = r.I32(), array = r.I32(), type = r.U8(), matrix = m }; if (m) { v.rows = r.U8(); v.cols = 4; } else { v.rows = 1; v.cols = r.U8(); } r.Align(); return v; }
        static Params ReadParams(ref Rd r, Pass p)
        {
            var q = new Params(); for (int i = r.Count(8); i > 0; i--) q.vars.Add(V(ref r, p, false)); for (int i = r.Count(8); i > 0; i--) q.vars.Add(V(ref r, p, true));
            for (int i = r.Count(8); i > 0; i--) { var t = new Tex { name = N(p, r.I32()), index = r.I32(), sampler = r.I32(), ms = r.Bool(), dim = r.U8() }; r.Align(); q.tex.Add(t); }
            for (int i = r.Count(8); i > 0; i--) { r.I32(); r.I32(); r.I32(); }
            for (int i = r.Count(8); i > 0; i--)
            {
                var c = new CB { name = N(p, r.I32()) }; int nm = r.Count(8); for (; nm > 0; nm--) c.vars.Add(V(ref r, p, true)); for (int n = r.Count(8); n > 0; n--) c.vars.Add(V(ref r, p, false));
                for (int n = r.Count(8); n > 0; n--) { string sn = N(p, r.I32()); int si = r.I32(), sa = r.I32(), ss = r.I32(); for (int k = r.Count(8); k > 0; k--) V(ref r, p, false); for (int k = r.Count(8); k > 0; k--) V(ref r, p, true); }
                c.size = r.I32(); c.partial = r.Bool(); r.Align(); q.cbs.Add(c);
            }
            for (int i = r.Count(8); i > 0; i--) { q.binds.Add((N(p, r.I32()), r.I32())); r.I32(); }
            for (int i = r.Count(8); i > 0; i--) { r.I32(); r.I32(); r.I32(); }
            for (int i = r.Count(8); i > 0; i--) q.samplers.Add(((uint)r.I32(), r.I32()));
            return q;
        }
        static Prog ReadProg(ref Rd r, Pass p)
        {
            var g = new Prog();
            for (int i = r.Count(8); i > 0; i--)
            {
                var s = new Sub { blob = (uint)r.I32() }; for (int n = r.Count(2); n > 0; n--) s.channels.Add((r.U8(), r.U8())); r.Align(); r.I32(); s.keywords = U16s(ref r); r.U8(); s.type = r.U8(); r.Align(); ReadParams(ref r, p); r.I64(); g.subs.Add(s);
            }
            int tiers = r.Count(4), used = -1; var first = new List<Sub>();
            for (int t = 0; t < tiers; t++) for (int i = r.Count(8); i > 0; i--) { if (used < 0) used = t; var s = new Sub { blob = (uint)r.I32(), keywords = U16s(ref r) }; r.I64(); s.type = r.U8(); r.Align(); if (t == used) first.Add(s); }
            var pb = U32ss(ref r); for (int i = 0; i < first.Count; i++) if (used < pb.Length && i < pb[used].Length) first[i].paramBlob = pb[used][i]; g.subs.AddRange(first); g.common = ReadParams(ref r, p); return g;
        }
        static Pass ReadPass(ref Rd r)
        {
            var p = new Pass(); for (int i = r.Count(16); i > 0; i--) r.o += 16; int n = r.Count(); r.o += n; r.Align(); for (int i = r.Count(8); i > 0; i--) { var k = r.Str(); p.names[k] = r.I32(); }
            p.type = r.I32(); p.state = ReadState(ref r); p.mask = (uint)r.I32(); for (int i = 0; i < 6; i++) p.progs[i] = ReadProg(ref r, p);
            r.Bool(); r.Bool(); r.Align(); p.use = r.Str(); p.name = r.Str(); p.texture = r.Str(); p.tags = Tags(ref r); p.stateMask = U16s(ref r); return p;
        }
        public ShaderFile(Rd r)
        {
            r.Str();
            for (int i = r.Count(8); i > 0; i--) { var p = new Prop { name = r.Str() }; r.Str(); for (int n = r.Count(4); n > 0; n--) r.Str(); p.type = r.I32(); p.flags = (uint)r.I32(); p.def = new[] { r.F(), r.F(), r.F(), r.F() }; p.tex = r.Str(); p.dim = r.I32(); props.Add(p); }
            for (int i = r.Count(8); i > 0; i--) { var s = new SubShader(); for (int n = r.Count(8); n > 0; n--) s.passes.Add(ReadPass(ref r)); s.tags = Tags(ref r); s.lod = r.I32(); subs.Add(s); }
            keywords = new string[r.Count(4)]; for (int i = 0; i < keywords.Length; i++) keywords[i] = r.Str(); keywordFlags = r.Bytes(); name = r.Str(); r.Str(); fallback = r.Str();
            for (int i = r.Count(8); i > 0; i--) deps.Add((r.Str(), r.Str())); for (int i = r.Count(8); i > 0; i--) { r.Str(); r.Str(); } r.Bool(); r.Align();
            platforms = U32s(ref r); offs = U32ss(ref r); clen = U32ss(ref r); dlen = U32ss(ref r); blob = r.Bytes(); U32s(ref r); for (int i = r.Count(12); i > 0; i--) r.o += 12; for (int i = r.Count(12); i > 0; i--) { r.Str(); r.o += 12; } r.Bool(); r.Align(); Left = r.end - r.o;
        }
        int D3D => Array.IndexOf(platforms, 4u);
        byte[] Seg(int i) { if (!segs.TryGetValue(i, out var d)) { int p = D3D; var s = blob.AsSpan((int)offs[p][i], (int)clen[p][i]).ToArray(); d = new byte[dlen[p][i]]; if (s.Length == d.Length) d = s; else Bundle.Lz4(s, s.Length, d, d.Length); segs[i] = d; } return d; }
        /// <summary>The raw record of one program or parameter block.</summary>
        public ArraySegment<byte> Record(uint i)
        {
            if (entries == null) { var h = Seg(0); int n = BitConverter.ToInt32(h, 0); entries = new (int, int, int)[n]; for (int k = 0; k < n; k++) entries[k] = (BitConverter.ToInt32(h, 4 + 12 * k), BitConverter.ToInt32(h, 8 + 12 * k), BitConverter.ToInt32(h, 12 + 12 * k)); }
            var e = entries[i]; return new(Seg(e.seg), e.off, e.len);
        }
        public int Records { get { if (D3D < 0) return 0; Record(0); return entries.Length; } }
    }
}
