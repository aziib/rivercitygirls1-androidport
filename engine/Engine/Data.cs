using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Reflection; using System.Text; using UnityEngine; using UnityEngine.Networking; using Object = UnityEngine.Object;
namespace Rcg
{
    /// <summary>JSON the way JsonUtility does it: the same fields the game files hold.</summary>
    public static class Json
    {
        sealed class P
        {
            readonly string s; int i; public P(string t) => s = t; void W() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
            public object Value()
            {
                W(); if (i >= s.Length) throw new ArgumentException("JSON parse error: The document is empty."); char c = s[i];
                if (c == '{') { i++; var d = new Dictionary<string, object>(); W(); if (s[i] == '}') { i++; return d; } while (true) { W(); string k = Str(); W(); if (s[i++] != ':') throw new ArgumentException("JSON parse error: Missing a colon after a name of object member."); d[k] = Value(); W(); char e = s[i++]; if (e == '}') return d; if (e != ',') throw new ArgumentException("JSON parse error: Missing a comma or '}' after an object member."); } }
                if (c == '[') { i++; var l = new List<object>(); W(); if (s[i] == ']') { i++; return l; } while (true) { l.Add(Value()); W(); char e = s[i++]; if (e == ']') return l; if (e != ',') throw new ArgumentException("JSON parse error: Missing a comma or ']' after an array element."); } }
                if (c == '"') return Str(); int a = i; while (i < s.Length && ",}] \t\r\n".IndexOf(s[i]) < 0) i++; string w = s[a..i]; return w switch { "true" => true, "false" => false, "null" => null, _ => double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? w : throw new ArgumentException("JSON parse error: Invalid value.") };
            }
            string Str()
            {
                if (s[i++] != '"') throw new ArgumentException("JSON parse error: Missing a name for object member."); var b = new StringBuilder(); while (s[i] != '"') { char c = s[i++]; if (c != '\\') { b.Append(c); continue; } c = s[i++]; if (c == 'u') { b.Append((char)int.Parse(s.AsSpan(i, 4), NumberStyles.HexNumber)); i += 4; } else b.Append(c switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', _ => c }); } i++; return b.ToString();
            }
        }
        static IEnumerable<FieldInfo> Fields(Type t) => t.Namespace?.StartsWith("UnityEngine") == true && t.IsValueType ? t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : Serial.Fields(t);
        public static object From(string json, object into, Type t) { var v = new P(json).Value(); if (into != null) { Fill(into, v as Dictionary<string, object>); return into; } return Make(v, t, null); }
        static void Fill(object o, Dictionary<string, object> d) { if (d == null) return; foreach (var f in Fields(o.GetType())) if (d.TryGetValue(f.Name, out var v)) f.SetValue(o, Make(v, f.FieldType, f.GetValue(o))); Serial.After(o); }
        static object Make(object v, Type t, object old)
        {
            if (t == typeof(string)) return v as string ?? (v == null ? "" : v.ToString()); if (t == typeof(bool)) return v is bool b && b;
            if (t.IsEnum) return Enum.ToObject(t, v is string es ? (long)double.Parse(es, CultureInfo.InvariantCulture) : 0); if (t.IsPrimitive) { if (v is not string ns) return Activator.CreateInstance(t); if (t == typeof(long)) return long.TryParse(ns, out long l) ? l : 0; if (t == typeof(ulong)) return ulong.TryParse(ns, out ulong u) ? u : 0; return Convert.ChangeType(double.Parse(ns, CultureInfo.InvariantCulture), t, CultureInfo.InvariantCulture); }
            if (typeof(Object).IsAssignableFrom(t)) return v is Dictionary<string, object> r && r.TryGetValue("instanceID", out var iv) && iv is string id ? Table.At(int.Parse(id))?.obj : null;
            if (t.IsArray || t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { var et = t.IsArray ? t.GetElementType() : t.GetGenericArguments()[0]; var l = v as List<object> ?? new(); var a = Array.CreateInstance(et, l.Count); for (int i = 0; i < l.Count; i++) a.SetValue(Make(l[i], et, null), i); return t.IsArray ? a : Activator.CreateInstance(t, a); }
            var o = old ?? Serial.New(t); Fill(o, v as Dictionary<string, object>); return o;
        }
        public static string To(object o, bool pretty) { var b = new StringBuilder(); Put(b, o, o.GetType(), pretty, 0, true); return b.ToString(); }
        static void Nl(StringBuilder b, bool p, int n) { if (p) { b.Append('\n'); b.Append(' ', n * 4); } }
        static void Put(StringBuilder b, object o, Type t, bool p, int n, bool top = false)
        {
            if (t == typeof(string)) { b.Append('"'); foreach (char c in (string)o ?? "") b.Append(c switch { '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", < ' ' => "\\u" + ((int)c).ToString("x4"), _ => c.ToString() }); b.Append('"'); return; }
            if (t == typeof(bool)) { b.Append((bool)o ? "true" : "false"); return; } if (t.IsEnum) { b.Append(Convert.ToInt64(o)); return; } if (t.IsPrimitive) { string s = o is float f ? f.ToString("R", CultureInfo.InvariantCulture) : Convert.ToString(o, CultureInfo.InvariantCulture); if (o is float or double && s.IndexOfAny(new[] { '.', 'E', 'N', 'I' }) < 0) s += ".0"; b.Append(s); return; }
            if (!top && typeof(Object).IsAssignableFrom(t)) { b.Append("{\"instanceID\":").Append(o is Object u && Table.Alive(u) ? Table.Get(u).id : 0).Append('}'); return; }
            if (t.IsArray || t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { var et = t.IsArray ? t.GetElementType() : t.GetGenericArguments()[0]; b.Append('['); bool first = true; if (o is IEnumerable e) foreach (var x in e) { if (!first) b.Append(','); first = false; Nl(b, p, n + 1); Put(b, x ?? (et == typeof(string) ? "" : et.IsValueType ? x : typeof(Object).IsAssignableFrom(et) ? null : Serial.New(et)), et, p, n + 1); } if (!first) Nl(b, p, n); b.Append(']'); return; }
            if (o is ISerializationCallbackReceiver cb) cb.OnBeforeSerialize(); b.Append('{'); bool one = true; foreach (var f2 in Fields(t)) { if (!one) b.Append(','); one = false; Nl(b, p, n + 1); b.Append('"').Append(f2.Name).Append(p ? "\": " : "\":"); var v = f2.GetValue(o); if (v == null && f2.FieldType != typeof(string) && !typeof(Object).IsAssignableFrom(f2.FieldType) && !f2.FieldType.IsArray && !typeof(IList).IsAssignableFrom(f2.FieldType)) v = Serial.New(f2.FieldType); Put(b, v, f2.FieldType, p, n + 1); } if (!one) Nl(b, p, n); b.Append('}');
        }
    }
    [For("UnityEngine.JsonUtility")] public static class JsonCalls { public static string ToJsonInternal(object obj, bool prettyPrint) => Json.To(obj, prettyPrint); public static object FromJsonInternal(string json, object objectToOverwrite, Type type) => Json.From(json, objectToOverwrite, type); }

    /// <summary>The port never goes online: every request ends at once with "cannot connect".</summary>
    [For("UnityEngine.Networking.UnityWebRequest")] public static class WebCalls
    {
        sealed class R { public string url = "", method; public bool sent; public int redirects = 32; } static R N(UnityWebRequest r) => Boxes.Get<R>(r.m_Ptr);
        public static IntPtr Create() => Boxes.Add(new R());
        public static void Release(UnityWebRequest r) { if (r.m_Ptr != IntPtr.Zero) Boxes.Free(r.m_Ptr); }
        public static bool get_isModifiable(UnityWebRequest r) => !N(r).sent;
        public static UnityWebRequest.UnityWebRequestError SetUrl(UnityWebRequest r, string url) { N(r).url = url; return 0; }
        public static string GetUrl(UnityWebRequest r) => N(r).url;
        public static UnityWebRequestAsyncOperation BeginWebRequest(UnityWebRequest r) { N(r).sent = true; var h = Player.Handle<UnityWebRequestAsyncOperation>(); return Player.StartOp(h, () => true); }
        public static UnityWebRequest.Result get_result(UnityWebRequest r) => N(r).sent ? UnityWebRequest.Result.ConnectionError : UnityWebRequest.Result.InProgress;
        public static UnityWebRequest.UnityWebRequestError GetError(UnityWebRequest r) => N(r).sent ? (UnityWebRequest.UnityWebRequestError)8 : 0;
        public static string GetWebErrorString(UnityWebRequest.UnityWebRequestError err) => err == 0 ? "" : "Cannot connect to destination host";
        public static string GetHTTPStatusString(long responseCode) => "";
        public static int GetRedirectLimit(UnityWebRequest r) => N(r).redirects;
        public static void SetRedirectLimitFromScripting(UnityWebRequest r, int limit) => N(r).redirects = limit;
        public static float GetDownloadProgress(UnityWebRequest r) => N(r).sent ? 1 : 0;
        public static float GetUploadProgress(UnityWebRequest r) => N(r).sent ? 1 : 0;
    }
    [For("UnityEngine.Networking.DownloadHandlerBuffer")] public static class BufferCalls { public static IntPtr Create(DownloadHandlerBuffer obj) => Boxes.Add(new object()); }
    [For("UnityEngine.Networking.DownloadHandler")] public static class DownloadCalls { public static void Release(DownloadHandler h) { if (h.m_Ptr != IntPtr.Zero) Boxes.Free(h.m_Ptr); } public static bool IsDone(DownloadHandler h) => true; public static string GetErrorMsg(DownloadHandler h) => ""; public static string GetContentType(DownloadHandler h) => ""; }
    [For("UnityEngine.Networking.UploadHandlerRaw")] public static unsafe class UploadCalls { public static IntPtr Create(UploadHandlerRaw self, byte* data, int dataLength) => Boxes.Add(new object()); }
    [For("UnityEngine.Networking.UploadHandler")] public static class UploadBaseCalls { public static void Release(UploadHandler h) { if (h.m_Ptr != IntPtr.Zero) Boxes.Free(h.m_Ptr); } }
}
