using System; using System.Collections.Generic; using System.IO; using System.Text; using static System.Buffers.Binary.BinaryPrimitives;
namespace Rcg
{
    /// <summary>Reads the game data straight out of the OBB: a zip with one stored data.unity3d, packed in 128 KB LZ4 blocks.</summary>
    public sealed class Bundle
    {
        readonly FileStream f; readonly long body; readonly (long raw, long at, int rawLen, int len, int kind)[] blocks; readonly Dictionary<string, (long off, long size)> files = new();
        readonly Dictionary<int, LinkedListNode<(int i, byte[] d)>> cache = new(); readonly LinkedList<(int i, byte[] d)> order = new(); const int Keep = 128;
        public Bundle(string obb)
        {
            f = new FileStream(obb, FileMode.Open, FileAccess.Read, FileShare.Read, 1); long b = Entry("assets/bin/Data/data.unity3d"); var h = At(b, 64); if (Encoding.ASCII.GetString(h, 0, 7) != "UnityFS") throw new InvalidDataException("not a Unity archive");
            int e = Array.IndexOf(h, (byte)0, Array.IndexOf(h, (byte)0, 12) + 1) + 1; int ci = ReadInt32BigEndian(h.AsSpan(e + 8)), ui = ReadInt32BigEndian(h.AsSpan(e + 12)), fl = ReadInt32BigEndian(h.AsSpan(e + 16)); int start = e + 20 + 15 & ~15;
            var m = At(b + start, ci); if ((fl & 63) != 0) { var u = new byte[ui]; Lz4(m, ci, u, ui); m = u; }
            body = b + (start + ci + 15 & ~15); int n = ReadInt32BigEndian(m.AsSpan(16)), o = 20; blocks = new (long, long, int, int, int)[n]; long raw = 0, at = body;
            for (int i = 0; i < n; i++, o += 10) { int u = ReadInt32BigEndian(m.AsSpan(o)), c = ReadInt32BigEndian(m.AsSpan(o + 4)), k = ReadInt16BigEndian(m.AsSpan(o + 8)) & 63; blocks[i] = (raw, at, u, c, k); raw += u; at += c; }
            for (int i = ReadInt32BigEndian(m.AsSpan(o)), x = o += 4; i > 0; i--) { long p = ReadInt64BigEndian(m.AsSpan(o)), s = ReadInt64BigEndian(m.AsSpan(o + 8)); int z = Array.IndexOf(m, (byte)0, o + 20); files[Encoding.UTF8.GetString(m, o + 20, z - o - 20)] = (p, s); o = z + 1; }
        }
        byte[] At(long p, int n) { var b = new byte[n]; RandomAccess.Read(f.SafeFileHandle, b, p); return b; }
        long Entry(string name) => Entry(f, name).at;
        /// <summary>Where a file of a zip starts and how long it is. It has to be stored uncompressed.</summary>
        public static (long at, long size) Entry(FileStream f, string name)
        {
            byte[] At(long p, int n) { var b = new byte[n]; RandomAccess.Read(f.SafeFileHandle, b, p); return b; }
            var t = At(f.Length - 22, 22); if (ReadUInt32LittleEndian(t) != 0x06054b50) throw new InvalidDataException("incomplete OBB"); var d = At(ReadUInt32LittleEndian(t.AsSpan(16)), ReadInt32LittleEndian(t.AsSpan(12)));
            for (int o = 0; o < d.Length;) { int nl = ReadUInt16LittleEndian(d.AsSpan(o + 28)), xl = ReadUInt16LittleEndian(d.AsSpan(o + 30)), cl = ReadUInt16LittleEndian(d.AsSpan(o + 32)); if (Encoding.UTF8.GetString(d, o + 46, nl) == name) { long p = ReadUInt32LittleEndian(d.AsSpan(o + 42)); var h = At(p, 30); return (p + 30 + ReadUInt16LittleEndian(h.AsSpan(26)) + ReadUInt16LittleEndian(h.AsSpan(28)), ReadUInt32LittleEndian(d.AsSpan(o + 24))); } o += 46 + nl + xl + cl; }
            throw new FileNotFoundException(name);
        }
        /// <summary>Every file of a zip that is stored uncompressed.</summary>
        public static List<string> Names(FileStream f)
        {
            byte[] At(long p, int n) { var b = new byte[n]; RandomAccess.Read(f.SafeFileHandle, b, p); return b; }
            var t = At(f.Length - 22, 22); var d = At(ReadUInt32LittleEndian(t.AsSpan(16)), ReadInt32LittleEndian(t.AsSpan(12))); var all = new List<string>();
            for (int o = 0; o < d.Length;) { int nl = ReadUInt16LittleEndian(d.AsSpan(o + 28)), xl = ReadUInt16LittleEndian(d.AsSpan(o + 30)), cl = ReadUInt16LittleEndian(d.AsSpan(o + 32)); if (ReadUInt16LittleEndian(d.AsSpan(o + 10)) == 0) all.Add(Encoding.UTF8.GetString(d, o + 46, nl)); o += 46 + nl + xl + cl; }
            return all;
        }
        /// <summary>The game reads its data tables (bus stops, dialogue, items...) with plain file calls, which cannot look inside the OBB.
        /// They are copied once next to the app's files; sound banks and movies stay in the OBB and are found through <see cref="Player.Packed"/>.</summary>
        internal static string Unpack(string obb, string to)
        {
            Directory.CreateDirectory(to); string mark = Path.Combine(to, ".from"), stamp = new FileInfo(obb).Length + " " + File.GetLastWriteTimeUtc(obb).Ticks;
            if (File.Exists(mark) && File.ReadAllText(mark) == stamp) return to; int n = 0;
            using (var z = System.IO.Compression.ZipFile.OpenRead(obb)) foreach (var e in z.Entries)
            {
                string name = e.FullName; if (!name.StartsWith("assets/") || name.EndsWith("/") || name.StartsWith("assets/bin/") || name.StartsWith("assets/Managed/")) continue; string ext = Path.GetExtension(name).ToLowerInvariant(); if (ext is ".bank" or ".mp4" or ".m4v" or ".dll") continue;
                string dst = Path.Combine(to, name[7..]); Directory.CreateDirectory(Path.GetDirectoryName(dst)); using (var i = e.Open()) using (var o = File.Create(dst)) i.CopyTo(o); n++;
            }
            File.WriteAllText(mark, stamp); Log.Info($"[data] {n} data files copied out of the OBB to {to}"); return to;
        }
        public static void Lz4(byte[] s, int n, byte[] d, int size)
        {
            int i = 0, o = 0;
            while (i < n)
            {
                int t = s[i++], l = t >> 4, b; if (l == 15) do l += b = s[i++]; while (b == 255);
                Buffer.BlockCopy(s, i, d, o, l); i += l; o += l; if (i >= n) break;
                int off = s[i] | s[i + 1] << 8; i += 2; l = (t & 15) + 4; if (l == 19) do l += b = s[i++]; while (b == 255);
                if (off == 0 || off > o) throw new InvalidDataException("damaged block"); if (off >= l) { Buffer.BlockCopy(d, o - off, d, o, l); o += l; } else for (; l > 0; l--, o++) d[o] = d[o - off];
            }
            if (o != size) throw new InvalidDataException("damaged block");
        }
        byte[] Block(int i)
        {
            lock (cache)
            {
                if (cache.TryGetValue(i, out var n)) { order.Remove(n); order.AddFirst(n); return n.Value.d; }
                var (_, at, u, c, k) = blocks[i]; var d = At(at, c); if (k != 0) { var r = new byte[u]; Lz4(d, c, r, u); d = r; }
                cache[i] = order.AddFirst((i, d)); if (order.Count > Keep) { cache.Remove(order.Last.Value.i); order.RemoveLast(); } return d;
            }
        }
        public Stream Open(string name) => files.TryGetValue(name, out var x) ? new Part(this, x.off, x.size) : throw new FileNotFoundException(name);
        sealed class Part : Stream
        {
            readonly Bundle b; readonly long off, size; long pos; public Part(Bundle b, long off, long size) { this.b = b; this.off = off; this.size = size; }
            public override int Read(byte[] d, int o, int n) => Read(d.AsSpan(o, n));
            public override int Read(Span<byte> d)
            {
                int n = (int)Math.Min(d.Length, size - pos); if (n <= 0) return 0; long p = off + pos; int i = (int)(p / 131072); var r = b.blocks[i]; int s = (int)(p - r.raw); n = Math.Min(n, r.rawLen - s); b.Block(i).AsSpan(s, n).CopyTo(d); pos += n; return n;
            }
            public override long Seek(long o, SeekOrigin w) => pos = w == SeekOrigin.Begin ? o : w == SeekOrigin.Current ? pos + o : size + o;
            public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false; public override long Length => size; public override long Position { get => pos; set => pos = value; }
            public override void Flush() { } public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] a, int o, int n) => throw new NotSupportedException();
        }
    }

    /// <summary>Called by the Android app's native launcher.</summary>
    public static class AndroidEntry
    {
        [System.Runtime.InteropServices.DllImport("rcghost")] static extern void say(string text);
        static void Write(string s) { foreach (var l in s.Split('\n')) say(l); }
        static string error;
        /// <summary>Returns null, or why the game could not start.</summary>
        public static string Boot(string obb, string save, string initializers, int scene)
        {
            Log.Out = Write; AppContext.SetSwitch("System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization", true);
            try
            {
                var b = new Bundle(obb); string own = Path.GetDirectoryName(initializers); Assets.OpenFile = n => File.Exists(Path.Combine(own, Path.GetFileName(n))) ? File.OpenRead(Path.Combine(own, Path.GetFileName(n))) : b.Open(n); Player.SavePath = save; Player.DataPath = save; Player.Packed = "jar:file://" + obb + "!/assets"; Player.StreamingPath = Bundle.Unpack(obb, Path.Combine(own, "streaming")); Directory.CreateDirectory(save); Speaker.Start(); NVideo.Open = AndroidFilm.Open;
                Player.MainThread = Environment.CurrentManagedThreadId; string j = File.ReadAllText(initializers); Player.RunInitializers(j, true); Player.Boot(scene); Player.RunInitializers(j, false); Mods.Start(); return null;
            }
            catch (Exception e) { Log.Error("boot", e); return e.GetType().Name + ": " + e.Message; }
        }
        public static string Step(double dt) { try { Player.Step(dt); return Player.Quit ? "quit" : null; } catch (Exception e) { Log.Error("frame", e); return error = e.Message; } }
        /// <summary>Starts the renderer once a context is current. The argument is the address of eglGetProcAddress.</summary>
        public static unsafe void Graphics(long getProc) { var f = (delegate* unmanaged<byte*, IntPtr>)getProc; Gl.Load(n => { fixed (byte* p = System.Text.Encoding.ASCII.GetBytes(n + "\0")) return f(p); }); Draw.Init(1280, 720); }
        static (int w, int h) last;
        /// <summary>Puts the picture on the screen. The game draws at 16:9 and gets black borders on other shapes.</summary>
        public static void Show(int w, int h) { Perf.Mark("code outside"); Draw.Present(w, h); Perf.Mark("present"); if ((w, h) == last) return; last = (w, h); int gw = Math.Min(w, h * 16 / 9), gh = Math.Min(h, gw * 9 / 16); if ((gw, gh) != Draw.ScreenSize) Draw.Resize(gw, gh); }
        /// <summary>Takes the buttons as the app numbers them.</summary>
        public static void Input(int b)
        {
            void K(int from, int to) => Pads.Button(0, to, (b & from) != 0); for (int i = 0; i < 6; i++) K(1 << i, 1 << i); K(256, Pads.Start); K(512, Pads.Back); for (int i = 10; i < 14; i++) K(1 << i, 1 << i); Pads.Axis(0, 4, (b & 64) != 0 ? 1 : 0); Pads.Axis(0, 5, (b & 128) != 0 ? 1 : 0);
        }
        /// <summary>Silences the speaker while the game is paused from outside.</summary>
        public static void Quiet(int on) { Speaker.Quiet = on != 0; NVideo.Hold(on != 0); }
        public static void Settings(int cheats, int shots, int layout, int flags) => Mods.Set(cheats, shots, layout, (flags & 1) != 0);
        public static string Report() => Player.Report() + Audio.Report();
    }
}
