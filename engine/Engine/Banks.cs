using System; using System.Collections.Generic; using System.IO; using System.Text;
namespace Rcg
{
    /// <summary>Walks a record of a sound bank. Lists start with a count times two, plus one when all entries have the same size.</summary>
    public ref struct BR
    {
        public ReadOnlySpan<byte> b; public int o; public BR(ReadOnlySpan<byte> s) { b = s; o = 0; } public int Left => b.Length - o;
        public int U16() { int v = BitConverter.ToUInt16(b[o..]); o += 2; return v; } public int I32() { int v = BitConverter.ToInt32(b[o..]); o += 4; return v; } public float F() { float v = BitConverter.ToSingle(b[o..]); o += 4; return v; } public Guid G() { var v = new Guid(b.Slice(o, 16)); o += 16; return v; }
        public delegate T Item<T>(ref BR r);
        public T[] List<T>(Item<T> f) { int h = U16(), n = h >> 1; var l = new T[n]; if (n == 0) return l; int size = (h & 1) != 0 ? U16() : 0; for (int i = 0; i < n; i++) { int z = size != 0 ? size : U16(); var r = new BR(b.Slice(o, z)); l[i] = f(ref r); o += z; } return l; }
        public Guid[] Ids() => List((ref BR r) => r.G());
    }
    public sealed class BWave { public BankFile bank; public int channels, rate, codec; public long at, frames, loop0 = -1, loop1; }
    public sealed class BCurve { public (float x, float y, float shape)[] p;
        public float At(float x)
        {
            if (p.Length == 0) return 0; if (x <= p[0].x) return p[0].y; for (int i = 1; i < p.Length; i++) if (x < p[i].x) { var a = p[i - 1]; float t = (x - a.x) / (p[i].x - a.x); return a.y + (p[i].y - a.y) * Bend(t, a.shape); } return p[^1].y;
        }
        /// <summary>A straight line for shape 0, otherwise an exponential curve that starts slow (above 0) or fast (below 0).</summary>
        static float Bend(float t, float s) { float k = s * 6.9078f; return Math.Abs(k) < .01f ? t : (MathF.Exp(k * t) - 1) / (MathF.Exp(k) - 1); }
    }
    public sealed class BMap { public (float x, float y)[] p; public float To(float x) => Run(x, false); public float From(float y) => Run(y, true);
        float Run(float v, bool back) { for (int i = 0; i < p.Length; i++) { var (x, y) = back ? (p[i].y, p[i].x) : p[i]; if (v <= x || i == p.Length - 1) { if (i == 0 || v >= x) return y; var (x0, y0) = back ? (p[i - 1].y, p[i - 1].x) : p[i - 1]; return y0 + (y - y0) * (v - x0) / (x - x0); } } return v; } }
    public sealed class BMod { public int type; public bool down; public float amount, start, peak, sustain, attack, hold, decay, release, end; }
    public sealed class BProp { public int id; public Guid map; public Guid[] curves, mods; }
    public sealed class BEffect { public int type; public float[] v; public bool side; public BProp[] props = { }; public Guid target; }
    public sealed class BBus { public Guid id, to; public int channels; public Guid[] pre, post; public float volume, pitch; public int max, steal; public BProp[] props = { }; }
    public sealed class BInst { public Guid id, wave; public char kind; public Guid[] list = { }; public float[] weight = { }; public float volume, pitch, chance; public int loops; public long offset; public Guid bus; public BProp[] props = { }; public bool ranged; public Guid par; public float lo, hi, every0, every1; }
    public struct BPlace { public Guid ins; public long at, len; }
    public sealed class BLine { public BPlace[] locked, free; public (Guid id, long at, long len)[] regions; public List<(Guid to, long at)> jumps = new(); public Guid[] curves = { }; }
    public sealed class BSheet { public Guid par; public Guid[] ins, curves = { }; }
    public sealed class BParam { public string name; public float min, max, def; }
    public sealed class BEvent { public Guid id, line, input, master; public Guid[] tracks, sheets; public int max, steal; public long length; public bool oneshot; public string path; }

