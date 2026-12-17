// The small part of the BepInEx and Harmony API that RCGCompanion uses. Harmony rewrites methods at run time,
// which ahead-of-time compiled code cannot do, so Patcher inserts the calls into the game instead.
using System;
using System.Reflection;
using UnityEngine;

namespace BepInEx
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class BepInPlugin : Attribute { public BepInPlugin(string guid, string name, string version) { } }

    public abstract class BaseUnityPlugin : MonoBehaviour
    {
        protected Configuration.ConfigFile Config { get; } = new Configuration.ConfigFile();
        protected Logging.ManualLogSource Logger { get; } = new Logging.ManualLogSource();
    }
}

namespace BepInEx.Logging
{
    public sealed class ManualLogSource
    {
        public void LogInfo(object o) { Debug.Log("[Companion] " + o); }
        public void LogWarning(object o) { Debug.LogWarning("[Companion] " + o); }
        public void LogError(object o) { Debug.LogError("[Companion] " + o); }
    }
}

namespace BepInEx.Configuration
{
    public sealed class ConfigEntry<T> { public T Value { get; set; } }
    public sealed class AcceptableValueRange<T> { public AcceptableValueRange(T min, T max) { } }
    public sealed class ConfigDescription { public ConfigDescription(string text, object range) { } }

    public sealed class ConfigFile
    {
        public ConfigEntry<T> Bind<T>(string section, string key, T value, string description) { return new ConfigEntry<T> { Value = value }; }
        public ConfigEntry<T> Bind<T>(string section, string key, T value, ConfigDescription description) { return new ConfigEntry<T> { Value = value }; }
    }

    public struct KeyboardShortcut
    {
        private readonly KeyCode _key;
        public KeyboardShortcut(KeyCode key) { _key = key; }
        /// <summary>F8 is the companion's on/off key, so it "fires" whenever the Android switch disagrees with the mod.</summary>
        public bool IsDown()
        {
            if (_key == KeyCode.F8) return RcgAndroid.Device.Companion != RCGCompanion.Plugin.Enabled.Value;
            return Input.GetKeyDown(_key);
        }
        public override string ToString() { return _key.ToString(); }
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string method) { } }

    public sealed class Harmony
    {
        public Harmony(string id) { }
        public void PatchAll(Assembly assembly) { RcgAndroid.CompanionHooks.Register(); }
        public void UnpatchSelf() { RcgAndroid.CompanionHooks.Unregister(); }
    }

    public static class AccessTools
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static T Find<T>(Type t, Func<Type, T> get) where T : class
        {
            for (; t != null; t = t.BaseType) { T m = get(t); if (m != null) return m; }
            return null;
        }
        public static FieldInfo Field(Type t, string name) { return Find(t, x => x.GetField(name, All)); }
        public static PropertyInfo Property(Type t, string name) { return Find(t, x => x.GetProperty(name, All)); }
        public static MethodInfo PropertySetter(Type t, string name) { return Property(t, name)?.GetSetMethod(true); }
        public static MethodInfo Method(Type t, string name) { return Find(t, x => x.GetMethod(name, All)); }
    }
}
