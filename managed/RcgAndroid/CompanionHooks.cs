using System;
using System.Reflection;
using RCG;

namespace RcgAndroid
{
    /// <summary>Connects the companion's Harmony-style patch methods to the calls Patcher put into the game.</summary>
    internal static class CompanionHooks
    {
        private delegate void InputPre(PlayerInput i, out Rewired.Player state);
        private delegate void InputPost(PlayerInput i, Rewired.Player state);
        private delegate bool PhonePre(UI_PhoneScreen_Settings s, int player, UI_InputSelectable sel, ref bool sound);
        private delegate void ContinuePre(UI_ContinueOrExit_Main m);

        private static T Bind<T>(string type, string method) where T : class
        {
            MethodInfo m = typeof(RCGCompanion.Plugin).Assembly.GetType("RCGCompanion." + type, true)
                .GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            return (T)(object)Delegate.CreateDelegate(typeof(T), m);
        }

        internal static void Register()
        {
            var pre = Bind<InputPre>("PlayerInputUpdatePatch", "Prefix");
            var post = Bind<InputPost>("PlayerInputUpdatePatch", "Postfix");
            var phone = Bind<PhonePre>("PhoneSettingsQuitPatch", "Prefix");
            var cont = Bind<ContinuePre>("ContinueOrExitControlPatch", "Prefix");
            Rewired.Player state = null;
            Hooks.BeforePlayerInput = o => pre((PlayerInput)o, out state);
            Hooks.AfterPlayerInput = o => { post((PlayerInput)o, state); state = null; Hooks.HumanSlot = RCGCompanion.Plugin.HumanSlot; };
            Hooks.BeforePhoneSelect = (object s, int p, object sel, ref bool snd) => phone((UI_PhoneScreen_Settings)s, p, (UI_InputSelectable)sel, ref snd);
            Hooks.BeforeSaveExit = Bind<Action>("SessionSaveAndExitPatch", "Prefix");
            Hooks.BeforeContinue = o => cont((UI_ContinueOrExit_Main)o);
        }

        internal static void Unregister()
        {
            Hooks.BeforePlayerInput = Hooks.AfterPlayerInput = Hooks.BeforeContinue = null;
            Hooks.BeforeSaveExit = null;
            Hooks.BeforePhoneSelect = null;
        }
    }
}
