using System;
using TMPro;
using UnityEngine;

namespace RcgAndroid
{
    /// <summary>
    /// Entry points that the patcher inserts into the game's assemblies. This assembly never references
    /// Assembly-CSharp, so the game can reference it without a cycle; mods register through the delegates.
    /// </summary>
    public static class Hooks
    {
        public delegate bool PhoneSelect(object screen, int player, object selectable, ref bool makeSound);
        public static Action<object> BeforePlayerInput, AfterPlayerInput, BeforeContinue;
        public static Action BeforeSaveExit;
        public static PhoneSelect BeforePhoneSelect;
        public static int HumanSlot;
        public static bool GodMode;
        public static bool IsGodMode() { return GodMode; }

        public static void PlayerInputPre(object o) { BeforePlayerInput?.Invoke(o); }
        public static void PlayerInputPost(object o) { AfterPlayerInput?.Invoke(o); }
        public static void ContinuePre(object o) { BeforeContinue?.Invoke(o); }
        public static void SaveExitPre() { BeforeSaveExit?.Invoke(); }
        public static bool PhoneSelectPre(object o, int p, object s, ref bool snd) { return BeforePhoneSelect == null || BeforePhoneSelect(o, p, s, ref snd); }

        public static void Rumble(int player, float intensity, float seconds)
        {
            if (player == HumanSlot) Device.Vibrate(intensity, Mathf.RoundToInt(seconds * 1000f));
        }

        /// <summary>Button prompts follow the chosen layout when the game data has that sprite set.</summary>
        public static TMP_SpriteAsset Prompts(TMP_SpriteAsset ps, TMP_SpriteAsset sw, TMP_SpriteAsset xbox, TMP_SpriteAsset def)
        {
            var pick = Device.Layout == 0 ? sw : Device.Layout == 1 ? xbox : ps;
            return pick != null ? pick : def;
        }
    }

    /// <summary>What the app's settings say. The engine fills State once per frame and lends its vibration call.</summary>
    public static class Device
    {
        /// <summary>Cheats, one-shot cheats that still have to run, layout, flags (1 companion).</summary>
        public static readonly int[] State = { 0, 0, 1, 0 };
        public static Action<float, int> Vibrator;
        public static int Cheats { get { return State[0]; } }
        public static int OneShots { get { return State[1]; } set { State[1] = value; } }
        public static int Layout { get { return State[2]; } }
        public static bool Companion { get { return (State[3] & 1) != 0; } }
        public static void Vibrate(float intensity, int ms) { Vibrator?.Invoke(intensity, ms); }
    }
}
