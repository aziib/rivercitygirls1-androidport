using System; using System.Collections.Generic; using System.Linq; using System.Text;
namespace Rcg
{
    /// <summary>
    /// Translates Direct3D 10/11 shader code (DXBC, shader model 4 and 5) to GLSL ES 3.00.
    /// Registers stay untyped (uvec4) and are reinterpreted per instruction, as the original hardware model does.
    /// The output keeps Direct3D's conventions: row 0 of a target is the top row, so the vertex shader flips y.
    /// </summary>
    public sealed class Dxbc
    {
        public sealed class Sig { public string name; public int index, sys, type, reg; public byte mask; }
        public readonly List<Sig> input = new(), output = new(); public readonly SortedDictionary<int, int> cbs = new();
        public readonly SortedDictionary<int, int> dims = new(); public readonly SortedSet<(int t, int s, bool shadow)> samplers = new(); public readonly SortedSet<int> flat = new(); public readonly HashSet<int> opcodes = new();
        readonly uint[] code; readonly bool pixel; int pos; readonly StringBuilder sb = new(); int indent = 1, temps; readonly SortedDictionary<int, (int n, int c)> arrays = new(); uint[] icb; readonly Dictionary<int, int> siv = new(); int pass; bool depth, front; readonly HashSet<int> shadowSamplers = new();
        public Dxbc(ReadOnlySpan<byte> d, bool pixel)
        {
            this.pixel = pixel; int n = BitConverter.ToInt32(d[28..]);
            for (int i = 0; i < n; i++)
            {
                int o = BitConverter.ToInt32(d[(32 + 4 * i)..]); string tag = Encoding.ASCII.GetString(d.Slice(o, 4)); var c = d.Slice(o + 8, BitConverter.ToInt32(d[(o + 4)..]));
                if (tag is "ISGN" or "OSGN") Signature(c, tag == "ISGN" ? input : output); else if (tag is "SHDR" or "SHEX") { code = new uint[c.Length / 4]; System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(c[..(code.Length * 4)]).CopyTo(code); }
            }
            if (code == null) throw new NotSupportedException("no shader code");
        }
        static void Signature(ReadOnlySpan<byte> c, List<Sig> l)
        {
            for (int i = 0, n = BitConverter.ToInt32(c); i < n; i++) { var e = c.Slice(8 + 24 * i, 24); int s = BitConverter.ToInt32(e), z = s; while (c[z] != 0) z++; l.Add(new Sig { name = Encoding.ASCII.GetString(c[s..z]).ToUpperInvariant(), index = BitConverter.ToInt32(e[4..]), sys = BitConverter.ToInt32(e[8..]), type = BitConverter.ToInt32(e[12..]), reg = BitConverter.ToInt32(e[16..]), mask = e[20] }); }
        }

