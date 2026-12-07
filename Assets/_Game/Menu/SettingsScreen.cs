using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The settings screen. Built in the editor by the UI pack installer; this only reads
    /// <see cref="GameSettings"/> into what is already there and writes the player's
    /// choices back. Every change applies at once -- there is no Apply button to forget.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsScreen : MonoBehaviour
    {
        /// <summary>A row of plates of which exactly one is lit.</summary>
        [Serializable]
        public class Choice
        {
            public Image[] plates = new Image[0];
            public TMP_Text[] labels = new TMP_Text[0];

            public void Show(int on, UiArt art)
            {
                for (int i = 0; i < plates.Length; i++)
                {
                    bool lit = i == on;
                    if (plates[i] != null) plates[i].sprite = art.Get(lit ? "seg.on" : "seg.off");
                    if (i < labels.Length && labels[i] != null)
                        labels[i].color = lit ? art.Colour("amberInk", Color.black) : art.Colour("muted", Color.grey);
                }
            }
        }

        /// <summary>A two-way switch: a track and a knob that slides across it.</summary>
        [Serializable]
        public class Toggle
        {
            public Image track;
            public RectTransform knob;
            public TMP_Text state;
            public float travel = 22f;

            public void Show(bool on, UiArt art)
            {
                if (track != null) track.sprite = art.Get(on ? "switch.on" : "switch.off");
                if (knob != null) knob.anchoredPosition = new Vector2(on ? travel : -travel, knob.anchoredPosition.y);
                if (state != null)
                {
                    state.text = Loc.T(on ? "On" : "Off");
                    state.color = on ? art.Colour("text", Color.white) : art.Colour("faint", Color.grey);
                }
            }
        }

        public UiArt art;

        [Header("Frame")]
        public CanvasGroup group;
        public RectTransform sheet;

        [Header("Graphics")]
        public Choice quality = new Choice();
        public Choice frameRate = new Choice();

        [Header("Controls")]
        public Slider scale;
        public TMP_Text scaleValue;
        public Slider opacity;
        public TMP_Text opacityValue;
        public Toggle leftHanded = new Toggle();
        public Toggle haptics = new Toggle();

        [Header("Language")]
        public Choice language = new Choice();
        /// <summary>The stepper's readout; when it is there the plates above are its arrows.</summary>
        public TMP_Text languageName;

        Coroutine _fade;

        public void Open()
        {
            gameObject.SetActive(true);
            Refresh();
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(Fade(true));
        }

        public void Close()
        {
            if (!gameObject.activeInHierarchy) return;
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(Fade(false));
        }

        void OnEnable()
        {
            GameSettings.EnsureLoaded();
            GameSettings.Changed += Refresh;
            Refresh();
        }

        void OnDisable() => GameSettings.Changed -= Refresh;

        public void Refresh()
        {
            if (art == null) return;
            quality.Show((int)GameSettings.Quality, art);
            frameRate.Show(GameSettings.FrameRate >= 60 ? 1 : 0, art);
            if (languageName != null) languageName.text = Loc.NameOf(GameSettings.Language);
            else language.Show(Loc.IndexOf(GameSettings.Language), art);
            leftHanded.Show(GameSettings.LeftHanded, art);
            haptics.Show(GameSettings.HapticsOn, art);

            if (scale != null) scale.SetValueWithoutNotify(GameSettings.ControlScale);
            if (scaleValue != null) scaleValue.text = Mathf.RoundToInt(GameSettings.ControlScale * 100f) + "%";
            if (opacity != null) opacity.SetValueWithoutNotify(GameSettings.ControlOpacity);
            if (opacityValue != null) opacityValue.text = Mathf.RoundToInt(GameSettings.ControlOpacity * 100f) + "%";
        }

        // ------------------------------------------------------------------ what the controls call

        public void SetQuality(int level) => GameSettings.SetQuality((GameSettings.Graphics)Mathf.Clamp(level, 0, 2));
        public void SetFrameRate(int which) => GameSettings.SetFrameRate(which == 1 ? 60 : 30);
        public void SetLanguage(int which) =>
            GameSettings.SetLanguage(Loc.Languages[Mathf.Clamp(which, 0, Loc.Languages.Length - 1)].Code);

        /// <summary>The next language one way or the other, round the end of the list.</summary>
        public void StepLanguage(int step)
        {
            int n = Loc.Languages.Length;
            int at = Mathf.Max(0, Loc.IndexOf(GameSettings.Language));
            SetLanguage(((at + step) % n + n) % n);
        }
        public void ToggleLeftHanded() => GameSettings.SetLeftHanded(!GameSettings.LeftHanded);

        public void ToggleHaptics() => GameSettings.SetHaptics(!GameSettings.HapticsOn);

        // Sliders snap to steps of five per cent, so the readout never says 97%.
        public void ScaleChanged(float v) => GameSettings.SetControlScale(Mathf.Round(v * 20f) / 20f);
        public void OpacityChanged(float v) => GameSettings.SetControlOpacity(Mathf.Round(v * 20f) / 20f);

        public void ResetAll() => GameSettings.ResetAll();

        // ------------------------------------------------------------------ motion

        IEnumerator Fade(bool open)
        {
            if (group == null) { if (!open) gameObject.SetActive(false); yield break; }
            group.blocksRaycasts = open;
            float from = group.alpha, to = open ? 1f : 0f;
            for (float t = 0f; t < 0.2f; t += Time.unscaledDeltaTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / 0.2f);
                group.alpha = Mathf.Lerp(from, to, u);
                if (sheet != null) sheet.localScale = Vector3.one * Mathf.Lerp(open ? 0.97f : 1f, open ? 1f : 0.97f, u);
                yield return null;
            }
            group.alpha = to;
            if (sheet != null) sheet.localScale = Vector3.one;
            if (!open) gameObject.SetActive(false);
        }
    }
}
