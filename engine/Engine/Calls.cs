using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Runtime.CompilerServices; using UnityEngine; using UnityEngine.SceneManagement; using Object = UnityEngine.Object;
namespace Rcg
{
    [For("UnityEngine.GameObject")] public static unsafe class GameObjectCalls
    {
        static NGameObject N(GameObject g) => Table.Get<NGameObject>(g);
        public static void Internal_CreateGameObject(GameObject self, string name) { GC.SuppressFinalize(self); Life.Create(self, name); }
        public static Component GetComponent(GameObject g, Type type) => (Component)Life.Get(N(g), type)?.obj;
        internal static void Fast(NGameObject g, Type type, IntPtr end) { if (Life.Get(g, type)?.obj is { } o) Unsafe.AsRef<object>((void*)(end - IntPtr.Size)) = o; }
        public static void GetComponentFastPath(GameObject g, Type type, IntPtr end) => Fast(N(g), type, end);
        public static void TryGetComponentFastPath(GameObject g, Type type, IntPtr end) => Fast(N(g), type, end);
        public static Component TryGetComponentInternal(GameObject g, Type type) => GetComponent(g, type);
        internal static Component Named(NGameObject g, string type) { foreach (var c in g.comps) for (var t = c.obj?.GetType(); t != null; t = t.BaseType) if (t.Name == type) return (Component)c.obj; return null; }
        public static Component GetComponentByName(GameObject g, string type) => Named(N(g), type);
        public static Component GetComponentInChildren(GameObject g, Type type, bool includeInactive) => Down(N(g), type, includeInactive);
        static Component Down(NGameObject g, Type type, bool all) { if (all || g.active) { if (Life.Get(g, type) is { } c) return (Component)c.obj; } foreach (var k in g.tr.kids) if (Down(k.go, type, all) is { } r) return r; return null; }
        public static Component GetComponentInParent(GameObject g, Type type, bool includeInactive) { for (var t = N(g).tr; t != null; t = t.parent) if ((includeInactive || t.go.active) && Life.Get(t.go, type) is { } c) return (Component)c.obj; return null; }
        public static Array GetComponentsInternal(GameObject g, Type type, bool useSearchTypeAsArrayReturnType, bool recursive, bool includeInactive, bool reverse, object resultList)
        {
            var l = new List<object>(); var n = N(g);
            if (!recursive) Here(n, type, l); else if (reverse) { for (var t = n.tr; t != null; t = t.parent) if (includeInactive || t.go.active) Here(t.go, type, l); } else Tree(n, type, includeInactive, l);
            if (resultList is IList r) { r.Clear(); foreach (var x in l) r.Add(x); return null; }
            var a = Array.CreateInstance(useSearchTypeAsArrayReturnType ? type : typeof(Component), l.Count); for (int i = 0; i < l.Count; i++) a.SetValue(l[i], i); return a;
        }
        internal static void Here(NGameObject g, Type t, List<object> l) { foreach (var c in g.comps) if (t.IsInstanceOfType(c.obj)) l.Add(c.obj); }
        static void Tree(NGameObject g, Type t, bool all, List<object> l) { if (all || g.active) Here(g, t, l); foreach (var k in g.tr.kids) Tree(k.go, t, all, l); }
        public static Component Internal_AddComponentWithType(GameObject g, Type componentType) => Life.Add(N(g), componentType);
        public static Transform get_transform(GameObject g) => (Transform)N(g).tr.obj;
        public static int get_layer(GameObject g) => N(g).layer;
        public static void set_layer(GameObject g, int v) => N(g).layer = v;
        public static bool get_active(GameObject g) => N(g).active;
        public static void SetActive(GameObject g, bool v) => Life.SetActive(N(g), v);
        public static void set_active(GameObject g, bool v) => Life.SetActive(N(g), v);
        public static bool get_activeSelf(GameObject g) => N(g).self;
        public static bool get_activeInHierarchy(GameObject g) => N(g).active;
        public static string get_tag(GameObject g) => Assets.Tags.TryGetValue(N(g).tag, out var s) ? s : "Untagged";
        static int Tag(string s) { foreach (var k in Assets.Tags) if (k.Value == s) return k.Key; throw new UnityException($"Tag: {s} is not defined."); }
        public static void set_tag(GameObject g, string v) => N(g).tag = Tag(v);
        public static bool CompareTag(GameObject g, string tag) => get_tag(g) == tag;
        static IEnumerable<NGameObject> Objects() { for (int i = 1; i < Table.Count; i++) if (Table.At(i) is NGameObject { active: true } g) yield return g; }
        public static GameObject FindGameObjectWithTag(string tag) { int t = Tag(tag); return (GameObject)Objects().FirstOrDefault(g => g.tag == t)?.obj; }
        public static GameObject[] FindGameObjectsWithTag(string tag) { int t = Tag(tag); return Objects().Where(g => g.tag == t).Select(g => (GameObject)g.obj).ToArray(); }
        public static GameObject Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null; bool root = name[0] == '/'; if (root) name = name[1..]; int i = name.IndexOf('/'); string first = i < 0 ? name : name[..i];
            foreach (var g in Objects()) if (g.name == first && (!root || g.tr.parent == null)) { var t = i < 0 ? g.tr : TransformCalls.Path(g.tr, name[(i + 1)..]); if (t is { go.active: true }) return (GameObject)t.go.obj; }
            return null;
        }
        internal static void Send(NGameObject g, string m, object v, SendMessageOptions o) { if (!g.active) return; foreach (var c in g.comps.ToArray()) if (c is NScript { destroyed: false } s && Messages.Of(s.obj.GetType()).Find(m) is { } x) Life.Call(s.obj, x, m, v); }
        internal static void Up(NGameObject g, string m, object v, SendMessageOptions o) { for (var t = g.tr; t != null; t = t.parent) Send(t.go, m, v, o); }
        internal static void All(NGameObject g, string m, object v, SendMessageOptions o) { Send(g, m, v, o); foreach (var k in g.tr.kids.ToArray()) All(k.go, m, v, o); }
        public static void SendMessage(GameObject g, string m, object v, SendMessageOptions o) => Send(N(g), m, v, o);
        public static void SendMessageUpwards(GameObject g, string m, object v, SendMessageOptions o) => Up(N(g), m, v, o);
        public static void BroadcastMessage(GameObject g, string m, object v, SendMessageOptions o) => All(N(g), m, v, o);
        public static void get_scene_Injected(GameObject g, ref Scene r) => r = new Scene { m_Handle = N(g).scene };
    }
    [For("UnityEngine.Component")] public static class ComponentCalls
    {
        static NGameObject G(Component c) => Table.Get<NComponent>(c).go;
        public static Transform get_transform(Component c) => (Transform)G(c).tr.obj;
        public static GameObject get_gameObject(Component c) => (GameObject)G(c).obj;
        public static void GetComponentFastPath(Component c, Type type, IntPtr end) => GameObjectCalls.Fast(G(c), type, end);
        public static Component GetComponent(Component c, string type) => GameObjectCalls.Named(G(c), type);
        public static void GetComponentsForListInternal(Component c, Type searchType, object resultList) { var l = new List<object>(); GameObjectCalls.Here(G(c), searchType, l); var r = (IList)resultList; r.Clear(); foreach (var x in l) r.Add(x); }
        public static void SendMessage(Component c, string m, object v, SendMessageOptions o) => GameObjectCalls.Send(G(c), m, v, o);
        public static void SendMessageUpwards(Component c, string m, object v, SendMessageOptions o) => GameObjectCalls.Up(G(c), m, v, o);
        public static void BroadcastMessage(Component c, string m, object v, SendMessageOptions o) => GameObjectCalls.All(G(c), m, v, o);
    }
    [For("UnityEngine.Behaviour")] public static class BehaviourCalls
    {
        public static bool get_enabled(Behaviour b) => Table.Get<NComponent>(b).enabled;
        public static void set_enabled(Behaviour b, bool v) => Life.SetEnabled(Table.Get<NComponent>(b), v);
        public static bool get_isActiveAndEnabled(Behaviour b) => Table.Get<NComponent>(b).Live;
    }
    [For("UnityEngine.MonoBehaviour")] public static class ScriptCalls
    {
        static NScript N(Object b) => Table.Get<NScript>(b);
        public static bool IsObjectMonoBehaviour(Object obj) => obj is MonoBehaviour && Table.Alive(obj);
        public static Coroutine StartCoroutineManaged2(MonoBehaviour b, IEnumerator e) => Player.StartCo(N(b), e, null);
        public static Coroutine StartCoroutineManaged(MonoBehaviour b, string m, object v) => Messages.Of(b.GetType()).Find(m) is { } x && x.Invoke(b, x.GetParameters().Length == 0 ? null : new[] { v }) is IEnumerator e ? Player.StartCo(N(b), e, m) : null;
        public static void StopCoroutine(MonoBehaviour b, string m) => Player.Stop(N(b), c => c.name == m);
        public static void StopCoroutineManaged(MonoBehaviour b, Coroutine r) => Player.Stop(N(b), c => c.handle == r);
        public static void StopCoroutineFromEnumeratorManaged(MonoBehaviour b, IEnumerator r) => Player.Stop(N(b), c => c.e == r);
        public static void StopAllCoroutines(MonoBehaviour b) => Player.StopAll(N(b));
        public static void InvokeDelayed(MonoBehaviour self, string m, float time, float repeatRate) => Player.Invoke(N(self), m, time, repeatRate);
        public static void CancelInvoke(MonoBehaviour self, string m) => Player.CancelInvoke(N(self), m);
        public static void Internal_CancelInvokeAll(MonoBehaviour self) => Player.CancelInvoke(N(self), null);
        public static bool IsInvoking(MonoBehaviour self, string m) => Player.Invoking(N(self), m);
        public static bool Internal_IsInvokingAll(MonoBehaviour self) => Player.Invoking(N(self), null);
        public static string GetScriptClassName(MonoBehaviour b) => b.GetType().Name;
    }
    [For("UnityEngine.ScriptableObject")] public static class ScriptableCalls
    {
        /// <summary>Called by the constructor. Objects the engine makes itself are registered by the caller.</summary>
        public static void CreateScriptableObject(ScriptableObject self) { if (!Life.Making) Table.Add(self, new NAsset { cls = 114 }); }
        public static ScriptableObject CreateScriptableObjectInstanceFromName(string className) { foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetType(className) is { } t && typeof(ScriptableObject).IsAssignableFrom(t)) return CreateScriptableObjectInstanceFromType(t, true); return null; }
        public static ScriptableObject CreateScriptableObjectInstanceFromType(Type type, bool applyDefaultsAndReset) { var o = (ScriptableObject)Life.New(type); Life.EnableAsset(Table.Add(o, new NAsset { cls = 114 })); return o; }
    }
    [For("UnityEngine.Coroutine")] public static class CoroutineCalls { public static void ReleaseCoroutine(IntPtr ptr) { } }
    [For("UnityEngine.AsyncOperation")] public static class AsyncCalls
    {
        public static void InternalDestroy(IntPtr ptr) { }
        public static bool get_isDone(AsyncOperation a) => Player.Find(a)?.done ?? true;
        public static float get_progress(AsyncOperation a) => Player.Find(a)?.progress ?? 1;
        public static int get_priority(AsyncOperation a) => Player.Find(a)?.priority ?? 0;
        public static void set_priority(AsyncOperation a, int v) { if (Player.Find(a) is { } o) o.priority = v; }
        public static bool get_allowSceneActivation(AsyncOperation a) => Player.Find(a)?.allow ?? true;
        public static void set_allowSceneActivation(AsyncOperation a, bool v) { if (Player.Find(a) is { } o) o.allow = v; }
    }
    [For("UnityEngine.SceneManagement.SceneManagerAPIInternal")] public static class SceneApiCalls
    {
        public static int GetNumScenesInBuildSettings() => Assets.SceneNames.Length;
        public static void GetSceneByBuildIndex_Injected(int i, ref Scene r) => r = Scenes.Ref(Scenes.All.Find(s => s.index == i));
        public static AsyncOperation LoadSceneAsyncNameIndexInternal_Injected(string name, int index, ref LoadSceneParameters p, bool mustCompleteNextFrame)
        {
            int i = name != null && name.Length > 0 ? Scenes.Index(name) : index; if (i < 0 || i >= Assets.SceneNames.Length) { Log.Info($"Scene '{name}' ({index}) couldn't be loaded because it is not in the build"); return null; }
            bool single = p.loadSceneMode == LoadSceneMode.Single; var s = Scenes.Reserve(i); Log.Info($"[scene] loading {s.name}"); return Player.StartOp(Player.Handle<AsyncOperation>(), () => { Scenes.Load(s, single); return true; });
        }
        public static AsyncOperation UnloadSceneNameIndexInternal(string name, int index, bool immediately, UnloadSceneOptions options, ref bool ok)
        {
            int i = !string.IsNullOrEmpty(name) ? Scenes.Index(name) : index; var s = Scenes.All.Find(x => x.index == i && x.loaded); ok = s != null; if (!ok) return null;
            if (immediately) { Scenes.Unload(s); return null; } return Player.StartOp(Player.Handle<AsyncOperation>(), () => { Scenes.Unload(s); return true; });
        }
    }
    [For("UnityEngine.SceneManagement.SceneManager")] public static class SceneManagerCalls
    {
        public static int get_sceneCount() => Scenes.All.Count;
        public static void GetActiveScene_Injected(ref Scene r) => r = new Scene { m_Handle = Scenes.Active };
        public static bool SetActiveScene_Injected(ref Scene s) { var n = Scenes.At(s.m_Handle); if (n is not { loaded: true }) return false; var o = Scenes.At(Scenes.Active); Scenes.Active = n.handle; SceneManager.Internal_ActiveSceneChanged(Scenes.Ref(o), s); return true; }
        public static void GetSceneByPath_Injected(string path, ref Scene r) => r = Scenes.Ref(Scenes.All.Find(s => s.path == path));
        public static void GetSceneByName_Injected(string name, ref Scene r) => r = Scenes.Ref(Scenes.All.Find(s => s.name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        public static void GetSceneAt_Injected(int i, ref Scene r) => r = Scenes.Ref(Scenes.All[i]);
        public static void CreateScene_Injected(string name, ref CreateSceneParameters p, ref Scene r) => r = Scenes.Ref(Scenes.Empty(name));
        public static bool UnloadSceneInternal_Injected(ref Scene s, UnloadSceneOptions o) { var n = Scenes.At(s.m_Handle); if (n == null) return false; Scenes.Unload(n); return true; }
        public static AsyncOperation UnloadSceneAsyncInternal_Injected(ref Scene s, UnloadSceneOptions o) { var n = Scenes.At(s.m_Handle); return n == null ? null : Player.StartOp(Player.Handle<AsyncOperation>(), () => { Scenes.Unload(n); return true; }); }
        public static void MoveGameObjectToScene_Injected(GameObject go, ref Scene s) => Scenes.Move(Table.Get<NGameObject>(go), s.m_Handle);
    }
    [For("UnityEngine.SceneManagement.Scene")] public static class SceneCalls
    {
        public static bool IsValidInternal(int h) => Scenes.At(h) != null;
        public static string GetPathInternal(int h) => Scenes.At(h)?.path ?? "";
        public static string GetNameInternal(int h) => Scenes.At(h)?.name ?? "";
        public static bool GetIsLoadedInternal(int h) => Scenes.At(h)?.loaded ?? false;
        public static int GetBuildIndexInternal(int h) => Scenes.At(h)?.index ?? -1;
        public static int GetRootCountInternal(int h) => Scenes.At(h)?.roots.Count ?? 0;
        public static void GetRootGameObjectsInternal(int h, object list) { var l = (IList)list; l.Clear(); if (Scenes.At(h) is { } s) foreach (var g in s.roots) l.Add(g.obj); }
    }
    [For("UnityEngine.NoAllocHelpers")] public static class ListCalls
    {
        static readonly Dictionary<Type, System.Reflection.FieldInfo[]> f = new();
        static System.Reflection.FieldInfo[] F(object l) { var t = l.GetType(); lock (f) return f.TryGetValue(t, out var x) ? x : f[t] = new[] { "_items", "_size", "_version" }.Select(n => t.GetField(n, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)).ToArray(); }
        public static Array ExtractArrayFromList(object list) => (Array)F(list)[0].GetValue(list);
        public static void Internal_ResizeList(object list, int size) { var x = F(list); var a = (Array)x[0].GetValue(list); if (a.Length < size) { var b = Array.CreateInstance(a.GetType().GetElementType(), size); Array.Copy(a, b, a.Length); x[0].SetValue(list, b); } x[1].SetValue(list, size); x[2].SetValue(list, (int)x[2].GetValue(list) + 1); }
    }
    [For("UnityEngine.ResourcesAPIInternal")] public static class ResourcesCalls
    {
        public static Shader FindShaderByName(string name) => NShader.Find(name);
        static IEnumerable<Object> At(string path, Type t) { if (Assets.Resources.TryGetValue((path ?? "").Trim('/').ToLowerInvariant(), out var l)) foreach (var (f, p) in l) if (Assets.Get(f, p) is { } o) { if (t.IsInstanceOfType(o)) yield return o; else if (o is GameObject g && typeof(Component).IsAssignableFrom(t) && Life.Get(Table.Get<NGameObject>(g), t)?.obj is { } c) yield return c; } }
        public static Object Load(string path, Type t) => At(path, t).FirstOrDefault();
        public static Object[] LoadAll(string path, Type t) { path = (path ?? "").Trim('/').ToLowerInvariant(); var r = new List<Object>(); foreach (var k in Assets.Resources.Keys.ToArray()) if (path.Length == 0 || k == path || k.StartsWith(path + "/")) r.AddRange(At(k, t)); return Table.ToArray(t, r); }
        public static ResourceRequest LoadAsyncInternal(string path, Type type) { var h = Player.Handle<ResourceRequest>(); h.m_Path = path; h.m_Type = type; return Player.StartOp(h, () => true); }
        public static Object[] FindObjectsOfTypeAll(Type type) => Table.FindAll(type);
        public static void UnloadAsset(Object o) { }
    }
    [For("UnityEngine.Resources")] public static class ResourcesOldCalls
    {
        public static AsyncOperation UnloadUnusedAssets() => Player.StartOp(Player.Handle<AsyncOperation>(), () => true);
        public static Object InstanceIDToObject(int id) => Table.At(id)?.obj;
        public static Object GetBuiltinResource(Type type, string path) { string n = System.IO.Path.GetFileNameWithoutExtension(path); foreach (var f in new[] { "library/unity default resources", "library/unity_builtin_extra" }) { var s = Assets.File(f); foreach (long p in s.Paths) if (s.Cls(p) is 28 or 43 or 48 or 128 or 213 && Assets.Get(s, p) is { } o && type.IsInstanceOfType(o) && Table.Get(o).name == n) return o; } return null; }
    }
    [For("UnityEngine.Time")] public static class TimeCalls
    {
        public static float get_time() => (float)(Player.InFixed ? Player.Fixed : Player.Time);
        public static double get_timeAsDouble() => Player.InFixed ? Player.Fixed : Player.Time;
        public static float get_timeSinceLevelLoad() => (float)(Player.Time - Player.SceneStart);
        public static float get_deltaTime() => Player.InFixed ? Player.FixedDelta : Player.Delta;
        public static float get_fixedTime() => (float)Player.Fixed;
        public static float get_unscaledTime() => (float)Player.Unscaled;
        public static double get_unscaledTimeAsDouble() => Player.Unscaled;
        public static float get_unscaledDeltaTime() => Player.UnscaledDelta;
        public static float get_fixedUnscaledDeltaTime() => Player.FixedDelta;
        public static float get_fixedUnscaledTime() => (float)Player.Unscaled;
        public static float get_fixedDeltaTime() => Player.FixedDelta;
        public static void set_fixedDeltaTime(float v) => Player.FixedDelta = Math.Max(v, 0.0001f);
        public static float get_maximumDeltaTime() => Player.MaxDelta;
        public static void set_maximumDeltaTime(float v) => Player.MaxDelta = v;
        public static float get_smoothDeltaTime() => Player.Delta;
        public static float get_timeScale() => Player.Scale;
        public static void set_timeScale(float v) => Player.Scale = v;
        public static int get_frameCount() => Player.Frame;
        public static int get_renderedFrameCount() => Player.Frame;
        public static float get_realtimeSinceStartup() => (float)Player.Realtime;
        public static double get_realtimeSinceStartupAsDouble() => Player.Realtime;
        public static bool get_inFixedTimeStep() => Player.InFixed;
    }
    [For("UnityEngine.DebugLogHandler")] public static class LogCalls
    {
        public static void Internal_Log(LogType level, LogOption options, string msg, Object obj) => Log.Info($"[game {level}] {msg}");
        public static void Internal_LogException(Exception ex, Object obj) => Log.Error("logged by the game", ex);
    }
    [For("UnityEngine.LayerMask")] public static class LayerCalls
    {
        public static string LayerToName(int i) => Assets.Layers[i] ?? "";
        public static int NameToLayer(string n) => string.IsNullOrEmpty(n) ? -1 : Array.IndexOf(Assets.Layers, n);
    }
    [For("UnityEngine.TextAsset")] public static class TextCalls
    {
        static byte[] B(TextAsset t) { var n = Table.Get<NAsset>(t); if (n.data == null) { var r = n.raw; n.data = r.Bytes(); } return (byte[])n.data; }
        public static byte[] get_bytes(TextAsset t) => (byte[])B(t).Clone();
        public static void Internal_CreateInstance(TextAsset self, string text) => Table.Add(self, new NAsset { cls = 49, data = System.Text.Encoding.UTF8.GetBytes(text ?? "") });
        public static long GetDataSize(TextAsset t) => B(t).Length;
    }
    [For("UnityEngine.Application")] public static class ApplicationCalls
    {
        public static void Quit(int code) => Player.Quit = true;
        public static bool get_isPlaying() => true;
        public static bool IsPlaying(Object o) => true;
        public static bool get_isFocused() => true;
        public static bool get_runInBackground() => true;
        public static string get_dataPath() => Player.DataPath;
        public static string get_streamingAssetsPath() => Player.StreamingPath;
        public static string get_persistentDataPath() => Player.SavePath;
        public static string get_temporaryCachePath() => Player.SavePath;
        public static string get_unityVersion() => "2021.3.20f1";
        public static string get_version() => "1.0";
        public static string get_productName() => "River City Girls";
        public static string get_companyName() => "WayForward Technologies";
        public static string get_identifier() => "com.recomp.rcg1";
        public static RuntimePlatform get_platform() => RuntimePlatform.WindowsPlayer;
        public static SystemLanguage get_systemLanguage() => SystemLanguage.English;
        public static int get_targetFrameRate() => fps;
        public static void set_targetFrameRate(int v) => fps = v;
        static int fps = -1;
    }
}