        #region operands
        sealed class Op { public int type, comps, mode, sel, dim, mod; public int[] idx = new int[3]; public Op[] rel = new Op[3]; public uint[] imm = new uint[4]; public int Mask => comps == 4 ? mode == 0 ? sel : 15 : 1; }
        Op Operand()
        {
            uint t = code[pos++]; var o = new Op { comps = (t & 3) switch { 0 => 0, 1 => 1, _ => 4 }, mode = (int)(t >> 2 & 3), type = (int)(t >> 12 & 255), dim = (int)(t >> 20 & 3) }; o.sel = o.mode == 0 ? (int)(t >> 4 & 15) : o.mode == 1 ? (int)(t >> 4 & 255) : (int)(t >> 4 & 3) * 0x55;
            if (t >> 31 != 0) { uint e = code[pos++]; if ((e & 63) == 1) o.mod = (int)(e >> 6 & 255); while (e >> 31 != 0) e = code[pos++]; }
            if (o.type == 4) { int n = o.comps == 1 ? 1 : 4; for (int i = 0; i < n; i++) o.imm[i] = code[pos++]; if (n == 1) o.imm[1] = o.imm[2] = o.imm[3] = o.imm[0]; return o; }
            for (int i = 0; i < o.dim; i++) { int r = (int)(t >> (22 + 3 * i) & 7); if (r is 0 or 3) o.idx[i] = (int)code[pos++]; if (r is 2 or 3) o.rel[i] = Operand(); }
            return o;
        }
        const string XYZW = "xyzw";
        static string Vec(char t, int n) => n == 1 ? t == 'f' ? "float" : t == 'i' ? "int" : "uint" : (t == 'f' ? "vec" : t == 'i' ? "ivec" : "uvec") + n;
        static string Cast(char from, char to, string e, int n) => from == to ? e : (from, to) switch { ('u', 'f') => $"uintBitsToFloat({e})", ('f', 'u') => $"floatBitsToUint({e})", ('f', 'i') => $"floatBitsToInt({e})", ('i', 'f') => $"intBitsToFloat({e})", _ => $"{Vec(to, n)}({e})" };
        static int[] Bits(int mask) => Enumerable.Range(0, 4).Where(i => (mask >> i & 1) != 0).ToArray();
        string Index(Op o, int i) => o.rel[i] == null ? o.idx[i].ToString() : $"{(o.idx[i] == 0 ? "" : o.idx[i] + " + ")}{Src(o.rel[i], 'i', new[] { 0 })}";
        static string F(uint u)
        {
            float f = BitConverter.UInt32BitsToSingle(u); if (float.IsNaN(f) || float.IsInfinity(f) || u == 0x80000000 || (u != 0 && Math.Abs(f) < 1.2e-38f)) return $"uintBitsToFloat({u}u)";
            string s = f.ToString("R", System.Globalization.CultureInfo.InvariantCulture); return s.Contains('.') || s.Contains('E') ? s : s + ".0";
        }
        /// <summary>The value of a source operand for the given destination components, as type t.</summary>
        string Src(Op o, char t, int[] c)
        {
            int n = c.Length; int[] sw = c.Select(i => o.comps == 1 ? 0 : o.mode == 0 ? i : o.sel >> 2 * i & 3).ToArray(); string e; char k = 'u';
            switch (o.type)
            {
                case 4: { var v = sw.Select(i => o.comps == 1 ? o.imm[0] : o.imm[i]).Select(u => t == 'f' ? F(u) : t == 'i' ? u == 0x80000000 ? "(-2147483647 - 1)" : ((int)u).ToString() : u + "u").ToArray(); e = n == 1 ? v[0] : $"{Vec(t, n)}({string.Join(", ", v)})"; k = t; return Mod(o, t, e); }
                case 0: e = "r" + o.idx[0]; break;
                case 1: e = "v" + Index(o, 0); k = 'f'; if (siv.TryGetValue(o.idx[0], out int s) && s is 6 or 8) k = 'u'; else if (pixel && flat.Contains(o.idx[0])) k = 'f'; break;
                case 2: e = "o" + o.idx[0]; k = 'f'; break;
                case 3: e = $"x{o.idx[0]}[{Index(o, 1)}]"; break;
                case 8: e = $"{(pixel ? "p" : "v")}cb{o.idx[0]}[{Index(o, 1)}]"; break;
                case 9: e = $"icb[{Index(o, 0)}]"; break;
                case 11: e = "uvec4(0u)"; break;
                default: throw new NotSupportedException("operand type " + o.type);
            }
            string sx = new(sw.Select(i => XYZW[i]).ToArray()); if (sx != "xyzw") e += "." + sx; return Mod(o, t, Cast(k, t, e, n));
        }
        static string Mod(Op o, char t, string e) => o.mod switch { 0 => e, 1 => $"(-{e})", 2 => $"abs({e})", 3 => $"(-abs({e}))", _ => e };
        void Line(string s) { if (pass == 1) { sb.Append(' ', indent * 2); sb.Append(s); sb.Append('\n'); } }
        /// <summary>Writes an expression of type t to the masked destination.</summary>
        void Dst(Op d, char t, string e, bool sat = false)
        {
            if (d.type == 13) return; var m = Bits(d.Mask); int n = m.Length; if (sat) e = $"clamp({e}, 0.0, 1.0)"; string sx = n == 4 ? "" : "." + new string(m.Select(i => XYZW[i]).ToArray());
            switch (d.type)
            {
                case 0: Line($"r{d.idx[0]}{sx} = {Cast(t, 'u', e, n)};"); break;
                case 3: Line($"x{d.idx[0]}[{Index(d, 1)}]{sx} = {Cast(t, 'u', e, n)};"); break;
                case 2: Line($"o{d.idx[0]}{sx} = {Cast(t, 'f', e, n)};"); break;
                case 12: depth = true; Line($"gl_FragDepth = {Cast(t, 'f', e, 1)};"); break;
                default: throw new NotSupportedException("destination type " + d.type);
            }
        }
        #endregion

