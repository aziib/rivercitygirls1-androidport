using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using UnityEngine; using UnityEngine.SceneManagement; using Object = UnityEngine.Object;
namespace Rcg
{
    public sealed class Co { public NScript owner; public IEnumerator e; public Coroutine handle; public string name; public double wake; public int phase; public Func<bool> until; public Co waiting; public bool done; public List<Co> waiters; }
    public sealed class Op { public AsyncOperation handle; public Func<bool> step; public bool done, allow = true; public float progress; public int priority; public List<Co> waiters; }

    /// <summary>Where the time goes, in milliseconds per frame.</summary>
    public static class Perf
    {
        static readonly string[] names = new string[16]; static readonly long[] sum = new long[16]; static long at; static int frames, n;
        public static void Start() { at = System.Diagnostics.Stopwatch.GetTimestamp(); frames++; }
        public static void Mark(string name) { long t = System.Diagnostics.Stopwatch.GetTimestamp(); int i = 0; while (i < n && (object)names[i] != name) i++; if (i == n) names[n++] = name; sum[i] += t - at; at = t; }
        public static string Take() { var s = new System.Text.StringBuilder("ms:"); for (int i = 0; i < n; i++) { s.Append($" {names[i]} {sum[i] * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, frames):F2}"); sum[i] = 0; } s.Append("\n" + Cameras.Parts(frames)); frames = 0; return s.ToString(); }
    }

    /// <summary>The frame loop.</summary>
    public static class Player
    {
        public static int MainThread, Frame; public static double Time, Unscaled, Fixed, SceneStart, Real; public static float Delta, UnscaledDelta, FixedDelta = 0.02f, Scale = 1, MaxDelta = 1f / 3; public static bool InFixed, Quit;
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); public static double Realtime => clock.Elapsed.TotalSeconds;
        static readonly List<NScript> starts = new(), update = new(), late = new(), fixedUp = new(); static readonly List<(Native n, double at)> dying = new(); static readonly List<Co> cos = new(); static readonly List<Op> ops = new();
        static readonly List<(NScript s, string m, double at, float every)> invokes = new(); static readonly Dictionary<IntPtr, object> handles = new(); static int nextHandle = 1;
        public static string DataPath = "", SavePath = "", StreamingPath = "", Packed;
        /// <summary>A path inside the game's streaming folder that is not on disk points into the OBB instead (Android keeps banks and movies there).</summary>
        public static string Where(string path) { path = path.Replace('\\', '/'); string s = StreamingPath.Replace('\\', '/'); return Packed != null && path.StartsWith(s + "/") && !System.IO.File.Exists(path) ? Packed + path[s.Length..] : path; }

