using System; using System.Collections.Generic; using System.Linq; using UnityEngine; using UInput = UnityEngine.Input;
namespace Rcg
{
    /// <summary>Two gamepads, a keyboard and a pointer. The host writes the live state, the game sees one steady state for each frame.</summary>
    public static class Pads
    {
        /// <summary>Bits of a pad, in Xbox order: the first ten are Unity's joystick buttons 0 to 9.</summary>
        public const int A = 1, B = 2, X = 4, Y = 8, LB = 16, RB = 32, Back = 64, Start = 128, L3 = 256, R3 = 512, Up = 1 << 10, Down = 1 << 11, Left = 1 << 12, Right = 1 << 13;
        public sealed class Pad { public bool connected; public int live, now, old, taps; public readonly float[] axis = new float[6], cur = new float[6]; /* lx ly rx ry lt rt, up is + */ }
        public static readonly Pad[] P = { new() { connected = true }, new() }; public static readonly HashSet<KeyCode> Live = new(); static HashSet<KeyCode> keys = new(), oldKeys = new(); static readonly HashSet<KeyCode> tapped = new();
        public static Vector3 Mouse; public static bool HasMouse; public static string Typed = "";
        public static void Button(int pad, int bit, bool down) { lock (P) { var p = P[pad]; if (down) { p.live |= bit; p.taps |= bit; } else p.live &= ~bit; } }
        public static void Axis(int pad, int i, float v) => P[pad].axis[i] = v;
        public static void Key(KeyCode k, bool down) { lock (P) { if (down) { Live.Add(k); tapped.Add(k); } else Live.Remove(k); } }
        /// <summary>Takes the state for this frame. A tap shorter than a frame still counts.</summary>
        public static void Latch()
        {
            lock (P) { foreach (var p in P) { p.old = p.now; p.now = p.live | p.taps; p.taps = 0; p.axis.CopyTo(p.cur, 0); } (keys, oldKeys) = (oldKeys, keys); keys.Clear(); keys.UnionWith(Live); keys.UnionWith(tapped); tapped.Clear(); }
        }
        public static bool Key(KeyCode k, int when)
        {
            if (k >= KeyCode.JoystickButton0)
            {
                int n = (int)k - (int)KeyCode.JoystickButton0, pad = n / 20 - 1, b = n % 20; if (b > 9) return false; int bit = 1 << b;
                bool Test(Pad p) => p.connected && (when == 0 ? (p.now & bit) != 0 : when > 0 ? (p.now & ~p.old & bit) != 0 : (p.old & ~p.now & bit) != 0); return pad < 0 ? P.Any(Test) : pad < P.Length && Test(P[pad]);
            }
            return when == 0 ? keys.Contains(k) : when > 0 ? keys.Contains(k) && !oldKeys.Contains(k) : oldKeys.Contains(k) && !keys.Contains(k);
        }
        public static bool Any(bool down) => down ? keys.Any(k => !oldKeys.Contains(k)) || P.Any(p => (p.now & ~p.old) != 0) : keys.Count > 0 || P.Any(p => p.now != 0);
        static float Hat(Pad p, int plus, int minus) => ((p.now & plus) != 0 ? 1 : 0) - ((p.now & minus) != 0 ? 1 : 0);
        /// <summary>A joystick axis, numbered from 1 as Windows gives them for an Xbox pad.</summary>
        static float Joy(Pad p, int i) => !p.connected ? 0 : i switch { 1 => p.cur[0], 2 => -p.cur[1], 3 => p.cur[4] - p.cur[5], 4 => p.cur[2], 5 => -p.cur[3], 6 => Hat(p, Right, Left), 7 => Hat(p, Up, Down), 9 => p.cur[4], 10 => p.cur[5], _ => 0 };
        static readonly Dictionary<string, Func<float>> axes = new();
        public static float Axis(string name)
        {
            if (axes.TryGetValue(name, out var f)) return f();
            var m = System.Text.RegularExpressions.Regex.Match(name, "^Joy(\\d+)Axis(\\d+)$"); if (m.Success) { int j = int.Parse(m.Groups[1].Value) - 1, a = int.Parse(m.Groups[2].Value); f = j < P.Length ? () => Joy(P[j], a) : () => 0; }
            else f = name switch { "Horizontal" => () => Two(KeyCode.RightArrow, KeyCode.LeftArrow), "Vertical" => () => Two(KeyCode.UpArrow, KeyCode.DownArrow), _ => () => 0 };
            if (!m.Success) Log.Info("[input] axis " + name); axes[name] = f; return f();
        }
        static float Two(KeyCode a, KeyCode b) => (keys.Contains(a) ? 1 : 0) - (keys.Contains(b) ? 1 : 0);
        public static bool Named(string n, int when) => n switch { "Submit" => Key(KeyCode.Return, when), "Cancel" => Key(KeyCode.Escape, when), _ => false };
    }
    [For("UnityEngine.Input")] public static class InputCalls
    {
        public static bool GetKeyInt(KeyCode key) => Pads.Key(key, 0);
        public static bool GetKeyDownInt(KeyCode key) => Pads.Key(key, 1);
        public static bool GetKeyUpInt(KeyCode key) => Pads.Key(key, -1);
        internal static KeyCode Code(string n) => Enum.TryParse<KeyCode>(n.Replace(" ", ""), true, out var k) ? k : KeyCode.None;
        public static bool GetKeyString(string name) => Pads.Key(Code(name), 0);
        public static bool GetKeyDownString(string name) => Pads.Key(Code(name), 1);
        public static bool GetKeyUpString(string name) => Pads.Key(Code(name), -1);
        public static float GetAxis(string axisName) => Pads.Axis(axisName);
        public static float GetAxisRaw(string axisName) => Pads.Axis(axisName);
        public static bool GetButton(string buttonName) => Pads.Named(buttonName, 0);
        public static bool GetButtonDown(string buttonName) => Pads.Named(buttonName, 1);
        public static bool GetButtonUp(string buttonName) => Pads.Named(buttonName, -1);
        public static bool GetMouseButton(int button) => Pads.Key(KeyCode.Mouse0 + button, 0);
        public static bool GetMouseButtonDown(int button) => Pads.Key(KeyCode.Mouse0 + button, 1);
        public static bool GetMouseButtonUp(int button) => Pads.Key(KeyCode.Mouse0 + button, -1);
        public static string[] GetJoystickNames() => Pads.P.Where(p => p.connected).Select(_ => "Controller (XBOX 360 For Windows)").ToArray();
        public static bool get_anyKey() => Pads.Any(false);
        public static bool get_anyKeyDown() => Pads.Any(true);
        public static string get_inputString() => Pads.Typed;
        public static string get_compositionString() => "";
        public static bool get_mousePresent() => Pads.HasMouse;
        public static int get_touchCount() => 0;
        public static bool get_multiTouchEnabled() => true;
        public static void get_mousePosition_Injected(ref Vector3 ret) => ret = Pads.Mouse;
        public static void get_mouseScrollDelta_Injected(ref Vector2 ret) => ret = default;
        public static void get_acceleration_Injected(ref Vector3 ret) => ret = default;
    }