    /// <summary>One sound bank: the file and the samples in it. Everything else goes into the shared tables.</summary>
    public sealed class BankFile
    {
        public readonly string name; public readonly Stream f; public List<BEvent> events = new(); public List<Guid> buses = new(); public BWave[] waves = { }; public readonly object gate = new();
        public static readonly Dictionary<Guid, BEvent> Events = new(); public static readonly Dictionary<Guid, BLine> Lines = new(); public static readonly Dictionary<Guid, BInst> Insts = new(); public static readonly Dictionary<Guid, BWave> Waves = new(); public static readonly Dictionary<Guid, BBus> Buses = new();
        public static readonly Dictionary<Guid, BEffect> Effects = new(); public static readonly Dictionary<Guid, BCurve> Curves = new(); public static readonly Dictionary<Guid, Guid> Controls = new(); public static readonly Dictionary<Guid, BMap> Maps = new(); public static readonly Dictionary<Guid, BMod> Mods = new(); public static readonly Dictionary<Guid, BSheet> Sheets = new(); public static readonly Dictionary<Guid, BParam> Params = new();
        public static readonly Dictionary<string, Guid> Paths = new(StringComparer.OrdinalIgnoreCase); public static readonly Dictionary<Guid, string> Names = new(); public static Guid Root;
        readonly Dictionary<Guid, int> index = new();

        public BankFile(string n, Stream s)
        {
            name = n; f = s; var h = new byte[8]; long o = 12, end = f.Length; byte[] meta = null; long sound = -1;
            while (o + 8 <= end) { Read(o, h); int size = BitConverter.ToInt32(h, 4); string t = Encoding.ASCII.GetString(h, 0, 4); if (t == "LIST") { meta = new byte[size]; Read(o + 8, meta); } else if (t == "SND ") sound = o + 8; o += 8 + (uint)size + (size & 1); }
            if (meta != null) Walk(meta, 4, meta.Length, default); if (sound >= 0) Samples(sound, end); foreach (var (id, i) in index) if (i < waves.Length) Waves[id] = waves[i];
        }
        public void Read(long at, Span<byte> to) { lock (gate) { f.Position = at; int n = 0; while (n < to.Length) { int k = f.Read(to[n..]); if (k <= 0) break; n += k; } to[n..].Clear(); } }

