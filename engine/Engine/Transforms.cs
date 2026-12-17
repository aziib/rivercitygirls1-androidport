using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    public sealed class NTransform : NComponent
    {
        public Vector3 pos, scale = new(1, 1, 1); public Quaternion rot = new(0, 0, 0, 1); public NTransform parent; public List<NTransform> kids = new(); public bool watched, queued, isRect, changed = true;
        public Vector2 aMin = new(.5f, .5f), aMax = new(.5f, .5f), aPos, size = new(100, 100), pivot = new(.5f, .5f); public Object driver; public DrivenTransformProperties driven;
        Matrix4x4 l2w, w2l; bool ok, invOk;
        public override Native Copy() { var n = (NTransform)base.Copy(); n.kids = new(); n.watched = n.queued = false; n.parent = null; n.ok = n.invOk = false; return n; }
        public NTransform Root { get { var t = this; while (t.parent != null) t = t.parent; return t; } }
        public void Dirty() { changed = true; if (watched && !queued) { queued = true; Phys.Moved.Add(this); } if (!ok) { foreach (var k in kids) if (k.ok) k.Dirty(); return; } ok = invOk = false; foreach (var k in kids) k.Dirty(); }
        static Rect None => new(0, 0, 0, 0);
        Rect ParentRect => parent is { isRect: true } ? parent.Rect : None;
        public Rect Rect { get { var p = ParentRect; var s = new Vector2(p.width * (aMax.x - aMin.x) + size.x, p.height * (aMax.y - aMin.y) + size.y); return new Rect(-pivot.x * s.x, -pivot.y * s.y, s.x, s.y); } }
        Vector2 AnchorPoint { get { var p = ParentRect; return new(p.xMin + p.width * (aMin.x + (aMax.x - aMin.x) * pivot.x), p.yMin + p.height * (aMin.y + (aMax.y - aMin.y) * pivot.y)); } }
        public Vector3 Pos { get { if (!isRect) return pos; var a = AnchorPoint; return new(a.x + aPos.x, a.y + aPos.y, pos.z); } set { pos = value; if (isRect) { var a = AnchorPoint; aPos = new(value.x - a.x, value.y - a.y); } Dirty(); } }
        public Matrix4x4 World { get { if (!ok) { var l = Geo.TRS(Pos, rot, scale); l2w = parent == null ? l : Geo.Mul(parent.World, l); ok = true; invOk = false; } return l2w; } }
        public Matrix4x4 Inverse { get { var w = World; if (!invOk) { w2l = Geo.Inverse(w); invOk = true; } return w2l; } }
        public Quaternion Rotation { get { var q = rot; for (var p = parent; p != null; p = p.parent) { var s = p.scale; if (s.x < 0 || s.y < 0 || s.z < 0) q = Geo.Mirror(q, s); q = p.rot * q; } return q; } }
        public void SetPosition(Vector3 w) => Pos = parent == null ? w : Geo.Point(parent.Inverse, w);
        public void SetRotation(Quaternion w)
        {
            if (parent != null) { var chain = new List<NTransform>(); for (var p = parent; p != null; p = p.parent) chain.Add(p); for (int i = chain.Count - 1; i >= 0; i--) { w = Geo.Conj(chain[i].rot) * w; var s = chain[i].scale; if (s.x < 0 || s.y < 0 || s.z < 0) w = Geo.Mirror(w, s); } }
            rot = Geo.Norm(w); Dirty();
        }
        public Vector3 Lossy { get { var m = World; var i = Geo.Mul(Geo.TRS(default, Geo.Conj(Rotation), new(1, 1, 1)), m); return new(i.m00, i.m11, i.m22); } }
        public void SetWorld(Matrix4x4 m)
        {
            var l = parent == null ? m : Geo.Mul(parent.Inverse, m); var x = new Vector3(l.m00, l.m10, l.m20); var y = new Vector3(l.m01, l.m11, l.m21); var z = new Vector3(l.m02, l.m12, l.m22);
            var s = new Vector3(x.magnitude, y.magnitude, z.magnitude); if (Vector3.Dot(Vector3.Cross(x, y), z) < 0) { s.x = -s.x; }
            scale = s; if (s.x != 0 && s.y != 0 && s.z != 0) rot = Geo.FromAxes(x / s.x, y / s.y, z / s.z); Pos = new(l.m03, l.m13, l.m23);
        }
        public void SetParent(NTransform p, bool stay)
        {
            if (p == parent) return; for (var q = p; q != null; q = q.parent) if (q == this) return;
            var old = parent; var w = World; var wr = Rotation; if (parent != null) parent.kids.Remove(this); else if (go.scene != 0) Scenes.RemoveRoot(go);
            parent = p; if (p != null) { p.kids.Add(this); if (go.scene != p.go.scene) Scenes.Set(go, p.go.scene); } else Scenes.AddRoot(go);
            if (stay) SetWorld(w); Dirty(); if (go.scene != 0 || p != null) Life.Refresh(go); Life.ChildrenChanged(old); Life.ChildrenChanged(p);
        }
    }

    public static class Geo
    {
        public static Matrix4x4 TRS(Vector3 p, Quaternion q, Vector3 s)
        {
            float x = q.x * 2, y = q.y * 2, z = q.z * 2, xx = q.x * x, yy = q.y * y, zz = q.z * z, xy = q.x * y, xz = q.x * z, yz = q.y * z, wx = q.w * x, wy = q.w * y, wz = q.w * z;
            return new Matrix4x4 { m00 = (1 - yy - zz) * s.x, m10 = (xy + wz) * s.x, m20 = (xz - wy) * s.x, m01 = (xy - wz) * s.y, m11 = (1 - xx - zz) * s.y, m21 = (yz + wx) * s.y, m02 = (xz + wy) * s.z, m12 = (yz - wx) * s.z, m22 = (1 - xx - yy) * s.z, m03 = p.x, m13 = p.y, m23 = p.z, m33 = 1 };
        }
        public static Matrix4x4 Mul(in Matrix4x4 a, in Matrix4x4 b) => a * b;
        public static Vector3 Point(in Matrix4x4 m, Vector3 v) => new(m.m00 * v.x + m.m01 * v.y + m.m02 * v.z + m.m03, m.m10 * v.x + m.m11 * v.y + m.m12 * v.z + m.m13, m.m20 * v.x + m.m21 * v.y + m.m22 * v.z + m.m23);
        public static Vector3 Dir(in Matrix4x4 m, Vector3 v) => new(m.m00 * v.x + m.m01 * v.y + m.m02 * v.z, m.m10 * v.x + m.m11 * v.y + m.m12 * v.z, m.m20 * v.x + m.m21 * v.y + m.m22 * v.z);
        public static Quaternion Conj(Quaternion q) => new(-q.x, -q.y, -q.z, q.w);
        public static Quaternion Mirror(Quaternion q, Vector3 s) { float a = s.x < 0 ? -1 : 1, b = s.y < 0 ? -1 : 1, c = s.z < 0 ? -1 : 1; return new(q.x * b * c, q.y * a * c, q.z * a * b, q.w); }
        public static Quaternion Norm(Quaternion q) { float l = MathF.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w); return l < 1e-12f ? new(0, 0, 0, 1) : new(q.x / l, q.y / l, q.z / l, q.w / l); }
        public static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z)
        {
            float t = x.x + y.y + z.z; if (t > 0) { float s = MathF.Sqrt(t + 1) * 2; return Norm(new((y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, s / 4)); }
            if (x.x > y.y && x.x > z.z) { float s = MathF.Sqrt(1 + x.x - y.y - z.z) * 2; return Norm(new(s / 4, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s)); }
            if (y.y > z.z) { float s = MathF.Sqrt(1 + y.y - x.x - z.z) * 2; return Norm(new((y.x + x.y) / s, s / 4, (z.y + y.z) / s, (z.x - x.z) / s)); }
            { float s = MathF.Sqrt(1 + z.z - x.x - y.y) * 2; return Norm(new((z.x + x.z) / s, (z.y + y.z) / s, s / 4, (x.y - y.x) / s)); }
        }
        public static Quaternion Axis(Vector3 a, float rad) { float l = a.magnitude; if (l < 1e-9f) return new(0, 0, 0, 1); float s = MathF.Sin(rad / 2) / l; return new(a.x * s, a.y * s, a.z * s, MathF.Cos(rad / 2)); }
        /// <summary>Unity turns around z, then x, then y.</summary>
        public static Quaternion Euler(Vector3 e) => Axis(new(0, 1, 0), e.y) * Axis(new(1, 0, 0), e.x) * Axis(new(0, 0, 1), e.z);
        public static Vector3 ToEuler(Quaternion q)
        {
            q = Norm(q); float sx = 2 * (q.w * q.x - q.y * q.z);
            if (sx > 0.999999f) return new(MathF.PI / 2, 2 * MathF.Atan2(q.y, q.w), 0); if (sx < -0.999999f) return new(-MathF.PI / 2, 2 * MathF.Atan2(q.y, q.w), 0);
            return new(MathF.Asin(sx), MathF.Atan2(2 * (q.w * q.y + q.x * q.z), 1 - 2 * (q.x * q.x + q.y * q.y)), MathF.Atan2(2 * (q.w * q.z + q.x * q.y), 1 - 2 * (q.x * q.x + q.z * q.z)));
        }
        public static Quaternion Look(Vector3 f, Vector3 u)
        {
            float l = f.magnitude; if (l < 1e-6f) return new(0, 0, 0, 1); f /= l; var x = Vector3.Cross(u, f); if (x.magnitude < 1e-6f) return FromTo(new(0, 0, 1), f); x /= x.magnitude; return FromAxes(x, Vector3.Cross(f, x), f);
        }
        public static Quaternion FromTo(Vector3 a, Vector3 b)
        {
            a = a.normalized; b = b.normalized; float d = Vector3.Dot(a, b); if (d < -0.999999f) { var x = Vector3.Cross(new(1, 0, 0), a); if (x.magnitude < 1e-5f) x = Vector3.Cross(new(0, 1, 0), a); return Axis(x, MathF.PI); }
            var c = Vector3.Cross(a, b); return Norm(new(c.x, c.y, c.z, 1 + d));
        }
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t)
        {
            float d = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w; if (d < 0) { d = -d; b = new(-b.x, -b.y, -b.z, -b.w); }
            if (d > 0.9995f) return Lerp(a, b, t); float o = MathF.Acos(d), s = MathF.Sin(o), p = MathF.Sin((1 - t) * o) / s, q = MathF.Sin(t * o) / s; return new(a.x * p + b.x * q, a.y * p + b.y * q, a.z * p + b.z * q, a.w * p + b.w * q);
        }
        public static Quaternion Lerp(Quaternion a, Quaternion b, float t) { float s = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w < 0 ? -t : t, p = 1 - t; return Norm(new(a.x * p + b.x * s, a.y * p + b.y * s, a.z * p + b.z * s, a.w * p + b.w * s)); }
        public static float Det(in Matrix4x4 m) { Inv(m, out float d); return d; }
        public static Matrix4x4 Inverse(in Matrix4x4 m) => Inv(m, out _);
        static Matrix4x4 Inv(in Matrix4x4 a, out float det)
        {
            float b0 = a.m00 * a.m11 - a.m01 * a.m10, b1 = a.m00 * a.m12 - a.m02 * a.m10, b2 = a.m00 * a.m13 - a.m03 * a.m10, b3 = a.m01 * a.m12 - a.m02 * a.m11, b4 = a.m01 * a.m13 - a.m03 * a.m11, b5 = a.m02 * a.m13 - a.m03 * a.m12;
            float b6 = a.m20 * a.m31 - a.m21 * a.m30, b7 = a.m20 * a.m32 - a.m22 * a.m30, b8 = a.m20 * a.m33 - a.m23 * a.m30, b9 = a.m21 * a.m32 - a.m22 * a.m31, ba = a.m21 * a.m33 - a.m23 * a.m31, bb = a.m22 * a.m33 - a.m23 * a.m32;
            det = b0 * bb - b1 * ba + b2 * b9 + b3 * b8 - b4 * b7 + b5 * b6; if (det == 0) return default; float d = 1 / det;
            return new Matrix4x4
            {
                m00 = (a.m11 * bb - a.m12 * ba + a.m13 * b9) * d, m01 = (a.m02 * ba - a.m01 * bb - a.m03 * b9) * d, m02 = (a.m31 * b5 - a.m32 * b4 + a.m33 * b3) * d, m03 = (a.m22 * b4 - a.m21 * b5 - a.m23 * b3) * d,
                m10 = (a.m12 * b8 - a.m10 * bb - a.m13 * b7) * d, m11 = (a.m00 * bb - a.m02 * b8 + a.m03 * b7) * d, m12 = (a.m32 * b2 - a.m30 * b5 - a.m33 * b1) * d, m13 = (a.m20 * b5 - a.m22 * b2 + a.m23 * b1) * d,
                m20 = (a.m10 * ba - a.m11 * b8 + a.m13 * b6) * d, m21 = (a.m01 * b8 - a.m00 * ba - a.m03 * b6) * d, m22 = (a.m30 * b4 - a.m31 * b2 + a.m33 * b0) * d, m23 = (a.m21 * b2 - a.m20 * b4 - a.m23 * b0) * d,
                m30 = (a.m11 * b7 - a.m10 * b9 - a.m12 * b6) * d, m31 = (a.m00 * b9 - a.m01 * b7 + a.m02 * b6) * d, m32 = (a.m31 * b1 - a.m30 * b3 - a.m32 * b0) * d, m33 = (a.m20 * b3 - a.m21 * b1 + a.m22 * b0) * d
            };
        }
    }

    [For("UnityEngine.Transform")] public static class TransformCalls
    {
        static NTransform N(Transform t) => Table.Get<NTransform>(t); static Transform T(NTransform n) => (Transform)n?.obj;
        public static Transform GetParent(Transform t) => T(N(t).parent);
        public static void SetParent(Transform t, Transform parent, bool worldPositionStays) => N(t).SetParent(Table.Alive(parent) ? N(parent) : null, worldPositionStays);
        public static void GetPositionAndRotation(Transform t, ref Vector3 p, ref Quaternion r) { var n = N(t); p = P(n); r = n.Rotation; }
        public static void GetLocalPositionAndRotation(Transform t, ref Vector3 p, ref Quaternion r) { var n = N(t); p = n.Pos; r = n.rot; }
        static Vector3 P(NTransform n) { var m = n.World; return new(m.m03, m.m13, m.m23); }
        public static Transform GetRoot(Transform t) => T(N(t).Root);
        public static int get_childCount(Transform t) => N(t).kids.Count;
        public static int GetChildCount(Transform t) => N(t).kids.Count;
        public static Transform GetChild(Transform t, int index) { var k = N(t).kids; if ((uint)index >= k.Count) throw new UnityException("Transform child out of bounds"); return T(k[index]); }
        public static void DetachChildren(Transform t) { foreach (var k in N(t).kids.ToArray()) k.SetParent(null, true); }
        static void Move(NTransform n, int i)
        {
            if (n.parent != null) { var l = n.parent.kids; l.Remove(n); l.Insert(Math.Clamp(i, 0, l.Count), n); } else if (Scenes.At(n.go.scene) is { } s) { s.roots.Remove(n.go); s.roots.Insert(Math.Clamp(i, 0, s.roots.Count), n.go); }
        }
        public static void SetAsFirstSibling(Transform t) => Move(N(t), 0);
        public static void SetAsLastSibling(Transform t) => Move(N(t), int.MaxValue);
        public static void SetSiblingIndex(Transform t, int index) => Move(N(t), index);
        public static int GetSiblingIndex(Transform t) { var n = N(t); return n.parent != null ? n.parent.kids.IndexOf(n) : Math.Max(0, Scenes.At(n.go.scene)?.roots.IndexOf(n.go) ?? 0); }
        public static Transform FindRelativeTransformWithPath(Transform t, string path, bool isActiveOnly) => T(Path(N(t), path));
        internal static NTransform Path(NTransform n, string path) { if (path.Length == 0) return n; foreach (var s in path.Split('/')) { n = s == ".." ? n.parent : n.kids.Find(k => k.go.name == s); if (n == null) return null; } return n; }
        public static bool IsChildOf(Transform t, Transform parent) { var p = N(parent); for (var n = N(t); n != null; n = n.parent) if (n == p) return true; return false; }
        public static bool get_hasChanged(Transform t) => N(t).changed;
        public static void set_hasChanged(Transform t, bool v) => N(t).changed = v;
        public static void get_position_Injected(Transform t, ref Vector3 r) => r = P(N(t));
        public static void set_position_Injected(Transform t, ref Vector3 v) => N(t).SetPosition(v);
        public static void get_localPosition_Injected(Transform t, ref Vector3 r) => r = N(t).Pos;
        public static void set_localPosition_Injected(Transform t, ref Vector3 v) => N(t).Pos = v;
        public static void get_rotation_Injected(Transform t, ref Quaternion r) => r = N(t).Rotation;
        public static void set_rotation_Injected(Transform t, ref Quaternion v) => N(t).SetRotation(v);
        public static void get_localRotation_Injected(Transform t, ref Quaternion r) => r = N(t).rot;
        public static void set_localRotation_Injected(Transform t, ref Quaternion v) { var n = N(t); n.rot = Geo.Norm(v); n.Dirty(); }
        public static void get_localScale_Injected(Transform t, ref Vector3 r) => r = N(t).scale;
        public static void set_localScale_Injected(Transform t, ref Vector3 v) { var n = N(t); n.scale = v; n.Dirty(); }
        public static void get_lossyScale_Injected(Transform t, ref Vector3 r) => r = N(t).Lossy;
        public static void get_worldToLocalMatrix_Injected(Transform t, ref Matrix4x4 r) => r = N(t).Inverse;
        public static void get_localToWorldMatrix_Injected(Transform t, ref Matrix4x4 r) => r = N(t).World;
        public static void SetPositionAndRotation_Injected(Transform t, ref Vector3 p, ref Quaternion r) { var n = N(t); n.SetRotation(r); n.SetPosition(p); }
        public static void SetLocalPositionAndRotation_Injected(Transform t, ref Vector3 p, ref Quaternion r) { var n = N(t); n.rot = Geo.Norm(r); n.Pos = p; }
        public static void RotateAroundInternal_Injected(Transform t, ref Vector3 axis, float angle) { var n = N(t); n.SetRotation(Geo.Axis(axis, angle) * n.Rotation); }
        public static void Internal_LookAt_Injected(Transform t, ref Vector3 to, ref Vector3 up) { var n = N(t); n.SetRotation(Geo.Look(to - P(n), up)); }
        public static void TransformDirection_Injected(Transform t, ref Vector3 d, ref Vector3 r) => r = N(t).Rotation * d;
        public static void InverseTransformDirection_Injected(Transform t, ref Vector3 d, ref Vector3 r) => r = Geo.Conj(N(t).Rotation) * d;
        public static void TransformVector_Injected(Transform t, ref Vector3 d, ref Vector3 r) => r = Geo.Dir(N(t).World, d);
        public static void InverseTransformVector_Injected(Transform t, ref Vector3 d, ref Vector3 r) => r = Geo.Dir(N(t).Inverse, d);
        public static void TransformPoint_Injected(Transform t, ref Vector3 p, ref Vector3 r) => r = Geo.Point(N(t).World, p);
        public static void InverseTransformPoint_Injected(Transform t, ref Vector3 p, ref Vector3 r) => r = Geo.Point(N(t).Inverse, p);
        public static bool IsNonUniformScaleTransform(Transform t) { for (var n = N(t); n != null; n = n.parent) if (n.scale.x != n.scale.y || n.scale.y != n.scale.z) return true; return false; }
        public static int internal_getHierarchyCount(Transform t) { var l = new List<NGameObject>(); Life.Walk(N(t).Root.go, l); return l.Count; }
    }

    [For("UnityEngine.RectTransform")] public static class RectTransformCalls
    {
        static NTransform N(RectTransform t) => Table.Get<NTransform>(t);
        public static Object get_drivenByObject(RectTransform t) => N(t).driver;
        public static void set_drivenByObject(RectTransform t, Object v) => N(t).driver = v;
        public static DrivenTransformProperties get_drivenProperties(RectTransform t) => N(t).driven;
        public static void set_drivenProperties(RectTransform t, DrivenTransformProperties v) => N(t).driven = v;
        public static void ForceUpdateRectTransforms(RectTransform t) { }
        public static void get_rect_Injected(RectTransform t, ref Rect r) => r = N(t).Rect;
        public static void get_anchorMin_Injected(RectTransform t, ref Vector2 r) => r = N(t).aMin;
        public static void get_anchorMax_Injected(RectTransform t, ref Vector2 r) => r = N(t).aMax;
        public static void get_anchoredPosition_Injected(RectTransform t, ref Vector2 r) => r = N(t).aPos;
        public static void get_sizeDelta_Injected(RectTransform t, ref Vector2 r) => r = N(t).size;
        public static void get_pivot_Injected(RectTransform t, ref Vector2 r) => r = N(t).pivot;
        public static void set_anchorMin_Injected(RectTransform t, ref Vector2 v) { var n = N(t); if (n.aMin == v) return; n.aMin = v; Changed(n, true); }
        public static void set_anchorMax_Injected(RectTransform t, ref Vector2 v) { var n = N(t); if (n.aMax == v) return; n.aMax = v; Changed(n, true); }
        public static void set_anchoredPosition_Injected(RectTransform t, ref Vector2 v) { var n = N(t); n.aPos = v; n.Dirty(); }
        public static void set_sizeDelta_Injected(RectTransform t, ref Vector2 v) { var n = N(t); if (n.size == v) return; n.size = v; Changed(n, true); }
        public static void set_pivot_Injected(RectTransform t, ref Vector2 v) { var n = N(t); if (n.pivot == v) return; n.pivot = v; Changed(n, true); }
        /// <summary>Tells UI scripts about a new size; children that stretch with their parent change too.</summary>
        internal static void Changed(NTransform n, bool self)
        {
            n.Dirty(); if (n.go == null || !n.go.active) return;
            foreach (var c in n.go.comps.ToArray()) if (c is NScript { on: true } s && s.msg.Find("OnRectTransformDimensionsChange") is { } m) Life.Call(s.obj, m, "OnRectTransformDimensionsChange");
            foreach (var k in n.kids.ToArray()) if (k.isRect && k.aMin != k.aMax) Changed(k, false);
        }
    }
}