        static string Cmp(string fn, string op, string a, string b, int n) => n == 1 ? $"({a} {op} {b} ? 4294967295u : 0u)" : $"(uvec{n}({fn}({a}, {b})) * 4294967295u)";
        static readonly string[] Fn2 = { "lessThan", "greaterThanEqual", "equal", "notEqual" };
        static string Coord(int dim) => dim switch { 2 => "2", 5 or 6 or 8 => "3", 10 => "4", _ => "2" };
        static int CoordN(int dim) => dim is 2 or 3 or 4 ? 2 : dim == 10 ? 4 : 3;
        string Tex(int t, int s, bool shadow) { samplers.Add((t, s, shadow)); return $"t{t}s{s}{(shadow ? "c" : "")}"; }
        static string TexType(int dim, bool shadow) => dim switch { 5 => "sampler3D", 6 => shadow ? "samplerCubeShadow" : "samplerCube", 7 or 8 => shadow ? "sampler2DArrayShadow" : "sampler2DArray", _ => shadow ? "sampler2DShadow" : "sampler2D" };

        void Body()
        {
            int end = (int)code[1]; pos = 2; indent = 1; bool more = true;
            while (pos < end && more)
            {
                int start = pos; uint t = code[pos++]; int op = (int)(t & 0x7ff), len = (int)(t >> 24 & 127); bool sat = (t >> 13 & 1) != 0, nz = (t >> 18 & 1) != 0;
                if (op == 53) { len = (int)code[pos]; if ((t >> 11) == 3) { icb = new uint[len - 2]; Array.Copy(code, pos + 1, icb, 0, len - 2); } pos = start + len; continue; }
                string off = null; if (t >> 31 != 0) { uint x; do { x = code[pos++]; if ((x & 63) == 1) { static int S(uint v) => (int)(v & 15) << 28 >> 28; off = $"ivec2({S(x >> 9)}, {S(x >> 13)})"; } } while (x >> 31 != 0); }
                opcodes.Add(op); Instruction(op, t, sat, nz, off); pos = start + len;
            }
        }
        void Un(Func<string, int, string> f, char a = 'f', char r = 'f', bool sat = false) { var d = Operand(); var s = Operand(); var m = Bits(d.Mask); Dst(d, r, f(Src(s, a, m), m.Length), sat); }
        void Bin(Func<string, string, int, string> f, char a = 'f', char r = 'f', bool sat = false) { var d = Operand(); var x = Operand(); var y = Operand(); var m = Bits(d.Mask); Dst(d, r, f(Src(x, a, m), Src(y, a, m), m.Length), sat); }
        void Dot(int n, bool sat) { var d = Operand(); var a = Operand(); var b = Operand(); var c = Enumerable.Range(0, n).ToArray(); int w = Bits(d.Mask).Length; string e = $"dot({Src(a, 'f', c)}, {Src(b, 'f', c)})"; Dst(d, 'f', w == 1 ? e : $"vec{w}({e})", sat); }
        void Two(char t, Func<string, string, string, string> first, Func<string, string, string, string> second)
        {
            var d1 = Operand(); var d2 = Operand(); var a = Operand(); var b = Operand(); string e1 = null, e2 = null; int[] m1 = Bits(d1.Mask), m2 = Bits(d2.Mask); if (d1.type != 13) e1 = first(Src(a, t, m1), Src(b, t, m1), Vec(t, m1.Length)); if (d2.type != 13) e2 = second(Src(a, t, m2), Src(b, t, m2), Vec(t, m2.Length));
            if (e1 != null && e2 != null) { Line($"{{ {Vec(t, m1.Length)} q1 = {e1}; {Vec(t, m2.Length)} q2 = {e2};"); Dst(d1, t, "q1"); Dst(d2, t, "q2"); Line("}"); } else if (e1 != null) Dst(d1, t, e1); else if (e2 != null) Dst(d2, t, e2);
        }
        string Test(bool nz) { var o = Operand(); return $"{Src(o, 'u', new[] { 0 })} {(nz ? "!=" : "==")} 0u"; }
        static string Swz(string e, Op res, int[] m) { string s = new(m.Select(i => XYZW[res.mode == 0 ? i : res.sel >> 2 * i & 3]).ToArray()); return s == "xyzw" ? e : e + "." + s; }
        static int[] C(int n) => Enumerable.Range(0, n).ToArray();
        static int[] One => new[] { 0 };

