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
            string search = BuildSearch(scene, art);
            // Over the search (100) and the menu screens, under ScreenFade (32000).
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
            return $"built '{RootName}' and {search} in {scene.name}{missing}";
        }

        // ------------------------------------------------------------------ the search

        /// <summary>
        /// The search screen, redrawn on the object MatchSearch already lives on: its old
        /// children go, its events are pointed at the new screen, and the search itself --
        /// and everything that references it -- is left exactly where it was.
        /// </summary>
        static string BuildSearch(Scene scene, UiArt art)
        {
            MatchSearch ms = FindInScene<MatchSearch>(scene);
            if (ms == null) return "no search (no MatchSearch in the menu)";
            Transform root = ms.transform;
            Canvas canvas = root.GetComponent<Canvas>();
            if (canvas == null) return "no search (MatchSearch is not on a canvas)";
            canvas.sortingOrder = SearchBuilder.SearchOrder;

            for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
            MenuBackdrop old = root.GetComponent<MenuBackdrop>();
            if (old != null) Object.DestroyImmediate(old);
            ms.backdrop = null;
            foreach (UnityEngine.Events.UnityEventBase ev in new UnityEngine.Events.UnityEventBase[]
                     { ms.phaseChanged, ms.detailChanged, ms.barFilled, ms.tipChanged, ms.shownChanged })
                for (int i = ev.GetPersistentEventCount() - 1; i >= 0; i--)
                    UnityEditor.Events.UnityEventTools.RemovePersistentListener(ev, i);

            SearchScreen screen = root.GetComponent<SearchScreen>();
            if (screen == null) screen = root.gameObject.AddComponent<SearchScreen>();
            screen.art = art;
            screen.search = ms;
            RectTransform frame = Fill(Rect("Screen", root));
            screen.group = frame.gameObject.AddComponent<CanvasGroup>();
            Image dim = Img("Dim", frame, null, new Color(0.02f, 0.025f, 0.03f, 0.78f), true);
            Fill(dim.rectTransform);
            Fill(Img("Vignette", frame, S("vignette")).rectTransform);

            RectTransform mid = Pin(Rect("Middle", frame), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(900f, 560f));
            Image tag = Img("Mode", mid, S("tag.paper"));
            At(tag.rectTransform, 330, 0, 240, 40).localEulerAngles = new Vector3(0f, 0f, -2f);
            Fill(Txt("Label", tag.transform, "Ranked  1 v 1", A.bold, 20, C("ink")).rectTransform, 0, 0, 0, 2);

            // A ring of nuts round a stopwatch: one walks round while nobody is found.
            RectTransform dial = At(Rect("Dial", mid), 330, 60, 240, 240);
            At(Pic("Watch", dial, S("icon.stopwatch")).rectTransform, 70, 66, 100, 100);
            screen.clock = Txt("Clock", dial, "0:00", A.display, 30, C("text"), TextAlignmentOptions.Center, false);
            At(screen.clock.rectTransform, 40, 176, 160, 40);
            screen.ring = new Image[12];
            for (int i = 0; i < 12; i++)
            {
                float a = Mathf.PI / 2f - i * Mathf.PI * 2f / 12f;
                Image nut = Img($"Nut {i + 1}", dial, S("dot.locked"));
                nut.type = Image.Type.Simple;
                RectTransform nr = nut.rectTransform;
                nr.anchorMin = nr.anchorMax = nr.pivot = new Vector2(0.5f, 0.5f);
                nr.anchoredPosition = new Vector2(Mathf.Cos(a) * 112f, Mathf.Sin(a) * 112f);
                nr.sizeDelta = new Vector2(34f, 34f);
                screen.ring[i] = nut;
            }

            screen.phase = Txt("Phase", mid, "Searching", A.display, 64, C("text"));
            At(screen.phase.rectTransform, 0, 318, 900, 76);
            screen.detail = Txt("Detail", mid, "", A.body, 22, C("muted"), TextAlignmentOptions.Center, false);
            At(screen.detail.rectTransform, 0, 396, 900, 32);
            Image track = Img("Bar", mid, S("track"));
            At(track.rectTransform, 100, 450, 700, 22);
            RectTransform inner = Fill(Rect("Inner", track.rectTransform), 3, 3, 3, 3);
            Image fill = Img("Fill", inner, S("fill"));
            RectTransform fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = new Vector2(0f, 1f);
            fr.offsetMin = fr.offsetMax = Vector2.zero;
            screen.barFill = fr;

            Button cancel = Btn("Cancel", frame, art, "btn.secondary", "Cancel", 28, C("text"), "glyph.x");
            Pin((RectTransform)cancel.transform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(320f, 84f));
            Wire(cancel, screen.Cancel);
            screen.cancel = cancel.gameObject;

            Image tipTag = Img("Tip tag", frame, S("tag.paper"));
            Pin(tipTag.rectTransform, new Vector2(0.5f, 0f), new Vector2(-620f, 62f), new Vector2(80f, 36f));
            Fill(Txt("Label", tipTag.transform, "Tip", A.bold, 20, C("ink")).rectTransform, 0, 0, 0, 2);
            screen.tip = Txt("Tip", frame, "", A.body, 22, C("text"), TextAlignmentOptions.Left, false);
            Pin(screen.tip.rectTransform, new Vector2(0.5f, 0f), new Vector2(150f, 62f), new Vector2(1440f, 40f));

            UnityEditor.Events.UnityEventTools.AddPersistentListener(ms.phaseChanged, screen.Phase);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(ms.detailChanged, screen.Detail);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(ms.barFilled, screen.Bar);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(ms.tipChanged, screen.Tip);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(ms.shownChanged, screen.Shown);
            UnityEditor.EditorUtility.SetDirty(ms);
            return "the search screen";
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
