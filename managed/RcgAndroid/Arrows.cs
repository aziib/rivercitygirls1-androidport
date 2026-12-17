using System;
using System.Reflection;
using HarmonyLib;
using RCG;
using RCGCompanion;
using UnityEngine;
using UnityEngine.UI;

namespace RcgAndroid
{
    /// <summary>A bouncing arrow that shows for a few seconds who is being controlled: over the character after a switch, and over the phone after pausing or switching phones.</summary>
    public sealed class Arrows : MonoBehaviour
    {
        private const float Seconds = 3f;
        private static readonly FieldInfo Phones = AccessTools.Field(typeof(UI_PhoneManager), "_phones"), Frame = AccessTools.Field(typeof(UI_PhoneDisplayManager), "_phoneFrame");
        private RectTransform _arrow;
        private float _until;
        private int _human = -1, _phone = -1;

        private void LateUpdate()
        {
            bool show = false;
            Vector2 at = Vector2.zero;
            try { show = OverPhone(ref at) || OverCharacter(ref at); }
            catch (Exception e) { Debug.LogException(e); enabled = false; }
            if (!show) { if (_arrow != null && _arrow.gameObject.activeSelf) _arrow.gameObject.SetActive(false); return; }
            if (_arrow == null) Make();
            float size = Screen.height * 0.075f;
            _arrow.sizeDelta = new Vector2(size, size);
            _arrow.anchorMin = _arrow.anchorMax = new Vector2(Mathf.Clamp(at.x, 0.04f, 0.96f), Mathf.Clamp(at.y, 0.04f, 0.89f));
            _arrow.anchoredPosition = new Vector2(0f, size * 0.15f * (1f + Mathf.Sin(Time.unscaledTime * 9f)));
            _arrow.gameObject.SetActive(true);
        }

        private bool OverPhone(ref Vector2 at)
        {
            var mgr = UI_PhoneManager.instance;
            if (mgr == null || !mgr.Open) { if (_phone >= 0) { _phone = -1; _until = 0f; } return false; }
            if (!CompanionMenuControl.IsPhoneSwitchAvailable()) return false;
            CompanionMenuControl.EnsureStateUpdated();
            int now = CompanionMenuControl.ControllingAIPhone ? 1 : 0;
            if (now != _phone) { _phone = now; _until = Time.unscaledTime + Seconds; }
            if (Time.unscaledTime > _until) return false;
            var phones = (UI_PhoneDisplayManager[])Phones.GetValue(mgr);
            foreach (var p in phones) if (p != null && p.MapOpen) return false;
            var frame = ((Image)Frame.GetValue(phones[now])).rectTransform;
            Canvas canvas = frame.GetComponentInParent<Canvas>().rootCanvas;
            var c = new Vector3[4];
            frame.GetWorldCorners(c);
            Vector3 top = (c[1] + c[2]) / 2f;
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay && canvas.worldCamera != null) top = canvas.worldCamera.WorldToScreenPoint(top);
            at = new Vector2(top.x / Screen.width, top.y / Screen.height);
            return true;
        }

        private bool OverCharacter(ref Vector2 at)
        {
            if (!Plugin.Enabled.Value || GameState.CurrentState != GameStates.Playing) return false;
            Player me = Plugin.HumanPlayer;
            if (!Plugin.IsAlive(me)) { _human = -1; return false; }
            if (_human != Plugin.HumanSlot)
            {
                if (_human >= 0) _until = Time.unscaledTime + Seconds;
                _human = Plugin.HumanSlot;
            }
            if (Time.unscaledTime > _until) return false;
            Camera cam = Singleton<GameplayCamera>.HasInstance() ? Singleton<GameplayCamera>.instance.Camera : Camera.main;
            if (cam == null) return false;
            Vector3 head = (me.CharacterSprite != null ? (Vector3)me.CharacterSprite.RendererPosition : me.transform.position) + Vector3.up * 2.05f;
            Vector3 v = cam.WorldToViewportPoint(head);
            at = new Vector2(v.x, v.y);
            return v.z > 0f;
        }

        private void Make()
        {
            var top = new GameObject("Arrow canvas", typeof(Canvas));
            top.transform.SetParent(transform, false);
            var canvas = top.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var go = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
            _arrow = (RectTransform)go.transform;
            _arrow.SetParent(top.transform, false);
            _arrow.pivot = new Vector2(0.5f, 0f);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            image.sprite = Picture();
        }

        /// <summary>A pink arrow pointing down, with a white and a black edge so it stands out on any background.</summary>
        private static Sprite Picture()
        {
            const int n = 96;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Max(Head(x - 47.5f, y), Stem(x - 47.5f, y));
                    px[y * n + x] = d < 0f ? new Color32(0, 0, 0, 0) : d < 4f ? new Color32(0, 0, 0, 255) : d < 9f ? new Color32(255, 255, 255, 255) : new Color32(255, 60, 160, 255);
                }
            t.SetPixels32(px);
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0f), 100f);
        }

        // How far a point lies inside each part of the arrow; negative is outside.
        private static float Head(float x, float y) { return Mathf.Min((y - Mathf.Abs(x) * 1.2f) * 0.64f, 56f - y); }
        private static float Stem(float x, float y) { return Mathf.Min(20f - Mathf.Abs(x), Mathf.Min(y - 30f, 95f - y)); }
    }
}
