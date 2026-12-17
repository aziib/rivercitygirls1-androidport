using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Reflection; using UnityEngine; using UnityEngine.SceneManagement; using Object = UnityEngine.Object;
namespace Rcg
{
    public class NComponent : Native
    {
        public NGameObject go; public bool enabled = true; public Rd raw; public object data;
        public override void Parse(Rd r) => raw = r;
        /// <summary>Points links inside a copied object at the copy.</summary>
        public virtual void Remap(Cloner c) { }
        public int slot = -1;
        /// <summary>Called when the component starts or stops being active and enabled.</summary>
        public virtual void Switched(bool on) { }
        public virtual (Func<float> g, Action<float> s) Animate(string prop, int axis) => default;
        /// <summary>Being destroyed: from its OnDisable on, the game must see it as switched off.</summary>
        public bool dying; public bool Live => enabled && !dying && go != null && go.active;
    }
    public sealed class NGameObject : Native
    {
        public List<NComponent> comps = new(); public int layer, tag, scene; public bool self = true, active; public NTransform tr; public NBody body; public NCanvas canvas { get { foreach (var c in comps) if (c is NCanvas x) return x; return null; } }
        public override Native Copy() { var n = (NGameObject)base.Copy(); n.comps = new(); n.tr = null; n.body = null; n.scene = 0; n.active = false; return n; }
    }
    public sealed class NScript : NComponent
    {
        public int order; public bool awake, on, started, startQueued; public List<Co> cos; public Messages msg; public Action update, late, fixedUpdate;
        public override Native Copy() { var n = (NScript)base.Copy(); n.awake = n.on = n.started = n.startQueued = false; n.cos = null; n.update = n.late = n.fixedUpdate = null; return n; }
    }

    /// <summary>The methods Unity calls by name on a script class.</summary>
    public sealed class Messages
    {
        static readonly Dictionary<Type, Messages> cache = new(); readonly Dictionary<string, MethodInfo> m = new(); readonly Type type;
        public readonly MethodInfo Awake, OnEnable, Start, Update, LateUpdate, FixedUpdate, OnDisable, OnDestroy; public readonly int defaultOrder;
        Messages(Type t)
        {
            type = t; Awake = Find("Awake"); OnEnable = Find("OnEnable"); Start = Find("Start"); Update = Find("Update"); LateUpdate = Find("LateUpdate"); FixedUpdate = Find("FixedUpdate"); OnDisable = Find("OnDisable"); OnDestroy = Find("OnDestroy");
            defaultOrder = t.GetCustomAttribute<DefaultExecutionOrder>(true)?.order ?? 0;
        }
        public static Messages Of(Type t) { if (!cache.TryGetValue(t, out var v)) cache[t] = v = new Messages(t); return v; }
        public MethodInfo Find(string name)
        {
            if (m.TryGetValue(name, out var r)) return r;
            for (var t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject) && t != typeof(object) && r == null; t = t.BaseType)
                foreach (var x in t.GetMember(name, MemberTypes.Method, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (r == null || ((MethodInfo)x).GetParameters().Length < r.GetParameters().Length) r = (MethodInfo)x;
            return m[name] = r;
        }
        public static Action Bind(MethodInfo m, object o) => m == null || m.GetParameters().Length > 0 || m.ReturnType != typeof(void) ? null : (Action)Delegate.CreateDelegate(typeof(Action), m.IsStatic ? null : o, m);
    }

    /// <summary>Creation, activation and destruction, in Unity's order.</summary>
    public static class Life
    {
        [ThreadStatic] static bool making;
        public static bool Making => making;
        public static Object Blank(Type t) { var o = (Object)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t); GC.SuppressFinalize(o); return o; }
        /// <summary>Runs the script's constructor, so its field defaults are set, without registering it with the engine.</summary>
        public static Object New(Type t)
        {
            bool was = making; making = true;
            try { return (Object)Activator.CreateInstance(t, true); } catch (MissingMethodException) { return Blank(t); } catch (Exception e) { Log.Error("constructor of " + t, e); return Blank(t); } finally { making = was; }
        }
        public static void EnableAsset(Native n)
        {
            if (n.obj is not ScriptableObject) return; var m = Messages.Of(n.obj.GetType());
            Call(n.obj, m.Awake, "Awake"); Call(n.obj, m.OnEnable, "OnEnable");
        }
        public static object Call(object o, MethodInfo m, string what, params object[] args)
        {
            if (m == null) return null;
            try { return m.Invoke(m.IsStatic ? null : o, m.GetParameters().Length == 0 ? null : args); } catch (Exception e) { Log.Error($"{o.GetType().Name}.{what}", e); return null; }
        }

