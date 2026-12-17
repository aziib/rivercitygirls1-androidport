using System; using System.Collections.Generic; using System.IO; using System.Runtime.InteropServices; using System.Text; using Thread = System.Threading.Thread; using ThreadPriority = System.Threading.ThreadPriority; using FMOD; using FMOD.Studio;
namespace Rcg
{
    /// <summary>The sound library's side of the game: what the game holds handles to, connected to the banks and the mixer.</summary>
    public static class Audio
    {
        public sealed class Obj
        {
            public string path = ""; public GUID id; public float volume = 1, pitch = 1; public bool paused, muted; public IntPtr user, handle; public Dictionary<string, float> par = new(StringComparer.OrdinalIgnoreCase); public Obj desc; public EVENT_CALLBACK callback; public EVENT_CALLBACK_TYPE mask; public bool released, is3D; public float min, max;
            public BEvent e; public Mix.Inst i; public Guid bus; public BankFile bank; public ATTRIBUTES_3D at; public long seek;
        }
        static readonly Dictionary<IntPtr, Obj> objs = new(); static readonly Dictionary<string, Obj> paths = new(StringComparer.OrdinalIgnoreCase); static readonly Dictionary<Guid, Obj> ids = new(); static readonly HashSet<string> unknown = new(); static long next = 0x1000;
        static readonly List<Obj> made = new(); public static ATTRIBUTES_3D Ear = new() { forward = new VECTOR { z = 1 }, up = new VECTOR { y = 1 } }; public static VECTOR EarAt; static readonly Dictionary<string, List<BParam>> named = new(StringComparer.OrdinalIgnoreCase);
        public static IntPtr New(Obj o) { next += 16; o.handle = (IntPtr)next; objs[o.handle] = o; return o.handle; }
        public static Obj Get(IntPtr p) => objs.TryGetValue(p, out var o) ? o : null;
        public static string Text(byte[] b) { if (b == null) return ""; int n = Array.IndexOf(b, (byte)0); return Encoding.UTF8.GetString(b, 0, n < 0 ? b.Length : n); }
        public static RESULT Has(Obj o) => o == null ? RESULT.ERR_INVALID_HANDLE : RESULT.OK; public static void Free(Obj o) { objs.Remove(o.handle); made.Remove(o); }
        public static Guid Of(GUID g) { var b = new byte[16]; BitConverter.TryWriteBytes(b, g.Data1); BitConverter.TryWriteBytes(b.AsSpan(4), g.Data2); BitConverter.TryWriteBytes(b.AsSpan(8), g.Data3); BitConverter.TryWriteBytes(b.AsSpan(12), g.Data4); return new Guid(b); }
        public static GUID Of(Guid g) { var b = g.ToByteArray(); return new GUID { Data1 = BitConverter.ToInt32(b, 0), Data2 = BitConverter.ToInt32(b, 4), Data3 = BitConverter.ToInt32(b, 8), Data4 = BitConverter.ToInt32(b, 12) }; }

