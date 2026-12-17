using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    /// <summary>Unity's rules for which script fields are saved and how, worked out from the field types because the build has no type trees.</summary>
    public static class Serial
    {
        delegate object ReadFn(ref Rd r); delegate object CopyFn(object v, Cloner c);
        sealed class Kind { public ReadFn read; public CopyFn copy; public bool flat; }
        sealed class Plan { public (FieldInfo f, Kind k)[] fields; public bool callback; }
        static readonly Dictionary<Type, Plan> plans = new(); static readonly Dictionary<Type, Kind> kinds = new();
        const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static bool Has(FieldInfo f, string a) { foreach (var x in f.CustomAttributes) if (x.AttributeType.FullName == a) return true; return false; }

        public static IEnumerable<FieldInfo> Fields(Type t) => For(t).fields.Select(f => f.f);
        static Plan For(Type t)
        {
            if (plans.TryGetValue(t, out var p)) return p;
            plans[t] = p = new Plan { callback = typeof(ISerializationCallbackReceiver).IsAssignableFrom(t) };
            var chain = new List<Type>(); for (var b = t; b != null && b != typeof(MonoBehaviour) && b != typeof(ScriptableObject) && b != typeof(object) && b != typeof(ValueType); b = b.BaseType) chain.Insert(0, b);
            var l = new List<(FieldInfo, Kind)>();
            foreach (var b in chain) foreach (var f in b.GetFields(Inst | BindingFlags.DeclaredOnly).OrderBy(f => f.MetadataToken))
            {
                if (f.IsInitOnly || f.IsLiteral || f.IsNotSerialized) continue;
                if (Has(f, "UnityEngine.SerializeReference")) throw new NotSupportedException($"SerializeReference on {t}.{f.Name}");
                if (!f.IsPublic && !Has(f, "UnityEngine.SerializeField") || Has(f, "System.Runtime.CompilerServices.FixedBufferAttribute")) continue;
                var k = Of(f.FieldType, true); if (k != null) l.Add((f, k));
            }
            p.fields = l.ToArray(); return p;
        }
        static Kind Flat(ReadFn r) => new() { read = r, copy = (v, _) => v, flat = true };

        static Kind Of(Type t, bool allowList)
        {
            if (allowList && t.IsArray && t.GetArrayRank() == 1) { var e = Of(t.GetElementType(), false); return e == null ? null : List(t, t.GetElementType(), e, true); }
            if (allowList && t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { var et = t.GetGenericArguments()[0]; var e = Of(et, false); return e == null ? null : List(t, et, e, false); }
            if (kinds.TryGetValue(t, out var k)) return k;
            return kinds[t] = Single(t);
        }
        static Kind Single(Type t)
        {
            if (t.IsEnum) { var u = Enum.GetUnderlyingType(t); if (u == typeof(long) || u == typeof(ulong)) return null; var b = Single(u); return Flat((ref Rd r) => Enum.ToObject(t, b.read(ref r))); }
            if (t == typeof(int)) return Flat((ref Rd r) => r.I32());
            if (t == typeof(uint)) return Flat((ref Rd r) => (uint)r.I32());
            if (t == typeof(float)) return Flat((ref Rd r) => r.F());
            if (t == typeof(bool)) return Flat((ref Rd r) => r.Bool());
            if (t == typeof(string)) return Flat((ref Rd r) => r.Str());
            if (t == typeof(long)) return Flat((ref Rd r) => r.I64());
            if (t == typeof(ulong)) return Flat((ref Rd r) => (ulong)r.I64());
            if (t == typeof(double)) return Flat((ref Rd r) => r.D());
            if (t == typeof(byte)) return Flat((ref Rd r) => r.U8());
            if (t == typeof(sbyte)) return Flat((ref Rd r) => (sbyte)r.U8());
            if (t == typeof(short)) return Flat((ref Rd r) => r.I16());
            if (t == typeof(ushort)) return Flat((ref Rd r) => (ushort)r.I16());
            if (t == typeof(char)) return Flat((ref Rd r) => (char)r.I16());
            if (typeof(Object).IsAssignableFrom(t)) return new Kind { read = (ref Rd r) => { var o = r.Obj(); return t.IsInstanceOfType(o) ? o : null; }, copy = (v, c) => c.Map((Object)v) };
            if (t == typeof(Vector2)) return Flat((ref Rd r) => r.V2());
            if (t == typeof(Vector3)) return Flat((ref Rd r) => r.V3());
            if (t == typeof(Vector4)) return Flat((ref Rd r) => r.V4());
            if (t == typeof(Quaternion)) return Flat((ref Rd r) => r.Q());
            if (t == typeof(Color)) return Flat((ref Rd r) => r.C());
            if (t == typeof(Color32)) return Flat((ref Rd r) => { int v = r.I32(); return new Color32((byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)); });
            if (t == typeof(LayerMask)) return Flat((ref Rd r) => (LayerMask)r.I32());
            if (t == typeof(Rect)) return Flat((ref Rd r) => new Rect(r.F(), r.F(), r.F(), r.F()));
            if (t == typeof(Bounds)) return Flat((ref Rd r) => { var c = r.V3(); return new Bounds(c, r.V3() * 2); });
            if (t == typeof(Vector2Int)) return Flat((ref Rd r) => new Vector2Int(r.I32(), r.I32()));
            if (t == typeof(Vector3Int)) return Flat((ref Rd r) => new Vector3Int(r.I32(), r.I32(), r.I32()));
            if (t == typeof(RectInt)) return Flat((ref Rd r) => new RectInt(r.I32(), r.I32(), r.I32(), r.I32()));
            if (t == typeof(Matrix4x4)) return Flat((ref Rd r) => { var m = new Matrix4x4(); for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) m[i, j] = r.F(); return m; });
            if (t == typeof(PropertyName)) return Flat((ref Rd r) => new PropertyName(r.Str()));
            if (t == typeof(AnimationCurve)) return new Kind { read = (ref Rd r) => ReadCurve(ref r), copy = (v, _) => v is AnimationCurve a ? new AnimationCurve(a.keys) { preWrapMode = a.preWrapMode, postWrapMode = a.postWrapMode } : new AnimationCurve() };
            if (t == typeof(Gradient)) return new Kind { read = (ref Rd r) => ReadGradient(ref r), copy = (v, _) => { var g = new Gradient(); if (v is Gradient s) { g.SetKeys(s.colorKeys, s.alphaKeys); g.mode = s.mode; } return g; } };
            if (t == typeof(RectOffset)) return new Kind { read = (ref Rd r) => { int a = r.I32(), b = r.I32(), c = r.I32(), d = r.I32(); return new RectOffset(a, b, c, d); }, copy = (v, _) => v is RectOffset o ? new RectOffset(o.left, o.right, o.top, o.bottom) : new RectOffset() };
            if (t == typeof(GUIStyle)) return new Kind { read = ReadStyle, copy = (v, _) => v };
            if (t.IsPrimitive || t.IsPointer || t.IsInterface || t.IsAbstract || t.IsArray || t == typeof(object) || typeof(Delegate).IsAssignableFrom(t) || t.ContainsGenericParameters) return null;
            if (!t.IsSerializable) return null;
            string an = t.Assembly.GetName().Name; if (an is "mscorlib" or "netstandard" || an.StartsWith("System")) return null;
            return new Kind { read = (ref Rd r) => { var o = New(t); Read(ref r, o); After(o); return o; }, copy = (v, c) => { var o = New(t); if (v != null) CopyTo(v, o, c); return o; } };
        }
        public static object New(Type t) => t.IsValueType || t.GetConstructor(Inst, Type.EmptyTypes) != null ? Activator.CreateInstance(t, true) : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t);
        static Kind List(Type t, Type et, Kind e, bool arr) => new()
        {
            read = (ref Rd r) =>
            {
                int n = r.Count(); Array a;
                if (et == typeof(byte)) { r.o -= 4; a = r.Bytes(); } else { a = Array.CreateInstance(et, n); for (int i = 0; i < n; i++) { a.SetValue(e.read(ref r), i); } r.Align(); }
                return arr ? a : Activator.CreateInstance(t, a);
            },
            copy = (v, c) =>
            {
                var s = v as IList; int n = s?.Count ?? 0; var a = Array.CreateInstance(et, n);
                if (e.flat) s?.CopyTo(a, 0); else for (int i = 0; i < n; i++) a.SetValue(e.copy(s[i], c), i);
                return arr ? a : Activator.CreateInstance(t, a);
            }
        };
        public static CurveCalls.Curve Curve(ref Rd r) => Boxes.Get<CurveCalls.Curve>(ReadCurve(ref r).m_Ptr);
        public static GradientCalls.G Grad(ref Rd r) => Boxes.Get<GradientCalls.G>(ReadGradient(ref r).m_Ptr);
        public static AnimationCurve ReadCurve(ref Rd r)
        {
            var k = new Keyframe[r.Count(28)];
            for (int i = 0; i < k.Length; i++) { k[i] = new Keyframe(r.F(), r.F(), r.F(), r.F()); k[i].weightedMode = (WeightedMode)r.I32(); k[i].inWeight = r.F(); k[i].outWeight = r.F(); }
            int pre = r.I32(), post = r.I32(); r.I32();
            return new AnimationCurve(k) { preWrapMode = Wrap(pre), postWrapMode = Wrap(post) };
        }
        /// <summary>Files use 0 pingpong, 1 repeat, 2 clamp; the C# enum uses 4, 2, 8.</summary>
        static WrapMode Wrap(int v) => v == 0 ? WrapMode.PingPong : v == 1 ? WrapMode.Loop : WrapMode.ClampForever;
        public static Gradient ReadGradient(ref Rd r)
        {
            var c = new Color[8]; for (int i = 0; i < 8; i++) c[i] = r.C();
            var ct = new float[8]; var at = new float[8]; for (int i = 0; i < 8; i++) ct[i] = (ushort)r.I16() / 65535f; for (int i = 0; i < 8; i++) at[i] = (ushort)r.I16() / 65535f;
            int mode = r.I32(), nc = r.U8(), na = r.U8(); r.Align(); var g = new Gradient();
            g.SetKeys(Enumerable.Range(0, nc).Select(i => new GradientColorKey(c[i], ct[i])).ToArray(), Enumerable.Range(0, na).Select(i => new GradientAlphaKey(c[i].a, at[i])).ToArray());
            g.mode = (GradientMode)mode; return g;
        }
        static object ReadStyle(ref Rd r)
        {
            r.Str(); for (int i = 0; i < 8; i++) { r.Ref(); r.C(); }
            r.o += 64; r.Ref(); r.o += 16; r.Align(); r.Bool(); r.Bool(); r.Align(); r.o += 24; r.Bool(); r.Bool(); r.Align(); return null;
        }
        public static void Read(ref Rd r, object o)
        {
            foreach (var (f, k) in For(o.GetType()).fields)
            {
                object v; int at = r.o;
                try { v = k.read(ref r); } catch (Exception e) when (e is EndOfStreamException or InvalidDataException) { throw new InvalidDataException($"{o.GetType().FullName}.{f.Name} at {at}: {e.Message}"); }
                r.Align(); f.SetValue(o, v);
            }
        }
        public static void After(object o) { if (For(o.GetType()).callback) try { ((ISerializationCallbackReceiver)o).OnAfterDeserialize(); } catch (Exception e) { Log.Error("OnAfterDeserialize " + o.GetType(), e); } }
        public static void CopyTo(object a, object b, Cloner c)
        {
            var p = For(a.GetType());
            if (p.callback) try { ((ISerializationCallbackReceiver)a).OnBeforeSerialize(); } catch (Exception e) { Log.Error("OnBeforeSerialize", e); }
            foreach (var (f, k) in p.fields) f.SetValue(b, k.copy(f.GetValue(a), c));
            After(b);
        }
    }
}
