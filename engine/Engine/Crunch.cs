using System; using System.IO;
namespace Rcg
{
    /// <summary>Unpacks crunched textures (.crn, Unity's variant) into plain BC1 or BC3 blocks.</summary>
    public static class Crunch
    {
        /// <summary>A bit reader with canonical Huffman codes, most significant bit first.</summary>
        ref struct Bits
        {
            readonly ReadOnlySpan<byte> d; int p; ulong buf; int n; public Bits(ReadOnlySpan<byte> s) { d = s; p = 0; buf = 0; n = 0; }
            void Fill() { while (n <= 48) { buf |= (ulong)(p < d.Length ? d[p] : 0) << (56 - n); p++; n += 8; } }
            public uint Get(int c) { if (c == 0) return 0; Fill(); uint v = (uint)(buf >> (64 - c)); buf <<= c; n -= c; return v; }
            public int Sym(Model m) { Fill(); int l = m.first; uint top = (uint)(buf >> 48); while (l <= 16 && top >= m.limit[l]) l++; if (l > 16) throw new InvalidDataException("crunch: bad code"); int i = m.offset[l] + (int)(top >> (16 - l)); buf <<= l; n -= l; return m.syms[i]; }
            static readonly byte[] order = { 17, 18, 19, 20, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15, 16 };
            public Model Read()
            {
                int total = (int)Get(14); var sizes = new byte[total]; if (total == 0) return new Model(sizes); int k = (int)Get(5); if (k < 1 || k > 21) throw new InvalidDataException("crunch: bad code lengths"); var cl = new byte[21]; for (int i = 0; i < k; i++) cl[order[i]] = (byte)Get(3); var m = new Model(cl);
                for (int o = 0; o < total;)
                {
                    int c = Sym(m); if (c <= 16) { sizes[o++] = (byte)c; continue; } int run; byte v = 0; switch (c) { case 17: run = (int)Get(3) + 3; break; case 18: run = (int)Get(7) + 11; break; default: run = c == 19 ? (int)Get(2) + 3 : (int)Get(6) + 7; v = sizes[o - 1]; break; }
                    if (o + run > total) throw new InvalidDataException("crunch: bad run"); for (; run > 0; run--) sizes[o++] = v;
                }
                return new Model(sizes);
            }
        }
        sealed class Model
        {
            public readonly int[] syms; public readonly uint[] limit = new uint[18]; public readonly int[] offset = new int[18]; public readonly int first = 1;
            public Model(byte[] sizes)
            {
                var num = new int[18]; foreach (var s in sizes) if (s > 0) num[s]++; int total = 0; var start = new int[18]; uint code = 0; for (int l = 1; l <= 16; l++) { start[l] = total; offset[l] = total - (int)code; code += (uint)num[l]; limit[l] = code << (16 - l); total += num[l]; code <<= 1; }
                syms = new int[total]; for (int i = 0; i < sizes.Length; i++) if (sizes[i] > 0) syms[start[sizes[i]]++] = i;
            }
        }
        static int BE(byte[] d, int o, int n) { int v = 0; while (n-- > 0) v = v << 8 | d[o++]; return v; }
        static readonly byte[] alphaOrder = { 0, 2, 3, 4, 5, 6, 7, 1 };
        public static byte[] Decode(byte[] d, out int mips)
        {
            if (BE(d, 0, 2) != 0x4878) throw new InvalidDataException("not crunched"); int w = BE(d, 12, 2), h = BE(d, 14, 2); mips = d[16]; int size = BE(d, 6, 4); bool alpha = d[18] != 0; if (d[18] is not (0 or 2)) throw new NotSupportedException("crunch format " + d[18]);
            (int o, int s, int n) Pal(int at) => (BE(d, at, 3), BE(d, at + 3, 3), BE(d, at + 6, 2)); var (ceO, ceS, ceN) = Pal(33); var (csO, csS, csN) = Pal(41); var (aeO, aeS, aeN) = Pal(49); var (asO, asS, asN) = Pal(57);
            var t = new Bits(d.AsSpan(BE(d, 67, 3), BE(d, 65, 2))); var refs = t.Read(); Model ceD = null, csD = null, aeD = null, asD = null; if (ceN > 0) { ceD = t.Read(); csD = t.Read(); } if (aeN > 0) { aeD = t.Read(); asD = t.Read(); }
            var ce = new uint[ceN]; var cs = new uint[csN]; var ae = new uint[aeN]; var al = new ulong[asN];
            if (ceN > 0)
            {
                var b = new Bits(d.AsSpan(ceO, ceS)); var m0 = b.Read(); var m1 = b.Read(); int a = 0, g = 0, c = 0, x = 0, y = 0, z = 0;
                for (int i = 0; i < ceN; i++) { a = a + b.Sym(m0) & 31; g = g + b.Sym(m1) & 63; c = c + b.Sym(m0) & 31; x = x + b.Sym(m0) & 31; y = y + b.Sym(m1) & 63; z = z + b.Sym(m0) & 31; ce[i] = (uint)(c | g << 5 | a << 11) | (uint)(z | y << 5 | x << 11) << 16; }
                b = new Bits(d.AsSpan(csO, csS)); var m = b.Read(); uint s = 0; for (int i = 0; i < csN; i++) { for (int k = 0; k < 32; k += 4) s ^= (uint)b.Sym(m) << k; cs[i] = (s ^ s << 1) & 0xAAAAAAAA | s >> 1 & 0x55555555; }
            }
            if (aeN > 0)
            {
                var b = new Bits(d.AsSpan(aeO, aeS)); var m = b.Read(); int p = 0, q = 0; for (int i = 0; i < aeN; i++) { p = p + b.Sym(m) & 255; q = q + b.Sym(m) & 255; ae[i] = (uint)(p | q << 8); }
                b = new Bits(d.AsSpan(asO, asS)); m = b.Read(); ulong s = 0; for (int i = 0; i < asN; i++) { for (int k = 0; k < 48; k += 6) s ^= (ulong)b.Sym(m) << k; ulong r = 0; for (int k = 0; k < 48; k += 3) r |= (ulong)alphaOrder[s >> k & 7] << k; al[i] = r; }
            }
            int bs = alpha ? 16 : 8, len = 0; for (int l = 0; l < mips; l++) len += Math.Max(1, (w >> l) + 3 >> 2) * Math.Max(1, (h >> l) + 3 >> 2) * bs; var o = new byte[len]; int at = 0;
            for (int l = 0; l < mips; l++)
            {
                int bw = Math.Max(1, (Math.Max(1, w >> l) + 3) >> 2), bh = Math.Max(1, (Math.Max(1, h >> l) + 3) >> 2), W = bw + 1 & ~1, H = bh + 1 & ~1, from = BE(d, 70 + l * 4, 4), to = l + 1 < mips ? BE(d, 74 + l * 4, 4) : size; var b = new Bits(d.AsSpan(from, Math.Min(to, d.Length) - from)); var row = new (int c, int a, int r)[W]; int ci = 0, ai = 0, group = 0;
                for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                    {
                        if ((y & 1) == 0 && (x & 1) == 0) group = b.Sym(refs); ref var q = ref row[x]; int r; if ((y & 1) != 0) r = q.r; else { r = group & 3; group >>= 2; q.r = group & 3; group >>= 2; }
                        if (r == 0) { ci += b.Sym(ceD); if (ci >= ceN) ci -= ceN; q.c = ci; if (alpha) { ai += b.Sym(aeD); if (ai >= aeN) ai -= aeN; q.a = ai; } } else if (r == 1) { q.c = ci; q.a = ai; } else { ci = q.c; ai = q.a; }
                        int si = b.Sym(csD), asi = alpha ? b.Sym(asD) : 0; if (x >= bw || y >= bh) continue; int k = at + (y * bw + x) * bs; if (alpha) { BitConverter.TryWriteBytes(o.AsSpan(k), ae[ai] | al[asi] << 16); k += 8; } BitConverter.TryWriteBytes(o.AsSpan(k), ce[ci] | (ulong)cs[si] << 32);
                    }
                at += bw * bh * bs;
            }
            return o;
        }
    }
}
