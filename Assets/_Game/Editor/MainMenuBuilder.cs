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
    /// Builds the main menu over the cell: the nameplate and the rank (which opens the trophy
    /// road) top left, the purse and the settings top right, the shop, the inventory and the
    /// contracts bottom left, PLAY bottom right. The middle stays open for the fighter.
    ///
    /// It becomes MenuUI's home panel, and the old menu's own blocks are switched off
    /// (not deleted: the contracts sheet and MenuUI itself still live there).
    /// </summary>
    public static class MainMenuBuilder
    {
        public const string CanvasName = "Main Menu Canvas";
        public const string RootName = "Home";
        const string CatalogueAsset = "Assets/_Game/Shop/Cosmetics.asset";
        static readonly string[] OldBlocks = { "League", "Purse", "Name plate", "Play", "Corner", "Contracts" };

        static UiArt A;
        static Color C(string key) => A.Colour(key, Color.white);
        static Sprite S(string key) => A.Get(key);

        public static string Build(string scenePath, UiArt art)
        {
            A = art;
            Scene scene = OpenMenu(scenePath);
            MenuUI ui = FindInScene<MenuUI>(scene);
            string screens = MenuScreensBuilder.Build(scene, art);

            GameObject canvasGo = Overlay(scene, CanvasName, art, 20, out CanvasGroup cg, out RectTransform sheetIn, false);
            cg.alpha = 1f;
            cg.blocksRaycasts = true;
            Object.DestroyImmediate(sheetIn.gameObject);

            RectTransform home = Fill(Rect(RootName, canvasGo.transform));
            home.gameObject.AddComponent<CanvasGroup>();
            home.gameObject.AddComponent<PanelRise>();
            MainMenuScreen screen = home.gameObject.AddComponent<MainMenuScreen>();
            screen.art = art;
            screen.menu = ui;
            screen.road = FindInScene<TrophyRoadScreen>(scene);
            screen.settings = FindInScene<SettingsScreen>(scene);
            screen.shop = FindInScene<ShopScreen>(scene);
            screen.friends = FindInScene<FriendsScreen>(scene);
            screen.squads = FindInScene<SquadQueue>(scene);
            screen.catalogue = AssetDatabase.LoadAssetAtPath<CosmeticCatalogue>(CatalogueAsset);

            // A soft dark at the top and the bottom, so type reads over any wall of the cell.
            Image top = Img("Top shade", home, S("shade.bottom"));
            top.type = Image.Type.Simple;
            RectTransform tr = top.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f);
            tr.anchorMax = Vector2.one;
            tr.pivot = new Vector2(0.5f, 0.5f);
            tr.sizeDelta = new Vector2(0f, 260f);
            tr.anchoredPosition = new Vector2(0f, -130f);
            tr.localScale = new Vector3(1f, -1f, 1f);     // the bottom shade, upside down
            Image low = Img("Bottom shade", home, S("shade.bottom"));
            low.type = Image.Type.Simple;
            RectTransform lr = low.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = new Vector2(1f, 0f);
            lr.pivot = new Vector2(0.5f, 0f);
            lr.sizeDelta = new Vector2(0f, 320f);
            lr.anchoredPosition = Vector2.zero;

            Who(home, screen);
            Purse(home, screen);
            Corner(home, screen);
            Play(home, screen);

            string retired = "";
            if (ui != null)
            {
                Undo.RecordObject(ui, "Build the main menu");
                ui.homePanel = home.gameObject;
                EditorUtility.SetDirty(ui);
                int off = 0;
                foreach (string name in OldBlocks)
                {
                    Transform t = FindChild(ui.transform, name);
                    if (t != null && t.gameObject != home.gameObject && !t.IsChildOf(home)) { t.gameObject.SetActive(false); off++; }
                }
                retired = $"; {off} block(s) of the old menu switched off";
            }
            Save(scene);
            string missing = (screen.road == null ? " no trophy road;" : "") + (screen.settings == null ? " no settings;" : "")
                             + (screen.shop == null ? " no shop;" : "") + (ui == null ? " no MenuUI, PLAY does nothing;" : "");
            return $"built '{RootName}' as the menu's home, with {screens}{retired}" + (missing.Length > 0 ? " --" + missing : "");
        }

        // ------------------------------------------------------------------ top left: who and where

        static void Who(RectTransform home, MainMenuScreen screen)
        {
            RectTransform np = (RectTransform)Nameplate(home, A, 40, 32).transform;
            np.localScale = new Vector3(1.2f, 1.2f, 1f);
            screen.plate = np.GetComponent<NameplateView>();
            Image hit = np.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            hit.raycastTarget = true;
            Wire(Press(np.gameObject, hit), screen.OpenProfile);

            Image card = Img("Rank", home, S("card.free"), null, true);
            RectTransform cr = At(card.rectTransform, 40, 150, 428, 150);
            screen.rankEmblem = Pic("Emblem", cr, S("rank.silver"));
            At(screen.rankEmblem.rectTransform, 14, 14, 112, 112);
            screen.rankName = Txt("Name", cr, "Silver II", A.display, 32, C("text"), TextAlignmentOptions.Left);
            At(screen.rankName.rectTransform, 136, 14, 270, 40);
            At(Pic("Cup", cr, S("icon.cup")).rectTransform, 136, 58, 36, 36);
            screen.trophies = Txt("Trophies", cr, "0", A.display, 32, C("amber"), TextAlignmentOptions.Left, false);
            At(screen.trophies.rectTransform, 178, 54, 200, 42);

            Image track = Img("Bar", cr, S("track"));
            At(track.rectTransform, 136, 104, 270, 14);
            RectTransform inner = Fill(Rect("Inner", track.rectTransform), 2, 2, 2, 2);
            Image fill = Img("Fill", inner, S("fill"));
            RectTransform fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = new Vector2(0.4f, 1f);
            fr.offsetMin = fr.offsetMax = Vector2.zero;
            screen.rankFill = fr;
            screen.toNext = Txt("Next", cr, "360 to Gold", A.bold, 15, C("muted"), TextAlignmentOptions.Left);
            At(screen.toNext.rectTransform, 136, 120, 270, 22);

            Image tag = Img("Road tag", cr, S("tag.paper"));
            RectTransform tg = tag.rectTransform;
            tg.anchorMin = tg.anchorMax = tg.pivot = new Vector2(1f, 1f);
            tg.anchoredPosition = new Vector2(-12f, 18f);
            tg.sizeDelta = new Vector2(150f, 34f);
            tg.localEulerAngles = new Vector3(0f, 0f, 3f);
            Fill(Txt("Label", tag.transform, "Trophy road", A.bold, 17, C("ink")).rectTransform, 0, 0, 0, 2);

            Image dot = Img("Waiting", cr, S("dot.reached"), C("danger"));
            dot.type = Image.Type.Simple;
            RectTransform dr = dot.rectTransform;
            dr.anchorMin = dr.anchorMax = dr.pivot = new Vector2(1f, 1f);
            dr.anchoredPosition = new Vector2(14f, 30f);
            dr.sizeDelta = new Vector2(40f, 40f);
            screen.roadCount = Txt("Count", dr, "1", A.display, 20, Color.white, TextAlignmentOptions.Center, false);
            Fill(screen.roadCount.rectTransform, 0, 0, 0, 2);
            screen.roadDot = dot.gameObject;
            dot.gameObject.SetActive(false);

            Wire(Press(card.gameObject, card), screen.OpenRoad);
        }

        // ------------------------------------------------------------------ top right: the purse

        static void Purse(RectTransform home, MainMenuScreen screen)
        {
            Button gear = IconBtn("Settings", home, A, "btn.secondary", "glyph.gear", C("text"), 40);
            Pin((RectTransform)gear.transform, new Vector2(1f, 1f), new Vector2(-40f, -30f), new Vector2(76f, 76f));
            Wire(gear, screen.OpenSettings);

            screen.crystals = Wallet(home, A, "Crystals", "icon.crystals", -136f, 36f);
            screen.gold = Wallet(home, A, "Gold", "icon.coins", -386f, 36f);
            foreach (TMP_Text t in new[] { screen.crystals, screen.gold })
            {
                RectTransform pill = (RectTransform)t.transform.parent;
                // The "+" sits inside the pill's right end; the amount steps left for it.
                t.rectTransform.sizeDelta = new Vector2(118f, 46f);
                Image plus = Pic("Plus", pill, S("glyph.plus"), C("amber"));
                Pin(plus.rectTransform, new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(26f, 26f));
                Image hit = pill.GetComponent<Image>();
                hit.raycastTarget = true;
                Wire(Press(pill.gameObject, hit), screen.OpenTreasury);
            }
        }

        // ------------------------------------------------------------------ bottom left

        static void Corner(RectTransform home, MainMenuScreen screen)
        {
            (string name, string icon, UnityEngine.Events.UnityAction call)[] buttons =
            {
                ("Shop", "icon.shop", screen.OpenShop),
                ("Inventory", "icon.bag", screen.OpenInventory),
                ("Contracts", "icon.scroll", screen.OpenContracts),
                ("Friends", "icon.person", screen.OpenFriends),
            };
            for (int i = 0; i < buttons.Length; i++)
            {
                Image b = Img(buttons[i].name, home, S("btn.secondary"), null, true);
                RectTransform br = b.rectTransform;
                br.anchorMin = br.anchorMax = br.pivot = Vector2.zero;
                br.anchoredPosition = new Vector2(40f + i * 196f, 40f);
                br.sizeDelta = new Vector2(180f, 150f);
                Image icon = Pic("Icon", br, S(buttons[i].icon));
                Pin(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(76f, 76f));
                TextMeshProUGUI label = Txt("Label", br, buttons[i].name, A.display, 24, C("text"));
                Pin(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(170f, 34f));
                label.enableAutoSizing = true;
                label.fontSizeMin = 16;
                label.fontSizeMax = 24;
                if (buttons[i].name == "Contracts")
                {
                    Image tag = Img("Count", br, S("tag.paper"));
                    RectTransform tg = tag.rectTransform;
                    tg.anchorMin = tg.anchorMax = tg.pivot = new Vector2(1f, 1f);
                    tg.anchoredPosition = new Vector2(10f, 14f);
                    tg.sizeDelta = new Vector2(70f, 34f);
                    tg.localEulerAngles = new Vector3(0f, 0f, -4f);
                    screen.contracts = Txt("Label", tag.transform, "0/3", A.bold, 18, C("ink"), TextAlignmentOptions.Center, false);
                    Fill(screen.contracts.rectTransform, 0, 0, 0, 2);
                }
                if (buttons[i].name == "Friends")
                {
                    // Requests and invites waiting: the same red dot as the road's.
                    Image dot = Img("Waiting", br, S("dot.reached"), C("danger"));
                    dot.type = Image.Type.Simple;
                    RectTransform dr = dot.rectTransform;
                    dr.anchorMin = dr.anchorMax = dr.pivot = new Vector2(1f, 1f);
                    dr.anchoredPosition = new Vector2(12f, 12f);
                    dr.sizeDelta = new Vector2(40f, 40f);
                    screen.friendsCount = Txt("Count", dr, "1", A.display, 20, Color.white, TextAlignmentOptions.Center, false);
                    Fill(screen.friendsCount.rectTransform, 0, 0, 0, 2);
                    screen.friendsDot = dot.gameObject;
                    dot.gameObject.SetActive(false);
                }
                Wire(Press(b.gameObject, b), buttons[i].call);
            }
        }

        // ------------------------------------------------------------------ bottom right: PLAY

        static void Play(RectTransform home, MainMenuScreen screen)
        {
            Image play = Img("Play", home, S("btn.primary"), null, true);
            RectTransform pr = play.rectTransform;
            pr.anchorMin = pr.anchorMax = new Vector2(1f, 0f);
            pr.pivot = new Vector2(0.5f, 0.5f);
            pr.sizeDelta = new Vector2(460f, 160f);
            pr.anchoredPosition = new Vector2(-40f - 230f, 40f + 80f);
            TextMeshProUGUI word = Txt("Label", pr, "Play", A.display, 84, C("amberInk"));
            Fill(word.rectTransform, 90, 0, 0, 10);
            Image glyph = Pic("Glyph", pr, S("glyph.play"), C("amberInk"));
            Pin(glyph.rectTransform, new Vector2(0f, 0.5f), new Vector2(48f, 4f), new Vector2(64f, 64f));
            glyph.rectTransform.pivot = new Vector2(0f, 0.5f);
            Wire(Press(play.gameObject, play), screen.Play);
            screen.playButton = pr;

            // The mode tag is a switch: one on one, or two on two with whoever is looking.
            Image tag = Img("Mode", home, S("tag.paper"), null, true);
            RectTransform tg = tag.rectTransform;
            tg.anchorMin = tg.anchorMax = tg.pivot = new Vector2(1f, 0f);
            tg.anchoredPosition = new Vector2(-60f, 214f);
            tg.sizeDelta = new Vector2(280f, 46f);
            tg.localEulerAngles = new Vector3(0f, 0f, -2f);
            screen.mode = Txt("Label", tag.transform, "Ranked  1 v 1", A.bold, 20, C("ink"), TextAlignmentOptions.Center);
            Fill(screen.mode.rectTransform, 0, 0, 40, 2);
            Image swap = Pic("Swap", tag.transform, S("glyph.chevron-right"), C("ink"));
            Pin(swap.rectTransform, new Vector2(1f, 0.5f), new Vector2(-24f, 0f), new Vector2(24f, 24f));
            Wire(Press(tag.gameObject, tag), screen.ToggleMode);
        }

        static Transform FindChild(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name && t != root) return t;
            return null;
        }
    }
}