        public static NGameObject Create(GameObject o, string name, params Type[] types)
        {
            var g = Table.Add(o, new NGameObject { name = name ?? "", active = true, scene = Scenes.Active }); Scenes.AddRoot(g); AddTransform(g, false); return g;
        }
        static NTransform AddTransform(NGameObject g, bool rect)
        {
            var old = g.tr; var t = Table.Add(Blank(rect ? typeof(RectTransform) : typeof(Transform)), new NTransform { isRect = rect, go = g }); g.tr = t;
            if (old == null) { g.comps.Insert(0, t); return t; }
            g.comps[g.comps.IndexOf(old)] = t; t.pos = old.pos; t.rot = old.rot; t.scale = old.scale; t.kids = old.kids; t.parent = old.parent;
            foreach (var k in t.kids) k.parent = t;
            if (t.parent != null) t.parent.kids[t.parent.kids.IndexOf(old)] = t;
            Table.Remove(old); t.Dirty(); return t;
        }
        public static Component Add(NGameObject g, Type t)
        {
            if (t == null || t.IsAbstract || !typeof(Component).IsAssignableFrom(t)) return null;
            if (typeof(Transform).IsAssignableFrom(t)) { if (t == typeof(RectTransform) && !g.tr.isRect) AddTransform(g, true); return (Component)g.tr.obj; }
            foreach (RequireComponent q in t.GetCustomAttributes(typeof(RequireComponent), true)) foreach (var x in new[] { q.m_Type0, q.m_Type1, q.m_Type2 }) if (x != null && Get(g, x) == null) Add(g, x);
            var n = (NComponent)Assets.Make(t); var o = n is NScript ? New(t) : Blank(t); n.go = g; if (n is NScript s) s.order = Messages.Of(t).defaultOrder; if (n is NSpriteRend sr) sr.mats = new Object[] { SpriteCallsR.Default };
            Table.Add(o, n); g.comps.Add(n); if (g.active) Enable(n); return (Component)o;
        }
        public static NComponent Get(NGameObject g, Type t) { foreach (var c in g.comps) if (t.IsInstanceOfType(c.obj)) return c; return null; }

        public static void Enable(NComponent n)
        {
            if (n is not NScript s) { if (n.Live) n.Switched(true); return; } var o = s.obj; if (o is null) return; s.msg ??= Messages.Of(o.GetType());
            if (!s.awake) { s.awake = true; Call(o, s.msg.Awake, "Awake"); }
            if (s.destroyed || s.on || !s.Live) return;
            s.on = true; Call(o, s.msg.OnEnable, "OnEnable"); if (!s.destroyed && s.on) Player.Register(s);
        }
        public static void Disable(NComponent n, bool stop)
        {
            if (n is not NScript s) { n.Switched(false); return; } if (s.obj is null) return;
            if (s.on) { s.on = false; Player.Unregister(s); Call(s.obj, s.msg.OnDisable, "OnDisable"); }
            if (stop) Player.StopAll(s);
        }
        public static void Activate(NGameObject root, bool parentActive)
        {
            var on = new List<NComponent>(); Mark(root, parentActive, on, null); foreach (var c in on.OrderBy(c => c is NScript s ? s.order : 0)) if (!c.destroyed && c.go.active) Enable(c);
        }
        /// <summary>Sets the active flag on a whole tree and collects the components that change.</summary>
        static void Mark(NGameObject g, bool parent, List<NComponent> on, List<NComponent> off)
        {
            bool now = parent && g.self; if (now != g.active) { g.active = now; (now ? on : off)?.AddRange(g.comps); }
            foreach (var k in g.tr.kids) Mark(k.go, now, on, off);
        }
        /// <summary>Activates many objects at once, as a scene load does: every Awake and OnEnable in script order.</summary>
        public static void ActivateAll(List<NGameObject> roots)
        {
            var on = new List<NComponent>(); foreach (var g in roots) Mark(g, true, on, null);
            // A scene load wakes every object that was active in the file, even one whose parent switched itself off in its own Awake (menus do this).
            foreach (var c in on.OrderBy(c => c is NScript s ? s.order : 0)) if (!c.destroyed) { if (c.go.active) Enable(c); else if (c is NScript { awake: false, obj: not null } q) { q.msg ??= Messages.Of(q.obj.GetType()); q.awake = true; Call(q.obj, q.msg.Awake, "Awake"); } }
        }
        public static void Refresh(NGameObject g)
        {
            bool parent = g.tr.parent?.go.active ?? g.scene != 0; var on = new List<NComponent>(); var off = new List<NComponent>(); Mark(g, parent, on, off);
            foreach (var c in off) Disable(c, true);
            foreach (var c in on.OrderBy(c => c is NScript s ? s.order : 0)) if (!c.destroyed && c.go.active) Enable(c);
        }
        public static void SetActive(NGameObject g, bool v) { if (g.self == v) return; g.self = v; if (g.Persistent) return; Refresh(g); }
        public static void SetEnabled(NComponent c, bool v) { if (c.enabled == v) return; c.enabled = v; if (c.go == null || !c.go.active || c.Persistent) return; if (v) Enable(c); else Disable(c, false); }

