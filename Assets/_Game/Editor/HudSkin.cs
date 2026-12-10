using System.Collections.Generic;
using System.IO;
using GulagRunners.Game;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GulagRunners.GameEditor.UiPackInstaller;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// The HUD pack's installer. Puts the pack's sprites into the HUD's sprite list (the
    /// item icons and everything else the pack does not draw stay as they are), rebuilds
    /// the HUD in every arena with HudBuilder, gives the touch controls what the settings
    /// need (ControlLayout and a CanvasGroup each) and dresses the result screen in the
    /// same steel, with the trophies counting on it.
    /// </summary>
    public static class HudSkin
    {
        const string SetName = "HUD Sprites";

        public static string Build(UiArt art, string spritesDir)
        {
            UiSpriteSet set = FindSet();
            if (set == null) return $"no UiSpriteSet called '{SetName}' -- open Build the combat HUD once to make it";

            int put = 0;
            foreach (UiArt.Entry e in art.sprites)
                if (e != null && e.sprite != null && e.key.StartsWith("hud/"))
                {
                    set.Put(e.key, e.sprite);
                    put++;
                }
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();

            // Held by PATH, not by reference. Saving the list and opening scenes can reimport it,
            // and a reference taken before that points at an object Unity has since destroyed --
            // which is how the last install lost the HUD.
            string setPath = AssetDatabase.GetAssetPath(set), setName = set.name;
            List<string> done = new List<string>();
            foreach (string path in Arenas())
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include) == null) continue;
                UiSpriteSet fresh = AssetDatabase.LoadAssetAtPath<UiSpriteSet>(setPath);
                UiArt live = AssetDatabase.LoadAssetAtPath<UiArt>(ArtPath);
                if (live != null) art = live;
                int found = HudBuilder.BuildHeadless(fresh != null ? fresh : set, out int needed);
                // A HUD with no art still builds -- grey boxes in the right places -- so an
                // empty list has to be said out loud, or the log reads "rebuilt" over it.
                if (found == 0)
                    throw new System.InvalidOperationException(
                        $"{scene.name}: the HUD found none of its {needed} sprites in '{setName}'");
                HudView view = Object.FindFirstObjectByType<HudView>(FindObjectsInactive.Include);
                if (view == null) continue;
                Controls(view);
                TopBar(view, art);
                Result(view, art);
                Type(scene, art);
                Lock(art);
                Save(scene);
                done.Add($"{scene.name} ({found}/{needed} sprites)");
            }
            return $"{put} HUD sprites in '{setName}'; rebuilt in {done.Count} arena(s): {string.Join(", ", done)}";
        }

        static UiSpriteSet FindSet()
        {
            UiSpriteSet any = null;
            foreach (string guid in AssetDatabase.FindAssets("t:UiSpriteSet"))
            {
                UiSpriteSet s = AssetDatabase.LoadAssetAtPath<UiSpriteSet>(AssetDatabase.GUIDToAssetPath(guid));
                if (s == null) continue;
                if (s.name == SetName) return s;
                if (any == null && s.Has("hud/bar/frame")) any = s;
            }
            return any;
        }

        internal static IEnumerable<string> Arenas()
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
                if (s.enabled && Path.GetFileName(s.path).StartsWith("Arena_") && seen.Add(s.path)) yield return s.path;
            foreach (string guid in AssetDatabase.FindAssets("t:Scene Arena_", new[] { "Assets/Scenes" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(p).StartsWith("Arena_") && seen.Add(p)) yield return p;
            }
        }

        /// <summary>The sticks and buttons, each under a CanvasGroup the opacity setting can turn.</summary>
        static void Controls(HudView view)
        {
            ControlLayout layout = view.GetComponent<ControlLayout>();
            if (layout == null) layout = view.gameObject.AddComponent<ControlLayout>();
            layout.controls.Clear();
            foreach (VirtualJoystick j in view.GetComponentsInChildren<VirtualJoystick>(true))
                Add(layout, (RectTransform)j.transform);
            foreach (Graphic g in new[] { view.aim.ring, view.action.ring, view.jump.ring })
                if (g != null) Add(layout, g.rectTransform);
            EditorUtility.SetDirty(layout);
        }

        static void Add(ControlLayout layout, RectTransform rt)
        {
            if (rt == null || layout.controls.Contains(rt)) return;
            layout.controls.Add(rt);
            if (rt.GetComponent<CanvasGroup>() == null) rt.gameObject.AddComponent<CanvasGroup>();
        }

        // ------------------------------------------------------------------ the result screen

        /// <summary>
        /// The result panel's content, rebuilt: MatchResultView stays where it is (NetMatch
        /// and the recorder hold it), everything under it is replaced by the animated screen.
        /// </summary>
        static void Result(HudView hud, UiArt art)
        {
            MatchResultView rv = Object.FindFirstObjectByType<MatchResultView>(FindObjectsInactive.Include);
            if (rv == null)
            {
                ResultBuilder.Build(null);
                rv = Object.FindFirstObjectByType<MatchResultView>(FindObjectsInactive.Include);
            }
            if (rv == null) return;

            Transform root = rv.transform;
            // Last under the HUD canvas, so the sticks and the top bar draw under it.
            root.SetAsLastSibling();
            for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
            Clean(rv.HeadlineChanged);
            Clean(rv.ScoreChanged);
            Clean(rv.Shown);
            Clean(rv.Hidden);
            MatchRecorder rec = Object.FindFirstObjectByType<MatchRecorder>(FindObjectsInactive.Include);
            if (rec != null) { Clean(rec.GoldChanged); Clean(rec.LeagueChanged); }
            Fill((RectTransform)root);

            ResultScreen screen = root.GetComponent<ResultScreen>();
            if (screen == null) screen = root.gameObject.AddComponent<ResultScreen>();
            screen.art = art;
            screen.match = rv.match != null ? rv.match : Object.FindFirstObjectByType<MatchState>(FindObjectsInactive.Include);
            screen.recorder = rec;
            screen.road = AssetDatabase.LoadAssetAtPath<GulagRunners.Meta.TrophyRoad>("Assets/_Game/Shop/TrophyRoad.asset");

            RectTransform frame = Fill(Rect("Screen", root));
            screen.group = frame.gameObject.AddComponent<CanvasGroup>();
            Image dim = Img("Dim", frame, null, new Color(0.02f, 0.025f, 0.03f, 0.88f), true);
            Fill(dim.rectTransform);
            Button skip = Press(dim.gameObject, dim);
            skip.transition = Selectable.Transition.None;
            Object.DestroyImmediate(dim.GetComponent<UiPress>());
            Wire(skip, screen.Skip);
            Image vig = Img("Vignette", frame, art.Get("vignette"));
            Fill(vig.rectTransform);
            RectTransform shake = Fill(Rect("Shake", frame));
            screen.shake = shake;

            // ---- the stamp and the score
            screen.stamp = Pic("Stamp", shake, art.Get("stamp.victory"));
            Pin(screen.stamp.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(680f, 210f));
            screen.score = Txt("Score", shake, "2 — 1", art.display, 76, art.Colour("text", Color.white), TextAlignmentOptions.Center, false);
            Pin(screen.score.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -246f), new Vector2(300f, 84f));
            screen.youName = Txt("You", shake, "You", art.display, 34, art.Colour("text", Color.white), TextAlignmentOptions.Right, false);
            RectTransform yn = Pin(screen.youName.rectTransform, new Vector2(0.5f, 1f), new Vector2(-170f, -258f), new Vector2(560f, 46f));
            yn.pivot = new Vector2(1f, 1f);
            screen.themName = Txt("Them", shake, "Them", art.display, 34, art.Colour("muted", Color.grey), TextAlignmentOptions.Left, false);
            RectTransform tn = Pin(screen.themName.rectTransform, new Vector2(0.5f, 1f), new Vector2(170f, -258f), new Vector2(560f, 46f));
            tn.pivot = new Vector2(0f, 1f);
            screen.youPips = Pips(shake, art, "You marks", -170f, true);
            screen.themPips = Pips(shake, art, "Their marks", 170f, false);

            // ---- the trophies
            RectTransform tb = Block(shake, "Trophies", new Vector2(-330f, -70f), out RectTransform ti);
            screen.trophyBlock = tb;
            Fill(Img("Plate", ti, art.Get("panel")).rectTransform);
            screen.rank = Pic("Rank", ti, art.Get("rank.silver"));
            At(screen.rank.rectTransform, 24, 40, 150, 150);
            At(Txt("Caption", ti, "Trophies", art.bold, 16, art.Colour("faint", Color.grey), TextAlignmentOptions.Left).rectTransform, 196, 14, 300, 22);
            screen.rankName = Txt("Rank name", ti, "Silver II", art.display, 32, art.Colour("text", Color.white), TextAlignmentOptions.Left);
            At(screen.rankName.rectTransform, 196, 34, 400, 42);
            At(Pic("Cup", ti, art.Get("icon.cup")).rectTransform, 196, 86, 44, 44);
            screen.trophies = Txt("Count", ti, "0", art.display, 52, art.Colour("amber", Color.white), TextAlignmentOptions.Left, false);
            At(screen.trophies.rectTransform, 248, 76, 220, 62);
            screen.delta = Txt("Change", ti, "+0", art.display, 40, art.Colour("claimed", Color.green), TextAlignmentOptions.Right, false);
            At(screen.delta.rectTransform, 430, 82, 166, 50);
            Image track = Img("Bar", ti, art.Get("track"));
            At(track.rectTransform, 196, 160, 400, 18);
            RectTransform inner = Fill(Rect("Inner", track.rectTransform), 2, 2, 2, 2);
            Image fill = Img("Fill", inner, art.Get("fill"));
            RectTransform fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = new Vector2(0.4f, 1f);
            fr.offsetMin = fr.offsetMax = Vector2.zero;
            screen.rankFill = fr;
            screen.toNext = Txt("Next", ti, "", art.bold, 18, art.Colour("muted", Color.grey), TextAlignmentOptions.Left);
            At(screen.toNext.rectTransform, 196, 186, 400, 26);
            screen.rankStamp = Pic("Rank stamp", ti, art.Get("stamp.rankup"));
            At(screen.rankStamp.rectTransform, 250, 206, 340, 110);
            screen.rankStamp.gameObject.SetActive(false);

            // ---- the gold
            RectTransform gb = Block(shake, "Gold", new Vector2(330f, -70f), out RectTransform gi);
            screen.goldBlock = gb;
            Fill(Img("Plate", gi, art.Get("panel")).rectTransform);
            At(Pic("Coin", gi, art.Get("icon.coins")).rectTransform, 24, 16, 34, 34);
            At(Txt("Header", gi, "Gold earned", art.display, 26, art.Colour("amber", Color.white), TextAlignmentOptions.Left).rectTransform, 66, 14, 300, 36);
            screen.contracts = Txt("Contracts", gi, "Contracts 0/3", art.bold, 17, art.Colour("muted", Color.grey), TextAlignmentOptions.Right);
            At(screen.contracts.rectTransform, 340, 20, 256, 26);
            RectTransform list = At(Rect("Rows", gi), 24, 58, 572, 200);
            VerticalLayoutGroup v = list.gameObject.AddComponent<VerticalLayoutGroup>();
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            v.spacing = 2f;
            screen.rows = new RectTransform[5];
            screen.rowLabel = new TMP_Text[5];
            screen.rowAmount = new TMP_Text[5];
            for (int i = 0; i < 5; i++)
            {
                RectTransform row = Rect($"Row {i + 1}", list);
                row.gameObject.AddComponent<CanvasGroup>();
                LayoutElement le = row.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 38f;
                RectTransform ri = Fill(Rect("Inner", row));
                screen.rowLabel[i] = Txt("Label", ri, "Match", art.bold, 22, art.Colour("text", Color.white), TextAlignmentOptions.Left);
                Fill(screen.rowLabel[i].rectTransform, 0, 0, 160, 0);
                Image coin = Pic("Coin", ri, art.Get("icon.coins"));
                Pin(coin.rectTransform, new Vector2(1f, 0.5f), new Vector2(-118f, 0f), new Vector2(28f, 28f));
                screen.rowAmount[i] = Txt("Amount", ri, "+0", art.display, 26, art.Colour("amber", Color.white), TextAlignmentOptions.Right, false);
                Pin(screen.rowAmount[i].rectTransform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(110f, 36f));
                screen.rows[i] = row;
            }
            At(Img("Rule", gi, null, new Color(1f, 1f, 1f, 0.1f)).rectTransform, 24, 260, 572, 2);
            At(Txt("Total label", gi, "Total", art.display, 24, art.Colour("text", Color.white), TextAlignmentOptions.Left).rectTransform, 24, 264, 200, 32);
            At(Pic("Coin", gi, art.Get("icon.coins")).rectTransform, 424, 266, 30, 30);
            screen.total = Txt("Total", gi, "0", art.display, 32, art.Colour("amber", Color.white), TextAlignmentOptions.Right, false);
            At(screen.total.rectTransform, 460, 260, 136, 38);

            // ---- the trophy road, and the way out
            Image nudge = Img("Road nudge", shake, art.Get("tag.paper"));
            Pin(nudge.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(660f, 46f));
            nudge.rectTransform.localEulerAngles = new Vector3(0f, 0f, -1.5f);
            screen.roadText = Txt("Label", nudge.transform, "", art.bold, 20, art.Colour("ink", Color.black));
            Fill(screen.roadText.rectTransform, 0, 0, 0, 2);
            screen.roadNudge = nudge.gameObject;

            RectTransform buttons = Pin(Rect("Buttons", shake), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(720f, 96f));
            buttons.gameObject.AddComponent<CanvasGroup>();
            screen.buttons = buttons;
            Button rematch = Btn("Rematch", buttons, art, "btn.primary", "Rematch", 34, art.Colour("amberInk", Color.black));
            At((RectTransform)rematch.transform, 0, 0, 390, 96);
            Wire(rematch, rv.Rematch);
            Button menu = Btn("Menu", buttons, art, "btn.secondary", "Menu", 30, art.Colour("text", Color.white));
            At((RectTransform)menu.transform, 410, 0, 310, 96);
            Wire(menu, rv.ToMenu);

            UnityEditor.Events.UnityEventTools.AddPersistentListener(rv.Shown, screen.Play);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(rv.Hidden, screen.Hide);
            if (rec != null) UnityEditor.Events.UnityEventTools.AddPersistentListener(rv.Hidden, rec.Rearm);
            rv.panel = root.gameObject;
            EditorUtility.SetDirty(rv);
            EditorUtility.SetDirty(screen);
            root.gameObject.SetActive(false);
        }

        /// <summary>A block that slides: a CanvasGroup on the outside, everything inside "Inner".</summary>
        static RectTransform Block(RectTransform parent, string name, Vector2 at, out RectTransform inner)
        {
            RectTransform b = Pin(Rect(name, parent), new Vector2(0.5f, 0.5f), at, new Vector2(620f, 300f));
            b.gameObject.AddComponent<CanvasGroup>();
            inner = Fill(Rect("Inner", b));
            return b;
        }

        static Image[] Pips(RectTransform parent, UiArt art, string name, float x, bool mine)
        {
            RectTransform row = Pin(Rect(name, parent), new Vector2(0.5f, 1f), new Vector2(x, -308f), new Vector2(5 * 40f, 36f));
            row.pivot = new Vector2(mine ? 1f : 0f, 1f);
            HorizontalLayoutGroup h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = mine ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            h.spacing = 6f;
            h.childControlWidth = h.childControlHeight = false;
            h.reverseArrangement = mine;
            Image[] pips = new Image[5];
            for (int i = 0; i < 5; i++)
            {
                pips[i] = Img($"Mark {i + 1}", row, art.Get("dot.locked"));
                pips[i].type = Image.Type.Simple;
                pips[i].rectTransform.sizeDelta = new Vector2(34f, 34f);
            }
            return pips;
        }

        /// <summary>Takes off listeners whose target is gone or is one of the old labels.</summary>
        static void Clean(UnityEngine.Events.UnityEventBase ev)
        {
            if (ev == null) return;
            for (int i = ev.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                Object target = ev.GetPersistentTarget(i);
                if (target == null || target is MenuLabel || target is ResultScreen || target is MatchRecorder)
                    UnityEditor.Events.UnityEventTools.RemovePersistentListener(ev, i);
            }
        }

        // ------------------------------------------------------------------ the top bar

        const float DesignW = 1920f, Readout = 0.85f;     // HudBuilder's sheet and its readout scale

        /// <summary>
        /// What turns the bars into the yard's: a riveted plate behind each fighter's bar and
        /// name with their rank patch at the outer end, and one behind the clock and the round.
        /// Laid behind HudBuilder's own pieces, on its own grid, so nothing it built moves.
        /// </summary>
        static void TopBar(HudView view, UiArt art)
        {
            Transform bar = view.transform.Find("Top Bar");
            if (bar == null) return;
            foreach (string old in new[] { "Plate / P1", "Plate / P2", "Plate / Clock", "Squad / Mate", "Squad / Foe" })
            {
                Transform t = bar.Find(old);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }

            Image p1 = Plate(bar, art, "Plate / P1", 36, 16, 586, 156, 0f);
            Image p2 = Plate(bar, art, "Plate / P2", DesignW - 36 - 586, 16, 586, 156, 1f);
            Image clock = Plate(bar, art, "Plate / Clock", 792, 14, 336, 150, 0.5f);
            clock.transform.SetSiblingIndex(0);
            p2.transform.SetSiblingIndex(0);
            p1.transform.SetSiblingIndex(0);

            HudRanks ranks = view.GetComponent<HudRanks>();
            if (ranks == null) ranks = view.gameObject.AddComponent<HudRanks>();
            ranks.art = art;
            ranks.view = view;
            ranks.left = Patch(p1.rectTransform, art, true);
            ranks.right = Patch(p2.rectTransform, art, false);
            EditorUtility.SetDirty(ranks);

            view.mateRow = Mate(bar, art, view, "Squad / Mate", 36, true);
            view.foeRow = Mate(bar, art, view, "Squad / Foe", DesignW - 36 - 586, false);
            EditorUtility.SetDirty(view);
        }

        /// <summary>
        /// Two on two's second fighter of a side, on a slim plate under the side's own: the
        /// name at the outer end like the main one's, a short bar towards the middle that
        /// drains the same way, and a knockout tag over it. Hidden until HudView is told
        /// the match is a squad one.
        /// </summary>
        static HudMate Mate(Transform parent, UiArt art, HudView view, string name, float fx, bool left)
        {
            const float w = 586f, h = 66f, top = 16f + 156f + 6f;
            float k = Readout;
            Image plate = Plate(parent, art, name, fx, top, w, h, left ? 0f : 1f);
            plate.color = new Color(1f, 1f, 1f, 0.86f);
            RectTransform pr = plate.rectTransform;

            // Inside the plate, measured from its outer end so the right one is a mirror.
            float X(float x, float width) => (left ? x : w - x - width) * k;

            Image mainFrame = view.bar1 != null ? view.bar1.frame as Image : null;
            Image mainFill = view.bar1 != null ? view.bar1.fill as Image : null;
            Sprite frameSprite = mainFrame != null ? mainFrame.sprite : art.Get("hud/bar/frame");
            Sprite fillSprite = mainFill != null ? mainFill.sprite : art.Get("hud/bar/fill");

            HudMate row = new HudMate { root = plate.gameObject };

            TextMeshProUGUI label = Txt("Name", pr, "RUNNER", art.display, 24f * k, art.Colour("text", Color.white),
                                        left ? TextAlignmentOptions.Left : TextAlignmentOptions.Right, false);
            label.overflowMode = TextOverflowModes.Ellipsis;
            At(label.rectTransform, X(22f, 214f), 14f * k, 214f * k, 38f * k);
            row.name = label;

            const float barW = 318f, barH = 26f, inset = 5f;
            Image frame = Img("Health", pr, frameSprite);
            frame.type = Image.Type.Sliced;
            RectTransform fr = At(frame.rectTransform, X(248f, barW), 20f * k, barW * k, barH * k);
            Image fill = Img("Fill", fr, fillSprite);
            fill.type = Image.Type.Sliced;
            RectTransform fl = fill.rectTransform;
            fl.anchorMin = fl.anchorMax = new Vector2(left ? 0f : 1f, 1f);
            fl.pivot = new Vector2(left ? 0f : 1f, 1f);
            fl.sizeDelta = new Vector2(barW - inset * 2f, barH - inset * 2f) * k;
            fl.anchoredPosition = new Vector2(left ? inset : -inset, -inset) * k;
            row.bar = new HudBar { frame = frame, fill = fill, fillRect = fl };

            TextMeshProUGUI down = Txt("Down", fr, "KNOCKOUT", art.display, 20f * k, art.Colour("danger", Color.red));
            Fill(down.rectTransform);
            down.gameObject.SetActive(false);
            row.down = down;

            plate.gameObject.SetActive(false);
            return row;
        }

        static Image Plate(Transform parent, UiArt art, string name, float fx, float fy, float w, float h, float anchorX)
        {
            Image img = Img(name, parent, art.Get("panel"), new Color(1f, 1f, 1f, 0.92f));
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(anchorX, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w, h) * Readout;
            rt.anchoredPosition = new Vector2(fx - anchorX * DesignW, -fy) * Readout;
            return img;
        }

        static Image Patch(RectTransform plate, UiArt art, bool left)
        {
            Image img = Pic("Rank", plate, art.Get("rank.silver"));
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(left ? 0f : 1f, 1f);
            rt.anchoredPosition = new Vector2(left ? 10f : -10f, -14f) * Readout;
            rt.sizeDelta = new Vector2(86f, 86f) * Readout;
            return img;
        }

        /// <summary>
        /// Every label in the arena in the stencil face: the HUD's names and clock, the round
        /// countdown, the network notices, the round opening. The result screen set its own.
        /// </summary>
        static void Type(Scene scene, UiArt art)
        {
            if (art.display == null) return;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (t.GetComponentInParent<ResultScreen>(true) != null) continue;
                    t.font = art.display;
                    EditorUtility.SetDirty(t);
                }
        }

        /// <summary>The lock panel: white chamfered plates the view tints, nuts for pips, the icon family's glyphs.</summary>
        internal static void Lock(UiArt art)
        {
            PuzzleView pv = Object.FindFirstObjectByType<PuzzleView>(FindObjectsInactive.Include);
            if (pv == null) return;
            Sprite plate = art.Get("rarity");
            if (pv.plateFace != null) Sliced(pv.plateFace, plate);
            foreach (Image f in pv.optionFaces) if (f != null) Sliced(f, plate);
            foreach (Image p in pv.pips)
                if (p != null) { p.sprite = art.Get("hud/pip"); p.type = Image.Type.Simple; p.preserveAspect = true; }
            foreach (Image m in pv.optionMarks) if (m != null) Picture(m, art.Get("glyph.check"));
            pv.rune = art.Get("glyph.key");
            pv.turnLeft = art.Get("glyph.arrow-left");
            pv.turnRight = art.Get("glyph.arrow-right");
            pv.gear = art.Get("glyph.gear");
            foreach (Image g in pv.optionGlyphs) if (g != null) { g.type = Image.Type.Simple; g.preserveAspect = true; }
            EditorUtility.SetDirty(pv);
        }

        static void Sliced(Image img, Sprite s)
        {
            if (s == null) return;
            img.sprite = s;
            img.type = s.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.color = Color.white;
        }

        static void Picture(Image img, Sprite s)
        {
            if (s == null) return;
            img.sprite = s;
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
            img.color = Color.white;
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
