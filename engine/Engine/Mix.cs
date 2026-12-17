using System; using System.Collections.Generic; using static System.Runtime.InteropServices.MemoryMarshal;
namespace Rcg
{
    /// <summary>Plays sound events: 48 kHz stereo, in blocks of 256 samples. Render and all changes from the game take the same lock.</summary>
    public static class Mix
    {
        public const int N = 256, Rate = 48000; public static readonly object Gate = new(); public static readonly List<Inst> Live = new(); public static readonly Dictionary<Guid, Bus> Groups = new(); static Bus root; public static float Peak; public static long Block; public static readonly bool NoFade = Environment.GetEnvironmentVariable("NOFADE") != null; public static void Reset() { lock (Gate) { Live.Clear(); Groups.Clear(); } } static uint seed = 1;
        public static float Rnd() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed >> 8) / 16777216f; }
        public static float Db(float db) => db <= -80 ? 0 : MathF.Pow(10, db / 20); public static float Semi(float s) => s == 0 ? 1 : MathF.Pow(2, s / 12);

        public static void Measure(BEvent e)
        {
            long n = 0; bool loop = false; if (BankFile.Lines.TryGetValue(e.line, out var l)) { foreach (var p in l.locked) n = Math.Max(n, p.at + p.len); foreach (var p in l.free) n = Math.Max(n, p.at + p.len); loop = l.jumps.Count > 0; foreach (var p in l.free) if (BankFile.Insts.TryGetValue(p.ins, out var i) && i.loops < 0) loop = true; } if (e.sheets.Length > 0) loop = true; e.length = n; e.oneshot = !loop;
        }

        /// <summary>A bus: adds up what is sent to it, runs its effects and passes the result on.</summary>
        public sealed class Bus
        {
            public BBus d; public Bus to; public float user = 1; public bool paused, muted; public readonly float[] a = new float[N * 2]; public bool used; public Fx[] pre, post; float last = -1; public Props props; public int order, quiet = 1 << 20; public long alive; public List<Inst> inside;
            public Bus(BBus b, Inst i) { d = b; pre = Make(b.pre, i, b.channels > 1); post = Make(b.post, i, b.channels > 1); if (b.props.Length > 0) props = new Props(b.props); }
            static Fx[] Make(Guid[] ids, Inst i, bool wide) { if (ids.Length == 0) return Array.Empty<Fx>(); var l = new Fx[ids.Length]; for (int k = 0; k < l.Length; k++) l[k] = new Fx(BankFile.Effects[ids[k]], i, wide); return l; }
            public bool HasFx => pre.Length + post.Length > 0; public bool Silent => quiet > Rate * 2;
            public void Run(Inst i)
            {
                bool fx = pre.Length + post.Length > 0; if (!used && (!fx || Silent)) { last = -1; return; } if (!used) Array.Clear(a); if (d.channels == 1) for (int k = 0; k < N * 2; k += 2) a[k] = a[k + 1] = (a[k] + a[k + 1]) * .5f;
                foreach (var f in pre) f.Run(a, i); float v = d.volume; if (props != null) v = props.Get(0, v, i, 0); float g = Db(v) * user * (muted ? 0 : 1); if (last < 0) last = g; if (g != 1 || last != 1) { float s = (g - last) / N, x = last; for (int k = 0; k < N * 2; k += 2) { x += s; a[k] *= x; a[k + 1] *= x; } } last = g; foreach (var f in post) f.Run(a, i);
                if (fx) { float m = 0; for (int k = 0; k < N * 2; k++) m = Math.Max(m, Math.Abs(a[k])); quiet = used || m > 1e-4f ? 0 : quiet + N; } used = false; if (to != null) Add(to, a);
            }
            public static void Add(Bus b, float[] s) { var o = b.a; if (!b.used) { b.used = true; Array.Copy(s, o, N * 2); return; } for (int k = 0; k < N * 2; k += 4) { o[k] += s[k]; o[k + 1] += s[k + 1]; o[k + 2] += s[k + 2]; o[k + 3] += s[k + 3]; } }
            public bool Stopped { get { for (var b = this; b != null; b = b.to) if (b.paused) return true; return false; } }
        }

        /// <summary>Settings that move by themselves: random offsets, fades in and out, curves over time or a parameter.</summary>
        public sealed class Props
        {
            readonly BProp[] d; readonly float[] rnd; public long age, left = -1; public readonly long tail; readonly float[] held;
            public Props(BProp[] p) { d = p; int n = 0; foreach (var x in p) n += x.mods.Length; rnd = new float[n]; held = new float[n]; n = 0; foreach (var x in p) foreach (var m in x.mods) { if (BankFile.Mods.TryGetValue(m, out var q)) { if (q.type == 1) rnd[n] = (Rnd() * 2 - 1) * q.amount; else tail = Math.Max(tail, (long)(q.release * 48)); } n++; } }
            public void Release() { if (left < 0) left = 0; }
            public float Get(int id, float basis, Inst i, long at)
            {
                int n = 0; foreach (var x in d)
                {
                    if (x.id != id || id == 4 && NoFade) { n += x.mods.Length; continue; } BankFile.Maps.TryGetValue(x.map, out var map); float v = map != null ? map.From(basis) : basis;
                    foreach (var c in x.curves) if (BankFile.Curves.TryGetValue(BankFile.Controls.TryGetValue(c, out var q) ? q : c, out var curve)) { float y = curve.At(i.Where(c, at)); if (id == 4) v = y; else v += y; }
                    foreach (var g in x.mods) { if (BankFile.Mods.TryGetValue(g, out var m)) v += m.type == 1 ? rnd[n] : Level(m, map, ref held[n]); n++; } basis = map != null ? map.To(v) : v;
                }
                return basis;
            }
            float Level(BMod m, BMap map, ref float hold)
            {
                float S(float db) => map != null ? map.From(db) : db; if (left >= 0) { float e = S(m.end); return m.release <= 0 ? e : hold + (e - hold) * Math.Min(1, left / (m.release * 48)); } float ms = age / 48f, v; if (ms < m.attack) v = S(m.start) + (S(m.peak) - S(m.start)) * ms / m.attack; else if ((ms -= m.attack) < m.hold) v = S(m.peak); else if ((ms -= m.hold) < m.decay) v = S(m.peak) + (S(m.sustain) - S(m.peak)) * ms / m.decay; else v = S(m.sustain); return hold = v;
            }
            public void Pass(int n) { age += n; if (left >= 0) left += n; } public bool Done => left > tail;
        }

        /// <summary>One sample being played into a bus.</summary>
        public sealed class Voice
        {
            public BWave w; public BInst d; public Bus bus; public double pos; public float step, gain, last = -1, pitch = 1, extra; public int loops, wait; public long left = long.MaxValue; public bool done, cut; public Props props; Inst owner; short[] buf = new short[4096]; long from = -1; int have; byte[] raw;
            public Voice(BInst i, BWave wave, Bus b, Inst o, float volume, float semis, int loop) { d = i; w = wave; bus = b; owner = o; extra = volume; loops = loop; pos = i.offset * (double)wave.rate / Rate; if (i.props.Length > 0) props = new Props(i.props); pitch = semis; }
            void Fill(long f)
            {
                int ch = w.channels; if (w.codec == 16)
                {
                    const int frame = 0x8c, spf = 256; int k = 4096 / (spf * ch); long first = f / spf; int n = (int)Math.Min(k, (w.frames + spf - 1) / spf - first); raw ??= new byte[k * ch * frame]; w.bank.Read(w.at + first * ch * frame, raw.AsSpan(0, n * ch * frame)); for (int i = 0; i < n; i++) for (int c = 0; c < ch; c++) Decode(raw.AsSpan((i * ch + c) * frame, frame), buf, i * spf * ch + c, ch); from = first * spf; have = (int)Math.Min(n * spf, w.frames - from);
                }
                else { int n = (int)Math.Min(buf.Length / ch, w.frames - f); w.bank.Read(w.at + f * ch * 2, AsBytes(buf.AsSpan(0, n * ch))); from = f; have = n; }
            }
            static readonly int[] C0 = { 0, 60, 122, 115, 98, 0, 0 }, C1 = { 0, 0, 60, 52, 55, 0, 0 };
            static void Decode(ReadOnlySpan<byte> s, short[] o, int at, int step)
            {
                uint coefs = BitConverter.ToUInt32(s), shifts = BitConverter.ToUInt32(s[4..]); int h1 = BitConverter.ToInt16(s[8..]), h2 = BitConverter.ToInt16(s[10..]); for (int b = 0; b < 8; b++) { int c = (int)(coefs >> b * 4 & 15) % 7, sh = 22 - (int)(shifts >> b * 4 & 15), k0 = C0[c], k1 = C1[c]; for (int j = 0; j < 4; j++) { int nib = BitConverter.ToInt32(s[(12 + b * 16 + j * 4)..]); for (int k = 0; k < 8; k++) { int v = nib << 28 >> sh; nib >>= 4; v = v - h2 * k1 + h1 * k0 >> 6; if (v > 32767) v = 32767; else if (v < -32768) v = -32768; o[at] = (short)v; at += step; h2 = h1; h1 = v; } } }
            }
            public void Run(float eventPitch, long line)
            {
                int i0 = 0; if (wait >= N) { wait -= N; return; } if (wait > 0) { i0 = wait; wait = 0; } float v = extra + d.volume, semis = pitch + d.pitch, fade = 1; if (props != null) { v = props.Get(0, v, owner, line); semis = props.Get(1, semis, owner, line); fade = props.Get(4, 1, owner, line); } int n = (int)Math.Min(N - i0, left) + i0; if (left != long.MaxValue) left -= n - i0;
                float g = Db(v) * fade; if (cut) g = 0; if (last < 0) last = g; if (w.channels == 1) g *= .70710678f; float dg = (g - last) / (N - i0), x = last; last = g; step = w.rate / (float)Rate * Semi(semis) * eventPitch; var o = bus.a; if (!bus.used) { Array.Clear(o); bus.used = true; } int ch = w.channels; const float m = 1 / 32768f; float c0 = 1, c1 = 1, c2 = 1, c3 = 1; if (ch == 4) { foreach (var f in bus.pre) if (f.Type == 33) { c0 = f.Channel(0, owner); c1 = f.Channel(1, owner); c2 = f.Channel(2, owner); c3 = f.Channel(3, owner); } } long lend = w.loop0 >= 0 && loops != 0 ? w.loop1 + 1 : w.frames, l0 = w.loop0 >= 0 ? w.loop0 : 0;
                for (int i = i0; i < n; i++)
                {
                    long p = (long)pos; if (p >= lend) { if (loops == 0) { done = true; break; } if (loops > 0) loops--; pos -= lend - l0; p = (long)pos; if (p >= lend) { done = true; break; } } float t = (float)(pos - p); if (p < from || p >= from + have || from < 0) { Fill(p); if (have <= 0) { done = true; break; } } int q = (int)(p - from) * ch; float l, r; int n1 = p + 1 < from + have ? ch : 0;
                    if (ch == 1) { l = r = buf[q] + (buf[q + n1] - buf[q]) * t; } else if (ch == 4) { l = (buf[q] + (buf[q + n1] - buf[q]) * t) * c0 + (buf[q + 2] + (buf[q + n1 + 2] - buf[q + 2]) * t) * c2; r = (buf[q + 1] + (buf[q + n1 + 1] - buf[q + 1]) * t) * c1 + (buf[q + 3] + (buf[q + n1 + 3] - buf[q + 3]) * t) * c3; } else { l = buf[q] + (buf[q + n1] - buf[q]) * t; r = buf[q + 1] + (buf[q + n1 + 1] - buf[q + 1]) * t; } x += dg; o[i * 2] += l * x * m; o[i * 2 + 1] += r * x * m; pos += step;
                }
                if (n < N || cut) done = true; props?.Pass(N);
            }
        }

        /// <summary>An event that is playing.</summary>
        public sealed class Inst
        {
            public BEvent e; public BLine line; public Bus master, input; public Bus[] tracks; public readonly List<Voice> voices = new(); public float volume = 1, pitch = 1; public bool paused, stopping, dead = true, started; public long pos, age; public Dictionary<Guid, float> par = new(); readonly List<(BInst d, long next)> spawn = new();
            public float distance, side; public float Near(float min, float max) => distance <= min ? 1 : distance >= max ? 0 : (max - distance) * (max - distance) / ((max - min) * (max - min)); public float ParOf(Guid g) => par.TryGetValue(g, out var v) ? v : BankFile.Params.TryGetValue(g, out var p) ? p.def : 0;
            /// <summary>Where a curve is read: at the parameter it belongs to, or at the time on the line.</summary>
            public float Where(Guid control, long at) { foreach (var s in e.sheets) if (BankFile.Sheets.TryGetValue(s, out var q) && Array.IndexOf(q.curves, control) >= 0) return ParOf(q.par); return at; }
            static Bus Find(Guid g) { if (g == default) return null; if (Groups.TryGetValue(g, out var b)) return b; if (!BankFile.Buses.TryGetValue(g, out var d)) return null; Groups[g] = b = new Bus(d, null) { inside = new() }; b.to = Find(d.to); if (b.to == null) root = b; return b; }
            public static Bus Group(Guid g) => Find(g);
            public Inst(BEvent ev) { e = ev; BankFile.Lines.TryGetValue(ev.line, out line); if (ev.length == 0 && ev.path == null) { Measure(ev); ev.path = BankFile.Names.TryGetValue(ev.id, out var n) ? n : "?"; } }
            void Build()
            {
                master = new Bus(BankFile.Buses[e.master], this); input = new Bus(BankFile.Buses[e.input], this) { to = Find(BankFile.Buses[e.input].to) }; master.to = input; tracks = new Bus[e.tracks.Length]; for (int i = 0; i < tracks.Length; i++) tracks[i] = BankFile.Buses.TryGetValue(e.tracks[i], out var b) ? new Bus(b, this) : null;
                foreach (var t in tracks) if (t != null) t.to = Array.Find(tracks, x => x != null && x.d.id == t.d.to) ?? master; Array.Sort(tracks, (a, b) => Depth(b) - Depth(a));
            }
            static int Depth(Bus b) { int n = 0; for (; b?.to != null; b = b.to) n++; return n; }
            public bool Start()
            {
                if (!dead) Kill(); int same = 0; Inst old = null; foreach (var i in Live) if (i.e == e && !i.stopping && i != this) { same++; if (old == null || i.age > old.age) old = i; } if (same >= e.max) { if (e.steal != 0) return false; old.Stop(true); }
                master = null; Build(); for (var b = input; b != null; b = b.to) if (b.d.max != int.MaxValue) { same = 0; old = null; foreach (var i in Live) if (!i.stopping && i != this && i.Under(b)) { same++; if (old == null || i.age > old.age) old = i; } if (same >= b.d.max) { if (b.d.steal == 3) return false; old.Stop(true); } }
                voices.Clear(); spawn.Clear(); age = 0; stopping = false; dead = false; started = true; Live.Add(this); foreach (var s in e.sheets) if (BankFile.Sheets.TryGetValue(s, out var q)) foreach (var g in q.ins) if (BankFile.Insts.TryGetValue(g, out var i)) Trigger(i, 0, 0, 0); if (pos > 0 && line != null) Resume(0, false); return true;
            }
            bool Under(Bus b) { for (var x = input; x != null; x = x.to) if (x.d.id == b.d.id) return true; return false; }
            Bus BusOf(Guid g) { foreach (var t in tracks) if (t != null && t.d.id == g) return t; return master; }
            void Trigger(BInst i, int wait, long into, long length, float vol = 0, float semis = 0, Guid bus = default, int loops = int.MinValue)
            {
                if (i.chance < 100 && Rnd() * 100 >= i.chance) return; if (i.ranged && par.Count >= 0) { float v = ParOf(i.par); if (v < i.lo || v > i.hi) return; } if (bus == default) bus = i.bus; if (loops == int.MinValue) loops = i.loops;
                if (i.kind == 'S') { spawn.Add((i, age + wait)); return; }
                if (i.kind == 'M') { if (Pick(i) is { } c) { var o = i.props.Length > 0 ? new Props(i.props) : null; Trigger(c, wait, into, length, vol + (o?.Get(0, i.volume, this, 0) ?? i.volume), semis + (o?.Get(1, i.pitch, this, 0) ?? i.pitch), bus, i.loops != 0 ? i.loops : c.loops); } return; }
                if (i.kind != 'W' || !BankFile.Waves.TryGetValue(i.wave, out var w)) return; var q = new Voice(i, w, BusOf(bus), this, vol, semis, loops) { wait = wait }; if (length > 0) q.left = length; if (into > 0) { q.pos += into * (double)w.rate / Rate; if (loops < 0) q.pos %= w.frames; } voices.Add(q);
            }
            static readonly Dictionary<BInst, List<int>> decks = new();
            /// <summary>Draws from a shuffled list, never the same one twice in a row.</summary>
            static BInst Pick(BInst m)
            {
                if (m.list.Length == 0) return null; if (!decks.TryGetValue(m, out var l)) decks[m] = l = new(); if (l.Count <= 1) { int last = l.Count == 1 ? l[0] : -1; l.Clear(); for (int k = 0; k < m.list.Length; k++) l.Insert((int)(Rnd() * (l.Count + 1)), k); if (last >= 0 && l[0] == last && l.Count > 1) (l[0], l[1]) = (l[1], l[0]); if (m.list.Length > 1) l.Add(l[0]); } int x = l[0]; l.RemoveAt(0); return BankFile.Insts.TryGetValue(m.list[x], out var c) ? c : null;
            }
            public void Stop(bool fade)
            {
                if (dead) return; stopping = true; long most = 0; if (fade) { if (master.props != null) { master.props.Release(); most = Math.Max(most, master.props.tail); } foreach (var t in tracks) if (t?.props != null) { t.props.Release(); most = Math.Max(most, t.props.tail); } foreach (var v in voices) if (v.props != null) { v.props.Release(); most = Math.Max(most, v.props.tail); } } if (most == 0) foreach (var v in voices) v.cut = true; ending = age + most;
            }
            long ending; public void Kill() { dead = true; stopping = false; voices.Clear(); Live.Remove(this); }
            /// <summary>Moves along the line and starts what comes up, then mixes one block.</summary>
            public void Run()
            {
                if (stopping && age > ending + N) { Kill(); return; } bool still = e.sheets.Length > 0; float sp = pitch * Semi(input.d.pitch + master.d.pitch); for (var b = input.to; b != null; b = b.to) sp *= Semi(b.d.pitch); long here = pos;
                if (line != null && !(stopping && voices.Count == 0))
                {
                    for (int done = 0, guard = 0; done < N && guard++ < 64;)
                    {
                        long lim = long.MaxValue, to = 0; foreach (var (g, at) in line.jumps) if (at >= pos && at < lim) foreach (var r in line.regions) if (r.id == g) { lim = at; to = r.at; }
                        int n = (int)Math.Min(N - done, lim - pos); foreach (var p in line.locked) if (p.at >= pos && p.at < pos + n) Enter(p, done + (int)(p.at - pos), 0, lim); foreach (var p in line.free) if (p.at >= pos && p.at < pos + n) Enter(p, done + (int)(p.at - pos), 0, long.MaxValue);
                        pos += n; done += n; if (pos < lim) continue; if (lim <= to) break; pos = to; Resume(done, true);
                    }
                    if (line.jumps.Count > 0) still = true; foreach (var p in line.locked) if (p.at >= pos) still = true; foreach (var p in line.free) if (p.at >= pos) still = true;
                }
                for (int k = 0; k < spawn.Count; k++) if (spawn[k].next <= age) { var d = spawn[k].d; spawn[k] = (d, age + (long)((d.every0 + (d.every1 - d.every0) * Rnd()) * Rate)); if (Pick(d) is { } c) Trigger(c, 0, 0, 0, d.volume, d.pitch, d.bus); }
                foreach (var v in voices) v.Run(sp, here); voices.RemoveAll(v => v.done); foreach (var t in tracks) if (t != null) { t.Run(this); t.props?.Pass(N); } master.user = volume; master.Run(this); master.props?.Pass(N); input.Run(this); age += N;
                if (voices.Count > 0 || still || stopping) return; foreach (var t in tracks) if (t != null && t.HasFx && !t.Silent) return; if (master.HasFx && !master.Silent) return; Kill();
            }
            /// <summary>Starts what is under the cursor after a jump.</summary>
            void Resume(int wait, bool jumped) { foreach (var p in line.locked) if (p.at < pos && pos < p.at + p.len) Enter(p, wait, pos - p.at, long.MaxValue); }
            void Enter(BPlace p, int wait, long into, long lim) { if (BankFile.Insts.TryGetValue(p.ins, out var i)) Trigger(i, wait, into, Math.Min(p.at + p.len, lim) - p.at - into); }
            public void Seek(long to) { pos = to; foreach (var v in voices) if (v.left != long.MaxValue) v.cut = true; if (!dead && line != null) Resume(0, false); }
        }
        /// <summary>Mixes the next block of everything that plays.</summary>
        public static void Render(float[] o)
        {
            lock (Gate)
            {
                Block++; foreach (var x in Live) for (var b = x.input.to; b != null && b.alive != Block; b = b.to) b.alive = Block;
                // A bus nothing plays through is thrown away by the PC library, and its effects with it.
                foreach (var b in Groups.Values) if (b.alive != Block && !b.Silent) { foreach (var f in b.pre) f.Forget(); foreach (var f in b.post) f.Forget(); }
                for (int i = Live.Count - 1; i >= 0; i--) { var l = Live[i]; if (l.paused || l.input.to != null && l.input.to.Stopped) continue; l.Run(); } list.Clear(); foreach (var b in Groups.Values) { b.order = 0; for (var x = b.to; x != null; x = x.to) b.order++; list.Add(b); } list.Sort((a, b) => b.order - a.order); Array.Clear(o);
                foreach (var b in list) { b.Run(null); if (b.to == null) { for (int k = 0; k < N * 2; k++) o[k] += b.a[k]; Array.Clear(b.a); } } float m = 0; for (int k = 0; k < N * 2; k++) { float v = o[k]; if (v > 1) v = 1; else if (v < -1) v = -1; o[k] = v; m = Math.Max(m, Math.Abs(v)); } Peak = m;
            }
        }
        static readonly List<Bus> list = new();
    }
}
