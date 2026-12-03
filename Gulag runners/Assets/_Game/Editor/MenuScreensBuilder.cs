using GulagRunners.Game;
using GulagRunners.Meta;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GulagRunners.GameEditor.UiPackInstaller;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// The menu's two smaller screens, in the yard's style: the day's contracts (MenuUI's
    /// dailies panel) and the player's profile (its profile panel). Built before the main
    /// menu, which opens them.
    /// </summary>
    public static class MenuScreensBuilder
    {
        const string CatalogueAsset = "Assets/_Game/Shop/Cosmetics.asset";

        static UiArt A;
        static Color C(string key) => A.Colour(key, Color.white);
        static Sprite S(string key) => A.Get(key);

        public static string Build(Scene scene, UiArt art)
        {
            A = art;
            MenuUI ui = FindInScene<MenuUI>(scene);
            ContractsScreen contracts = Contracts(scene, ui);
            ProfileScreen profile = Profile(scene, ui);
            if (ui != null)
            {
                Undo.RecordObject(ui, "Build the menu screens");
                ui.dailiesPanel = contracts.gameObject;
                ui.profilePanel = profile.gameObject;
                EditorUtility.SetDirty(ui);
            }
            return "contracts and profile" + (ui == null ? " (no MenuUI to open them)" : "");
        }

        // ------------------------------------------------------------------ contracts

        static ContractsScreen Contracts(Scene scene, MenuUI ui)
        {
            RectTransform panel = MenuPanel(scene, "Contracts Canvas", "Contracts UI", A, 45, true);
            ContractsScreen screen = panel.gameObject.AddComponent<ContractsScreen>();
            screen.art = A;
            screen.menu = ui;
            TitleBar(panel, A, "Contracts", $"Three a day, {Purse.PerDaily} gold each. They are done by playing -- nothing to claim.", screen.Close);

            screen.earned = Txt("Earned", panel, "0 / 120", A.display, 30, C("amber"), TextAlignmentOptions.Right, false);
            Pin(screen.earned.rectTransform, new Vector2(1f, 1f), new Vector2(-96f, -44f), new Vector2(260f, 44f));
            Image coin = Pic("Coin", panel, S("icon.coins"));
            Pin(coin.rectTransform, new Vector2(1f, 1f), new Vector2(-40f, -46f), new Vector2(44f, 44f));

            const float w = 500f, h = 470f, gap = 40f;
            RectTransform row = Pin(Rect("Sheets", panel), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(3 * w + 2 * gap, h));
            screen.sheets = new ContractsScreen.Sheet[Dailies.Count];
            float[] tilt = { -1.5f, 1f, -0.5f };
            for (int i = 0; i < Dailies.Count; i++)
            {
                Image paper = Img($"Contract {i + 1}", row, S("tag.paper"));
                RectTransform pr = At(paper.rectTransform, i * (w + gap), 0, w, h);
                pr.localEulerAngles = new Vector3(0f, 0f, tilt[i % tilt.Length]);
                // Taped up, not floating.
                Image tape = Pic("Tape", pr, S("tape"));
                RectTransform tt = tape.rectTransform;
                tt.anchorMin = tt.anchorMax = tt.pivot = new Vector2(0.5f, 1f);
                tt.anchoredPosition = new Vector2(0f, 14f);
                tt.sizeDelta = new Vector2(150f, 44f);
                tt.localEulerAngles = new Vector3(0f, 0f, i % 2 == 0 ? 4f : -3f);

                At(Pic("Icon", pr, S("icon.contract"), C("ink")).rectTransform, 30, 44, 56, 56);
                At(Txt("No", pr, $"Contract No. {i + 1}", A.bold, 20, C("ink"), TextAlignmentOptions.Left).rectTransform, 98, 52, 360, 30);
                ContractsScreen.Sheet sh = new ContractsScreen.Sheet();
                sh.title = Txt("Task", pr, "Task", A.display, 34, C("ink"), TextAlignmentOptions.TopLeft);
                At(sh.title.rectTransform, 30, 120, w - 60f, 150);
                sh.title.textWrappingMode = TextWrappingModes.Normal;
                sh.title.enableAutoSizing = true;
                sh.title.fontSizeMin = 20;
                sh.title.fontSizeMax = 34;
                sh.progress = Txt("Progress", pr, "Not yet", A.display, 40, C("ink"), TextAlignmentOptions.Left, false);
                At(sh.progress.rectTransform, 30, 292, 300, 50);
                Image track = Img("Bar", pr, S("track"));
                At(track.rectTransform, 30, 350, w - 60f, 20);
                RectTransform inner = Fill(Rect("Inner", track.rectTransform), 3, 3, 3, 3);
                Image fill = Img("Fill", inner, S("fill"));
                sh.fill = fill.rectTransform;
                sh.fill.anchorMin = Vector2.zero;
                sh.fill.anchorMax = new Vector2(0.4f, 1f);
                sh.fill.offsetMin = sh.fill.offsetMax = Vector2.zero;
                At(Pic("Coin", pr, S("icon.coins")).rectTransform, 30, 392, 44, 44);
                sh.reward = Txt("Reward", pr, "+40", A.display, 34, C("ink"), TextAlignmentOptions.Left, false);
                At(sh.reward.rectTransform, 82, 388, 200, 48);
                Image stamp = Pic("Done", pr, S("stamp.done"));
                RectTransform st = stamp.rectTransform;
                st.anchorMin = st.anchorMax = st.pivot = new Vector2(0.5f, 0.5f);
                st.anchoredPosition = new Vector2(70f, -40f);
                st.sizeDelta = new Vector2(280f, 150f);
                st.localEulerAngles = new Vector3(0f, 0f, 8f);
                sh.stamp = stamp.gameObject;
                screen.sheets[i] = sh;
            }

            // ---- the week, and the clock
            Image band = Img("Streak", panel, S("panel"));
            Pin(band.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(3 * w + 2 * gap, 130f));
            RectTransform br = band.rectTransform;
            br.pivot = new Vector2(0.5f, 0f);
            At(Pic("Calendar", br, S("icon.calendar")).rectTransform, 30, 30, 70, 70);
            At(Txt("Header", br, "Days in a row", A.display, 26, C("amber"), TextAlignmentOptions.Left).rectTransform, 116, 22, 400, 36);
            screen.streakText = Txt("Line", br, "", A.bold, 20, C("muted"), TextAlignmentOptions.Left);
            At(screen.streakText.rectTransform, 116, 64, 640, 30);
            screen.streak = new Image[7];
            for (int d = 0; d < 7; d++)
            {
                Image nut = Img($"Day {d + 1}", br, S("dot.locked"));
                nut.type = Image.Type.Simple;
                At(nut.rectTransform, 820 + d * 84, 32, 64, 64);
                At(Txt("N", nut.transform, (d + 1).ToString(), A.display, 22, C("text"), TextAlignmentOptions.Center, false).rectTransform,
                   0, 70, 64, 26);
                screen.streak[d] = nut;
            }
            screen.clock = Txt("Clock", panel, "", A.bold, 22, C("muted"), TextAlignmentOptions.Center, false);
            Pin(screen.clock.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(800f, 34f));

            panel.gameObject.SetActive(false);
            return screen;
        }

        // ------------------------------------------------------------------ profile

        static readonly string[] Ranks = { "bronze", "silver", "gold", "platinum", "diamond", "master", "grandmaster", "champion" };

        static ProfileScreen Profile(Scene scene, MenuUI ui)
        {
            RectTransform panel = MenuPanel(scene, "Profile Canvas", "Profile UI", A, 46, true);
            ProfileScreen screen = panel.gameObject.AddComponent<ProfileScreen>();
            screen.art = A;
            screen.menu = ui;
            screen.shop = FindInScene<ShopScreen>(scene);
            screen.catalogue = AssetDatabase.LoadAssetAtPath<CosmeticCatalogue>(CatalogueAsset);
            TitleBar(panel, A, "Profile", "Your record in the yard.", screen.Close);

            RectTransform body = Pin(Rect("Body", panel), new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(1720f, 820f));

            // ---- left: who
            Image left = Img("Who", body, S("panel"));
            RectTransform lr = At(left.rectTransform, 0, 0, 640, 560);
            RectTransform np = (RectTransform)Nameplate(lr, A, 40, 40).transform;
            np.localScale = new Vector3(1.6f, 1.6f, 1f);
            screen.plate = np.GetComponent<NameplateView>();
            Button edit = Btn("Edit", lr, A, "btn.secondary", "Edit nameplate", 24, C("text"), "glyph.gear");
            At((RectTransform)edit.transform, 40, 200, 560, 76);
            Wire(edit, screen.EditPlate);
            screen.rank = Pic("Rank", lr, S("rank.silver"));
            At(screen.rank.rectTransform, 40, 300, 200, 200);
            screen.rankName = Txt("Rank name", lr, "Silver II", A.display, 40, C("text"), TextAlignmentOptions.Left);
            At(screen.rankName.rectTransform, 260, 320, 360, 50);
            At(Pic("Cup", lr, S("icon.cup")).rectTransform, 260, 384, 50, 50);
            screen.trophies = Txt("Trophies", lr, "0", A.display, 52, C("amber"), TextAlignmentOptions.Left, false);
            At(screen.trophies.rectTransform, 318, 374, 300, 64);
            screen.best = Txt("Best", lr, "Best 0", A.bold, 22, C("muted"), TextAlignmentOptions.Left);
            At(screen.best.rectTransform, 260, 446, 360, 30);

            // ---- right: the record
            Image right = Img("Record", body, S("panel"));
            RectTransform rr = At(right.rectTransform, 680, 0, 1040, 560);
            At(Pic("Icon", rr, S("icon.histogram")).rectTransform, 40, 32, 48, 48);
            At(Txt("Header", rr, "Record", A.display, 32, C("amber"), TextAlignmentOptions.Left).rectTransform, 100, 30, 400, 48);
            string[] labels = { "Matches", "Wins", "Win rate", "Days in a row", "Collection", "Trophy road" };
            string[] icons = { "icon.swords", "icon.medal", "icon.cup", "icon.calendar", "icon.bag", "icon.banner" };
            screen.stats = new TMP_Text[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                float x = 40 + (i % 3) * 330, y = 110 + (i / 3) * 210;
                Image tile = Img(labels[i], rr, S("tile.free"));
                RectTransform tr = At(tile.rectTransform, x, y, 310, 190);
                At(Pic("Icon", tr, S(icons[i])).rectTransform, 20, 20, 52, 52);
                At(Txt("Label", tr, labels[i], A.bold, 20, C("muted"), TextAlignmentOptions.Left).rectTransform, 84, 30, 210, 30);
                screen.stats[i] = Txt("Value", tr, "0", A.display, 52, C("text"), TextAlignmentOptions.Left, false);
                At(screen.stats[i].rectTransform, 20, 92, 270, 70);
                screen.stats[i].enableAutoSizing = true;
                screen.stats[i].fontSizeMin = 24;
                screen.stats[i].fontSizeMax = 52;
            }

            // ---- the ladder
            Image strip = Img("Ladder", body, S("panel"));
            RectTransform sr = At(strip.rectTransform, 0, 590, 1720, 220);
            screen.ladder = new Image[Ranks.Length];
            for (int i = 0; i < Ranks.Length; i++)
            {
                Image r = Pic(Ranks[i], sr, S("rank." + Ranks[i]));
                RectTransform rt = r.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(70 + i * 206, -26f);
                rt.sizeDelta = new Vector2(110f, 110f);
                At(Txt("Name", sr, Ranks[i], A.bold, 18, C("text"), TextAlignmentOptions.Center).rectTransform, 40 + i * 206, 140, 170, 26);
                At(Txt("Floor", sr, Trophies.Floors[i].ToString("N0"), A.display, 20, C("muted"), TextAlignmentOptions.Center, false)
                   .rectTransform, 40 + i * 206, 168, 170, 28);
                screen.ladder[i] = r;
            }
            Image you = Img("You", sr, S("tag.paper"));
            RectTransform yr = you.rectTransform;
            yr.anchorMin = yr.anchorMax = new Vector2(0f, 1f);
            yr.pivot = new Vector2(0f, 0.5f);
            yr.anchoredPosition = new Vector2(70f, -8f);
            yr.sizeDelta = new Vector2(110f, 30f);
            Fill(Txt("Label", yr, "You", A.bold, 18, C("ink")).rectTransform, 0, 0, 0, 2);
            screen.you = yr;

            panel.gameObject.SetActive(false);
            return screen;
        }
    }
}
