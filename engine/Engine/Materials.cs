using System; using System.Collections.Generic; using System.Linq; using UnityEngine; using UnityEngine.Rendering; using Object = UnityEngine.Object;
namespace Rcg
{
    public static class Ids { static readonly Dictionary<string, int> map = new(); static readonly List<string> names = new() { "" }; public static int Of(string s) { lock (map) { if (!map.TryGetValue(s, out int i)) { map[s] = i = names.Count; names.Add(s); } return i; } } public static string Name(int i) => i > 0 && i < names.Count ? names[i] : ""; }

    /// <summary>Shader property values by name id.</summary>
    public sealed class Props
    {
        public sealed class Val { public Vector4 v; public Object tex; public Array arr; public bool isTex; }
        public readonly Dictionary<int, Val> d = new(); public int adds;
        Val E(int id) { if (!d.TryGetValue(id, out var v)) { d[id] = v = new Val(); adds++; } return v; }
        public void Set(int id, Vector4 v) { var e = E(id); e.v = v; e.arr = null; }
        public void Set(int id, Object t) { var e = E(id); e.tex = t; e.isTex = true; }
        public void Set(int id, in Matrix4x4 m) { var e = E(id); if (e.arr is Matrix4x4[] { Length: 1 } a) a[0] = m; else e.arr = new[] { m }; }
        public void SetArray(int id, Array a, int n) { var c = Array.CreateInstance(a.GetType().GetElementType(), n); Array.Copy(a, c, n); E(id).arr = c; }
        public Val Get(int id) => d.TryGetValue(id, out var v) ? v : null;
        public Vector4 Vec(int id) => Get(id)?.v ?? default;
        public Matrix4x4 Mat(int id) => Get(id)?.arr is Matrix4x4[] { Length: > 0 } a ? a[0] : Matrix4x4.identity;
        public Props Clone() { var p = new Props(); foreach (var (k, v) in d) p.d[k] = new Val { v = v.v, tex = v.tex, isTex = v.isTex, arr = (Array)v.arr?.Clone() }; return p; }
        public void CopyFrom(Props o) { adds++; foreach (var (k, v) in o.d) d[k] = new Val { v = v.v, tex = v.tex, isTex = v.isTex, arr = (Array)v.arr?.Clone() }; }
        public T[] Arr<T>(int id) => Get(id)?.arr as T[];
        public static Vector4 V(Color c) => new(c.r, c.g, c.b, c.a);
        public static Color C(Vector4 v) => new(v.x, v.y, v.z, v.w);
    }
    public sealed class NShader : NAsset
    {
        Rd rd; ShaderFile f; public readonly Dictionary<(int pass, string kw), Program> programs = new(); public Props defaults;
        public override void Parse(Rd r) { r.o = 0; rd = r; }
        public ShaderFile File { get { if (f == null) { f = new ShaderFile(rd); rd = default; name = f.name; defaults = new Props(); foreach (var p in f.props) { int id = Ids.Of(p.name); if (p.type == 4) { defaults.Set(id, (Object)null); defaults.Set(Ids.Of(p.name + "_ST"), new Vector4(1, 1, 0, 0)); } else defaults.Set(id, p.type is 0 or 1 ? new Vector4(p.def[0], p.def[1], p.def[2], p.def[3]) : new Vector4(p.def[0], p.def[0], p.def[0], p.def[0])); } } return f; } }
        public int Queue { get { if (File.subs.Count == 0 || !File.subs[0].tags.TryGetValue("QUEUE", out var q) && !File.subs[0].tags.TryGetValue("Queue", out q)) return 2000; int i = q.IndexOfAny(new[] { '+', '-' }), o = 0; if (i > 0) { int.TryParse(q[i..], out o); q = q[..i]; } return o + q.Trim().ToLowerInvariant() switch { "background" => 1000, "alphatest" => 2450, "transparent" => 3000, "overlay" => 4000, _ => 2000 }; } }
        static Dictionary<string, (SFile, long)> byName;
        public static Shader Find(string n)
        {
            if (byName == null) { byName = new(); foreach (var fn in new[] { "globalgamemanagers.assets", "sharedassets0.assets", "resources.assets", "library/unity_builtin_extra", "library/unity default resources" }.Concat(Enumerable.Range(1, Assets.SceneNames.Length - 1).Select(i => $"sharedassets{i}.assets"))) { SFile s; try { s = Assets.File(fn); } catch (System.IO.FileNotFoundException) { continue; } foreach (long p in s.Paths) if (s.Cls(p) == 48) byName.TryAdd(ShaderName(s, p), (s, p)); } }
            return byName.TryGetValue(n, out var k) ? (Shader)Assets.Get(k.Item1, k.Item2) : null;
        }
        static string ShaderName(SFile s, long p) => new ShaderFile(s.Read(p)).name;
    }
    public sealed class NMat : NAsset
    {
        public Object shader; public Props p = new(); public SortedSet<string> kw = new(StringComparer.Ordinal); public int queue = -1; public HashSet<string> off = new(); public Dictionary<string, string> tags = new(); string key; public int version; public Program[] progs; public Props.Val[][] vals; public Props valP; public int valA, valG; public Draw.Kept[] kept; public string progExtra; public object progSh;
        public NShader Sh => Table.Alive(shader) ? Table.Get<NShader>(shader) : null;
        public override void Parse(Rd r)
        {
            shader = r.Obj(); for (int i = r.Count(); i > 0; i--) kw.Add(r.Str()); for (int i = r.Count(); i > 0; i--) kw.Add(r.Str()); r.I32(); r.Bool(); r.Bool(); r.Align(); queue = r.I32(); for (int i = r.Count(); i > 0; i--) { var k = r.Str(); tags[k] = r.Str(); } for (int i = r.Count(); i > 0; i--) off.Add(r.Str());
            for (int i = r.Count(); i > 0; i--) { string n = r.Str(); p.Set(Ids.Of(n), r.Obj()); var s = r.V2(); var o = r.V2(); p.Set(Ids.Of(n + "_ST"), new Vector4(s.x, s.y, o.x, o.y)); }
            for (int i = r.Count(); i > 0; i--) { int id = Ids.Of(r.Str()); p.Set(id, Vector4.one * r.I32()); } for (int i = r.Count(); i > 0; i--) { int id = Ids.Of(r.Str()); float f = r.F(); p.Set(id, new Vector4(f, f, f, f)); } for (int i = r.Count(); i > 0; i--) { int id = Ids.Of(r.Str()); p.Set(id, r.V4()); }
        }
        public override Native Copy() { var n = (NMat)base.Copy(); n.p = p.Clone(); n.kw = new(kw, StringComparer.Ordinal); n.off = new(off); n.tags = new(tags); n.Key = null; return n; }
        public string Key { get => key ??= string.Join(" ", kw); set { key = value; progs = null; } }
        public int Queue => queue >= 0 ? queue : Sh?.Queue ?? 2000;
        public Props.Val Get(int id) => p.Get(id) ?? (Sh is { } s && s.File != null ? s.defaults.Get(id) : null);
        public void Keyword(string k, bool on) { if (on ? kw.Add(k) : kw.Remove(k)) Key = null; }
        public static Material New(Object shader, string name) { var m = (Material)Life.Blank(typeof(Material)); Table.Add(m, new NMat { cls = 21, shader = shader, name = name }); return m; }
        public static NMat Of(Object o) => Table.Alive(o) ? Table.Get<NMat>(o) : null;
        static readonly Dictionary<string, Material> builtin = new();
        /// <summary>A material that ships inside Unity's built-in resource files.</summary>
        public static Material Builtin(string name, string shaderName)
        {
            if (builtin.TryGetValue(name, out var m) && Table.Alive(m)) return m; foreach (var fn in new[] { "library/unity_builtin_extra", "library/unity default resources" }) { var s = Assets.File(fn); foreach (long p in s.Paths) if (s.Cls(p) == 21 && s.Read(p).Str() == name) return builtin[name] = (Material)Assets.Get(s, p); }
            return builtin[name] = New(NShader.Find(shaderName), name);
        }
    }