        /// <summary>Tells a parent that children were added, removed or reordered. Layout groups arrange themselves again on this.</summary>
        public static void ChildrenChanged(NTransform p) { if (p?.go is not { active: true } g || g.Persistent) return; foreach (var c in g.comps.ToArray()) if (c is NScript { on: true } s && s.msg.Find("OnTransformChildrenChanged") is { } m) Call(s.obj, m, "OnTransformChildrenChanged"); }
        public static void Destroy(Native n)
        {
            if (n.destroyed || n.obj is null) return;
            switch (n)
            {
                case NTransform: return;
                case NGameObject g:
                    var all = new List<NGameObject>(); Walk(g, all);
                    foreach (var x in all) foreach (var c in x.comps) c.dying = true; foreach (var x in all) foreach (var c in x.comps.ToArray()) Disable(c, true);
                    foreach (var x in all) foreach (var c in x.comps.ToArray()) if (c is NScript { awake: true } s && s.obj is { } so) Call(so, s.msg.OnDestroy, "OnDestroy");
                    var up = g.tr.parent; if (g.tr.parent != null) { g.tr.parent.kids.Remove(g.tr); g.tr.parent = null; } else Scenes.RemoveRoot(g);
                    foreach (var x in all) { foreach (var c in x.comps) if (!c.destroyed) Table.Remove(c); if (!x.destroyed) Table.Remove(x); }
                    if (up is { destroyed: false }) ChildrenChanged(up);
                    break;
                case NComponent c:
                    c.dying = true; Disable(c, true); if (c is NScript { awake: true } q) Call(q.obj, q.msg.OnDestroy, "OnDestroy"); c.go.comps.Remove(c); if (!c.destroyed) Table.Remove(c); break;
                default:
                    if (n.obj is ScriptableObject so2) { var m = Messages.Of(so2.GetType()); Call(so2, m.OnDisable, "OnDisable"); Call(so2, m.OnDestroy, "OnDestroy"); }
                    if (!n.destroyed) Table.Remove(n); break;
            }
        }
        public static void Walk(NGameObject g, List<NGameObject> l) { l.Add(g); foreach (var k in g.tr.kids) Walk(k.go, l); }
    }

    public sealed class Cloner
    {
        readonly Dictionary<Object, Object> map = new(ReferenceEqualityComparer.Instance);
        public Object Map(Object o) => o is null || !Table.Alive(o) ? null : map.TryGetValue(o, out var c) ? c : o;
        public static Object Clone(Object src, Transform parent, bool worldStays, Vector3? pos, Quaternion? rot)
        {
            var n = Table.Get(src); var c = new Cloner();
            if (n is NAsset)
            {
                var o = n.obj is ScriptableObject ? Life.New(src.GetType()) : Life.Blank(src.GetType()); var m = Table.Add(o, n.Copy()); m.name = n.name + "(Clone)";
                if (o is ScriptableObject) { Serial.CopyTo(src, o, c); Life.EnableAsset(m); }
                return o;
            }
            var g = n as NGameObject ?? ((NComponent)n).go; var all = new List<NGameObject>(); Life.Walk(g, all);
            var world = g.tr.World;
            foreach (var x in all)
            {
                var y = (NGameObject)Table.Add(Life.Blank(typeof(GameObject)), x.Copy()); c.map[x.obj] = y.obj;
                foreach (var k in x.comps)
                {
                    if (k.obj is null) continue;
                    var kc = (NComponent)Table.Add(k is NScript ? Life.New(k.obj.GetType()) : Life.Blank(k.obj.GetType()), k.Copy()); kc.go = y; y.comps.Add(kc); if (kc is NTransform t) y.tr = t; c.map[k.obj] = kc.obj;
                }
            }
            foreach (var x in all)
            {
                var y = Table.Get<NGameObject>(c.map[x.obj]);
                foreach (var k in x.tr.kids) { var kt = Table.Get<NTransform>(c.map[k.obj]); kt.parent = y.tr; y.tr.kids.Add(kt); }
                foreach (var k in x.comps) if (k is NScript) Serial.CopyTo(k.obj, c.map[k.obj], c); else if (k is not NTransform) Table.Get<NComponent>(c.map[k.obj]).Remap(c);
            }
            var r = Table.Get<NGameObject>(c.map[g.obj]); r.name = g.name + "(Clone)"; var rt = r.tr; rt.parent = null;
            if (parent is not null) { var p = Table.Get<NTransform>(parent); rt.parent = p; p.kids.Add(rt); SetScene(r, p.go.scene); if (worldStays) rt.SetWorld(world); }
            else { SetScene(r, Scenes.Active); Scenes.AddRoot(r); }
            if (pos is { } wp) rt.SetPosition(wp); if (rot is { } wr) rt.SetRotation(wr);
            rt.Dirty(); Life.Activate(r, parent is null || rt.parent.go.active); if (parent is not null) Life.ChildrenChanged(rt.parent); return c.map[src];
        }
        static void SetScene(NGameObject g, int s) { g.scene = s; foreach (var k in g.tr.kids) SetScene(k.go, s); }
    }

