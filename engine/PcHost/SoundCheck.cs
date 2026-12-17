using System; using System.Collections.Generic; using System.IO; using System.Linq;
namespace Rcg
{
    /// <summary>Compares the bank reader with what the PC version's own sound library says (build/ev.tsv).</summary>
    public static class SoundCheck
    {
        public static List<BankFile> Load(string dir) { var l = new List<BankFile>(); foreach (var f in Directory.GetFiles(dir, "*.bank").OrderBy(x => x.Contains("Master") ? 0 : 1)) l.Add(new BankFile(Path.GetFileNameWithoutExtension(f), File.OpenRead(f))); return l; }
        public static void Run(string dir, string[] a)
        {
            var t = System.Diagnostics.Stopwatch.StartNew(); var banks = Load(dir); Console.WriteLine($"read in {t.ElapsedMilliseconds} ms: events {BankFile.Events.Count} waves {BankFile.Waves.Count} buses {BankFile.Buses.Count} effects {BankFile.Effects.Count} names {BankFile.Paths.Count} parameters {string.Join(" ", BankFile.Params.Values.Select(p => $"{p.name}[{p.min}..{p.max}]={p.def}"))}");
            foreach (var g in BankFile.Waves.Values.GroupBy(w => (w.channels, w.rate, w.codec))) Console.WriteLine($"  {g.Count()} waves {g.Key}");
            int bad = 0, n = 0, name = 0, shot = 0; foreach (var line in File.ReadAllLines("../build/ev.tsv")) { var p = line.Split('\t'); n++; var id = Guid.Parse(p[0]); if (!BankFile.Events.TryGetValue(id, out var e)) { Console.WriteLine("missing " + p[1]); continue; } Mix.Measure(e); if (!BankFile.Paths.TryGetValue(p[1], out var g) || g != id) name++; int ms = (int)(e.length * 1000 / 48000); if (Math.Abs(ms - int.Parse(p[2])) > 1 && bad++ < 12) Console.WriteLine($"{p[1]} length {ms} should be {p[2]}"); if (e.oneshot != (p[3] == "1") && shot++ < 12) Console.WriteLine($"{p[1]} one shot {e.oneshot}"); }
            Console.WriteLine($"{n} events: {bad} wrong lengths, {shot} wrong loop kinds, {name} wrong names");
            foreach (var x in BankFile.Paths.Keys.Take(8)) Console.WriteLine("  " + x); foreach (var e in BankFile.Events.Values.Take(4)) { var l = BankFile.Lines[e.line]; var i = BankFile.Insts[l.free.Length > 0 ? l.free[0].ins : l.locked[0].ins]; if (i.kind == 'W') { var w = BankFile.Waves[i.wave]; Console.WriteLine($"  {w.frames} frames, length on the line {e.length}, rate {w.frames * 48000.0 / e.length}"); } }
            bool Odd(BProp[] p) => p.Any(x => x.mods.Any(m => BankFile.Mods.TryGetValue(m, out var q) && q.type == 1)); bool RndI(Guid g) => BankFile.Insts.TryGetValue(g, out var i) && (i.kind is 'M' or 'S' && i.list.Length > 1 || i.chance < 100 || Odd(i.props) || i.list.Any(RndI)); bool RndB(Guid g) => BankFile.Buses.TryGetValue(g, out var b) && Odd(b.props);
            File.WriteAllLines("../build/random.txt", BankFile.Events.Values.Where(e => e.tracks.Any(RndB) || RndB(e.master) || BankFile.Lines.TryGetValue(e.line, out var l) && (l.free.Any(p => RndI(p.ins)) || l.locked.Any(p => RndI(p.ins))) || e.sheets.Any(q => BankFile.Sheets[q].ins.Any(RndI))).Select(e => Convert.ToHexString(e.id.ToByteArray()).ToLower()));
            File.WriteAllLines("../build/fades.txt", BankFile.Events.Values.Where(e => BankFile.Lines.TryGetValue(e.line, out var l) && l.free.Length + l.locked.Length == 1 && BankFile.Insts[l.free.Concat(l.locked).First().ins].props.Any(p => p.id == 4)).SelectMany(e => { var l = BankFile.Lines[e.line]; return BankFile.Insts[l.free.Concat(l.locked).First().ins].props.Where(p => p.id == 4).SelectMany(p => p.curves).Select(c => BankFile.Curves[BankFile.Controls.TryGetValue(c, out var q) ? q : c]).SelectMany(c => c.p.Zip(c.p.Skip(1), (a, b) => $"{BankFile.Names.GetValueOrDefault(e.id, "?")}\t{a.x}\t{b.x}\t{a.y}\t{b.y}\t{a.shape}")); }));
            int hole = 0; foreach (var e in BankFile.Events.Values) { if (!BankFile.Buses.ContainsKey(e.input) || !BankFile.Buses.ContainsKey(e.master) || e.line != default && !BankFile.Lines.ContainsKey(e.line)) hole++; } foreach (var b in BankFile.Buses.Values) { if (b.to != default && !BankFile.Buses.ContainsKey(b.to)) hole++; foreach (var x in b.pre.Concat(b.post)) if (!BankFile.Effects.ContainsKey(x)) hole++; } foreach (var i in BankFile.Insts.Values) { if (i.kind == 'W' && !BankFile.Waves.ContainsKey(i.wave)) hole++; foreach (var x in i.list) if (!BankFile.Insts.ContainsKey(x)) hole++; } Console.WriteLine($"{hole} broken links");
        }
    }
}
namespace Rcg
{
    public static class SoundRender
    {
        /// <summary>Plays one event and prints the level on each bus of its way out.</summary>
        public static void Probe(string dir, string[] n)
        {
            SoundCheck.Load(dir); foreach (var name in n) { Mix.Reset(); var i = new Mix.Inst(BankFile.Events[BankFile.Paths[name]]); Console.WriteLine(name + " started " + i.Start()); var o = new float[Mix.N * 2]; for (int k = 0; k < 400; k++) { Mix.Render(o); if (k % 20 != 4) continue; var l = new List<string>(); for (var b = i.input; b != null; b = b.to) l.Add($"{b.d.id.ToString()[..4]} {b.a.Max(Math.Abs):0.0000}"); Console.WriteLine($"  {k * Mix.N / 48} ms voices {i.voices.Count} pos {i.pos} dead {i.dead}: {string.Join("  ", l)}  out {Mix.Peak:0.0000}"); } }
        }
        /// <summary>Prints everything an event is made of.</summary>
        public static void Show(string dir, string[] names)
        {
            SoundCheck.Load(dir); string P(BProp[] l) => string.Concat(l.Select(p => $" [{p.id}: curves {string.Join(",", p.curves.Select(c => string.Join(" ", BankFile.Curves[BankFile.Controls.TryGetValue(c, out var q) ? q : c].p.Select(a => $"({a.x:0.###},{a.y:0.###},{a.shape:0.##})"))))} mods {string.Join(",", p.mods.Select(m => BankFile.Mods[m]).Select(m => m.type == 1 ? $"random {m.amount} {(m.down ? "down" : "both")}" : $"{m.start}>{m.peak}>{m.sustain} a{m.attack} h{m.hold} d{m.decay} r{m.release} {m.end}"))}]")); string F(Guid[] l) => string.Join(" | ", l.Select(g => BankFile.Effects[g]).Select(e => e.type < 0 ? "key for " + string.Join(",", BankFile.Effects[e.target].v) : $"fx{e.type}({string.Join(",", e.v.Take(24))}){P(e.props)}"));
            void B(string t, BBus b) => Console.WriteLine($"  {t} {b.id.ToString()[..8]} {(BankFile.Names.TryGetValue(b.id, out var n) ? n : "")} ch{b.channels} vol {b.volume} pitch {b.pitch} max {(b.max == int.MaxValue ? "-" : b.max)} steal {b.steal} pre {F(b.pre)} post {F(b.post)}{P(b.props)}");
            void I(Guid g, string t) { var i = BankFile.Insts[g]; Console.WriteLine($"    {t} {i.kind} vol {i.volume} pitch {i.pitch} loops {i.loops} chance {i.chance} offset {i.offset} bus {i.bus.ToString()[..8]}{P(i.props)} {(i.kind == 'W' && BankFile.Waves.TryGetValue(i.wave, out var w) ? $"wave {w.channels}ch {w.rate} {w.frames * 48000 / w.rate} loop {w.loop0}-{w.loop1}" : "")} {(i.ranged ? $"{i.lo}..{i.hi}" : "")}"); foreach (var c in i.list) I(c, t + "  "); }
            foreach (var n in names)
            {
                var e = BankFile.Events[BankFile.Paths[n]]; var l = BankFile.Lines[e.line]; Console.WriteLine($"{n} max {e.max} steal {e.steal}"); foreach (var p in l.locked) { Console.WriteLine($"    locked {p.at}+{p.len}"); I(p.ins, "  "); } foreach (var p in l.free) { Console.WriteLine($"    free {p.at}+{p.len}"); I(p.ins, "  "); } foreach (var r in l.regions) Console.WriteLine($"    region {r.at}+{r.len}"); foreach (var j in l.jumps) Console.WriteLine($"    jump at {j.at}"); foreach (var q in e.sheets) foreach (var i in BankFile.Sheets[q].ins) I(i, "sheet");
                foreach (var t in e.tracks) B("track to " + BankFile.Buses[t].to.ToString()[..8], BankFile.Buses[t]); B("master", BankFile.Buses[e.master]); for (var g = e.input; BankFile.Buses.TryGetValue(g, out var b); g = b.to) B("out", b);
            }
        }
        /// <summary>Plays the schedule of build/ora/name.txt and writes build/mine/name.wav.</summary>
        public static void Run(string dir, string[] names)
        {
            SoundCheck.Load(dir); Directory.CreateDirectory("../build/mine"); double busy = 0, total = 0; foreach (var name in names)
            {
                foreach (var b in Mix.Groups.Values) { } Mix.Reset(); var plan = File.ReadAllLines($"../build/ora/{name}.txt").Select(l => l.Split('\t')).ToArray(); long end = long.Parse(plan[^1][1]) + 8192, t = 0; using var f = new BinaryWriter(File.Create($"../build/mine/{name}.wav")); f.Write("RIFF"u8); f.Write((int)(36 + end * 4)); f.Write("WAVEfmt "u8); f.Write(16); f.Write((short)1); f.Write((short)2); f.Write(48000); f.Write(48000 * 4); f.Write((short)4); f.Write((short)16); f.Write("data"u8); f.Write((int)(end * 4));
                var o = new float[Mix.N * 2]; int k = 0; Mix.Inst cur = null; long stop = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); for (; t < end; t += Mix.N)
                {
                    if (cur != null && t >= stop) { cur.Stop(false); cur = null; } if (k < plan.Length && t >= long.Parse(plan[k][0])) { cur = new Mix.Inst(BankFile.Events[new Guid(Convert.FromHexString(plan[k][3]))]); cur.Start(); stop = long.Parse(plan[k][1]); k++; }
                    Mix.Render(o); foreach (var v in o) f.Write((short)MathF.Round(v * 32767));
                }
                busy += sw.Elapsed.TotalSeconds; total += end / 48000.0;
            }
            Console.WriteLine($"{total:0} s of sound in {busy:0.0} s");
        }
    }
}
public static class BusList { public static void Run(string dir) { Rcg.SoundCheck.Load(dir); foreach (var (p, g) in Rcg.BankFile.Paths) if (!p.StartsWith("event:") ) System.Console.WriteLine($"{p} {g} bus {Rcg.BankFile.Buses.ContainsKey(g)} root {Rcg.BankFile.Root == g}"); } }
