using System; using System.Collections.Generic; using System.IO; using System.Linq; using Rcg;
static class Shaders
{
    public static IEnumerable<(string file, long id, ShaderFile s)> All(string data)
    {
        foreach (var n in Directory.GetFiles(data, "*.assets").Select(Path.GetFileName).Append("globalgamemanagers.assets").Distinct().Append("library/unity_builtin_extra").Append("library/unity default resources"))
        {
            var f = Assets.File(n); foreach (long p in f.Paths.Where(p => f.Cls(p) == 48)) { ShaderFile s; try { s = new ShaderFile(f.Read(p)); } catch (Exception e) { Console.WriteLine($"FAILED {n}:{p} {e.Message}"); continue; } yield return (n, p, s); }
        }
    }
    public static void List(string[] a)
    {
        Player.MainThread = Environment.CurrentManagedThreadId; Assets.Init(); int vs = 0, n = 0, bad = 0;
        foreach (var (f, id, s) in All(a[1]))
        {
            int v = s.subs.Sum(x => x.passes.Sum(p => p.progs.Sum(g => g.subs.Count))); vs += v; n++; if (s.Left != 0) bad++;
            Console.WriteLine($"{s.name} | {f}:{id} | passes {string.Join("+", s.subs.Select(x => x.passes.Count))} | programs {v} | records {s.Records} | left {s.Left}");
        }
        Console.WriteLine($"{n} shaders, {vs} programs, {bad} not read exactly"); Materials.Count(); TexInfo.Count(a[1]); if (a.Length > 3) foreach (var (f, id, s) in All(a[1]).Where(x => x.s.name is "Sprites/Default" or "TextMeshPro/Mobile/Distance Field").Take(2)) { Console.WriteLine(s.name); foreach (var g in s.subs[0].passes[0].progs.Take(2)) { Console.WriteLine($" common: {g.common.vars.Count} vars, {g.common.cbs.Count} buffers"); foreach (var u in g.subs.Take(2)) { Console.WriteLine($" type {u.type} blob {u.blob} params {u.paramBlob} kw {string.Join(",", u.keywords.Select(k => s.keywords[k]))}"); foreach (var rec in new[] { s.Record(u.blob), s.Record(u.paramBlob) }) { Console.WriteLine("  " + rec.Count + ": " + System.Text.RegularExpressions.Regex.Replace(Convert.ToHexString(rec.Take(900).ToArray()), "(.{8})", "$1 ")); Console.WriteLine("  " + new string(rec.Take(900).Select(b => b >= 32 && b < 127 ? (char)b : (char)46).ToArray())); } } } }
    }
}
static class Materials
{
    /// <summary>How many renderers of all scenes use each shader.</summary>
    public static void Count()
    {
        var by = new Dictionary<string, (int n, HashSet<string> mats, HashSet<string> kw)>(); var cams = new Dictionary<string, int>(); var classes = new Dictionary<string, int>(); var names = new Dictionary<(SFile, long), string>();
        for (int i = 0; i < Assets.SceneNames.Length; i++)
        {
            var f = Assets.File("level" + i);
            foreach (long p in f.Paths)
            {
                int c = f.Cls(p); classes[c.ToString()] = classes.GetValueOrDefault(c.ToString()) + 1;
                if (c is 23 or 212 or 137 or 199 or 120 or 96)
                {
                    var r = f.Read(p); r.o = 16; int o = r.o; r.o = 16; // renderer header: flags, layers, lightmap data, then the material list
                    for (int at = 16; at + 16 < r.end && at < 140; at += 4) { r.o = at; int n = r.I32(); if (n < 1 || n > 32 || at + 4 + 12 * n > r.end) continue; var q = new List<(SFile, long)>(); bool ok = true; for (int k = 0; k < n && ok; k++) { try { var x = r.Ref(); ok = x.Item1 != null && x.Item1.Has(x.Item2) && x.Item1.Cls(x.Item2) == 21; q.Add(x); } catch { ok = false; } } if (!ok) continue;
                        foreach (var m in q) { var mr = m.Item1.Read(m.Item2); string mn = mr.Str(); var sh = mr.Ref(); string sn = sh.Item1 == null ? "none" : names.TryGetValue(sh, out var z) ? z : names[sh] = new ShaderFile(sh.Item1.Read(sh.Item2)).name; int nk = mr.I32(); var kw = new List<string>(); for (int k = 0; k < nk; k++) kw.Add(mr.Str()); string key = sn + " (" + c + ")"; if (!by.TryGetValue(key, out var e)) by[key] = e = (0, new(), new()); e.mats.Add(mn); e.kw.Add(string.Join(" ", kw)); by[key] = (e.n + 1, e.mats, e.kw); } break; }
                }
            }
        }
        foreach (var k in by.OrderByDescending(k => k.Value.n)) Console.WriteLine($"{k.Value.n,7} {k.Key}: {k.Value.mats.Count} materials, keywords: {string.Join(" | ", k.Value.kw)}");
        Console.WriteLine(string.Join(", ", classes.OrderByDescending(k => k.Value).Select(k => k.Key + ":" + k.Value)));
    }
}
static class TexInfo
{
    public static void Count(string data)
    {
        var by = new Dictionary<string, (int n, long bytes, int max)>();
        foreach (var n in Directory.GetFiles(data).Select(Path.GetFileName).Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, "^(level\\d+|sharedassets\\d+\\.assets|resources\\.assets)$")))
        {
            var f = Assets.File(n); foreach (long p in f.Paths.Where(p => f.Cls(p) == 28))
            { var r = f.Read(p); r.Str(); r.I32(); r.Bool(); r.Bool(); r.Align(); int w = r.I32(), h = r.I32(), size = r.I32(); r.I32(); int fmt = r.I32(), mips = r.I32(); string k = ((UnityEngine.TextureFormat)fmt) + (mips > 1 ? " mips" : ""); var e = by.GetValueOrDefault(k); by[k] = (e.n + 1, e.bytes + size, Math.Max(e.max, Math.Max(w, h))); }
        }
        foreach (var k in by.OrderByDescending(k => k.Value.bytes)) Console.WriteLine($"texture {k.Key}: {k.Value.n}, {k.Value.bytes / 1e6:F0} MB, largest {k.Value.max}");
    }
}
static class Translate
{
    static ReadOnlySpan<byte> Code(ShaderFile s, uint i) { var r = s.Record(i).AsSpan(); int at = r.IndexOf("DXBC"u8); return at < 0 ? default : r[at..]; }
    public static void Run(string[] a)
    {
        Player.MainThread = Environment.CurrentManagedThreadId; Assets.Init(); GlWindow.Open(); Console.WriteLine(Gl.Str(0x1F01) + " | " + Gl.Str(0x1F02) + " | " + Gl.Str(0x8B8C));
        int ok = 0, n = 0; var fails = new Dictionary<string, int>(); var done = new HashSet<(ShaderFile, uint, uint)>(); var dir = Directory.CreateDirectory(Path.Combine(a[0], "..", "glsl")).FullName; var bad = new HashSet<string>();
        foreach (var (f, id, s) in All2(a[1]))
            foreach (var p in s.subs.SelectMany(x => x.passes))
                foreach (var v in p.progs[0].subs.Where(v => !Code(s, v.blob).IsEmpty))
                {
                    // the pixel program with the same keywords, as far as the pixel side knows them
                    var fs = p.progs[1].subs.Where(q => q.keywords.All(v.keywords.Contains)).OrderByDescending(q => q.keywords.Length).FirstOrDefault() ?? p.progs[1].subs.FirstOrDefault(); if (fs == null || !done.Add((s, v.blob, fs.blob))) continue; n++; string vt = null, ft = null;
                    try { var x = new Dxbc(Code(s, v.blob), false); var y = new Dxbc(Code(s, fs.blob), true); ft = y.Translate(null); vt = x.Translate(y.flat); Gl.DeleteProgram(Gl.Link(Gl.Compile(0x8B31, vt), Gl.Compile(0x8B30, ft))); ok++; if (s.name is "Sprites/Default" or "UI/Default" or "TextMeshPro/Distance Field") File.WriteAllText(Path.Combine(dir, s.name.Replace('/', '_') + "_" + v.blob + ".txt"), vt + "\n//////// pixel\n" + ft); }
                    catch (Exception e) { string k = e.Message.Split('\n')[0]; fails[k] = fails.GetValueOrDefault(k) + 1; bad.Add(s.name); if (vt != null) File.WriteAllText(Path.Combine(dir, "FAIL_" + s.name.Replace('/', '_') + ".txt"), e.Message + vt + "\n////////\n" + ft); }
                }
        Console.WriteLine($"{ok} of {n} shader programs translated, compiled and linked"); foreach (var k in fails.OrderByDescending(k => k.Value)) Console.WriteLine($"  {k.Value} x {k.Key}"); Console.WriteLine("with failures: " + string.Join(", ", bad));
    }
    static IEnumerable<(string, long, ShaderFile)> All2(string d) => Shaders.All(d);
}
