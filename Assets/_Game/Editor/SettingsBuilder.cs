using GulagRunners.Game;
using TMPro;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GulagRunners.GameEditor.UiPackInstaller;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// Builds the settings screen into the menu: graphics and language on the left, the
    /// touch controls on the right, credits at the foot. Two panels side by side, no tabs --
    /// there are few enough settings that a tab would only hide one of them.
    /// </summary>
    public static class SettingsBuilder
    {
        public const string RootName = "Settings UI";
        const float PanelW = 900f, PanelH = 760f, Gap = 40f;

        static UiArt A;
        static Color C(string key) => A.Colour(key, Color.white);
        static Sprite S(string key) => A.Get(key);

        public static string Build(string scenePath, UiArt art)
        {
            A = art;
            Scene scene = OpenMenu(scenePath);
            GameObject rootGo = Overlay(scene, RootName, art, 60, out CanvasGroup group, out RectTransform sheet);
            SettingsScreen screen = rootGo.AddComponent<SettingsScreen>();
            screen.art = art;
            screen.group = group;
            screen.sheet = sheet;

            TitleBar(sheet, art, "Settings", "Changes apply at once and stay on this phone.", screen.Close);

            RectTransform body = Pin(Rect("Body", sheet), new Vector2(0.5f, 1f), new Vector2(0f, -140f),
                                     new Vector2(PanelW * 2f + Gap, PanelH));
            RectTransform left = Panel(body, "Graphics panel", 0f);
            RectTransform right = Panel(body, "Controls panel", PanelW + Gap);

            // ---- graphics
            Header(left, "Graphics", "glyph.gear", 34);
            Label(left, "Quality", 116);
            screen.quality = Segments(left, 116, new[] { "Low", "Medium", "High" }, screen.SetQuality);
            Label(left, "Frame rate", 206);
            screen.frameRate = Segments(left, 206, new[] { "30", "60" }, screen.SetFrameRate);
            Hint(left, "High looks best. Low and 30 save battery on older phones.", 276);

            // ---- language
            Header(left, "Language", "icon.scroll", 356);
            Label(left, "Interface", 438);
            screen.language = Stepper(left, 438, screen.StepLanguage, out screen.languageName);

            // ---- credits
            Header(left, "Credits", "icon.banner", 540);
            TextMeshProUGUI credits = Txt("Credits", left,
                "Icons: game-icons.net by Lorc, Delapouite, Skoll and Willdabeast, under CC BY 3.0.\n" +
                "Fonts: Oswald and Rubik, under the SIL Open Font License.",
                A.body, 17, C("faint"), TextAlignmentOptions.TopLeft, false);
            credits.textWrappingMode = TextWrappingModes.Normal;
            At(credits.rectTransform, 40, 612, PanelW - 80f, 110);

            // ---- controls
            Header(right, "Controls", "icon.sprint", 34);
            Label(right, "Button size", 116);
            screen.scale = SliderRow(right, 116, GameSettings.MinScale, GameSettings.MaxScale, out screen.scaleValue);
            UnityEventTools.AddPersistentListener(screen.scale.onValueChanged, screen.ScaleChanged);
            Label(right, "Button opacity", 206);
            screen.opacity = SliderRow(right, 206, GameSettings.MinOpacity, 1f, out screen.opacityValue);
            UnityEventTools.AddPersistentListener(screen.opacity.onValueChanged, screen.OpacityChanged);
            Label(right, "Left-handed", 296);
            screen.leftHanded = Switch(right, 296, screen.ToggleLeftHanded);
            Hint(right, "The stick goes right and the buttons go left.", 366);
            Label(right, "Vibration", 436);
            screen.haptics = Switch(right, 436, screen.ToggleHaptics);

            Button reset = Btn("Reset", right, art, "btn.secondary", "Reset to defaults", 24, C("text"));
            At((RectTransform)reset.transform, 40, PanelH - 124f, 360, 80);
            Wire(reset, screen.ResetAll);

            rootGo.SetActive(false);
            Save(scene);
            return $"built '{RootName}' in {scene.name}";
        }

        static RectTransform Panel(RectTransform body, string name, float x)
        {
            Image p = Img(name, body, S("panel"));
            return At(p.rectTransform, x, 0, PanelW, PanelH);
        }

        static void Header(RectTransform panel, string text, string icon, float y)
        {
            At(Pic("Icon", panel, S(icon), C("amber")).rectTransform, 40, y, 44, 44);
            At(Txt("Header", panel, text, A.display, 32, C("amber"), TextAlignmentOptions.Left).rectTransform,
               98, y - 2, 600, 48);
            At(Img("Rule", panel, null, new Color(1f, 1f, 1f, 0.07f)).rectTransform, 40, y + 56, PanelW - 80f, 2);
        }

        static void Label(RectTransform panel, string text, float y) =>
            At(Txt("Label", panel, text, A.bold, 26, C("text"), TextAlignmentOptions.Left).rectTransform,
               40, y + 8, 300, 48);

        static void Hint(RectTransform panel, string text, float y) =>
            At(Txt("Hint", panel, text, A.body, 17, C("muted"), TextAlignmentOptions.Left, false).rectTransform,
               40, y, PanelW - 80f, 26);

        /// <summary>Plates in a row on the right of the panel, each calling `pick(i)`.</summary>
        static SettingsScreen.Choice Segments(RectTransform panel, float y, string[] words,
                                              UnityEngine.Events.UnityAction<int> pick)
        {
            const float right = 40f, h = 64f, gap = 8f;
            float w = words.Length == 2 ? 230f : 150f;
            float x = PanelW - right - words.Length * w - (words.Length - 1) * gap;
            SettingsScreen.Choice c = new SettingsScreen.Choice
            {
                plates = new Image[words.Length],
                labels = new TMP_Text[words.Length],
            };
            for (int i = 0; i < words.Length; i++)
            {
                Image plate = Img(words[i], panel, S(i == 0 ? "seg.on" : "seg.off"), null, true);
                At(plate.rectTransform, x + i * (w + gap), y, w, h);
                // Not upper-cased: "Українська" reads as a word, and the stencil face is
                // already all-caps in spirit.
                TextMeshProUGUI t = Txt("Label", plate.transform, words[i], A.display, 24, C("muted"),
                                        TextAlignmentOptions.Center, words[i].Length > 0 && words[i][0] < 0x400);
                Fill(t.rectTransform, 0, 0, 0, 4);
                Wire(Press(plate.gameObject, plate), pick, i);
                c.plates[i] = plate;
                c.labels[i] = t;
            }
            return c;
        }

        /// <summary>Arrows either side of a readout: one tap per language, round the list.</summary>
        static SettingsScreen.Choice Stepper(RectTransform panel, float y, UnityEngine.Events.UnityAction<int> step,
                                             out TMP_Text readout)
        {
            const float right = 40f, h = 64f, gap = 8f, arrow = 72f, plate = 300f;
            float x = PanelW - right - arrow * 2f - plate - gap * 2f;
            Button back = IconBtn("Previous", panel, A, "btn.secondary", "glyph.arrow-left", C("text"), 30);
            At((RectTransform)back.transform, x, y, arrow, h);
            Wire(back, step, -1);
            Image middle = Img("Language", panel, S("seg.on"));
            At(middle.rectTransform, x + arrow + gap, y, plate, h);
            // Each language in its own name and its own letters, never translated.
            readout = Txt("Name", middle.transform, "English", A.display, 26, C("amberInk"),
                          TextAlignmentOptions.Center, false);
            Fill(readout.rectTransform, 8, 0, 8, 4);
            Button next = IconBtn("Next", panel, A, "btn.secondary", "glyph.arrow-right", C("text"), 30);
            At((RectTransform)next.transform, x + arrow + plate + gap * 2f, y, arrow, h);
            Wire(next, step, 1);
            return new SettingsScreen.Choice
            {
                plates = new[] { (Image)back.targetGraphic, (Image)next.targetGraphic },
                labels = new TMP_Text[0],
            };
        }

        static Slider SliderRow(RectTransform panel, float y, float min, float max, out TMP_Text value)
        {
            RectTransform row = At(Rect("Slider", panel), 380, y + 10, 360, 44);
            Slider s = row.gameObject.AddComponent<Slider>();
            Image track = Img("Track", row, S("track"));
            RectTransform tr = track.rectTransform;
            tr.anchorMin = new Vector2(0f, 0.5f);
            tr.anchorMax = new Vector2(1f, 0.5f);
            tr.sizeDelta = new Vector2(0f, 20f);
            tr.anchoredPosition = Vector2.zero;

            RectTransform area = Rect("Fill Area", row);
            area.anchorMin = new Vector2(0f, 0.5f);
            area.anchorMax = new Vector2(1f, 0.5f);
            area.sizeDelta = new Vector2(-4f, 16f);
            area.anchoredPosition = Vector2.zero;
            Image fill = Img("Fill", area, S("fill"));
            fill.rectTransform.sizeDelta = Vector2.zero;

            RectTransform slide = Rect("Handle Slide Area", row);
            Fill(slide, 22, 0, 22, 0);
            Image knob = Img("Handle", slide, S("knob"), null, true);
            knob.type = Image.Type.Simple;
            knob.rectTransform.sizeDelta = new Vector2(56f, 56f);

            s.fillRect = fill.rectTransform;
            s.handleRect = knob.rectTransform;
            s.targetGraphic = knob;
            s.direction = Slider.Direction.LeftToRight;
            s.minValue = min;
            s.maxValue = max;
            s.value = 1f;

            value = Txt("Value", panel, "100%", A.display, 28, C("text"), TextAlignmentOptions.Right, false);
            At(value.rectTransform, PanelW - 180f, y + 6, 140, 48);
            return s;
        }

        static SettingsScreen.Toggle Switch(RectTransform panel, float y, UnityEngine.Events.UnityAction flip)
        {
            Image track = Img("Switch", panel, S("switch.off"), null, true);
            At(track.rectTransform, PanelW - 40f - 112f, y + 6, 112, 56);
            Image knob = Img("Knob", track.transform, S("knob"));
            knob.type = Image.Type.Simple;
            RectTransform kr = knob.rectTransform;
            kr.anchorMin = kr.anchorMax = kr.pivot = new Vector2(0.5f, 0.5f);
            kr.sizeDelta = new Vector2(48f, 48f);
            kr.anchoredPosition = new Vector2(-28f, 0f);
            TextMeshProUGUI state = Txt("State", panel, "Off", A.display, 24, C("faint"), TextAlignmentOptions.Right);
            At(state.rectTransform, PanelW - 40f - 112f - 120f, y + 10, 104, 48);
            Wire(Press(track.gameObject, track), flip);
            return new SettingsScreen.Toggle { track = track, knob = kr, state = state, travel = 28f };
        }
    }
}