    [For("UnityEngine.Shader")] public static class ShaderCalls
    {
        static NShader N(Shader s) => Table.Get<NShader>(s); public static readonly Props Global = new(); public static readonly SortedSet<string> Keywords = new(StringComparer.Ordinal);
        public static bool get_isSupported(Shader s) => true;
        public static int get_renderQueue(Shader s) => N(s).Queue;
        public static int TagToID(string name) => Ids.Of(name);
        public static string IDToTag(int i) => Ids.Name(i);
        public static int PropertyToID(string name) => Ids.Of(name);
        public static int get_passCount(Shader s) => N(s).File.subs.FirstOrDefault()?.passes.Count ?? 0;
        public static void EnableKeyword(string k) => Keywords.Add(k);
        public static void DisableKeyword(string k) => Keywords.Remove(k);
        public static bool IsKeywordEnabled(string k) => Keywords.Contains(k);
        public static void SetGlobalIntImpl(int name, int v) => Global.Set(name, Vector4.one * v);
        public static void SetGlobalFloatImpl(int name, float v) => Global.Set(name, Vector4.one * v);
        public static void SetGlobalTextureImpl(int name, Texture v) => Global.Set(name, (Object)v);
        public static void SetGlobalVectorImpl_Injected(int name, ref Vector4 v) => Global.Set(name, v);
        public static void SetGlobalMatrixImpl_Injected(int name, ref Matrix4x4 v) => Global.Set(name, v);
        public static void SetGlobalVectorArrayImpl(int name, Vector4[] v, int n) => Global.SetArray(name, v, n);
        public static void SetGlobalFloatArrayImpl(int name, float[] v, int n) => Global.SetArray(name, v, n);
        public static void SetGlobalMatrixArrayImpl(int name, Matrix4x4[] v, int n) => Global.SetArray(name, v, n);
        public static float GetGlobalFloatImpl(int name) => Global.Vec(name).x;
        public static Texture GetGlobalTextureImpl(int name) => Global.Get(name)?.tex as Texture;
        public static void GetGlobalVectorImpl_Injected(int name, ref Vector4 r) => r = Global.Vec(name);
        public static void GetGlobalMatrixImpl_Injected(int name, ref Matrix4x4 r) => r = Global.Mat(name);
        static ShaderFile.Prop P(Shader s, int i) => N(s).File.props[i];
        public static int GetPropertyCount(Shader s) => N(s).File.props.Count;
        public static int FindPropertyIndex(Shader s, string n) => N(s).File.props.FindIndex(p => p.name == n);
        public static string GetPropertyName(Shader s, int i) => P(s, i).name;
        public static int GetPropertyNameId(Shader s, int i) => Ids.Of(P(s, i).name);
        public static ShaderPropertyType GetPropertyType(Shader s, int i) => (ShaderPropertyType)P(s, i).type;
        public static string GetPropertyTextureDefaultName(Shader s, int i) => P(s, i).tex;
        public static void GetPropertyDefaultValue_Injected(Shader s, int i, ref Vector4 r) { var d = P(s, i).def; r = new(d[0], d[1], d[2], d[3]); }
    }
    [For("UnityEngine.Material")] public static class MaterialCalls
    {
        static NMat N(Material m) => Table.Get<NMat>(m); static readonly int color = Ids.Of("_Color"), mainTex = Ids.Of("_MainTex");
        public static void CreateWithShader(Material self, Shader shader) => Table.Add(self, new NMat { cls = 21, shader = shader, name = Table.Alive(shader) ? Table.Get(shader).name : "" });
        public static void CreateWithMaterial(Material self, Material source) { var c = (NMat)N(source).Copy(); c.name = N(source).name; Table.Add(self, c); }
        public static void CreateWithString(Material self) => Table.Add(self, new NMat { cls = 21 });
        public static Material GetDefaultMaterial() => NMat.Builtin("Default-Material", "Standard");
        public static Material GetDefaultParticleMaterial() => NMat.Builtin("Default-ParticleSystem", "Legacy Shaders/Particles/Alpha Blended");
        public static Material GetDefaultLineMaterial() => NMat.Builtin("Default-Line", "Legacy Shaders/Particles/Alpha Blended");
        public static Shader get_shader(Material m) => (Shader)N(m).shader;
        public static void set_shader(Material m, Shader v) => N(m).shader = v;
        public static int GetFirstPropertyNameIdByAttribute(Material m, ShaderPropertyFlags f) { var s = N(m).Sh; if (s != null) foreach (var p in s.File.props) if ((p.flags & (uint)f) != 0) return Ids.Of(p.name); return -1; }
        static bool Has(Material m, int id) { var n = N(m); return n.Sh is { } s ? s.File != null && s.defaults.Get(id) != null : n.p.Get(id) != null; }
        public static bool HasProperty(Material m, int id) => Has(m, id);
        public static bool HasFloatImpl(Material m, int id) => Has(m, id);
        public static bool HasIntImpl(Material m, int id) => Has(m, id);
        public static bool HasTextureImpl(Material m, int id) => Has(m, id) && N(m).Get(id) is { isTex: true };
        public static bool HasVectorImpl(Material m, int id) => Has(m, id);
        public static int get_renderQueue(Material m) => N(m).Queue;
        public static int get_rawRenderQueue(Material m) => N(m).queue;
        public static void set_renderQueue(Material m, int v) => N(m).queue = v;
        public static void EnableKeyword(Material m, string k) => N(m).Keyword(k, true);
        public static void DisableKeyword(Material m, string k) => N(m).Keyword(k, false);
        public static bool IsKeywordEnabled(Material m, string k) => N(m).kw.Contains(k);
        public static string[] GetShaderKeywords(Material m) => N(m).kw.ToArray();
        public static void SetShaderKeywords(Material m, string[] k) { var n = N(m); n.kw = new(k ?? Array.Empty<string>(), StringComparer.Ordinal); n.Key = null; }
        public static int get_passCount(Material m) => N(m).Sh?.File.subs.FirstOrDefault()?.passes.Count ?? 0;
        public static void SetShaderPassEnabled(Material m, string p, bool on) { if (on) N(m).off.Remove(p); else N(m).off.Add(p); }
        public static bool GetShaderPassEnabled(Material m, string p) => !N(m).off.Contains(p);
        public static void SetOverrideTag(Material m, string t, string v) => N(m).tags[t] = v;
        public static string GetTagImpl(Material m, string t, bool c, string d) { var n = N(m); return n.tags.TryGetValue(t, out var v) || n.Sh is { } s && s.File.subs.Count > 0 && s.File.subs[0].tags.TryGetValue(t, out v) ? v : d; }
        public static void CopyPropertiesFromMaterial(Material m, Material o) { var a = N(m); var b = N(o); a.p = b.p.Clone(); a.kw = new(b.kw, StringComparer.Ordinal); a.queue = b.queue; a.Key = null; }
        public static bool SetPass(Material m, int pass) { Draw.NowMaterial = N(m); Draw.NowPass = pass; return true; }
        public static void SetIntImpl(Material m, int id, int v) => N(m).p.Set(id, Vector4.one * v);
        public static void SetFloatImpl(Material m, int id, float v) => N(m).p.Set(id, Vector4.one * v);
        public static void SetTextureImpl(Material m, int id, Texture v) => N(m).p.Set(id, (Object)v);
        public static void SetColorImpl_Injected(Material m, int id, ref Color v) => N(m).p.Set(id, Props.V(v));
        public static void SetMatrixImpl_Injected(Material m, int id, ref Matrix4x4 v) => N(m).p.Set(id, v);
        public static void SetFloatArrayImpl(Material m, int id, float[] v, int n) => N(m).p.SetArray(id, v, n);
        public static void SetVectorArrayImpl(Material m, int id, Vector4[] v, int n) => N(m).p.SetArray(id, v, n);
        public static int GetIntImpl(Material m, int id) => (int)(N(m).Get(id)?.v.x ?? 0);
        public static float GetFloatImpl(Material m, int id) => N(m).Get(id)?.v.x ?? 0;
        public static Texture GetTextureImpl(Material m, int id) => N(m).Get(id)?.tex as Texture;
        public static void GetColorImpl_Injected(Material m, int id, ref Color r) => r = Props.C(N(m).Get(id)?.v ?? default);
        public static void GetMatrixImpl_Injected(Material m, int id, ref Matrix4x4 r) => r = N(m).p.Mat(id);
        static int St(int id) => Ids.Of(Ids.Name(id) + "_ST");
        public static void GetTextureScaleAndOffsetImpl_Injected(Material m, int id, ref Vector4 r) => r = N(m).Get(St(id))?.v ?? new Vector4(1, 1, 0, 0);
        public static void SetTextureOffsetImpl_Injected(Material m, int id, ref Vector2 v) { Vector4 c = default; GetTextureScaleAndOffsetImpl_Injected(m, id, ref c); N(m).p.Set(St(id), new Vector4(c.x, c.y, v.x, v.y)); }
        public static void SetTextureScaleImpl_Injected(Material m, int id, ref Vector2 v) { Vector4 c = default; GetTextureScaleAndOffsetImpl_Injected(m, id, ref c); N(m).p.Set(St(id), new Vector4(v.x, v.y, c.z, c.w)); }
        public static int ComputeCRC(Material m) => N(m).id;
    }
    [For("UnityEngine.MaterialPropertyBlock")] public static class BlockCalls
    {
        static Props N(MaterialPropertyBlock b) => Boxes.Get<Props>(b.m_Ptr);
        public static IntPtr CreateImpl() => Boxes.Add(new Props());
        public static void DestroyImpl(IntPtr p) => Boxes.Free(p);
        public static bool get_isEmpty(MaterialPropertyBlock b) => N(b).d.Count == 0;
        public static void Clear(MaterialPropertyBlock b, bool keep) => N(b).d.Clear();
        public static bool HasPropertyImpl(MaterialPropertyBlock b, int id) => N(b).Get(id) != null;
        public static int GetIntImpl(MaterialPropertyBlock b, int id) => (int)N(b).Vec(id).x;
        public static float GetFloatImpl(MaterialPropertyBlock b, int id) => N(b).Vec(id).x;
        public static Texture GetTextureImpl(MaterialPropertyBlock b, int id) => N(b).Get(id)?.tex as Texture;
        public static void SetIntImpl(MaterialPropertyBlock b, int id, int v) => N(b).Set(id, Vector4.one * v);
        public static void SetFloatImpl(MaterialPropertyBlock b, int id, float v) => N(b).Set(id, Vector4.one * v);
        public static void SetTextureImpl(MaterialPropertyBlock b, int id, Texture v) => N(b).Set(id, (Object)v);
        public static void SetVectorImpl_Injected(MaterialPropertyBlock b, int id, ref Vector4 v) => N(b).Set(id, v);
        public static void SetColorImpl_Injected(MaterialPropertyBlock b, int id, ref Color v) => N(b).Set(id, Props.V(v));
        public static void SetMatrixImpl_Injected(MaterialPropertyBlock b, int id, ref Matrix4x4 v) => N(b).Set(id, v);
        public static void GetVectorImpl_Injected(MaterialPropertyBlock b, int id, ref Vector4 r) => r = N(b).Vec(id);
        public static void GetColorImpl_Injected(MaterialPropertyBlock b, int id, ref Color r) => r = Props.C(N(b).Vec(id));
        public static void GetMatrixImpl_Injected(MaterialPropertyBlock b, int id, ref Matrix4x4 r) => r = N(b).Mat(id);
    }
}
