using GulagRunners.Game;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GulagRunners.GameEditor.UiPackInstaller;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// Builds the loading screen into the menu: the arena's own picture full-bleed, the two
    /// runners face to face across a stamped VS, the arena's name, the real load bar and a
    /// tip. Sits over the search screen and under the screen fade.
    /// </summary>
    public static class LoadingBuilder
    {
        public const string RootName = "Loading UI";

        static UiArt A;
        static Color C(string key) => A.Colour(key, Color.white);
        static Sprite S(string key) => A.Get(key);

        public static string Build(string scenePath, UiArt art)
        {
            A = art;
            Scene scene = OpenMenu(scenePath);
            // Over the search (10) and the menu screens, under ScreenFade (32000).
            GameObject rootGo = Overlay(scene, RootName, art, 200, out CanvasGroup group, out RectTransform sheet, false);
            LoadingScreen screen = rootGo.AddComponent<LoadingScreen>();
            screen.art = art;
            screen.group = group;
            screen.search = FindInScene<MatchSearch>(scene);
            screen.director = FindInScene<MenuDirector>(scene);

            // ---- the arena
            RectTransform back = Fill(Rect("Picture frame", rootGo.transform));
            back.SetAsFirstSibling();
            Image black = back.gameObject.AddComponent<Image>();
            black.color = C("scrim");
            black.raycastTarget = true;
            Sprite first = S("loading.Arena_Forest");
            Image pic = Img("Picture", back, first != null ? first : S("bg.hall"));
            pic.type = Image.Type.Simple;
            Fill(pic.rectTransform);
            AspectRatioFitter fit = pic.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = pic.sprite != null ? pic.sprite.rect.width / pic.sprite.rect.height : 16f / 9f;
            screen.picture = pic;
            Image low = Img("Shade", back, S("shade.bottom"));
            low.type = Image.Type.Simple;
            RectTransform lr = low.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = new Vector2(1f, 0.62f);
            lr.offsetMin = lr.offsetMax = Vector2.zero;
            Fill(Img("Vignette", back, S("vignette")).rectTransform);

            // ---- face to face
            RectTransform vs = Pin(Rect("Versus", sheet), new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(1400f, 150f));
            Side(vs, true, screen);
            Side(vs, false, screen);
            TextMeshProUGUI stamp = Txt("VS", vs, "VS", A.display, 110, C("amber"));
            RectTransform sr = stamp.rectTransform;
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0.5f, 0.5f);
            sr.anchoredPosition = new Vector2(0f, -4f);
            sr.sizeDelta = new Vector2(220f, 150f);
            sr.localEulerAngles = new Vector3(0f, 0f, -7f);
            stamp.outlineColor = new Color32(14, 15, 16, 255);
            stamp.outlineWidth = 0.18f;
            screen.versus = sr;

            // ---- the arena's name, bottom left
            RectTransform foot = Rect("Foot", sheet);
            foot.anchorMin = Vector2.zero;
            foot.anchorMax = new Vector2(1f, 0f);
            foot.pivot = new Vector2(0.5f, 0f);
            foot.offsetMin = new Vector2(80f, 40f);
            foot.offsetMax = new Vector2(-80f, 360f);

            Image tag = Img("Tag", foot, S("tag.paper"));
            At(tag.rectTransform, 0, 0, 150, 40).localEulerAngles = new Vector3(0f, 0f, 2f);
            Fill(Txt("Label", tag.transform, "Arena", A.bold, 22, C("ink")).rectTransform, 0, 0, 0, 2);
            screen.arenaName = Txt("Arena", foot, "The forest", A.display, 104, C("text"), TextAlignmentOptions.Left);
            At(screen.arenaName.rectTransform, -4, 34, 1400, 128);

            // ---- the load
            screen.phase = Txt("Phase", foot, "Loading the arena", A.bold, 26, C("muted"), TextAlignmentOptions.Left);
            At(screen.phase.rectTransform, 0, 178, 900, 36);
            RectTransform pr = Txt("Percent", foot, "0%", A.display, 30, C("text"), TextAlignmentOptions.Right, false).rectTransform;
            pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(1f, 1f);
            pr.anchoredPosition = new Vector2(0f, -174f);
            pr.sizeDelta = new Vector2(200f, 40f);
            screen.percent = pr.GetComponent<TMP_Text>();

            Image track = Img("Bar", foot, S("track"));
            RectTransform tr = track.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.anchoredPosition = new Vector2(0f, -222f);
            tr.sizeDelta = new Vector2(0f, 22f);
            RectTransform inner = Fill(Rect("Inner", tr), 3, 3, 3, 3);
            Image fill = Img("Fill", inner, S("fill"));
            RectTransform fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = new Vector2(0.3f, 1f);
            fr.offsetMin = fr.offsetMax = Vector2.zero;
            screen.barFill = fr;

            Image tipTag = Img("Tip tag", foot, S("tag.paper"));
            At(tipTag.rectTransform, 0, 270, 80, 36);
            Fill(Txt("Label", tipTag.transform, "Tip", A.bold, 20, C("ink")).rectTransform, 0, 0, 0, 2);
            screen.tip = Txt("Tip", foot, "", A.body, 22, C("text"), TextAlignmentOptions.Left, false);
            At(screen.tip.rectTransform, 100, 268, 1500, 40);

            rootGo.SetActive(true);
            Save(scene);
            string missing = screen.search == null ? " -- no MatchSearch in the scene, so it will never show" : "";
            return $"built '{RootName}' in {scene.name}{missing}";
        }

        static void Side(RectTransform vs, bool mine, LoadingScreen screen)
        {
            Image plate = Img(mine ? "You" : "Them", vs, S("card.free"));
            RectTransform pr = plate.rectTransform;
            pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(mine ? 0f : 1f, 0.5f);
            pr.anchoredPosition = Vector2.zero;
            pr.sizeDelta = new Vector2(560f, 130f);

            Image rank = null;
            if (mine)
            {
                rank = Pic("Rank", plate.transform, S("rank.silver"));
                RectTransform rr = rank.rectTransform;
                rr.anchorMin = rr.anchorMax = rr.pivot = new Vector2(0f, 0.5f);
                rr.anchoredPosition = new Vector2(18f, 0f);
                rr.sizeDelta = new Vector2(100f, 100f);
            }

            TextAlignmentOptions side = mine ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
            float inset = mine ? 136f : 36f;     // from the left; 36 from the right either way
            TextMeshProUGUI name = Txt("Name", plate.transform, mine ? "You" : "Them", A.display, 40, C("text"), side, false);
            RectTransform nr = name.rectTransform;
            nr.anchorMin = new Vector2(0f, 1f);
            nr.anchorMax = new Vector2(1f, 1f);
            nr.pivot = new Vector2(0.5f, 1f);
            nr.offsetMin = new Vector2(inset, -76f);
            nr.offsetMax = new Vector2(-36f, -18f);
            name.enableAutoSizing = true;
            name.fontSizeMin = 24;
            name.fontSizeMax = 40;

            RectTransform row = Rect("Trophies", plate.transform);
            row.anchorMin = new Vector2(0f, 0f);
            row.anchorMax = new Vector2(1f, 0f);
            row.pivot = new Vector2(0.5f, 0f);
            row.offsetMin = new Vector2(inset, 16f);
            row.offsetMax = new Vector2(-36f, 54f);
            TextMeshProUGUI count = Txt("Count", row, "0", A.display, 30, C("amber"), side, false);
            Fill(count.rectTransform, mine ? 44 : 0, 0, mine ? 0 : 44, 0);
            Image cup = Pic("Cup", row, S("icon.cup"));
            RectTransform cr = cup.rectTransform;
            cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(mine ? 0f : 1f, 0.5f);
            cr.anchoredPosition = Vector2.zero;
            cr.sizeDelta = new Vector2(38f, 38f);

            if (mine)
            {
                screen.you = name;
                screen.youTrophies = count;
                screen.youRank = rank;
            }
            else
            {
                screen.them = name;
                screen.themTrophies = count;
            }
        }
    }
}