        void Instruction(int op, uint t, bool sat, bool nz, string off)
        {
            string ex() => pixel && false ? "" : "";
            switch (op)
            {
                case 0: Bin((a, b, n) => $"{a} + {b}", sat: sat); break;
                case 1: Bin((a, b, n) => $"{a} & {b}", 'u', 'u'); break;
                case 2: Line("break;"); break;
                case 3: Line($"if ({Test(nz)}) break;"); break;
                case 6: { var o = Operand(); indent--; Line($"case {Src(o, 'i', One)}:"); indent++; break; }
                case 7: Line("continue;"); break;
                case 8: Line($"if ({Test(nz)}) continue;"); break;
                case 10: indent--; Line("default:"); indent++; break;
                case 11 or 121 or 122: Un((a, n) => $"dFdx({a})", sat: sat); break;
                case 12 or 123 or 124: Un((a, n) => $"dFdy({a})", sat: sat); break;
                case 13: Line($"if ({Test(nz)}) discard;"); break;
                case 14: Bin((a, b, n) => $"{a} / {b}", sat: sat); break;
                case 15: Dot(2, sat); break;
                case 16: Dot(3, sat); break;
                case 17: Dot(4, sat); break;
                case 18: indent--; Line("} else {"); indent++; break;
                case 21 or 22 or 23: indent--; Line("}"); break;
                case 24: Bin((a, b, n) => Cmp("equal", "==", a, b, n), 'f', 'u'); break;
                case 25: Un((a, n) => $"exp2({a})", sat: sat); break;
                case 26: Un((a, n) => $"fract({a})", sat: sat); break;
                case 27: Un((a, n) => $"{Vec('i', n)}({a})", 'f', 'i'); break;
                case 28: Un((a, n) => $"{Vec('u', n)}(max({a}, 0.0))", 'f', 'u'); break;
                case 29: Bin((a, b, n) => Cmp("greaterThanEqual", ">=", a, b, n), 'f', 'u'); break;
                case 30: Bin((a, b, n) => $"{a} + {b}", 'i', 'i'); break;
                case 31: Line($"if ({Test(nz)}) {{"); indent++; break;
                case 32: Bin((a, b, n) => Cmp("equal", "==", a, b, n), 'i', 'u'); break;
                case 33: Bin((a, b, n) => Cmp("greaterThanEqual", ">=", a, b, n), 'i', 'u'); break;
                case 34: Bin((a, b, n) => Cmp("lessThan", "<", a, b, n), 'i', 'u'); break;
                case 35 or 82: { var d = Operand(); var a = Operand(); var b = Operand(); var c = Operand(); var m = Bits(d.Mask); char k = op == 35 ? 'i' : 'u'; Dst(d, k, $"{Src(a, k, m)} * {Src(b, k, m)} + {Src(c, k, m)}"); break; }
                case 36: Bin((a, b, n) => $"max({a}, {b})", 'i', 'i'); break;
                case 37: Bin((a, b, n) => $"min({a}, {b})", 'i', 'i'); break;
                case 38: Two('i', (a, b, v) => throw new NotSupportedException("high half of a product"), (a, b, v) => $"{a} * {b}"); break;
                case 39: Bin((a, b, n) => Cmp("notEqual", "!=", a, b, n), 'i', 'u'); break;
                case 40: Un((a, n) => $"-({a})", 'i', 'i'); break;
                case 41: Bin((a, b, n) => $"{a} << ({b} & {Vec('i', n)}(31))", 'i', 'i'); break;
                case 42: Bin((a, b, n) => $"{a} >> ({b} & {Vec('i', n)}(31))", 'i', 'i'); break;
                case 43: Un((a, n) => $"{Vec('f', n)}({a})", 'i', 'f'); break;
                case 45 or 46: { var d = Operand(); var a = Operand(); var r = Operand(); var m = Bits(d.Mask); if (op == 46) Operand(); int dim = dims[r.idx[0]]; string uv = Src(a, 'i', C(CoordN(dim) == 2 ? 2 : 3)), lod = op == 46 ? "0" : Src(a, 'i', new[] { 3 }); string e = off == null ? $"texelFetch({Tex(r.idx[0], -1, false)}, {uv}, {lod})" : $"texelFetchOffset({Tex(r.idx[0], -1, false)}, {uv}, {lod}, {off})"; Dst(d, 'f', Swz(e, r, m)); break; }
                case 47: Un((a, n) => $"log2({a})", sat: sat); break;
                case 48: Line("while (true) {"); indent++; break;
                case 49: Bin((a, b, n) => Cmp("lessThan", "<", a, b, n), 'f', 'u'); break;
                case 50: { var d = Operand(); var a = Operand(); var b = Operand(); var c = Operand(); var m = Bits(d.Mask); Dst(d, 'f', $"{Src(a, 'f', m)} * {Src(b, 'f', m)} + {Src(c, 'f', m)}", sat); break; }
                case 51: Bin((a, b, n) => $"min({a}, {b})", sat: sat); break;
                case 52: Bin((a, b, n) => $"max({a}, {b})", sat: sat); break;
                case 54: if (sat) Un((a, n) => a, sat: true); else Un((a, n) => a, 'u', 'u'); break;
                case 55: { var d = Operand(); var c = Operand(); var a = Operand(); var b = Operand(); var m = Bits(d.Mask); char k = sat || a.mod != 0 || b.mod != 0 ? 'f' : 'u'; var p = m.Select(i => $"{Src(c, 'u', new[] { i })} != 0u ? {Src(a, k, new[] { i })} : {Src(b, k, new[] { i })}").ToArray(); Dst(d, k, p.Length == 1 ? $"({p[0]})" : $"{Vec(k, p.Length)}({string.Join(", ", p)})", sat); break; }
                case 56: Bin((a, b, n) => $"{a} * {b}", sat: sat); break;
                case 57: Bin((a, b, n) => Cmp("notEqual", "!=", a, b, n), 'f', 'u'); break;
                case 58: break;
                case 59: Un((a, n) => $"~{a}", 'u', 'u'); break;
                case 60: Bin((a, b, n) => $"{a} | {b}", 'u', 'u'); break;
                case 61: { var d = Operand(); var l = Operand(); var r = Operand(); var m = Bits(d.Mask); int rt = (int)(t >> 11 & 3), dim = dims[r.idx[0]]; string sz = $"textureSize({Tex(r.idx[0], -1, false)}, {Src(l, 'i', One)})"; string v = CoordN(dim) == 2 || dim == 6 ? $"vec4({sz}, 0.0, 1.0)" : $"vec4({sz}, 1.0)"; if (rt == 2) v = $"uintBitsToFloat(uvec4({v}))"; else if (rt == 1) v = $"vec4(1.0 / {v}.xy, {v}.zw)"; Dst(d, 'f', Swz(v, r, m)); break; }
                case 62: if (pixel || indent > 1) Line(indent > 1 ? "{ done(); return; }" : ""); break;
                case 63: Line($"if ({Test(nz)}) {{ done(); return; }}"); break;
                case 64: Un((a, n) => $"roundEven({a})", sat: sat); break;
                case 65: Un((a, n) => $"floor({a})", sat: sat); break;
                case 66: Un((a, n) => $"ceil({a})", sat: sat); break;
                case 67: Un((a, n) => $"trunc({a})", sat: sat); break;
                case 68: Un((a, n) => $"inversesqrt({a})", sat: sat); break;
                case 69 or 70 or 71 or 72 or 73 or 74:
                {
                    var d = Operand(); var a = Operand(); var r = Operand(); var s = Operand(); var m = Bits(d.Mask); int dim = dims[r.idx[0]], cn = CoordN(dim); string uv = Src(a, 'f', C(cn)), o = off == null ? "" : "Offset", oe = off == null ? "" : ", " + off, e;
                    if (dim is 2 or 7) throw new NotSupportedException("1D texture");
                    if (op is 70 or 71)
                    {
                        string rf = Src(Operand(), 'f', One), sn = Tex(r.idx[0], s.idx[0], true); e = cn == 2 ? op == 71 ? $"textureLod{o}({sn}, vec3({uv}, {rf}), 0.0{oe})" : $"texture{o}({sn}, vec3({uv}, {rf}){oe})" : $"texture({sn}, vec4({uv}, {rf}))"; Dst(d, 'f', m.Length == 1 ? e : $"vec{m.Length}({e})", sat); break;
                    }
                    string sm = Tex(r.idx[0], s.idx[0], false);
                    e = op switch { 69 => $"texture{o}({sm}, {uv}{oe})", 72 => $"textureLod{o}({sm}, {uv}, {Src(Operand(), 'f', One)}{oe})", 74 => $"texture{o}({sm}, {uv}{oe}, {Src(Operand(), 'f', One)})", _ => null };
                    if (op == 73) { var dx = Operand(); var dy = Operand(); int gn = dim is 5 or 6 ? 3 : 2; e = $"textureGrad{o}({sm}, {uv}, {Src(dx, 'f', C(gn))}, {Src(dy, 'f', C(gn))}{oe})"; }
                    if (!pixel) e = e.Replace("texture(", "textureLod0("); Dst(d, 'f', Swz(e, r, m), sat); break;
                }
                case 75: Un((a, n) => $"sqrt({a})", sat: sat); break;
                case 76: { var o = Operand(); Line($"switch ({Src(o, 'i', One)}) {{"); indent += 2; indent--; break; }
                case 77: { var d1 = Operand(); var d2 = Operand(); var a = Operand(); int[] m1 = Bits(d1.Mask), m2 = Bits(d2.Mask); if (d1.type != 13 && d2.type != 13) { Line($"{{ {Vec('f', m1.Length)} q1 = sin({Src(a, 'f', m1)}); {Vec('f', m2.Length)} q2 = cos({Src(a, 'f', m2)});"); Dst(d1, 'f', "q1", sat); Dst(d2, 'f', "q2", sat); Line("}"); } else if (d1.type != 13) Dst(d1, 'f', $"sin({Src(a, 'f', m1)})", sat); else Dst(d2, 'f', $"cos({Src(a, 'f', m2)})", sat); break; }
                case 78: Two('u', (a, b, v) => $"{a} / max({b}, {v}(1u))", (a, b, v) => $"{a} % max({b}, {v}(1u))"); break;
                case 79: Bin((a, b, n) => Cmp("lessThan", "<", a, b, n), 'u', 'u'); break;
                case 80: Bin((a, b, n) => Cmp("greaterThanEqual", ">=", a, b, n), 'u', 'u'); break;
                case 81: Two('u', (a, b, v) => throw new NotSupportedException("high half of a product"), (a, b, v) => $"{a} * {b}"); break;
                case 83: Bin((a, b, n) => $"max({a}, {b})", 'u', 'u'); break;
                case 84: Bin((a, b, n) => $"min({a}, {b})", 'u', 'u'); break;
                case 85: Bin((a, b, n) => $"{a} >> ({b} & {Vec('u', n)}(31u))", 'u', 'u'); break;
                case 86: Un((a, n) => $"{Vec('f', n)}({a})", 'u', 'f'); break;
                case 87: Bin((a, b, n) => $"{a} ^ {b}", 'u', 'u'); break;
                case 88: { int dim = (int)(t >> 11 & 31); var o = Operand(); dims[o.idx[0]] = dim; break; }
                case 89: { var o = Operand(); cbs[o.idx[0]] = Math.Max(o.idx[1], 1); break; }
                case 90: { var o = Operand(); if ((t >> 11 & 15) == 1) shadowSamplers.Add(o.idx[0]); break; }
                case 91: throw new NotSupportedException("indexed inputs");
                case 95: Operand(); break;
                case 96 or 97 or 99 or 100: { var o = Operand(); siv[o.type == 1 ? o.idx[0] : -1] = (int)code[pos]; break; }
                case 98: { var o = Operand(); if ((t >> 11 & 15) == 1) flat.Add(o.idx[0]); break; }
                case 101 or 102 or 103: { var o = Operand(); if (o.type == 12) depth = true; break; }
                case 104: temps = (int)code[pos]; break;
                case 105: arrays[(int)code[pos]] = ((int)code[pos + 1], (int)code[pos + 2]); break;
                case 106: break;
                case 111: { var d = Operand(); Operand(); Dst(d, (t >> 11 & 3) != 0 ? (char)117 : (char)102, (t >> 11 & 3) != 0 ? $"uvec{Bits(d.Mask).Length}(1u)".Replace("uvec1", "uint") : $"vec{Bits(d.Mask).Length}(1.0)".Replace("vec1", "float")); break; } // one sample per pixel
                case 129: Un((a, n) => $"1.0 / {a}", sat: sat); break;
                case 138: { var d = Operand(); var w = Operand(); var o = Operand(); var a = Operand(); var m = Bits(d.Mask); string v = Vec('u', m.Length); Dst(d, 'u', $"({Src(a, 'u', m)} >> {Src(o, 'u', m)}) & (({v}(1u) << {Src(w, 'u', m)}) - {v}(1u))"); break; }
                case 140: { var d = Operand(); var w = Operand(); var o = Operand(); var a = Operand(); var b = Operand(); var m = Bits(d.Mask); string v = Vec('u', m.Length), mask = $"((({v}(1u) << {Src(w, 'u', m)}) - {v}(1u)) << {Src(o, 'u', m)})"; Dst(d, 'u', $"(({Src(a, 'u', m)} << {Src(o, 'u', m)}) & {mask}) | ({Src(b, 'u', m)} & ~{mask})"); break; }
                default: throw new NotSupportedException("instruction " + op);
            }
        }

