using System; using System.Collections.Generic; using System.Runtime.CompilerServices; using System.Runtime.InteropServices;
using UnityEngine; using Object = UnityEngine.Object;
#region the engine uses internal members of Unity's C# libraries
[assembly: IgnoresAccessChecksTo("UnityEngine.CoreModule")]
[assembly: IgnoresAccessChecksTo("UnityEngine.PhysicsModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.AIModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.Physics2DModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.AnimationModule")]
[assembly: IgnoresAccessChecksTo("UnityEngine.UIModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.TextRenderingModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.TextCoreFontEngineModule")]
[assembly: IgnoresAccessChecksTo("UnityEngine.ParticleSystemModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.AIModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.InputLegacyModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.VideoModule")]
[assembly: IgnoresAccessChecksTo("UnityEngine.UnityWebRequestModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.JSONSerializeModule")] [assembly: IgnoresAccessChecksTo("FMODUnity")] [assembly: IgnoresAccessChecksTo("UnityEngine.InputLegacyModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.VideoModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.AudioModule")]
[assembly: IgnoresAccessChecksTo("UnityEngine.IMGUIModule")] [assembly: IgnoresAccessChecksTo("UnityEngine.DirectorModule")]
namespace System.Runtime.CompilerServices { [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)] sealed class IgnoresAccessChecksToAttribute : Attribute { public IgnoresAccessChecksToAttribute(string n) { } } }
#endregion
namespace Rcg
{
    /// <summary>Names the Unity class whose missing engine calls a class here supplies.</summary>
    [AttributeUsage(AttributeTargets.Class)] public sealed class ForAttribute : Attribute { public ForAttribute(string type) { } }

    /// <summary>Every engine call that is not written yet ends up here and returns a default value.</summary>
    public static class Stub
    {
        public static readonly Dictionary<string, int> Seen = new();
        public static void Miss(string name) { lock (Seen) { Seen.TryGetValue(name, out int n); Seen[name] = n + 1; } }
    }

    public static class Log
    {
        public static Action<string> Out = Console.WriteLine; public static int Errors;
        public static readonly Dictionary<string, int> Exceptions = new();
        public static void Info(string s) => Out(s);
        public static void Error(string where, Exception e)
        {
            while (e is System.Reflection.TargetInvocationException && e.InnerException != null) e = e.InnerException;
            Errors++; string at = (e.StackTrace ?? "").Split('\n')[0].Trim(), k = $"{where}: {e.GetType().Name}: {e.Message} {at}";
            lock (Exceptions) { Exceptions.TryGetValue(k, out int n); Exceptions[k] = n + 1; if (n == 0) Out("[exception] " + where + ": " + e); }
        }
    }

    /// <summary>The engine side of a Unity object.</summary>
    public class Native
    {
        public int id; public Object obj; public string name = ""; public HideFlags flags; public int cls; public SFile file; public long path; public bool destroyed;
        public bool Persistent => file != null && !file.isScene;
        public virtual Native Copy() { var n = (Native)MemberwiseClone(); n.file = null; n.path = 0; n.obj = null; n.id = 0; return n; }
        /// <summary>Takes in the data that follows the standard header in the game files.</summary>
        public virtual void Parse(Rd r) { }
        public virtual void Removed() { }
        public virtual void Added() { }
    }