        public static void ReadTime(Rd r) { FixedDelta = r.F(); MaxDelta = r.F(); Scale = r.F(); }
        public static void Boot(int scene)
        {
            MainThread = Environment.CurrentManagedThreadId; UnitySynchronizationContext.InitializeSynchronizationContext(); Assets.Init();
            Scenes.Load(Scenes.Reserve(scene), true);
        }
        /// <summary>Runs the static methods the build marked to start with the game.</summary>
        public static void RunInitializers(string json, bool before)
        {
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(json, "\"assemblyName\":\"(.*?)\",\"nameSpace\":\"(.*?)\",\"className\":\"(.*?)\",\"methodName\":\"(.*?)\",\"loadTypes\":(\\d)"))
            {
                int type = int.Parse(m.Groups[5].Value); if ((type != 0) != before) continue; string cn = m.Groups[2].Length > 0 ? m.Groups[2] + "." + m.Groups[3] : m.Groups[3].Value;
                try { Assets.LoadAssembly(m.Groups[1].Value).GetType(cn)?.GetMethod(m.Groups[4].Value, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, null); }
                catch (System.IO.FileNotFoundException) { Log.Info($"[start] {cn} is for another platform"); } catch (Exception e) { Log.Error("start method " + cn, e); }
            }
        }

        static void Insert(List<NScript> l, NScript s) { int i = l.Count; while (i > 0 && l[i - 1] != null && l[i - 1].order > s.order) i--; l.Insert(i, s); }
        public static void Register(NScript s)
        {
            if (!s.started && !s.startQueued) { s.startQueued = true; starts.Add(s); }
            if (s.msg.Update != null) { s.update ??= Messages.Bind(s.msg.Update, s.obj); if (s.update != null) Insert(update, s); }
            if (s.msg.LateUpdate != null) { s.late ??= Messages.Bind(s.msg.LateUpdate, s.obj); if (s.late != null) Insert(late, s); }
            if (s.msg.FixedUpdate != null) { s.fixedUpdate ??= Messages.Bind(s.msg.FixedUpdate, s.obj); if (s.fixedUpdate != null) Insert(fixedUp, s); }
        }
        public static void Unregister(NScript s) { update.Remove(s); late.Remove(s); fixedUp.Remove(s); }
        static void RunStarts()
        {
            while (starts.Count > 0)
            {
                var l = starts.OrderBy(s => s.order).ToArray(); starts.Clear();
                foreach (var s in l) Begin(s);
            }
        }
        static void Begin(NScript s)
        {
            s.startQueued = false; if (s.destroyed || !s.on || s.started) return; s.started = true;
            if (Life.Call(s.obj, s.msg.Start, "Start") is IEnumerator e && !s.destroyed) StartCo(s, e, "Start");
        }
        static void Run(List<NScript> list, Func<NScript, Action> pick, string what)
        {
            foreach (var s in list.ToArray()) { if (!s.on || s.destroyed) continue; if (!s.started) Begin(s); if (!s.on || s.destroyed) continue; try { pick(s)(); } catch (Exception e) { Log.Error(s.obj?.GetType().Name + "." + what, e); } }
        }
        public static void Step(double dt)
        {
            Perf.Start(); Pads.Latch(); Frame++; UnscaledDelta = (float)dt; Unscaled += dt; Delta = (float)Math.Min(dt, MaxDelta) * Scale; Time += Delta;
            RunStarts(); Phys.Unsmooth(); InFixed = true;
            while (Scale > 0 && Fixed + FixedDelta <= Time) { Fixed += FixedDelta; Run(fixedUp, s => s.fixedUpdate, "FixedUpdate"); NAnimator.Frame(true); Perf.Mark("fixed"); if (Phys.Auto) try { Phys.Step(FixedDelta); Flat.Step(FixedDelta); } catch (Exception e) { Log.Error("physics", e); } Perf.Mark("physics"); Resume(1); }
            InFixed = false; if (Scale > 0) Phys.Smooth((Time - Fixed) / FixedDelta); RunStarts();
            try { UnitySynchronizationContext.ExecuteTasks(); } catch (Exception e) { Log.Error("task", e); }
            try { UnityEngine.AI.NavMesh.onPreUpdate?.Invoke(); } catch (Exception e) { Log.Error("navigation", e); } Run(update, s => s.update, "Update"); RunInvokes(); Resume(0); Perf.Mark("update"); NAnimator.Frame(false); NVideo.Frame(); Perf.Mark("animation"); Run(late, s => s.late, "LateUpdate"); Perf.Mark("late"); NParticles.Frame(); Perf.Mark("particles"); Cameras.Frame(); Perf.Mark("draw");
            Resume(2); RunOps(); Reap(); Perf.Mark("end");
        }
        static void Reap() { for (int i = 0; i < dying.Count; i++) if (dying[i].at <= Time) { var n = dying[i].n; dying.RemoveAt(i--); Life.Destroy(n); } }
        public static void DestroyLater(Native n, float t) => dying.Add((n, t <= 0 ? double.MinValue : Time + t));

        #region Invoke
        static void RunInvokes()
        {
            foreach (var x in invokes.ToArray())
            {
                if (x.at > Time) continue; int i = invokes.IndexOf(x); if (i < 0) continue;
                if (x.every > 0) invokes[i] = (x.s, x.m, x.at + x.every, x.every); else invokes.RemoveAt(i);
                if (!x.s.destroyed) Life.Call(x.s.obj, x.s.msg.Find(x.m), x.m);
            }
        }
        public static void Invoke(NScript s, string m, float t, float every) { s.msg ??= Messages.Of(s.obj.GetType()); invokes.Add((s, m, Time + t, every)); }
        public static void CancelInvoke(NScript s, string m) => invokes.RemoveAll(x => x.s == s && (m == null || x.m == m));
        public static bool Invoking(NScript s, string m) => invokes.Exists(x => x.s == s && (m == null || x.m == m));
        #endregion

        #region coroutines
        public static Coroutine StartCo(NScript s, IEnumerator e, string name)
        {
            if (s.go == null || !s.go.active) { Log.Info($"Coroutine couldn't be started because the game object '{s.go?.name}' is inactive!"); return null; }
            var c = new Co { owner = s, e = e, name = name, handle = (Coroutine)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Coroutine)) }; GC.SuppressFinalize(c.handle);
            c.handle.m_Ptr = (IntPtr)nextHandle++; handles[c.handle.m_Ptr] = c; (s.cos ??= new()).Add(c); Advance(c); return c.handle;
        }
        static void Finish(Co c) { if (c.done) return; c.done = true; c.owner.cos?.Remove(c); cos.Remove(c); handles.Remove(c.handle.m_Ptr); Wake(c.waiters); c.waiters = null; }
        static void Wake(List<Co> l) { if (l != null) foreach (var w in l) if (!w.done) Advance(w); }
        static void Advance(Co c)
        {
            cos.Remove(c); c.until = null; bool more;
            try { more = c.e.MoveNext(); } catch (Exception e) { Log.Error($"{c.owner.obj?.GetType().Name} coroutine {c.e.GetType().Name}", e); more = false; }
            if (c.done) return; if (!more) { Finish(c); return; }
            c.phase = 0; c.wake = 0;
            switch (c.e.Current)
            {
                case WaitForSeconds w: c.wake = Time + w.m_Seconds; break;
                case WaitForFixedUpdate: c.phase = 1; break;
                case WaitForEndOfFrame: c.phase = 2; break;
                case Coroutine h: if (handles.TryGetValue(h.m_Ptr, out var t) && t is Co { done: false } q) { (q.waiters ??= new()).Add(c); return; } break;
                case AsyncOperation a: if (handles.TryGetValue(a.m_Ptr, out var t2) && t2 is Op { done: false } op) { (op.waiters ??= new()).Add(c); return; } break;
                case IEnumerator inner: // also WaitUntil, WaitWhile and WaitForSecondsRealtime
                    if (inner is CustomYieldInstruction cy) { c.until = () => !cy.MoveNext(); break; }
                    var sub = StartCo(c.owner, inner, null); if (sub != null && handles.TryGetValue(sub.m_Ptr, out var t3) && t3 is Co { done: false } q2) { (q2.waiters ??= new()).Add(c); return; } break;
            }
            cos.Add(c);
        }
        static void Resume(int phase)
        {
            foreach (var c in cos.ToArray())
            {
                if (c.done || c.phase != phase || c.wake > Time) continue;
                if (c.until != null) { bool ok; try { ok = c.until(); } catch (Exception e) { Log.Error("wait", e); ok = true; } if (!ok) continue; }
                Advance(c);
            }
        }
        static void Kill(Co c) { if (c.done) return; c.done = true; c.owner.cos?.Remove(c); cos.Remove(c); handles.Remove(c.handle.m_Ptr); }
        public static void StopAll(NScript s) { if (s.cos != null) foreach (var c in s.cos.ToArray()) Kill(c); }
        public static void Stop(NScript s, Predicate<Co> p) { if (s.cos != null) foreach (var c in s.cos.ToArray()) if (p(c)) Kill(c); }
        #endregion

        #region background operations
        public static T StartOp<T>(T h, Func<bool> step) where T : AsyncOperation { var o = new Op { handle = h, step = step }; h.m_Ptr = (IntPtr)nextHandle++; handles[h.m_Ptr] = o; ops.Add(o); return h; }
        public static T Handle<T>() where T : AsyncOperation { var h = (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T)); GC.SuppressFinalize(h); return h; }
        public static Op Find(AsyncOperation h) => handles.TryGetValue(h.m_Ptr, out var o) ? (Op)o : null;
        static void RunOps()
        {
            foreach (var o in ops.ToArray())
            {
                if (!o.allow) { o.progress = 0.9f; continue; }
                try { if (!o.step()) continue; } catch (Exception e) { Log.Error("background operation", e); }
                o.done = true; o.progress = 1; ops.Remove(o); handles.Remove(o.handle.m_Ptr);
                try { o.handle.InvokeCompletionEvent(); } catch (Exception e) { Log.Error("completed", e); }
                Wake(o.waiters);
            }
        }
        #endregion
        public static string Report()
        {
            var sb = new System.Text.StringBuilder(); sb.AppendLine(Perf.Take()); sb.AppendLine($"frame {Frame}, time {Time:F2}, scenes {string.Join("+", Scenes.All.Select(s => s.name))}, live objects {Enumerable.Range(1, Table.Count - 1).Count(i => Table.At(i) is { } n && !n.Persistent)}, scripts updating {update.Count}, coroutines {cos.Count}");
            sb.AppendLine($"scripts read to the exact byte {Assets.Exact}, not exact {Assets.Inexact.Count}, exceptions {Log.Errors} ({Log.Exceptions.Count} different), engine calls still missing {Stub.Seen.Count}");
            foreach (var k in Assets.Inexact.Take(30)) sb.AppendLine($"  not exact: {k.Key} x{k.Value}");
            return sb.ToString();
        }
    }
}