        sealed class Ctx { public object o; public Guid id; } readonly List<(BProp, Ctx)> props = new();
        static string Tag(byte[] d, int o) => Encoding.ASCII.GetString(d, o, 4);
        void Walk(byte[] d, int o, int end, Ctx owner)
        {
            var c = owner; while (o + 8 <= end)
            {
                string t = Tag(d, o); int n = BitConverter.ToInt32(d, o + 4), b = o + 8; if (n < 0 || b + n > d.Length) throw new InvalidDataException($"{name}: damaged record {t} at {o}");
                if (t == "LIST") { string k = Tag(d, b); Walk(d, b + 4, b + n, k is "PRPS" or "TRNS" or "TRAN" ? c : new Ctx()); } else { try { One(t, new BR(d.AsSpan(b, n)), c); } catch (Exception e) { throw new InvalidDataException($"{name}: cannot read {t}: {e.Message}", e); } }
                o = b + n + (n & 1);
            }
        }
        static (float, float)[] Pairs(ref BR r) => r.List((ref BR q) => (q.F(), q.F()));
        void One(string t, BR r, Ctx c)
        {
            switch (t)
            {
                case "EVTB":
                    {
                        var e = new BEvent { id = r.G() }; r.G(); e.line = r.G(); e.input = r.G(); e.master = r.G(); e.max = r.I32(); r.I32(); e.steal = r.b[r.o]; r.o = 93; e.sheets = r.Ids(); r.o += 20; e.tracks = r.Ids(); Events[e.id] = e; events.Add(e); break;
                    }
                case "TLNB": { var l = new BLine(); var id = r.G(); l.locked = r.List(Place); l.free = r.List(Place); r.U16(); l.regions = r.List((ref BR q) => { var g = q.G(); long a = (uint)q.I32(); q.U16(); return (g, a, (long)(uint)q.I32()); }); Lines[id] = l; c.o = l; break; }
                case "TRNB": { r.G(); var to = r.G(); ((BLine)c.o).jumps.Add((to, (uint)r.I32())); break; }
                case "CTRO": { var l = r.Ids(); if (c.o is BLine a) a.curves = l; else if (c.o is BSheet s) s.curves = l; break; }
                case "PMLB": { var id = r.G(); var s = new BSheet { par = r.G(), ins = r.Ids() }; Sheets[id] = s; c.o = s; break; }
                case "PRMB": { var id = r.G(); r.I32(); r.I32(); int n = r.U16(); var p = new BParam { name = Encoding.UTF8.GetString(r.b.Slice(r.o, n)).TrimEnd('\0') }; r.o += n; Params[id] = p; Range(r, p); break; }
                case "WAIB": { var i = new BInst { kind = 'W', id = r.G(), wave = r.G() }; Insts[i.id] = i; c.o = i; break; }
                case "MUIB": { var i = new BInst { kind = 'M', id = r.G() }; Insts[i.id] = i; c.o = i; break; }
                case "PRIB": { var i = new BInst { kind = 'P', id = r.G() }; Insts[i.id] = i; c.o = i; break; }
                case "SPIB": { var i = new BInst { kind = 'S', id = r.G() }; r.I32(); r.I32(); i.every0 = r.F(); i.every1 = r.F(); Insts[i.id] = i; c.o = i; break; }
                case "PLST": { var i = (BInst)c.o; r.I32(); r.I32(); var l = r.List((ref BR q) => (q.G(), q.F())); i.list = Array.ConvertAll(l, x => x.Item1); i.weight = Array.ConvertAll(l, x => x.Item2); break; }
                case "INST":
                    {
                        var i = (BInst)c.o; r.G(); i.volume = r.F(); i.pitch = r.F(); i.loops = r.I32(); r.o = 36; i.chance = r.F(); r.o = 86; i.bus = r.G(); r.o = 114; i.offset = (uint)r.I32(); if (r.b.Length >= 162) { i.ranged = true; r.o = 134; i.par = r.G(); r.o = 154; i.lo = r.F(); i.hi = r.F(); } break;
                    }
                case "WAV ": { var id = r.G(); r.U16(); r.I32(); index[id] = r.I32(); break; }
                case "IBSB": case "GBSB": case "MBSB": { var b = new BBus { id = r.G() }; if (t == "MBSB") { if (name.StartsWith("Master")) Root = b.id; } else { r.U16(); b.to = r.G(); } Buses[b.id] = b; buses.Add(b.id); c.o = b; break; }
                case "BUS ": { var b = (BBus)c.o; r.I32(); b.channels = r.I32() - 1; b.pre = r.Ids(); b.post = r.Ids(); r.U16(); b.volume = r.F(); b.pitch = r.F(); r.U16(); b.max = r.I32(); b.steal = r.I32(); break; }
                case "BEFB": { var id = r.G(); var e = new BEffect { type = r.I32() }; Effects[id] = e; c.o = e; break; }
                case "SCEF": { var id = r.G(); r.o = 21; Effects[id] = new BEffect { type = -1, target = r.G() }; break; }
                case "PMEF": { var e = (BEffect)c.o; int n = r.I32(); e.v = new float[n]; for (int i = 0; i < n; i++) switch (r.I32()) { case 0: e.v[i] = r.F(); break; case 1: e.v[i] = r.I32(); break; case 2: e.v[i] = r.b[r.o++]; break; case 3: { int k = r.U16(); if (k >= 4) e.v[i] = BitConverter.ToInt32(r.b[r.o..]); r.o += k; break; } default: throw new InvalidDataException("effect value kind"); } break; }
                case "MODB":
                    {
                        r.U16(); var id = r.G(); r.G(); r.I32(); var m = new BMod { type = r.I32(), down = r.I32() != 0 }; if (m.type == 1) m.amount = r.F(); else { m.start = r.F(); m.peak = r.F(); m.sustain = r.F(); m.attack = r.F(); m.hold = r.F(); m.decay = r.F(); m.release = r.F(); r.o += 12; m.end = r.F(); } Mods[id] = m; break;
                    }
                case "PROP": { var p = new BProp { id = r.I32() }; r.I32(); p.map = r.G(); p.curves = r.Ids(); p.mods = r.Ids(); if (c.o is BInst i) i.props = [.. i.props, p]; else if (c.o is BBus b) b.props = [.. b.props, p]; else if (c.o is BEffect e) e.props = [.. e.props, p]; break; }
                case "CTRL": { var id = r.G(); r.G(); Controls[id] = r.G(); break; }
                case "CURV":
                    {
                        // Points on the timeline have whole sample numbers, those on a parameter have plain numbers.
                        var id = r.G(); r.G(); var l = r.List((ref BR q) => (q.I32(), q.F(), q.F())); bool f = false; foreach (var (x, _, _) in l) if (x < 0 || x > 0x20000000) f = true; Curves[id] = new BCurve { p = Array.ConvertAll(l, x => (f ? BitConverter.Int32BitsToSingle(x.Item1) : x.Item1, x.Item2, x.Item3)) }; break;
                    }
                case "MAP ": { var id = r.G(); Maps[id] = new BMap { p = Pairs(ref r) }; break; }
                case "STDT": Names_(r.b.ToArray()); break;
            }
        }
        static void Range(BR r, BParam p) { int o = r.o; float F(ReadOnlySpan<byte> b, int at) => BitConverter.ToSingle(b[at..]); p.min = F(r.b, o); p.max = F(r.b, o + 4); p.def = F(r.b, o + 8); }
        static BPlace Place(ref BR q) => new() { ins = q.G(), at = (uint)q.I32(), len = (uint)q.I32() };