    public static unsafe class Table
    {
        static Native[] all = new Native[65536]; static int count = 1; static byte* slab; static int left;
        const int Size = 16, Offset = 8;
        public static int Count => count;
        public static Native At(int id) => id > 0 && id < count ? all[id] : null;
        public static T Add<T>(Object o, T n) where T : Native
        {
            if (count == all.Length) Array.Resize(ref all, count * 2);
            if (left == 0) { left = 4096; slab = (byte*)NativeMemory.AllocZeroed((nuint)(left * Size)); }
            n.id = count; n.obj = o; all[count++] = n; *(int*)(slab + Offset) = n.id; o.m_CachedPtr = (IntPtr)slab; slab += Size; left--; n.Added();
            return n;
        }
        /// <summary>The memory block stays allocated, so a stale reference can never read someone else's object.</summary>
        public static void Remove(Native n) { n.destroyed = true; n.Removed(); if (n.obj is { } o) o.m_CachedPtr = IntPtr.Zero; all[n.id] = null; n.obj = null; }
        public static Native Get(Object o)
        {
            if (o is null) throw new NullReferenceException();
            if (o.m_CachedPtr == IntPtr.Zero) throw new MissingReferenceException($"The object of type '{o.GetType().Name}' has been destroyed but you are still trying to access it.");
            return all[*(int*)(o.m_CachedPtr + Offset)];
        }
        public static T Get<T>(Object o) where T : Native => (T)Get(o);
        public static bool Alive(Object o) => o is not null && o.m_CachedPtr != IntPtr.Zero;
        public static Object[] Find(Type type, bool inactive)
        {
            var r = new List<Object>();
            for (int i = count - 1; i > 0; i--)
            {
                if (all[i] is not { } n || n.Persistent || n.obj is null || !type.IsInstanceOfType(n.obj)) continue;
                var go = n as NGameObject ?? (n as NComponent)?.go;
                if (go == null || go.scene == 0 || !(inactive || go.active)) continue;
                r.Add(n.obj);
            }
            return ToArray(type, r);
        }
        public static Object[] FindAll(Type type) { var r = new List<Object>(); for (int i = 1; i < count; i++) if (all[i]?.obj is { } o && type.IsInstanceOfType(o)) r.Add(o); return ToArray(type, r); }
        public static Object[] ToArray(Type type, List<Object> r) { var a = (Object[])Array.CreateInstance(typeof(Object).IsAssignableFrom(type) ? type : typeof(Object), r.Count); for (int i = 0; i < a.Length; i++) a[i] = r[i]; return a; }
    }

    [For("UnityEngine.Object")] public static class ObjectCalls
    {
        public static int GetOffsetOfInstanceIDInCPlusPlusObject() => 8;
        public static bool CurrentThreadIsMainThread() => Environment.CurrentManagedThreadId == Player.MainThread;
        public static string GetName(Object obj) { var n = Table.Get(obj); return n is NComponent c ? c.go.name : n.name; }
        public static void SetName(Object obj, string name) { var n = Table.Get(obj); if (n is NComponent c) n = c.go; n.name = name ?? ""; }
        public static HideFlags get_hideFlags(Object o) => Table.Get(o).flags;
        public static void set_hideFlags(Object o, HideFlags v) => Table.Get(o).flags = v;
        public static bool IsPersistent(Object obj) => Table.Get(obj).Persistent;
        public static bool DoesObjectWithInstanceIDExist(int id) => Table.At(id) != null;
        public static Object FindObjectFromInstanceID(int id) => Table.At(id)?.obj;
        public static Object ForceLoadFromInstanceID(int id) => Table.At(id)?.obj;
        public static string ToString(Object obj) => Table.Alive(obj) ? $"{GetName(obj)} ({obj.GetType().FullName})" : "null";
        public static void DontDestroyOnLoad(Object target) { var n = Table.Get(target); var go = n as NGameObject ?? ((NComponent)n).go; Scenes.Move(go.tr.Root.go, Scenes.Persistent); }
        public static void Destroy(Object obj, float t) { if (Table.Alive(obj)) Player.DestroyLater(Table.Get(obj), t); }
        public static void DestroyImmediate(Object obj, bool assets) { if (Table.Alive(obj)) Life.Destroy(Table.Get(obj)); }
        public static Object[] FindObjectsOfType(Type type, bool includeInactive) => Table.Find(type, includeInactive);
        public static Object[] FindObjectsByType(Type type, FindObjectsInactive inactive, FindObjectsSortMode sort) => Table.Find(type, inactive == FindObjectsInactive.Include);
        public static Object[] FindObjectsOfTypeIncludingAssets(Type type) => Table.FindAll(type);
        public static Object Internal_CloneSingle(Object data) => Cloner.Clone(data, null, false, null, null);
        public static Object Internal_CloneSingleWithParent(Object data, Transform parent, bool worldPositionStays) => Cloner.Clone(data, parent, worldPositionStays, null, null);
        public static Object Internal_InstantiateSingle_Injected(Object data, ref Vector3 pos, ref Quaternion rot) => Cloner.Clone(data, null, false, pos, rot);
        public static Object Internal_InstantiateSingleWithParent_Injected(Object data, Transform parent, ref Vector3 pos, ref Quaternion rot) => Cloner.Clone(data, parent, false, pos, rot);
    }
}