        /// <summary>A sound event, a bus or a volume group by name. Null when no loaded bank has it.</summary>
        public static Obj Path(string p)
        {
            if (string.IsNullOrEmpty(p)) return null; if (paths.TryGetValue(p, out var o)) return o; if (BankFile.Paths.TryGetValue(p, out var g) && (o = ById(g)) != null) { paths[p] = o; return o; } if (unknown.Add(p)) Log.Info("[sound] not in the banks: " + p); return null;
        }
        public static Obj ById(Guid g)
        {
            if (ids.TryGetValue(g, out var o)) return o; BankFile.Names.TryGetValue(g, out var name); o = new Obj { id = Of(g), path = name ?? "" };
            if (BankFile.Events.TryGetValue(g, out o.e)) { new Mix.Inst(o.e); foreach (var b in new[] { o.e.master, o.e.input }) if (BankFile.Buses.TryGetValue(b, out var q)) foreach (var list in new[] { q.pre, q.post }) foreach (var f in list) if (BankFile.Effects.TryGetValue(f, out var e) && e.type == 27 && e.v[0] == 2) { o.is3D = true; o.min = e.v[12]; o.max = e.v[13]; } }
            else if (BankFile.Buses.ContainsKey(g)) o.bus = g; else if (name == null || !name.StartsWith("vca:")) return null; New(o); ids[g] = o; return o;
        }
        public static Obj Load(string file)
        {
            file = Player.Where(file); string n = System.IO.Path.GetFileNameWithoutExtension(file.Replace('\\', '/')), key = "bank:/" + n; if (paths.TryGetValue(key, out var o)) return o; int z = file.IndexOf("!/", StringComparison.Ordinal); Stream s; var t = System.Diagnostics.Stopwatch.StartNew();
            try { if (z >= 0) { string obb = file[(file.IndexOf("file://", StringComparison.Ordinal) + 7)..z]; s = new Slice(obb, file[(z + 2)..]); } else s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1); } catch (Exception e) { Log.Info($"[sound] no bank {file}: {e.Message}"); return null; }
            lock (Mix.Gate) o = new Obj { path = key, bank = new BankFile(n, s) }; New(o); paths[key] = o; unknown.Clear(); named.Clear(); foreach (var p in BankFile.Params.Values) { if (!named.TryGetValue(p.name, out var l)) named[p.name] = l = new(); l.Add(p); } Log.Info($"[sound] bank {n}: {o.bank.events.Count} events, {o.bank.waves.Length} sounds in {t.ElapsedMilliseconds} ms"); return o;
        }
        /// <summary>Reads one uncompressed file inside a zip.</summary>
        sealed class Slice : Stream
        {
            readonly FileStream f; readonly long at, size; long pos;
            public Slice(string zip, string entry) { f = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read, 1); (at, size) = Bundle.Entry(f, entry); }
            public override int Read(Span<byte> b) { int n = (int)Math.Min(b.Length, size - pos); if (n <= 0) return 0; n = RandomAccess.Read(f.SafeFileHandle, b[..n], at + pos); pos += n; return n; }
            public override int Read(byte[] b, int o, int n) => Read(b.AsSpan(o, n)); public override long Length => size; public override long Position { get => pos; set => pos = value; } public override long Seek(long o, SeekOrigin w) => pos = w == SeekOrigin.Begin ? o : w == SeekOrigin.End ? size + o : pos + o;
            public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false; public override void Flush() { } public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] b, int o, int n) => throw new NotSupportedException();
        }

        public static Obj Make(Obj d) { var o = new Obj { desc = d, path = d.path, id = d.id, e = d.e, i = new Mix.Inst(d.e), is3D = d.is3D, at = new ATTRIBUTES_3D { forward = new VECTOR { z = 1 }, up = new VECTOR { y = 1 } } }; New(o); made.Add(o); return o; }
        public static int Count(Obj d) { int n = 0; foreach (var o in made) if (o.desc == d) n++; return n; }
        public static void Start(Obj o) { lock (Mix.Gate) { o.i.pos = o.seek; o.seek = 0; Place(o); o.i.Start(); } Trace?.Invoke(o.path); }
        public static Action<string> Trace;
        public static PLAYBACK_STATE State(Obj o) { lock (Mix.Gate) return o.i == null || o.i.dead ? PLAYBACK_STATE.STOPPED : o.i.stopping ? PLAYBACK_STATE.STOPPING : PLAYBACK_STATE.PLAYING; }
        public static void Set(Obj o, string name, float v) { o.par[name] = v; if (named.TryGetValue(name, out var l)) lock (Mix.Gate) foreach (var (g, p) in BankFile.Params) if (l.Contains(p)) o.i.par[g] = Math.Clamp(v, p.min, p.max); }
        public static void SetAll(string name, float v) { if (named.TryGetValue(name, out var l)) lock (Mix.Gate) foreach (var p in l) p.def = Math.Clamp(v, p.min, p.max); }
        public static void Bus(Obj o) { if (o.bus == default) return; lock (Mix.Gate) if (Mix.Inst.Group(o.bus) is { } b) { b.user = o.volume; b.paused = o.paused; b.muted = o.muted; } }
        public static void StopAll(Obj o, bool fade) { lock (Mix.Gate) { if (Mix.Inst.Group(o.bus) is not { } b) return; foreach (var i in Mix.Live.ToArray()) for (var x = i.input; x != null; x = x.to) if (x == b) { i.Stop(fade); break; } } }
        /// <summary>How far away a sound is and how much to the side.</summary>
        static void Place(Obj o)
        {
            if (!o.is3D) return; float X(VECTOR a, VECTOR b) => a.x * b.x + a.y * b.y + a.z * b.z; VECTOR D(VECTOR a, VECTOR b) => new() { x = a.x - b.x, y = a.y - b.y, z = a.z - b.z }; var far = D(o.at.position, EarAt); o.i.distance = MathF.Sqrt(X(far, far)); var d = D(o.at.position, Ear.position); VECTOR u = Ear.up, f = Ear.forward, r = new() { x = u.y * f.z - u.z * f.y, y = u.z * f.x - u.x * f.z, z = u.x * f.y - u.y * f.x }; float n = MathF.Sqrt(X(d, d)); o.i.side = n < .001f ? 0 : Math.Clamp(X(d, r) / n, -1, 1);
        }

        static double clock = -1; static float[] block; public static Stream Dump; static float peak;
        /// <summary>Once per frame. Where nothing plays the sound (the PC test program) the mixer follows the game's clock.</summary>
        public static void Update()
        {
            lock (Mix.Gate) for (int i = made.Count - 1; i >= 0; i--) { var o = made[i]; if (o.i.dead) { if (o.released) Free(o); } else Place(o); }
            if (Speaker.On) return; double t = Player.Unscaled; if (clock < 0 || t - clock > 1) clock = t; block ??= new float[Mix.N * 2]; while (clock < t) { Mix.Render(block); clock += (double)Mix.N / Mix.Rate; peak = Math.Max(peak, Mix.Peak); Dump?.Write(MemoryMarshal.AsBytes(block.AsSpan())); }
        }
        public static string Report() { int n; lock (Mix.Gate) n = Mix.Live.Count; string s = $"sound: {n} playing, {made.Count} held, {Speaker.Report(ref peak)}\n"; peak = 0; return s; }
        public static RESULT Copy(string s, IntPtr to, int size, ref int got) { var b = Encoding.UTF8.GetBytes(s + "\0"); got = b.Length; if (to == IntPtr.Zero || size <= 0) return RESULT.OK; Marshal.Copy(b, 0, to, Math.Min(size, b.Length)); return b.Length > size ? RESULT.ERR_TRUNCATED : RESULT.OK; }
    }

    /// <summary>Android's speaker: a thread that mixes and hands the sound to AAudio.</summary>
    public static unsafe class Speaker
    {
        const string A = "aaudio"; const int Ahead = 2400;
        [DllImport(A)] static extern int AAudio_createStreamBuilder(out IntPtr b); [DllImport(A)] static extern void AAudioStreamBuilder_setFormat(IntPtr b, int f); [DllImport(A)] static extern void AAudioStreamBuilder_setChannelCount(IntPtr b, int n); [DllImport(A)] static extern void AAudioStreamBuilder_setSampleRate(IntPtr b, int n); [DllImport(A)] static extern void AAudioStreamBuilder_setPerformanceMode(IntPtr b, int m); [DllImport(A)] static extern void AAudioStreamBuilder_setBufferCapacityInFrames(IntPtr b, int n); [DllImport(A)] static extern void AAudioStreamBuilder_setUsage(IntPtr b, int u);
        [DllImport(A)] static extern int AAudioStreamBuilder_openStream(IntPtr b, out IntPtr s); [DllImport(A)] static extern int AAudioStreamBuilder_delete(IntPtr b); [DllImport(A)] static extern int AAudioStream_setBufferSizeInFrames(IntPtr s, int n); [DllImport(A)] static extern int AAudioStream_requestStart(IntPtr s); [DllImport(A)] static extern int AAudioStream_requestPause(IntPtr s); [DllImport(A)] static extern int AAudioStream_close(IntPtr s); [DllImport(A)] static extern int AAudioStream_write(IntPtr s, float* d, int n, long timeout); [DllImport(A)] static extern int AAudioStream_getXRunCount(IntPtr s);
        public static bool On; public static volatile bool Quiet; static int gaps, size; static long busy, blocks; static float top; static string trouble;
        public static void Start() { if (On) return; On = true; new Thread(Loop) { IsBackground = true, Name = "sound", Priority = ThreadPriority.Highest }.Start(); }
        static IntPtr Open()
        {
            if (AAudio_createStreamBuilder(out var b) != 0) return default; AAudioStreamBuilder_setFormat(b, 2); AAudioStreamBuilder_setChannelCount(b, 2); AAudioStreamBuilder_setSampleRate(b, Mix.Rate); AAudioStreamBuilder_setPerformanceMode(b, 12); AAudioStreamBuilder_setBufferCapacityInFrames(b, Ahead * 2); AAudioStreamBuilder_setUsage(b, 14);
            int r = AAudioStreamBuilder_openStream(b, out var s); AAudioStreamBuilder_delete(b); if (r != 0) { trouble = "could not open the speaker: " + r; return default; } size = AAudioStream_setBufferSizeInFrames(s, Ahead); return s;
        }
        static void Loop()
        {
            var o = GC.AllocateArray<float>(Mix.N * 2, true); var w = new System.Diagnostics.Stopwatch(); while (true)
            {
                try
                {
                    var s = Open(); if (s == default) { Log.Info("[sound] " + trouble); Thread.Sleep(2000); continue; } AAudioStream_requestStart(s); bool held = false; int r = 0;
                    while (r >= 0)
                    {
                        if (Quiet) { if (!held) { AAudioStream_requestPause(s); held = true; } Thread.Sleep(20); continue; } if (held) { held = false; AAudioStream_requestStart(s); }
                        w.Restart(); Mix.Render(o); busy += w.ElapsedTicks; blocks++; top = Math.Max(top, Mix.Peak); fixed (float* p = o) for (int n = 0; n < Mix.N && r >= 0 && !Quiet; n += r) r = AAudioStream_write(s, p + n * 2, Mix.N - n, 500_000_000); gaps = AAudioStream_getXRunCount(s);
                    }
                    Log.Info("[sound] the speaker changed: " + r); AAudioStream_close(s);
                }
                catch (Exception e) { Log.Error("sound", e); Thread.Sleep(1000); }
            }
        }
        public static string Report(ref float peak) { if (!On) return $"loudest {peak:0.00}"; string s = $"loudest {top:0.00}, {(blocks == 0 ? 0 : busy * 1000.0 / System.Diagnostics.Stopwatch.Frequency / blocks):0.00} of 5.33 ms per block, {gaps} gaps, buffer {size}"; top = 0; busy = blocks = 0; return s; }
    }
}
