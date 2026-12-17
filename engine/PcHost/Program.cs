// Runs the game on this PC with the replacement engine, for testing without Android.
// pchost <linked folder> <..._Data> run <scene> <frames>   |   pchost <linked folder> <..._Data> readall
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.CompilerServices; using System.Runtime.Loader;
static class P
{
    static int Main(string[] a)
    {
        AssemblyLoadContext.Default.Resolving += (c, n) => { var f = Path.Combine(Path.GetFullPath(a[0]), n.Name + ".dll"); return File.Exists(f) ? c.LoadFromAssemblyPath(f) : null; };
        return Go(a);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Go(string[] a)
    {
        string data = a[1]; Rcg.Assets.OpenFile = n => File.OpenRead(Path.Combine(data, n)); Rcg.Player.DataPath = data; Rcg.Player.StreamingPath = Path.Combine(data, "StreamingAssets");
        Rcg.Player.SavePath = Path.Combine(Path.GetFullPath(a[0]), "..", "pcsave"); Directory.CreateDirectory(Rcg.Player.SavePath);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (a[2] == "readall")
        {
            Rcg.Player.MainThread = Environment.CurrentManagedThreadId; Rcg.Assets.Init(); int n = 0;
            for (int i = 0; i < Rcg.Assets.SceneNames.Length; i++) n += Rcg.Assets.LoadScene(i).Count;
            Console.WriteLine($"{Rcg.Assets.SceneNames.Length} scenes, {n} scene objects, {Rcg.Assets.LoadedCount} shared assets, {clock.ElapsedMilliseconds} ms, memory {GC.GetTotalMemory(false) / 1000000} MB");
            foreach (var r in Rcg.Assets.Resources.Values) foreach (var (f, p) in r) Rcg.Assets.Get(f, p);
            Console.WriteLine($"resources: {Rcg.Assets.Resources.Count}; assets now {Rcg.Assets.LoadedCount}; unknown classes {string.Join(", ", Rcg.Assets.Unknown.Select(k => k.Key + "x" + k.Value))}");
        }
        else if (a[2] == "translate") Translate.Run(a);
        else if (a[2] == "dump") { Rcg.Player.MainThread = Environment.CurrentManagedThreadId; Rcg.Assets.Init(); var f = Rcg.Assets.File(a[3]); int cls = int.Parse(a[4]), n = int.Parse(a[5]); foreach (long p in f.Paths.Where(p => f.Cls(p) == cls).Take(n)) { var r = f.Read(p); if (Environment.GetEnvironmentVariable("RAW") is { } raw) File.WriteAllBytes(raw, r.b.AsSpan(0, r.end).ToArray()); Console.WriteLine($"--- {p} size {r.end}"); for (int o = 0; o + 4 <= Math.Min(r.end, 900); o += 4) Console.Write($"{o}:{BitConverter.ToInt32(r.b, o)}/{BitConverter.ToSingle(r.b, o):G5} "); Console.WriteLine(); } }
        else if (a[2] == "anims")
        {
            Rcg.Player.MainThread = Environment.CurrentManagedThreadId; Rcg.Assets.Init(); int nc = 0, bad = 0, ctl = 0, badc = 0, cur = 0, miss = 0, old = 0; var use = new System.Collections.Generic.Dictionary<string, int>(); var ev = new System.Collections.Generic.Dictionary<string, int>(); var st = new System.Collections.Generic.Dictionary<string, int>(); void Inc(System.Collections.Generic.Dictionary<string, int> d, string k) => d[k] = d.GetValueOrDefault(k) + 1;
            var known = "m_IsActive m_Enabled m_Sprite m_Alpha m_AnchoredPosition.x m_AnchoredPosition.y m_SizeDelta.x m_SizeDelta.y m_AnchorMin.x m_AnchorMin.y m_AnchorMax.x m_AnchorMax.y m_Pivot.x m_Pivot.y m_LocalPosition.z m_AnchoredPosition.z m_Color.r m_Color.g m_Color.b m_Color.a m_FlipX m_FlipY m_FillAmount m_fontColor.r m_fontColor.g m_fontColor.b m_fontColor.a m_SortingOrder m_Size.x m_Size.y material._Color.r material._Color.g material._Color.b material._Color.a orthographic|size field|of|view m_fontSize m_Material m_Materials.Array.data[0] m_RaycastTarget".Split(' ').ToDictionary(s => Rcg.Crc.Of(s.Replace((char)124, (char)32)));
            foreach (var fn in Directory.GetFiles(data).Select(Path.GetFileName).Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, "^(level\\d+|sharedassets\\d+\\.assets|resources\\.assets)$")))
            {
                var f = Rcg.Assets.File(fn); foreach (long p in f.Paths) { int c = f.Cls(p); if (c is not (74 or 91)) continue; var o = Rcg.Assets.Get(f, p); if (o is null) continue; var n = Rcg.Table.Get(o);
                    if (n is Rcg.NClip k) { nc++; if (k.left != 0 || k.bindings.Sum(b => b.Count) != k.Curves && !k.legacy) { if (bad++ < 8) Console.WriteLine($"clip {k.name}: {k.left} left, {k.bindings.Sum(b => b.Count)} bound values, {k.Curves} curves"); } if (k.legacy) old++; cur += k.Curves; foreach (var b in k.bindings) { string sn = b.type == 114 && b.script.Item1 != null ? Rcg.Assets.ScriptName(b.script) : b.type.ToString(); Inc(use, $"{sn} {(known.TryGetValue(b.attr, out var kn) ? kn : b.attr.ToString())} c{b.custom}{(b.pptr ? " pptr" : "")}"); } foreach (var e in k.events) Inc(ev, e.functionName); }
                    else if (n is Rcg.NController x) { ctl++; if (x.left != 0) { if (badc++ < 8) Console.WriteLine($"controller {x.name}: {x.left} left"); } foreach (var l in x.layers) Inc(st, $"layer mode {l.mode} set {l.set}"); foreach (var m in x.machines) { foreach (var s in m.states) { Inc(st, "defaults " + s.defaults); foreach (var t in s.trans) { Inc(st, "interrupt " + t.interrupt); foreach (var q in t.conds) Inc(st, "cond " + q.mode); if (t.dest >= 30000) Inc(st, "to selector"); } foreach (var t in s.blend) foreach (var b in t) Inc(st, "blend " + b.type + (t.Length > 1 ? "+" : "")); } Inc(st, "any " + (m.any.Length > 0)); } foreach (var q in x.pars) Inc(st, "param " + q.type); if (x.behaviours.Length > 0) Inc(st, "behaviours"); }
                }
            }
            Console.WriteLine($"{nc} clips, {bad} wrong, {old} legacy, {cur} curves; {ctl} controllers, {badc} wrong"); foreach (var d in new[] { use, ev, st }) { Console.WriteLine(string.Join(Environment.NewLine, d.OrderByDescending(k => k.Value).Take(90).Select(k => $"  {k.Value} {k.Key}"))); Console.WriteLine("-----"); }
        }
        else if (a[2] == "render") { Rcg.SoundRender.Run(Rcg.Player.StreamingPath, a[3..]); }
        else if (a[2] == "show") { Rcg.SoundRender.Show(Rcg.Player.StreamingPath, a[3..]); }
        else if (a[2] == "probe") { Rcg.SoundRender.Probe(Rcg.Player.StreamingPath, a[3..]); }
        else if (a[2] == "buses") BusList.Run(Rcg.Player.StreamingPath); else if (a[2] == "sounds") { Rcg.SoundCheck.Run(Rcg.Player.StreamingPath, a[3..]); }
        else if (a[2] == "navcheck")
        {
            Rcg.Player.MainThread = Environment.CurrentManagedThreadId; Rcg.Assets.Init(); var rnd = new Random(3); int maps = 0, polys = 0, paths = 0, full = 0, bad = 0, gates = 0, longer = 0; var lens = new System.Collections.Generic.Dictionary<int, int>();
            foreach (var fn in Directory.GetFiles(data).Select(Path.GetFileName).Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, "^(level\\d+|sharedassets\\d+\\.assets|resources\\.assets)$")))
            {
                var f = Rcg.Assets.File(fn); foreach (long p in f.Paths) if (f.Cls(p) == 238)
                {
                    var n = (Rcg.NNavData)Rcg.Table.Get(Rcg.Assets.Get(f, p)); foreach (var t in n.tiles) if (t.Length >= 72 && BitConverter.ToInt32(t, 20) is > 0 and var np) { int nv = BitConverter.ToInt32(t, 24); for (int i = 0; i < np; i++) { int k = t[72 + nv * 12 + i * 32 + 28]; lens[k] = lens.GetValueOrDefault(k) + 1; lens[100 + t[72 + nv * 12 + i * 32 + 29]] = lens.GetValueOrDefault(100 + t[72 + nv * 12 + i * 32 + 29]) + 1; } }
                    int id = Rcg.Nav.Add(n, n.pos, n.rot); maps++; polys += Rcg.Nav.Polys.Count; gates += Rcg.Nav.Polys.Sum(q => q.gates.Count); var all = Rcg.Nav.Polys; if (all.Count == 0) { Rcg.Nav.Remove(id); continue; }
                    UnityEngine.Vector3 P() { var q = all[rnd.Next(all.Count)]; UnityEngine.Vector3 m = default; float w = 0; foreach (var v in q.v) { float k = (float)rnd.NextDouble() + .01f; m += v * k; w += k; } return m / w; }
                    for (int i = 0; i < 100; i++) { var a0 = P(); var b0 = P(); var r = new Rcg.Nav.Path(); if (!Rcg.Nav.Find(a0, b0, -1, r)) { bad++; continue; } paths++; if (r.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) continue; full++; bool straight = !Rcg.Nav.Ray(a0, b0, -1, out _); if (straight && r.pts.Length > 2) { longer++; if (longer < 6) Console.WriteLine($"longer {fn} {a0} {b0} : {string.Join(" ", r.pts)}"); }
                        for (int k = 1; k < r.pts.Length; k++) { var d = (r.pts[k] - r.pts[k - 1]); if (d.magnitude < .02f) continue; var u = r.pts[k - 1] + d * .001f; if (Rcg.Nav.Ray(u, r.pts[k] - d * .001f, -1, out var h) && (h.position - r.pts[k]).magnitude > .05f) { bad++; if (bad < 10) Console.WriteLine($"blocked {fn} {r.pts[k - 1]} {r.pts[k]} at {h.position} of {r.pts.Length}"); break; } } }
                    Rcg.Nav.Remove(id);
                }
            }
            Console.WriteLine($"navcheck: maps {maps}, polygons {polys}, gates {gates}, routes {paths}, complete {full}, detours {longer}, wrong {bad}; corners {string.Join(" ", lens.Select(k => k.Key + ":" + k.Value))}"); return 0;
        }
        else if (a[2] == "particles")
        {
            Rcg.Player.MainThread = Environment.CurrentManagedThreadId; Rcg.Assets.Init(); int n = 0, bad = 0; var use = new System.Collections.Generic.SortedDictionary<string, int>(); void U(string k) => use[k] = use.GetValueOrDefault(k) + 1;
            foreach (var fn in Directory.GetFiles(data).Select(Path.GetFileName).Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, "^(level\\d+|sharedassets\\d+\\.assets|resources\\.assets)$")))
            {
                var f = Rcg.Assets.File(fn); foreach (long p in f.Paths) if (f.Cls(p) == 198)
                {
                    n++; var r = f.Read(p); r.o = 12; try { var s = Rcg.PSet.Read(ref r); if (r.o != r.end) { bad++; if (bad < 8) Console.WriteLine($"off {fn} {p} {r.end - r.o}"); }
                        foreach (var x in typeof(Rcg.PSet).GetFields()) { var v = x.GetValue(s); if (v is true || v is int && x.Name is "shape" or "scaling" or "space" or "stop" or "ring" or "velMode" or "uvMode" or "uvTime" or "uvAnim" or "trailMode" or "hitType" or "quality" or "octaves" or "radMode" or "arcMode" or "place" or "trailTex" or "culling" or "ribbons") U(x.Name + "=" + v); else if (v is Rcg.MG g) { if (g.mode == 4) U(x.Name + " random color"); } } if (s.maxCount > 1000) U("max>1000"); if (s.uvOn && s.uvMode == 1) U("sprites " + s.sprites.Length); if (s.bursts.Length > 0) U("bursts"); if (s.customOn) U($"custom {s.cMode[0]} {s.cCount[0]} {s.cMode[1]} {s.cCount[1]}"); }
                    catch (Exception e) { bad++; if (bad < 8) Console.WriteLine($"fail {fn} {p} {e.Message}"); }
                }
            }
            Console.WriteLine($"particles {n}, wrong {bad}"); foreach (var k in use) Console.WriteLine($"  {k.Value,5} {k.Key}"); return 0;
        }
        else if (a[2] == "physcheck")
        {
            var rnd = new Random(5); double U(double x, double y) => x + rnd.NextDouble() * (y - x); int bad = 0, hits = 0, pens = 0, misses = 0; double worst = 0;
            Rcg.Hull Any() { var h = new Rcg.Hull(8); int k = rnd.Next(4); var c = new Rcg.D3(U(-2, 2), U(-2, 2), U(-2, 2)); h.r = 0; if (k == 0) { h.Box(c - new Rcg.D3(U(.1, 1), U(.1, 1), U(.1, 1)), c + new Rcg.D3(U(.1, 1), U(.1, 1), U(.1, 1))); return h; } h.r = k == 1 ? U(.1, 1) : k == 2 ? U(.1, .5) : 0; h.Set(k == 1 ? 1 : k == 2 ? 2 : 8 + rnd.Next(20)); for (int i = 0; i < h.n; i++) h.p[i] = c + new Rcg.D3(U(-1, 1), U(-1, 1), U(-1, 1)); h.Done(); return h; }
            for (int it = 0; it < 200000; it++)
            {
                var A = Any(); var B = Any(); var d = new Rcg.D3(U(-1, 1), U(-1, 1), U(-1, 1)).Unit; double max = 5; bool start = Rcg.Gjk.Overlap(A, B); bool hit = Rcg.Gjk.Cast(A, d, max, B, out var h);
                if (start != (hit && h.inside)) { bad++; if (bad < 10) Console.WriteLine($"start {it} {start} {hit} {h.inside} {h.t}"); continue; }
                if (!start)
                {
                    // step along and look for the first overlap
                    double lim = hit ? h.t - 1e-4 : max; for (int k = 0; k < 12; k++) { double t = lim * rnd.NextDouble(); A.Move(d * t); bool o = Rcg.Gjk.Overlap(A, B); A.Move(d * -t); if (o) { bad++; if (bad < 10) Console.WriteLine($"early {it} {hit} {h.t} at {t}"); break; } }
                    if (hit) { hits++; A.Move(d * (h.t + 1e-5)); double g = Rcg.Gjk.Distance(A, default, B, out _, out _, out _) - A.r - B.r; if (g > 1e-4) { bad++; if (bad < 10) Console.WriteLine($"short {it} {h.t} gap {g}"); } } else misses++;
                }
                else if (A.n > 2 && B.n > 2 && Rcg.Gjk.Depth(A, B, out var n, out double dep))
                {
                    pens++; A.Move(n * (dep + 1e-5)); if (Rcg.Gjk.Overlap(A, B)) { bad++; if (bad < 10) Console.WriteLine($"depth {it} {dep}"); } A.Move(n * -(dep + 1e-5)); for (int k = 0; k < 6; k++) { var q = new Rcg.D3(U(-1, 1), U(-1, 1), U(-1, 1)).Unit; A.Move(q * (dep * .99)); bool o = Rcg.Gjk.Overlap(A, B); A.Move(q * (-dep * .99)); if (!o) { bad++; if (bad < 10) Console.WriteLine($"too deep {it} {dep}"); break; } }
                }
            }
            Console.WriteLine($"physcheck: hits {hits}, misses {misses}, overlaps {pens}, wrong {bad}"); return 0;
        }
        else if (a[2] == "phys")
        {
            Rcg.Player.MainThread = Environment.CurrentManagedThreadId; Rcg.Assets.Init(); var d = new System.Collections.Generic.SortedDictionary<string, int>(); void Inc(string k) { d.TryGetValue(k, out int v); d[k] = v + 1; }
            foreach (var fn in Directory.GetFiles(data).Select(Path.GetFileName).Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, "^(level\\d+|sharedassets\\d+\\.assets|resources\\.assets)$")))
            {
                var f = Rcg.Assets.File(fn); foreach (long p in f.Paths)
                {
                    int c = f.Cls(p); if (c is 54) { var r = f.Read(p); r.o += 12; float m = r.F(), dr = r.F(), ad = r.F(); bool g = r.Bool(), k = r.Bool(); int ip = r.U8(); r.Align(); int con = r.I32(), cd = r.I32(); Inc($"body mass {m} drag {dr} gravity {g} kinematic {k} constraints {con} detection {cd}"); }
                    else if (c is 65 or 64 or 135 or 136 or 143) { var r = f.Read(p); r.o += 12; bool mat = r.Ref().p != 0, tr = r.Bool(), en = r.Bool(); r.Align(); string e = ""; if (c == 64) { e = $" convex {r.Bool()}"; } Inc($"collider {c} material {mat} trigger {tr}{e}"); }
                    else if (c is 50 or 58 or 60 or 61 or 62 or 66 or 68 or 70 or 59 or 134 or 138 or 145 or 144 or 153 or 154 or 195 or 208 or 191 or 238 or 198 or 218 or 111) Inc("class " + c);
                }
            }
            foreach (var k in d) Console.WriteLine($"{k.Value,6} {k.Key}");
        }
        else if (a[2] == "shaders") Shaders.List(a);
        else
        {
            if (Environment.GetEnvironmentVariable("REC") is { Length: > 0 } rec) { var w = File.Create(rec); Rcg.Audio.Dump = w; Rcg.Audio.Trace = p => Console.WriteLine($"[play] {Rcg.Player.Unscaled:0.00} {p}"); } bool shot = a[2] == "shot"; if (shot) { GlWindow.Open(); }
            string json = File.ReadAllText(Path.Combine(data, "RuntimeInitializeOnLoads.json"));
            Rcg.Player.MainThread = Environment.CurrentManagedThreadId; Rcg.Player.RunInitializers(json, true); if (shot) Rcg.Draw.Init(1280, 720); Rcg.Player.Boot(int.Parse(a[3])); Rcg.Player.RunInitializers(json, false); Rcg.Mods.Start(); int E(string n, int d) => int.TryParse(Environment.GetEnvironmentVariable(n), out int v) ? v : d; Rcg.Mods.Set(E("CHEATS", 0), E("SHOTS", 0), E("LAYOUT", 1), E("COMP", 0) != 0);
            for (int i = int.Parse(a[4]); i > 0 && !Rcg.Player.Quit; i--) { Play(a.Length > 6 ? a[6] : "", int.Parse(a[4]) - i); Watch.Frame(int.Parse(a[4]) - i); Rcg.Player.Step(1 / 60.0); if (shot && (i == 1 || a.Length > 5 && i % int.Parse(a[5]) == 0)) { Png.Save(Path.Combine(a[0], "..", $"shot{int.Parse(a[4]) - i}.png"), Rcg.Draw.Read(), 1280, 720); Console.WriteLine($"[shot] frame {Rcg.Player.Frame}: {Rcg.Cameras.Drawn} things, {Rcg.Draw.Calls} draw calls, {Rcg.Draw.Verts} indices"); } }
            if (Environment.GetEnvironmentVariable("CAM") != null) { foreach (var c in Rcg.Flat.All) if (c.cls == 60) { var b = c.Box; Console.WriteLine($"[poly] {c.go.name} on {c.go.tr.Root.go.name} {b.min} {b.max}"); } foreach (var c in UnityEngine.Camera.allCameras) Console.WriteLine($"[cam] {c.name} ortho {c.orthographicSize} aspect {c.aspect} at {c.transform.position} rect {c.rect} pix {c.pixelRect}"); foreach (var r in UnityEngine.Object.FindObjectsOfType<UnityEngine.SpriteRenderer>()) if (r.bounds.size.x > 30) Console.WriteLine($"[big] {r.name} {r.bounds.min} {r.bounds.max}"); }
            if (Environment.GetEnvironmentVariable("AREA") is { } ar) { var q = Array.ConvertAll(ar.Split(','), float.Parse); foreach (var r in Rcg.All<Rcg.NRend>.L) { var b = r.World; if (b.max.x < q[0] || b.min.x > q[2] || b.max.y < q[1] || b.min.y > q[3]) continue; string path = ""; for (var t = r.go?.tr; t != null; t = t.parent) path = t.go?.name + "/" + path; Console.WriteLine($"[area] live {r.Live} off {r.forceOff} ready {r.Ready} seen {r.visible} layer {r.go?.layer} sort {r.layerId}/{r.order} {b.min} {b.max} {r.GetType().Name} {path}"); } }
            if (Environment.GetEnvironmentVariable("TEX") is { Length: > 0 } tx) foreach (var o in Rcg.All<Rcg.NRend>.L.OfType<Rcg.NSpriteRend>().Where(r => r.go?.name == tx)) { var sp = Rcg.Table.Get<Rcg.NSprite>(o.sprite); var t = Rcg.NTex.Of(sp.tex); Console.WriteLine($"[tex] {sp.name} rect {sp.rect} tex {sp.texRect} verts {sp.v.Length} {t.name} {t.w}x{t.h} format {t.format}"); var u = sp.uv; float umin = u.Min(q => q.x), umax = u.Max(q => q.x), vmin = u.Min(q => q.y), vmax = u.Max(q => q.y); Console.WriteLine($"[alpha] uv {umin:0.000}..{umax:0.000} {vmin:0.000}..{vmax:0.000} data {t.data?.Length}"); var td = t.Data(); if (td != null) for (int k = 0; k <= 20; k++) { int y = Math.Min(t.h - 1, (int)((vmin + (vmax - vmin) * k / 20) * t.h)); int op = 0, n = 0; long rgb = 0; for (int x = (int)(umin * t.w); x < (int)(umax * t.w); x++) { int i = (y * t.w + x) * 4; n++; if (td[i + 3] > 250) { op++; rgb += td[i] + td[i + 1] + td[i + 2]; } } Console.WriteLine($"[alpha] {k * 5}% up: opaque {100f * op / Math.Max(1, n):0}% brightness {(op == 0 ? 0 : rgb / 3f / op):0}"); } Rcg.Draw.SetTarget(null); Rcg.Draw.SetView(null); Rcg.Draw.Clear(true, true, new UnityEngine.Color(0, 1, 0, 1)); Rcg.Draw.Film(t, 1, 1); Png.Save(Path.Combine(a[0], "..", "tex.png"), Rcg.Draw.Read(), 1280, 720); }
            if (Environment.GetEnvironmentVariable("PHYS") is { } who) foreach (var b in Rcg.Phys.Bodies) if (b.go.name.Contains(who)) { Console.WriteLine($"[phys] {b.go.name} pos {b.pos.V} vel {b.vel.V} kin {b.kinematic} lock {b.lockBits} shapes {b.shapes.Count} of {Rcg.Phys.Count}"); foreach (var q in b.shapes) Console.WriteLine($"   own {q.cls} trig {q.trigger} layer {q.go.layer} {q.go.name} {q.hull.min.V} {q.hull.max.V} pts {q.hull.n}"); for (int i = 0; i < Rcg.Phys.Count; i++) { var c = Rcg.Phys.Cells[i].c; var h = c.hull; if (Environment.GetEnvironmentVariable("ALLC") != null || c.body != b && h.min.x < b.pos.x + 1 && h.max.x > b.pos.x - 1 && h.min.z < b.pos.z + 1 && h.max.z > b.pos.z - 1) Console.WriteLine($"   near {c.cls} trig {c.trigger} layer {c.go.layer} {c.go.name} {h.min.V} {h.max.V} tris {c.triN?.Length}"); } }
            if (Environment.GetEnvironmentVariable("PEEK") is { Length: > 0 } peek) foreach (var w in peek.Split(' ')) Peek(w);
            foreach (var k in Rcg.Stub.Seen.OrderByDescending(k => k.Value)) Console.WriteLine($"[missing] {k.Value,7} {k.Key}");
        }
        Console.WriteLine(Rcg.Player.Report()); Console.Write(Rcg.Audio.Report()); Rcg.Audio.Dump?.Flush(); Console.Out.Flush(); Environment.Exit(0); return 0;
    }
    /// <summary>Prints the fields of every live object of a class.</summary>
    static void Peek(string cls)
    {
        for (int i = 1; i < Rcg.Table.Count; i++)
        {
            var n = Rcg.Table.At(i); if (n?.obj == null || n.obj.GetType().Name != cls) continue; Console.WriteLine($"[peek] {cls} #{n.id} {n.name} {(n as Rcg.NComponent)?.go?.name} live {(n as Rcg.NComponent)?.Live}");
            for (var t = n.obj.GetType(); t != null && t.Namespace != "UnityEngine"; t = t.BaseType) foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
            {
                object v = null; try { v = f.GetValue(n.obj); } catch (Exception e) { v = e.Message; } string s = v is System.Collections.ICollection c ? $"[{c.Count}] " + string.Join(", ", c.Cast<object>().Take(60).Select(x => x == null ? "NULL" : x.ToString())) : v?.ToString() ?? "null"; Console.WriteLine($"    {f.Name} = {(s.Length > 600 ? s[..600] : s)}");
            }
        }
    }
    /// <summary>Presses buttons by a list such as "A@300 Right@400-460" (frame numbers); a "2:" in front means the second pad.</summary>
    static void Play(string script, int frame)
    {
        foreach (var w in script.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = w.Split('@'); int pad = 0; string n = p[0]; if (n.StartsWith("2:")) { pad = 1; n = n[2..]; } var r = p[1].Split('-'); int from = int.Parse(r[0]), to = r.Length > 1 ? int.Parse(r[1]) : from + 6; if (frame != from && frame != to) continue;
            if (pad == 1) Rcg.Pads.P[1].connected = true; Rcg.Pads.Button(pad, (int)typeof(Rcg.Pads).GetField(n).GetValue(null), frame == from);
        }
    }
}