    [For("UnityEngine.PlayerPrefs")] public static class PrefsCalls
    {
        static Dictionary<string, string> all; static string Path => System.IO.Path.Combine(Player.SavePath, "prefs.txt"); static bool dirty;
        static Dictionary<string, string> All { get { if (all != null) return all; all = new(); try { if (System.IO.File.Exists(Path)) foreach (var l in System.IO.File.ReadAllLines(Path)) { int i = l.IndexOf('\t'); if (i > 0) all[Uri.UnescapeDataString(l[..i])] = Uri.UnescapeDataString(l[(i + 1)..]); } } catch (Exception e) { Log.Error("prefs", e); } return all; } }
        static bool Put(string k, string v) { if (!All.TryGetValue(k, out var o) || o != v) { All[k] = v; dirty = true; } return true; }
        public static bool TrySetInt(string key, int value) => Put(key, "i" + value);
        public static bool TrySetFloat(string key, float value) => Put(key, "f" + value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        public static bool TrySetSetString(string key, string value) => Put(key, "s" + value);
        public static int GetInt(string key, int defaultValue) => All.TryGetValue(key, out var v) && v[0] == 'i' ? int.Parse(v.AsSpan(1)) : defaultValue;
        public static float GetFloat(string key, float defaultValue) => All.TryGetValue(key, out var v) && v[0] == 'f' ? float.Parse(v.AsSpan(1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture) : defaultValue;
        public static string GetString(string key, string defaultValue) => All.TryGetValue(key, out var v) && v[0] == 's' ? v[1..] : defaultValue;
        public static bool HasKey(string key) => All.ContainsKey(key);
        public static void DeleteKey(string key) => dirty |= All.Remove(key);
        public static void DeleteAll() { All.Clear(); dirty = true; }
        public static void Save() { if (!dirty) return; dirty = false; try { System.IO.File.WriteAllLines(Path + ".new", All.Select(p => Uri.EscapeDataString(p.Key) + "\t" + Uri.EscapeDataString(p.Value))); System.IO.File.Move(Path + ".new", Path, true); } catch (Exception e) { Log.Error("prefs", e); } }
    }

    /// <summary>The Epic service: present but never signed in.</summary>
    [For("PlayEveryWare.EpicOnlineServices.EOSManager/EOSSingleton")] public static class EosCalls { public static IntPtr EOS_GetPlatformInterface() => (IntPtr)0x10; }
    [For("Epic.OnlineServices.Bindings")] public static class EosBindings
    {
        public static IntPtr EOS_Platform_GetAuthInterface(IntPtr handle) => (IntPtr)0x20; public static IntPtr EOS_Platform_GetConnectInterface(IntPtr handle) => (IntPtr)0x30; public static IntPtr EOS_Platform_GetAchievementsInterface(IntPtr handle) => (IntPtr)0x40;
        public static IntPtr EOS_Platform_GetUserInfoInterface(IntPtr handle) => (IntPtr)0x50; public static IntPtr EOS_Platform_GetStatsInterface(IntPtr handle) => (IntPtr)0x60; public static IntPtr EOS_Platform_GetUIInterface(IntPtr handle) => (IntPtr)0x70;
    }
}