        void Samples(long at, long end)
        {
            var h = new byte[64]; for (long o = at; o < Math.Min(end, at + 64); o++) { Read(o, h.AsSpan(0, 4)); if (h[0] != 'F' || h[1] != 'S' || h[2] != 'B' || h[3] != '5') continue; at = o; break; }
            Read(at, h); int n = BitConverter.ToInt32(h, 8), sh = BitConverter.ToInt32(h, 12), nt = BitConverter.ToInt32(h, 16), codec = BitConverter.ToInt32(h, 24); var s = new byte[sh]; Read(at + 60, s); long data = at + 60 + sh + nt; waves = new BWave[n]; int p = 0;
            int[] rates = { 4000, 8000, 11000, 11025, 16000, 22050, 24000, 32000, 44100, 48000, 96000 }, chans = { 1, 2, 6, 8 };
            for (int i = 0; i < n; i++)
            {
                ulong v = BitConverter.ToUInt64(s, p); p += 8; bool more = (v & 1) != 0; var w = waves[i] = new BWave { bank = this, rate = rates[Math.Min(10, (int)(v >> 1 & 15))], channels = chans[(int)(v >> 5 & 3)], at = data + (long)(v >> 7 & 0x7ffffff) * 32, frames = (long)(v >> 34), codec = codec };
                while (more) { uint x = BitConverter.ToUInt32(s, p); p += 4; more = (x & 1) != 0; int size = (int)(x >> 1 & 0xffffff); switch (x >> 25) { case 1: w.channels = s[p]; break; case 2: w.rate = BitConverter.ToInt32(s, p); break; case 3: w.loop0 = BitConverter.ToUInt32(s, p); w.loop1 = BitConverter.ToUInt32(s, p + 4); break; case 14: w.channels *= BitConverter.ToInt32(s, p); break; } p += size; }
            }
        }

        /// <summary>The names: a tree of text pieces, each leaf pointing at the id of an event, bus or bank.</summary>
        static void Names_(byte[] d) => StringTree.Read(d, (n, g) => { Paths[n] = g; Names[g] = n; });
    }
}
