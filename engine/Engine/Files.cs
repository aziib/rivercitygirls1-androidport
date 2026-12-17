using System; using System.Collections.Generic; using System.IO; using System.Text; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    public struct Rd
    {
        public byte[] b; public int o, end; public SFile f;
        public Rd(SFile f, byte[] b) { this.f = f; this.b = b; o = 0; end = b.Length; }
        void Need(int n) { if (n < 0 || o + n > end) throw new EndOfStreamException($"need {n} at {o} of {end}"); }
        public byte U8() { Need(1); return b[o++]; }
        public bool Bool() => U8() != 0;
        public short I16() { Need(2); var v = BitConverter.ToInt16(b, o); o += 2; return v; }
        public int I32() { Need(4); var v = BitConverter.ToInt32(b, o); o += 4; return v; }
        public long I64() { Need(8); var v = BitConverter.ToInt64(b, o); o += 8; return v; }
        public float F() { Need(4); var v = BitConverter.ToSingle(b, o); o += 4; return v; }
        public double D() { Need(8); var v = BitConverter.ToDouble(b, o); o += 8; return v; }
        public Vector2 V2() => new(F(), F());
        public Vector3 V3() => new(F(), F(), F());
        public Vector4 V4() => new(F(), F(), F(), F());
        public Quaternion Q() => new(F(), F(), F(), F());
        public Color C() => new(F(), F(), F(), F());
        public void Align() => o = (o + 3) & ~3;
        public int Count(int min = 1) { int n = I32(); if (n < 0 || (long)n * min > end - o) throw new InvalidDataException($"bad count {n} at {o - 4}"); return n; }
        public void Skip(int size) { int n = Count(size); o += n * size; }
        public string Str() { int n = Count(); var s = Encoding.UTF8.GetString(b, o, n); o += n; Align(); return s; }
        public byte[] Bytes() { int n = Count(); var r = new byte[n]; Array.Copy(b, o, r, 0, n); o += n; Align(); return r; }
        public (SFile f, long p) Ref() { int i = I32(); long p = I64(); return p == 0 ? (null, 0) : (i == 0 ? f : f.ext[i - 1], p); }
        public Object Obj() { var (g, p) = Ref(); return p == 0 ? null : Assets.Get(g, p); }
    }

    /// <summary>One of Unity's data files (format 22, as written by the 2021.3 Windows build).</summary>
    public sealed class SFile
    {
        public string name; public SFile[] ext; public bool isScene; public int platform;
        Stream s; readonly Dictionary<long, (long off, int size, int type)> objs = new();
        readonly List<(int cls, int script)> types = new(); readonly List<(int file, long path)> scripts = new();
        public IEnumerable<long> Paths => objs.Keys;
        public int Cls(long p) => types[objs[p].type].cls;
        public bool Has(long p) => objs.ContainsKey(p);
        public (SFile, long) Script(long p)
        {
            int i = types[objs[p].type].script;
            if (i < 0) { var r = Read(p); r.o = 16; return r.Ref(); }   // the object itself names its script too
            var (f, q) = scripts[i]; return (f == 0 ? this : ext[f - 1], q);
        }
        public Rd Read(long p) { var (off, size, _) = objs[p]; var b = new byte[size]; lock (s) { s.Position = off; s.ReadExactly(b); } return new Rd(this, b); }
        static uint BE(byte[] b, int o) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(o));
        static long BE8(byte[] b, int o) => System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(o));
        internal void Open(Stream st)
        {
            s = st; var h = new byte[48]; s.ReadExactly(h);
            if (BE(h, 8) != 22) throw new InvalidDataException($"{name}: format {BE(h, 8)} is not supported");
            var m = new byte[BE(h, 20)]; long data = BE8(h, 32); s.ReadExactly(m); var r = new Rd(this, m);
            while (r.U8() != 0) { }
            platform = r.I32(); if (r.Bool()) throw new InvalidDataException("type trees are not supported");
            for (int i = r.I32(); i > 0; i--) { int c = r.I32(); r.U8(); int si = r.I16(); if (c == 114) r.o += 16; r.o += 16; types.Add((c, si)); }
            // Alignment in this table counts from the start of the file; the header is 48 bytes, so it matches.
            for (int i = r.I32(); i > 0; i--) { r.Align(); long p = r.I64(), off = r.I64(); int size = r.I32(), t = r.I32(); objs[p] = (off + data, size, t); }
            for (int i = r.I32(); i > 0; i--) { int f = r.I32(); r.Align(); scripts.Add((f, r.I64())); }
            ext = new SFile[r.I32()];
            for (int i = 0; i < ext.Length; i++) { while (r.U8() != 0) { } r.o += 20; int a = r.o; while (r.U8() != 0) { } ext[i] = Assets.File(Encoding.UTF8.GetString(m, a, r.o - a - 1)); }
        }
    }

    public class NAsset : Native { public Rd raw; public object data; public override void Parse(Rd r) => raw = r; }

    public static class Assets
    {
        public static Func<string, Stream> OpenFile;
        public static Func<string, System.Reflection.Assembly> LoadAssembly = System.Reflection.Assembly.Load;
        static readonly Dictionary<string, SFile> files = new();
        static readonly Dictionary<(SFile, long), Object> loaded = new();
        static readonly Queue<(Native, SFile, long)> fill = new(); static readonly List<Native> enable = new(); static int depth;
        static readonly Dictionary<(SFile, long), (Type type, int order, string name)> scriptTypes = new();
        public static readonly Dictionary<string, List<(SFile f, long p)>> Resources = new();
        public static string[] SceneNames, ScenePaths;
        public static readonly Dictionary<int, string> Tags = new(); public static readonly string[] Layers = new string[32];
        public static int LoadedCount => loaded.Count;
        public static int Exact; public static readonly Dictionary<string, int> Inexact = new(); public static readonly Dictionary<int, int> Unknown = new();

        public static SFile File(string n)
        {
            n = n.ToLowerInvariant() switch { "library/unity default resources" => "Resources/unity default resources", "library/unity_builtin_extra" or "resources/unity_builtin_extra" => "Resources/unity_builtin_extra", _ => n };
            if (files.TryGetValue(n, out var f)) return f;
            files[n] = f = new SFile { name = n, isScene = n.StartsWith("level") }; f.Open(OpenFile(n)); return f;
        }
        public static void Init()
        {
            var g = File("globalgamemanagers");
            foreach (long p in g.Paths)
            {
                var r = g.Read(p);
                switch (g.Cls(p))
                {
                    case 141:
                        ScenePaths = new string[r.I32()]; SceneNames = new string[ScenePaths.Length];
                        for (int i = 0; i < ScenePaths.Length; i++) SceneNames[i] = Path.GetFileNameWithoutExtension(ScenePaths[i] = r.Str());
                        break;
                    case 147:
                        for (int i = r.I32(); i > 0; i--) { var k = r.Str(); var t = r.Ref(); if (!Resources.TryGetValue(k, out var l)) Resources[k] = l = new(); l.Add(t); }
                        break;
                    case 78:
                        string[] std = { "Untagged", "Respawn", "Finish", "EditorOnly", null, "MainCamera", null, "Player", "GameController" };
                        for (int i = 0; i < std.Length; i++) if (std[i] != null) Tags[i] = std[i];
                        for (int i = 0, n = r.I32(); i < n; i++) Tags[20000 + i] = r.Str();
                        for (int i = 0, n = r.I32(); i < n; i++) Layers[i] = r.Str();
                        Rcg.Layers.All.Clear(); for (int i = r.Count(); i > 0; i--) { string ln = r.Str(); int li = r.I32(); Rcg.Layers.All.Add((ln, li)); }
                        break;
                    case 5: Player.ReadTime(r); break;
                    case 55: Phys.ReadSettings(r); break;
                    case 126: Nav.ReadSettings(r); break;
                    case 19: Flat.ReadSettings(r); break;
                }
            }
        }

        static Type TypeOf(int cls) => cls switch
        {
            1 => typeof(GameObject), 4 => typeof(Transform), 224 => typeof(RectTransform), 20 => typeof(Camera), 21 => typeof(Material), 23 => typeof(MeshRenderer), 28 => typeof(Texture2D),
            33 => typeof(MeshFilter), 43 => typeof(Mesh), 48 => typeof(Shader), 49 => typeof(TextAsset), 50 => typeof(Rigidbody2D), 54 => typeof(Rigidbody), 58 => typeof(CircleCollider2D),
            60 => typeof(PolygonCollider2D), 61 => typeof(BoxCollider2D), 62 => typeof(PhysicsMaterial2D), 64 => typeof(MeshCollider), 65 => typeof(BoxCollider), 66 => typeof(CompositeCollider2D),
            68 => typeof(EdgeCollider2D), 70 => typeof(CapsuleCollider2D), 74 => typeof(AnimationClip), 81 => typeof(AudioListener), 82 => typeof(AudioSource), 83 => typeof(AudioClip),
            84 => typeof(RenderTexture), 89 => typeof(Cubemap), 90 => typeof(Avatar), 91 => typeof(RuntimeAnimatorController), 95 => typeof(Animator), 96 => typeof(TrailRenderer), 108 => typeof(Light),
            111 => typeof(Animation), 117 => typeof(Texture3D), 120 => typeof(LineRenderer), 124 => typeof(FlareLayer), 128 => typeof(Font), 134 => typeof(PhysicMaterial), 135 => typeof(SphereCollider),
            136 => typeof(CapsuleCollider), 137 => typeof(SkinnedMeshRenderer), 143 => typeof(CharacterController), 187 => typeof(Texture2DArray), 191 => typeof(UnityEngine.AI.OffMeshLink),
            195 => typeof(UnityEngine.AI.NavMeshAgent), 198 => typeof(ParticleSystem), 199 => typeof(ParticleSystemRenderer), 205 => typeof(LODGroup), 208 => typeof(UnityEngine.AI.NavMeshObstacle),
            210 => typeof(UnityEngine.Rendering.SortingGroup), 212 => typeof(SpriteRenderer), 213 => typeof(Sprite), 221 => typeof(AnimatorOverrideController), 222 => typeof(CanvasRenderer),
            223 => typeof(Canvas), 225 => typeof(CanvasGroup), 238 => typeof(UnityEngine.AI.NavMeshData), 241 => typeof(UnityEngine.Audio.AudioMixer), 243 => typeof(UnityEngine.Audio.AudioMixerGroup),
            245 => typeof(UnityEngine.Audio.AudioMixerSnapshot), 320 => typeof(UnityEngine.Playables.PlayableDirector), 328 => typeof(UnityEngine.Video.VideoPlayer), 329 => typeof(UnityEngine.Video.VideoClip),
            331 => typeof(SpriteMask), _ => null
        };
        public static (Type type, int order, string name) Script(SFile f, long p)
        {
            var k = f.Script(p); if (k.Item1 == null || !k.Item1.Has(k.Item2)) return (null, 0, "none"); if (scriptTypes.TryGetValue(k, out var v)) return v;
            var r = k.Item1.Read(k.Item2); r.Str(); int order = r.I32(); r.o += 16; string cn = r.Str(), ns = r.Str(), an = r.Str(), full = ns.Length > 0 ? ns + "." + cn : cn; Type t = null;
            try { t = LoadAssembly(an.EndsWith(".dll") ? an[..^4] : an).GetType(full); } catch (Exception e) { Log.Error("script " + full, e); }
            return scriptTypes[k] = (t, order, an + ":" + full);
        }

        public static (Type type, int order, string name) Script2((SFile f, long p) k) { if (k.f == null || !k.f.Has(k.p)) return default; if (scriptTypes.TryGetValue(k, out var v)) return v; var r = k.f.Read(k.p); r.Str(); int order = r.I32(); r.o += 16; string cn = r.Str(), ns = r.Str(), an = r.Str(); Type t = null; try { t = LoadAssembly(an.EndsWith(".dll") ? an[..^4] : an).GetType(ns.Length > 0 ? ns + "." + cn : cn); } catch (Exception) { } return (t, order, cn); }
        static Dictionary<Type, int> classOf; public static int ClassOf(Type t) { if (classOf == null) { classOf = new(); for (int i = 1; i < 400; i++) if (TypeOf(i) is { } x) classOf.TryAdd(x, i); } return classOf.TryGetValue(t, out int c) ? c : 0; }
        public static string ScriptName((SFile f, long p) k) { if (k.f == null || !k.f.Has(k.p)) return "?"; var r = k.f.Read(k.p); r.Str(); r.I32(); r.o += 16; return r.Str(); }
        public static Object Get(SFile f, long p)
        {
            if (loaded.TryGetValue((f, p), out var o)) return Table.Alive(o) ? o : null;
            if (!f.Has(p)) return null;
            depth++;
            try { o = Create(f, p); if (depth == 1) Drain(); } finally { depth--; }
            return o;
        }
        static Object Create(SFile f, long p)
        {
            int c = f.Cls(p); Object o; Native n; Type t;
            if (c == 114)
            {
                var (st, order, sn) = Script(f, p); t = st;
                if (t == null || t.IsAbstract) { loaded[(f, p)] = null; Inexact["missing script " + sn] = 1; return null; }
                n = typeof(MonoBehaviour).IsAssignableFrom(t) ? new NScript { order = order } : new NAsset(); o = Life.New(t);
            }
            else
            {
                t = TypeOf(c); if (t == null) { Unknown.TryGetValue(c, out int u); Unknown[c] = u + 1; loaded[(f, p)] = null; return null; }
                o = Life.Blank(t); n = Make(t);
            }
            n.cls = c; n.file = f; n.path = p; Table.Add(o, n); loaded[(f, p)] = o; fill.Enqueue((n, f, p)); return o;
        }
        public static Native Make(Type t) => t == typeof(GameObject) ? new NGameObject() : typeof(Transform).IsAssignableFrom(t) ? new NTransform { isRect = t == typeof(RectTransform) } : typeof(MonoBehaviour).IsAssignableFrom(t) ? new NScript() : typeof(Component).IsAssignableFrom(t) ? t.Name switch { "BoxCollider" or "SphereCollider" or "CapsuleCollider" or "MeshCollider" or "CharacterController" => new NCollider { cls = ClassOf(t) }, "ParticleSystem" => new NParticles(), "Rigidbody" => new NBody(), "OffMeshLink" => new NOffLink(), "BoxCollider2D" or "PolygonCollider2D" or "CircleCollider2D" or "EdgeCollider2D" or "CapsuleCollider2D" or "CompositeCollider2D" => new NCollider2 { cls = ClassOf(t) }, "Rigidbody2D" => new NBody2(), "Camera" => new NCam(), "SpriteRenderer" => new NSpriteRend(), "MeshRenderer" => new NMeshRend(), "SkinnedMeshRenderer" => new NSkin(), "SpriteMask" => new NMask(), "LineRenderer" => new NLine(), "Animator" => new NAnimator(), "VideoPlayer" => new NVideo(), "AudioSource" => new NAudio(), "ParticleSystemRenderer" => new NParticleRend(), "TrailRenderer" => new NTrail(), "MeshFilter" => new NFilter(), "Canvas" => new NCanvas(), "CanvasRenderer" => new NCanvasRend(), "CanvasGroup" => new NGroup(), _ => new NComponent() }
            : typeof(Texture).IsAssignableFrom(t) ? new NTex() : t == typeof(Shader) ? new NShader() : t == typeof(Material) ? new NMat() : t == typeof(Mesh) ? new NMesh() : t == typeof(PhysicMaterial) ? new NPhysMat() : t == typeof(UnityEngine.AI.NavMeshData) ? new NNavData() : t == typeof(Sprite) ? new NSprite() : t == typeof(AnimationClip) ? new NClip() : t == typeof(AnimatorOverrideController) ? new NOverride() : t == typeof(RuntimeAnimatorController) ? new NController() : new NAsset();
        static void Drain()
        {
            while (fill.TryDequeue(out var x)) { try { Fill(x.Item1, x.Item2.Read(x.Item3)); } catch (Exception e) { Inexact["FAILED " + x.Item1.obj?.GetType()] = 1; Log.Error($"read {x.Item2.name}:{x.Item3} class {x.Item1.cls} {x.Item1.obj?.GetType()}", e); } }
            var l = enable.ToArray(); enable.Clear();
            int d = depth; depth = 0; try { foreach (var n in l) Life.EnableAsset(n); } finally { depth = d; }
        }
        static void Fill(Native n, Rd r)
        {
            switch (n)
            {
                case NGameObject g:
                    for (int i = r.Count(12); i > 0; i--) if (r.Obj() is { } c) { var nc = Table.Get<NComponent>(c); nc.go = g; g.comps.Add(nc); if (nc is NTransform t) g.tr = t; }
                    g.layer = r.I32(); g.name = r.Str(); g.tag = (ushort)r.I16(); g.self = r.Bool(); break;
                case NTransform t:
                    r.Obj(); t.rot = r.Q(); t.pos = r.V3(); t.scale = r.V3();
                    for (int i = r.Count(12); i > 0; i--) if (r.Obj() is { } c) t.kids.Add(Table.Get<NTransform>(c));
                    if (r.Obj() is { } q) t.parent = Table.Get<NTransform>(q);
                    if (t.isRect) { t.aMin = r.V2(); t.aMax = r.V2(); t.aPos = r.V2(); t.size = r.V2(); t.pivot = r.V2(); }
                    break;
                case NScript s:
                    r.Obj(); s.enabled = r.Bool(); r.Align(); r.o += 12; n.name = r.Str(); Script(n, r); break;
                case NComponent c:
                    r.Obj(); if (n.obj is Behaviour or Renderer) { c.enabled = r.Bool(); r.Align(); } c.Parse(r); break;
                case NAsset a:
                    if (n.cls == 114) { r.o += 12; r.Bool(); r.Align(); r.o += 12; n.name = r.Str(); Script(n, r); enable.Add(n); }
                    else { n.name = r.Str(); a.Parse(r); }
                    break;
            }
        }
        static void Script(Native n, Rd r)
        {
            Serial.Read(ref r, n.obj);
            if (r.o == r.end) Exact++;
            else { var k = n.obj.GetType().FullName; Inexact.TryGetValue(k, out int c); Inexact[k] = c + 1; if (c == 0) Log.Info($"[read] {k} in {n.file.name}:{n.path}: {r.end - r.o} of {r.end} bytes left"); }
            Serial.After(n.obj);
        }

        /// <summary>Loads every object of a scene. Each load makes new objects.</summary>
        public static List<Native> LoadScene(int index)
        {
            var f = File("level" + index); var r = new List<Native>();
            foreach (long p in f.Paths) loaded.Remove((f, p));
            depth++;
            try
            {
                foreach (long p in f.Paths) { if (f.Cls(p) is 29 or 104 or 157 or 196 or 850595691) continue; var o = loaded.TryGetValue((f, p), out var x) ? x : Create(f, p); if (o is not null) r.Add(Table.Get(o)); }
                Drain();
            }
            finally { depth--; }
            foreach (long p in f.Paths) loaded.Remove((f, p));
            return r;
        }
    }
}
