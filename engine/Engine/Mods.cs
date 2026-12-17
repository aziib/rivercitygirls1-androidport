using System; using System.Reflection; using System.Runtime.InteropServices;
namespace Rcg
{
    /// <summary>Starts the cheats and the companion, when they were linked into the game, and passes them the app's settings.</summary>
    public static class Mods
    {
        [DllImport("rcghost")] static extern void vibrate(float strength, int ms); static int[] state; static int buzzes;
        public static void Start()
        {
            try { var a = Assets.LoadAssembly("RcgAndroid"); var d = a.GetType("RcgAndroid.Boot"); d.GetMethod("Init").Invoke(null, null); }
            catch (System.IO.FileNotFoundException) { Log.Info("[mods] none"); return; } catch (Exception e) { Log.Error("starting the mods", e); }
            var dev = Assets.LoadAssembly("RcgHooks").GetType("RcgAndroid.Device"); state = (int[])dev.GetField("State").GetValue(null); dev.GetField("Vibrator").SetValue(null, (Action<float, int>)((v, ms) => { if (buzzes++ < 3) Log.Info($"[mods] vibration {v:0.00} for {ms} ms"); if (OperatingSystem.IsAndroid()) vibrate(v, ms); })); Log.Info("[mods] started");
        }
        /// <summary>Cheats that are on, cheats pressed just now, button layout, companion on or off.</summary>
        public static void Set(int cheats, int shots, int layout, bool companion) { if (state == null) return; state[0] = cheats; state[1] |= shots; state[2] = layout; state[3] = companion ? 1 : 0; }
    }
}
