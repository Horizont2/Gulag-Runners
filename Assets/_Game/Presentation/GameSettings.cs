using System;
using UnityEngine;

namespace GulagRunners.Game
{
    /// <summary>
    /// The player's settings: graphics, controls, language. Saved to PlayerPrefs, applied the
    /// moment they change, and announced through <see cref="Changed"/> so the HUD and the
    /// screens can follow. Audio joins later.
    /// </summary>
    public static class GameSettings
    {
        public enum Graphics { Low = 0, Medium = 1, High = 2 }

        const string Key = "gr.settings.";

        public static event Action Changed;

        public static Graphics Quality { get; private set; } = Graphics.High;
        public static int FrameRate { get; private set; } = 60;
        public static float ControlScale { get; private set; } = 1f;
        public static float ControlOpacity { get; private set; } = 0.85f;
        public static bool LeftHanded { get; private set; }
        /// <summary>Haptics keeps its own switch (the menu asks it before any arena loads).</summary>
        public static bool HapticsOn => Haptics.Wanted;
        public static string Language { get; private set; } = "en";

        public const float MinScale = 0.8f, MaxScale = 1.3f, MinOpacity = 0.35f;

        static bool _loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Load();
            Apply();
        }

        public static void Load()
        {
            Quality = (Graphics)Mathf.Clamp(PlayerPrefs.GetInt(Key + "quality", (int)DefaultQuality()), 0, 2);
            FrameRate = PlayerPrefs.GetInt(Key + "fps", 60) >= 60 ? 60 : 30;
            ControlScale = Mathf.Clamp(PlayerPrefs.GetFloat(Key + "scale", 1f), MinScale, MaxScale);
            ControlOpacity = Mathf.Clamp(PlayerPrefs.GetFloat(Key + "opacity", 0.85f), MinOpacity, 1f);
            LeftHanded = PlayerPrefs.GetInt(Key + "lefty", 0) == 1;
            Language = PlayerPrefs.GetString(Key + "language", DefaultLanguage());
            if (Loc.IndexOf(Language) < 0) Language = "en";
            _loaded = true;
        }

        public static void EnsureLoaded()
        {
            if (!_loaded) Load();
        }

        static void Save()
        {
            PlayerPrefs.SetInt(Key + "quality", (int)Quality);
            PlayerPrefs.SetInt(Key + "fps", FrameRate);
            PlayerPrefs.SetFloat(Key + "scale", ControlScale);
            PlayerPrefs.SetFloat(Key + "opacity", ControlOpacity);
            PlayerPrefs.SetInt(Key + "lefty", LeftHanded ? 1 : 0);
            PlayerPrefs.SetString(Key + "language", Language);
            PlayerPrefs.Save();
        }

        /// <summary>Puts what can be applied globally into effect.</summary>
        public static void Apply()
        {
            int levels = QualitySettings.names.Length;
            if (levels > 0)
            {
                // Low, Medium and High spread across whatever levels the project defines.
                int level = Mathf.RoundToInt((int)Quality / 2f * (levels - 1));
                if (QualitySettings.GetQualityLevel() != level)
                    QualitySettings.SetQualityLevel(level, true);
            }
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = FrameRate;
        }

        public static void SetQuality(Graphics q) { Quality = q; Commit(); }
        public static void SetFrameRate(int fps) { FrameRate = fps >= 60 ? 60 : 30; Commit(); }
        public static void SetControlScale(float s) { ControlScale = Mathf.Clamp(s, MinScale, MaxScale); Commit(); }
        public static void SetControlOpacity(float a) { ControlOpacity = Mathf.Clamp(a, MinOpacity, 1f); Commit(); }
        public static void SetLeftHanded(bool on) { LeftHanded = on; Commit(); }
        public static void SetHaptics(bool on) { Haptics.Wanted = on; Commit(); }
        public static void SetLanguage(string code)
        {
            Language = Loc.IndexOf(code) >= 0 ? code : "en";
            Commit();
        }

        static void Commit()
        {
            _loaded = true;
            Save();
            Apply();
            // The words first, so a screen redrawing on Changed already reads the new language.
            Loc.Use(Language);
            Changed?.Invoke();
        }

        public static void ResetAll()
        {
            foreach (string k in new[] { "quality", "fps", "scale", "opacity", "lefty", "language" })
                PlayerPrefs.DeleteKey(Key + k);
            Load();
            Commit();
        }

        static Graphics DefaultQuality() =>
            SystemInfo.systemMemorySize >= 6000 ? Graphics.High :
            SystemInfo.systemMemorySize >= 3500 ? Graphics.Medium : Graphics.Low;

        static string DefaultLanguage() => Loc.FromSystem(Application.systemLanguage);
    }
}