        /// <summary>Names of vertex inputs, in the form the renderer uses for its vertex data.</summary>
        public static string Attribute(Sig s) => s.name switch { "POSITION" or "SV_POSITION" => "a_POSITION", "NORMAL" => "a_NORMAL", "TANGENT" => "a_TANGENT", "COLOR" => "a_COLOR", "TEXCOORD" => "a_TEXCOORD" + s.index, _ => "a_" + s.name + s.index };
        public string Translate(ISet<int> flatVaryings)
        {
            pass = 0; Body(); pass = 1; sb.Clear(); Body(); string body = sb.ToString(); var h = new StringBuilder("#version 300 es\nprecision highp float;\nprecision highp int;\nprecision highp sampler2D;\nprecision highp sampler2DShadow;\nprecision highp sampler3D;\nprecision highp sampler2DArray;\nprecision highp sampler2DArrayShadow;\nprecision highp samplerCubeShadow;\n");
            foreach (var (n, size) in cbs) h.Append($"layout(std140) uniform {(pixel ? "P" : "V")}CB{n} {{ uvec4 {(pixel ? "p" : "v")}cb{n}[{size}]; }};\n");
            foreach (var (t, s, c) in samplers) h.Append($"uniform {TexType(dims[t], c)} t{t}s{(s < 0 ? "-1" : s)}{(c ? "c" : "")};\n".Replace("s-1", "sx")); body = body.Replace("s-1", "sx");
            if (icb != null) { h.Append($"const uvec4 icb[{icb.Length / 4}] = uvec4[{icb.Length / 4}]("); h.Append(string.Join(", ", Enumerable.Range(0, icb.Length / 4).Select(i => $"uvec4({icb[4 * i]}u, {icb[4 * i + 1]}u, {icb[4 * i + 2]}u, {icb[4 * i + 3]}u)"))); h.Append(");\n"); }
            var fl = pixel ? flat : flatVaryings; var main = new StringBuilder();
            string Decl(int r, string dir) => $"{(fl != null && fl.Contains(r) ? "flat " : "")}{dir} vec4 x_{r};\n";
            if (pixel)
            {
                foreach (var g in input.GroupBy(s => s.reg))
                {
                    int r = g.Key; var s = g.First(); if (r < 0) continue;
                    if (s.name == "SV_POSITION") main.Append($"  vec4 v{r} = vec4(gl_FragCoord.xyz, 1.0 / gl_FragCoord.w);\n"); else if (s.name == "SV_ISFRONTFACE") main.Append($"  vec4 v{r} = vec4(uintBitsToFloat(gl_FrontFacing ? 4294967295u : 0u));\n"); else if (s.name.StartsWith("SV_")) main.Append($"  vec4 v{r} = vec4(0.0);\n"); else { h.Append(Decl(r, "in")); main.Append($"  vec4 v{r} = x_{r};\n"); }
                }
                foreach (var s in output.Where(s => s.name == "SV_TARGET")) h.Append($"layout(location = {s.index}) out vec4 o{s.reg};\n");
                h.Append("void done() { }\n");
            }
            else
            {
                foreach (var s in input) { if (s.name == "SV_VERTEXID") main.Append($"  uvec4 v{s.reg} = uvec4(gl_VertexID);\n"); else if (s.name == "SV_INSTANCEID") main.Append($"  uvec4 v{s.reg} = uvec4(gl_InstanceID);\n"); else { h.Append($"in vec4 {Attribute(s)};\n"); main.Append($"  vec4 v{s.reg} = {Attribute(s)};\n"); } }
                int posReg = -1; foreach (var g in output.GroupBy(s => s.reg)) { if (g.First().name == "SV_POSITION") { posReg = g.Key; h.Append($"vec4 o{g.Key};\n"); } else { h.Append(Decl(g.Key, "out")); h.Append($"vec4 o{g.Key};\n"); } }
                h.Append("void done() {\n"); foreach (int r in output.Select(s => s.reg).Distinct()) if (r != posReg) h.Append($"  x_{r} = o{r};\n"); if (posReg >= 0) h.Append($"  gl_Position = vec4(o{posReg}.x, -o{posReg}.y, o{posReg}.z * 2.0 - o{posReg}.w, o{posReg}.w);\n"); h.Append("}\n");
                body = body.Replace("textureLod0(", "texture(");
            }
            h.Append("void main() {\n"); for (int i = 0; i < temps; i++) h.Append($"  uvec4 r{i} = uvec4(0u);\n"); foreach (var (i, a) in arrays) h.Append($"  uvec4 x{i}[{a.n}];\n");
            h.Append(main); if (!pixel) foreach (int r in output.Select(s => s.reg).Distinct()) h.Append($"  o{r} = vec4(0.0);\n"); else foreach (var s in output.Where(s => s.name == "SV_TARGET")) h.Append($"  o{s.reg} = vec4(0.0);\n");
            h.Append(body).Append("  done();\n}\n"); return h.ToString();
        }
    }
}
