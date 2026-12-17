using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RCG;
using UnityEngine;

namespace RcgAndroid
{
    /// <summary>Created once at startup. Runs the trainer's cheats and the companion.</summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class Boot : MonoBehaviour
    {
        // Bit order matches the Cheat enum in Cheat.java.
        private const int Health = 1, FullSpecial = 2, God = 4, AddXp = 8, AddMoney = 16, Speed = 32, Slow = 64, Turbo = 128,
            Jump = 256, OneHit = 512, Freeze = 1024, DebugInvincible = 2048, Invincible = 4096, IgnoreSpecial = 8192;

        private static readonly FieldInfo Stamina = AccessTools.Field(typeof(CombatEntity), "_Stamina_Hidden");
        private static readonly FieldInfo DebugInv = AccessTools.Field(typeof(Player), "_debugInvincible");

        private sealed class Saved { public float Walk, Jump; public int Health; }
        private readonly Dictionary<Player, Saved> _players = new Dictionary<Player, Saved>();
        private readonly HashSet<EnemyEnitity> _frozen = new HashSet<EnemyEnitity>();
        private EnemyEnitity[] _enemies = new EnemyEnitity[0];
        private float _nextScan, _clock = 1f;
        private int _last;

        /// <summary>The engine calls this after the first scene has loaded.</summary>
        public static void Init()
        {
            var go = new GameObject("RcgAndroid");
            DontDestroyOnLoad(go);
            go.AddComponent<Boot>();
            go.AddComponent<RCGCompanion.Plugin>();
            go.AddComponent<Arrows>();
        }

        private void Update()
        {
            try { Cheats(Device.Cheats); }
            catch (Exception e) { Debug.LogException(e); }
        }

        private void Cheats(int on)
        {
            int off = _last & ~on;
            _last = on;
            Hooks.GodMode = (on & God) != 0;
            Clock((on & Slow) != 0 ? 0.5f : (on & Turbo) != 0 ? 2f : 1f);

            var pm = RCGCompanion.Plugin.PM;
            if (pm != null && pm.Players != null)
                foreach (Player p in pm.Players) if (p != null) ApplyPlayer(p, on, off);

            int shots = Device.OneShots;
            Player me = shots == 0 ? null : RCGCompanion.Plugin.HumanPlayer;
            if (me != null)
            {
                Device.OneShots = 0;
                if ((shots & AddXp) != 0) me._PlayerStatSystem.EXP += 500;
                if ((shots & AddMoney) != 0) GiveMoney(me, 1000f);
            }
            ApplyEnemies(on, off);
        }

        private void ApplyPlayer(Player p, int on, int off)
        {
            if (!_players.TryGetValue(p, out Saved s))
                _players[p] = s = new Saved { Walk = p.WalkSpeed, Jump = p.JumpImpulse };

            if ((on & Health) != 0)
            {
                // Locks health where it was when switched on, but keeps any healing.
                int now = (int)Stamina.GetValue(p);
                if (now > s.Health) s.Health = now; else if (now < s.Health) p.Stamina = s.Health;
            }
            else s.Health = 0;
            if ((on & FullSpecial) != 0 && p.Special < p.MaxSpecial) p.Special = p.MaxSpecial;

            if ((on & Speed) != 0) p.WalkSpeed = s.Walk * 2f; else if ((off & Speed) != 0) p.WalkSpeed = s.Walk; else s.Walk = p.WalkSpeed;
            if ((on & Jump) != 0) p.JumpImpulse = 36f; else if ((off & Jump) != 0) p.JumpImpulse = s.Jump; else s.Jump = p.JumpImpulse;

            if (((on | off) & DebugInvincible) != 0) DebugInv.SetValue(null, (on & DebugInvincible) != 0);
            if (((on | off) & Invincible) != 0) p.Invincible = (on & Invincible) != 0;
            if (((on | off) & IgnoreSpecial) != 0) p.DebugIgnoreSpecialValue = (on & IgnoreSpecial) != 0;
        }

        private void ApplyEnemies(int on, int off)
        {
            if ((off & Freeze) != 0)
            {
                foreach (var e in _frozen) if (e != null) e.enabled = true;
                _frozen.Clear();
            }
            if ((on & (OneHit | Freeze)) == 0) return;
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 0.25f;
                _enemies = FindObjectsOfType<EnemyEnitity>();
            }
            foreach (var e in _enemies)
            {
                if (e == null) continue;
                if ((on & OneHit) != 0 && (int)Stamina.GetValue(e) > 1) Stamina.SetValue(e, 1);
                if ((on & Freeze) != 0 && e.enabled) { e.enabled = false; _frozen.Add(e); }
            }
        }

        /// <summary>Only replaces normal speed, so menus (0) and the game's own slow motion still work.</summary>
        private void Clock(float want)
        {
            if (want == _clock && want == 1f) return;
            if (Mathf.Approximately(Time.timeScale, 1f) || Mathf.Approximately(Time.timeScale, _clock)) Time.timeScale = want;
            _clock = want;
        }

        private static void GiveMoney(Player p, float amount)
        {
            var inv = FindObjectOfType<PlayerGlobalInventory>();
            if (inv != null) inv.PlayerInventories[(int)p.PlayerCharacter].Money += amount;
            if (UI_HUDManager.Instance != null) UI_HUDManager.Instance.UpdatePlayerHUD();
        }
    }
}