    public static class Scenes
    {
        public sealed class S { public int handle, index; public string name, path; public List<NGameObject> roots = new(); public bool loaded; }
        static int next = 1; public static readonly List<S> All = new(); public static int Active; static readonly S keep = new() { handle = int.MaxValue, index = -1, name = "DontDestroyOnLoad", path = "", loaded = true };
        public static int Persistent => keep.handle;
        public static S At(int h) => h == keep.handle ? keep : All.Find(s => s.handle == h);
        public static void AddRoot(NGameObject g) { if (g.scene == 0) g.scene = Active; At(g.scene)?.roots.Add(g); }
        public static void RemoveRoot(NGameObject g) => At(g.scene)?.roots.Remove(g);
        public static void Move(NGameObject g, int scene) { if (g.scene == scene) return; RemoveRoot(g); Set(g, scene); At(scene).roots.Add(g); }
        public static void Set(NGameObject g, int scene) { g.scene = scene; foreach (var k in g.tr.kids) Set(k.go, scene); }
        public static int Index(string n)
        {
            if (string.IsNullOrEmpty(n)) return -1; if (n.EndsWith(".unity")) n = n[..^6]; int i = Array.FindIndex(Assets.SceneNames, s => s.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 ? i : Array.FindIndex(Assets.ScenePaths, s => s.EndsWith(n + ".unity", StringComparison.OrdinalIgnoreCase));
        }
        public static S Reserve(int index) { var s = new S { handle = next++, index = index, name = Assets.SceneNames[index], path = Assets.ScenePaths[index] }; All.Add(s); return s; }
        public static S Empty(string name) { var s = new S { handle = next++, index = -1, name = name, path = "", loaded = true }; All.Add(s); if (Active == 0) Active = s.handle; return s; }
        public static void Load(S s, bool single)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); var old = At(Active);
            if (single) foreach (var x in All.ToArray()) if (x != s) Unload(x);
            var list = Assets.LoadScene(s.index);
            foreach (var n in list) if (n is NGameObject g) { g.scene = s.handle; if (g.tr != null && g.tr.parent == null) s.roots.Add(g); }
            if (single || Active == 0) Active = s.handle;
            s.loaded = true; Player.SceneStart = Player.Time; long read = clock.ElapsedMilliseconds;
            Life.ActivateAll(s.roots.ToList());
            Log.Info($"[scene] {s.name} ({s.index}): {list.Count} objects, read in {read} ms, started in {clock.ElapsedMilliseconds - read} ms");
            if (single) SceneManager.Internal_ActiveSceneChanged(Ref(old), Ref(s));
            try { SceneManager.Internal_SceneLoaded(Ref(s), single ? LoadSceneMode.Single : LoadSceneMode.Additive); } catch (Exception e) { Log.Error("sceneLoaded", e); }
        }
        public static void Unload(S s)
        {
            foreach (var g in s.roots.ToArray()) Life.Destroy(g); All.Remove(s); if (Active == s.handle) Active = All.Count > 0 ? All[0].handle : 0; s.loaded = false;
            try { SceneManager.Internal_SceneUnloaded(Ref(s)); } catch (Exception e) { Log.Error("sceneUnloaded", e); }
        }
        public static Scene Ref(S s) => new() { m_Handle = s?.handle ?? 0 };
    }
}
