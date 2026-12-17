using System; using System.Collections; using System.Linq; using System.Reflection;
/// <summary>Switches cheats at given frames and prints the player's numbers. CHEATRUN="2700:4:16 2800:0:0" (frame:cheats:pressed), WATCH=30.</summary>
static class Watch
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
    static object Get(object o, string n) { for (var t = o as Type ?? o.GetType(); t != null; t = t.BaseType) { object w = o is Type ? null : o; var p = t.GetProperty(n, F); if (p != null) return p.GetValue(w); var f = t.GetField(n, F); if (f != null) return f.GetValue(w); } return "?" + n; }
    static string[] plan = (Environment.GetEnvironmentVariable("CHEATRUN") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries); static int every = int.TryParse(Environment.GetEnvironmentVariable("WATCH"), out int v) ? v : 0;
    static readonly int perf = int.TryParse(Environment.GetEnvironmentVariable("PERF"), out int pf) ? pf : 0;
    // SHOP=frame opens a shop for player 1, SHOP+200 moves on to player 2, SHOP+800 closes it, SHOP+1100 opens the phones.
    static readonly int shop = int.TryParse(Environment.GetEnvironmentVariable("SHOP"), out int sf) ? sf : 0;
    static void Shop(int f)
    {
        int k = f - shop; if (Environment.GetEnvironmentVariable("PHONE") == f.ToString()) k = 1100; else if (shop == 0 || k != 0 && k != 200 && k != 800 && k != 1100) return; var a = Rcg.Assets.LoadAssembly("Assembly-CSharp"); Type T(string n) => a.GetType(n) ?? a.GetType("RCG." + n);
        if (k == 1100) { var m = UnityEngine.Object.FindObjectOfType(T("UI_PhoneManager")); T("GameState").GetField("CurrentState", F).SetValue(null, Enum.Parse(T("GameStates"), "Paused")); m.GetType().GetMethod("OpenPhones").Invoke(m, null); return; }
        var s = Get(T("UI_StoreScreenV2"), "Instance"); Console.WriteLine($"[shop] {k}: screen {s}");
        if (k == 0) { var i = UnityEngine.Resources.FindObjectsOfTypeAll(T("Data_Store")); Console.WriteLine("[shop] stores " + string.Join(", ", i.Select(x => x.name))); var st = i.FirstOrDefault(x => Get(x, "StoreType").ToString() == "Regular" && !x.name.Contains("Debug")); var lm = UnityEngine.Object.FindObjectOfType(T("LevelMusic")); string song = lm.GetType().GetFields(F).Where(x => x.FieldType == typeof(string)).Select(x => x.GetValue(lm) as string).FirstOrDefault(x => x?.StartsWith("event:/") == true); var mf = st.GetType().GetField("_storeMusic", F); Console.WriteLine($"[shop] music {song} field {mf}"); mf?.SetValue(st, song); s.GetType().GetField("StoreDisplayData").SetValue(s, st); T("GameState").GetField("CurrentState", F).SetValue(null, Enum.Parse(T("GameStates"), "Paused")); UnityEngine.Time.timeScale = 0; s.GetType().GetMethod("ShowStore").Invoke(s, new object[] { 0 }); }
        else s.GetType().GetMethod("LeaveStore").Invoke(s, null);
    }
    public static void Frame(int f)
    {
        if (f == 2700 && Environment.GetEnvironmentVariable("PDUMP") == "1") foreach (var o in UnityEngine.Resources.FindObjectsOfTypeAll(Rcg.Assets.LoadAssembly("UnityEngine.ParticleSystemModule").GetType("UnityEngine.ParticleSystem")))
            { var q = Rcg.Table.Get(o) as Rcg.NParticles; if (q == null || !q.s.uvOn || q.s.uvMode != 1 || q.s.sprites.Length == 0) continue; var sp = Rcg.NSprite.Of(q.s.sprites[0]); if (sp == null) continue; var rr = q.go.comps.OfType<Rcg.NParticleRend>().First(); string path = q.go.name; for (var t = q.go.tr.parent; t != null; t = t.parent) path = t.go.name + "/" + path; Console.WriteLine($"[p] {path} sprite {sp.name} x{q.s.sprites.Length} {sp.rect.width}x{sp.rect.height} ppu {sp.ppu} pivot {sp.pivot} rend {rr.pivot} mode {rr.mode} box {sp.v.Min(z => z.x):0.00},{sp.v.Min(z => z.y):0.00}..{sp.v.Max(z => z.x):0.00},{sp.v.Max(z => z.y):0.00} size {q.s.sx.At(0, 0):0.00} 3d {q.s.size3} at {q.go.tr.Pos}"); }
        if (Environment.GetEnvironmentVariable("FX") is { } fx && f >= 2800 && f % 60 == 0)
        {
            var ga = Rcg.Assets.LoadAssembly("Assembly-CSharp"); var gpm = UnityEngine.Object.FindObjectOfType(ga.GetType("PlayerManager") ?? ga.GetType("RCG.PlayerManager")); var me = ((IEnumerable)Get(gpm, "Players")).Cast<UnityEngine.Component>().First(); var at = (UnityEngine.Vector2)Get(Get(me, "CharacterSprite"), "RendererPosition");
            var names = fx.Split(','); string nm = names[(f - 2800) / 60 % names.Length]; var pre = UnityEngine.Resources.FindObjectsOfTypeAll(typeof(UnityEngine.GameObject)).First(x => x.name == nm && ((UnityEngine.GameObject)x).transform.parent == null); UnityEngine.Object.Instantiate(pre, new UnityEngine.Vector3(at.x, at.y, me.transform.position.z - 5), UnityEngine.Quaternion.identity); Console.WriteLine($"[fx] {f} {nm}");
        }
        if (Environment.GetEnvironmentVariable("BUS") is { } bus && int.TryParse(bus, out int b0) && (f == b0 || f == b0 + 400 && Environment.GetEnvironmentVariable("BUSOPEN") != "0"))
        {
            var ba = Rcg.Assets.LoadAssembly("Assembly-CSharp"); Type T(string n) => ba.GetType(n) ?? ba.GetType("RCG." + n);
            object Inst(string n) { for (var t = T(n); t != null; t = t.BaseType) { var pi = t.GetProperty("instance", F | BindingFlags.Static) ?? t.GetProperty("Instance", F | BindingFlags.Static); if (pi != null) return pi.GetValue(null); } return null; }
            if (f == b0)
            {
                var pd = Inst("PersistentData"); foreach (var n in new[] { "Bus Stop Crosstown School Front Gate", "Bus Stop Crosstown Mall Entrance", "Bus Stop Downtown Transit Center", "Bus Stop Downtown City Streets", "Bus Stop Uptown Shopping Area", "Bus Stop Beach Homes", "Bus Stop Sanwakai Tower Entrance" }) pd.GetType().GetMethod("UnlockBusStop").Invoke(pd, new object[] { n });
                var dd = Activator.CreateInstance(T("DoorData")); foreach (var (k, v) in new[] { ("ToScene", (object)"World_2_FrontGate"), ("ToDoor", "DoorBusStopSpawn"), ("DisableDoorAfterPositioning", true) }) { var fi = dd.GetType().GetField(k, F); if (fi != null) fi.SetValue(dd, v); else dd.GetType().GetProperty(k, F).SetValue(dd, v); }
                var rs = Inst("RoomSwitch"); rs.GetType().GetMethods(F).First(m => m.Name == "ChangeRoom" && m.GetParameters().Length == 3).Invoke(rs, new[] { dd, (object)1f, false }); Console.WriteLine("[bus] went to front gate");
            }
            else { var bd = Inst("BusStopData"); Console.WriteLine($"[bus] data {((System.Collections.IDictionary)Get(bd, "m_Entries")).Count} on {((UnityEngine.Component)bd).gameObject.name} file {System.IO.File.Exists(System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath, "busstopdata.json"))}"); foreach (var nd in UnityEngine.Resources.FindObjectsOfTypeAll(T("UI_BusStopNode"))) Console.WriteLine($"[bus] node {nd.name} {Get(nd, "m_StopName")} entry {Get(nd, "m_MyDataEntry") != null} awake {Get(nd, "m_Display") != null} up {((UnityEngine.Component)nd).transform.parent?.name}/{((UnityEngine.Component)nd).transform.parent?.parent?.name} act {((UnityEngine.Component)nd).gameObject.activeSelf}"); var mm = Inst("UI_BusStopMenuManager"); mm.GetType().GetMethod("OpenMenu").Invoke(mm, new object[] { Enum.ToObject(T("UI_BusStopMenuManager+PlayerNum") ?? mm.GetType().GetNestedType("PlayerNum"), Environment.GetEnvironmentVariable("BUSOPEN") == "2" ? 1 : 0) }); Console.WriteLine("[bus] menu opened"); }
        }
        try { Shop(f); } catch (Exception e) { Console.WriteLine("[shop] " + e); }
        if (perf > 0 && f == perf) Rcg.Perf.Take();
        foreach (var s in plan) { var q = Array.ConvertAll(s.Split(':'), int.Parse); if (q[0] == f) { Rcg.Mods.Set(q[1], q[2], 1, Environment.GetEnvironmentVariable("COMP") == "1"); Console.WriteLine($"[cheat] frame {f}: on {q[1]} pressed {q[2]}"); } }
        if (every == 0 || f % every != 0) return;
        var a = Rcg.Assets.LoadAssembly("Assembly-CSharp"); var pmT = (a.GetType("PlayerManager") ?? a.GetType("RCG.PlayerManager")); object pm = f < 1800 ? null : UnityEngine.Object.FindObjectOfType(pmT); if (pm == null || Get(pm, "Players") is not IEnumerable ps) return; object inv = UnityEngine.Object.FindObjectOfType((a.GetType("PlayerGlobalInventory") ?? a.GetType("RCG.PlayerGlobalInventory"))); string line = "";
        foreach (var p in ps) { if (p is not UnityEngine.Component c || c == null) continue; object money = "?"; if (inv != null) money = Get(((IList)Get(inv, "PlayerInventories"))[Convert.ToInt32(Get(p, "PlayerCharacter"))], "Money"); line += $" | {Get(p, "PlayerCharacter")} health {Get(p, "Stamina")} special {Get(p, "Special")}/{Get(p, "MaxSpecial")} xp {Get(Get(p, "_PlayerStatSystem"), "EXP")} money {money} walk {Get(p, "WalkSpeed")} jump {Get(p, "JumpImpulse")} at {c.transform.position}"; }
        var es = UnityEngine.Object.FindObjectsOfType((a.GetType("EnemyEnitity") ?? a.GetType("RCG.EnemyEnitity"))); line += " | enemies " + string.Join(",", es.Select(e => $"{Get(e, "Stamina")}{(((UnityEngine.Behaviour)e).enabled ? "" : "(off)")}")); Console.WriteLine($"[watch] {f} time x{UnityEngine.Time.timeScale}{line}");
    }
}
