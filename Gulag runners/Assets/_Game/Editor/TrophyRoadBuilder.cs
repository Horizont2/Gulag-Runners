using GulagRunners.Game;
using GulagRunners.Meta;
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
    /// Builds the trophy road screen into the menu scene from a UI pack's art. Everything is
    /// made here, in the editor -- all fifty columns -- so the screen at runtime only sets state.
    /// Layout is in reference pixels (1920 x 1080, Expand): the rank panel keeps to the left and
    /// the road takes whatever width the phone has.
    /// </summary>
    public static class TrophyRoadBuilder
    {
        public const string RootName = "Trophy Road UI";
        const string RoadAsset = "Assets/_Game/Shop/TrophyRoad.asset";
        const string CatalogueAsset = "Assets/_Game/Shop/Cosmetics.asset";

        const float CardW = 200f, CardH = 236f, Step = 224f, X0 = 40f;
        const float PremiumY = 70f, LineY = 384f, FreeY = 466f, ContentH = 720f;

        static UiArt A;
        static Color C(string key) => A.Colour(key, Color.white);
        static Sprite S(string key) => A.Get(key);

        public static string Build(string scenePath, UiArt art)
        {
            A = art;
            TrophyRoad road = AssetDatabase.LoadAssetAtPath<TrophyRoad>(RoadAsset);
            CosmeticCatalogue catalogue = AssetDatabase.LoadAssetAtPath<CosmeticCatalogue>(CatalogueAsset);
            if (road == null || catalogue == null)
                return $"stopped: {RoadAsset} or {CatalogueAsset} is missing";

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject old = FindInScene(scene, RootName);
            if (old != null) Object.DestroyImmediate(old);

            // ---- the canvas, over the menu
            GameObject rootGo = new GameObject(RootName, typeof(RectTransform), typeof(Canvas),
                                               typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup))
            { layer = 5 };
            SceneManager.MoveGameObjectToScene(rootGo, scene);
            Canvas canvas = rootGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            CanvasScaler scaler = rootGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            CanvasGroup group = rootGo.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            TrophyRoadScreen screen = rootGo.AddComponent<TrophyRoadScreen>();
            screen.road = road;
            screen.catalogue = catalogue;
            screen.art = art;
            screen.group = group;
            Transform root = rootGo.transform;

            // ---- backdrop
            RectTransform back = Fill(Rect("Backdrop", root));
            Image hall = Img("Hall", back, S("bg.hall"), null, true);
            Fill(hall.rectTransform);
            AspectRatioFitter fit = hall.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            Sprite hs = S("bg.hall");
            fit.aspectRatio = hs != null ? hs.rect.width / hs.rect.height : 16f / 9f;
            Fill(Img("Shade", back, S("shade")).rectTransform);
            Fill(Img("Vignette", back, S("vignette")).rectTransform);

            RectTransform sheet = Fill(Rect("Sheet", root));
            screen.sheet = sheet;

            // ---- top bar
            Image backBtn = Img("Back", sheet, S("btn.secondary"), null, true);
            At(backBtn.rectTransform, 40, 28, 72, 72);
            Centre(Img("Glyph", backBtn.transform, S("glyph.arrow-left"), C("text")).rectTransform, 34);
            Wire(Press(backBtn.gameObject, backBtn), screen.Close);

            At(Txt("Title", sheet, "Trophy road", A.display, 48, C("text"), TextAlignmentOptions.Left).rectTransform,
               136, 22, 800, 56);
            At(Txt("Subtitle", sheet, "Win ranked matches to climb · rewards you reach are yours for good",
                   A.bold, 17, C("muted"), TextAlignmentOptions.Left).rectTransform, 138, 82, 1100, 26);

            screen.crystals = Wallet(sheet, "Crystals", "icon.crystals", -40f);
            screen.gold = Wallet(sheet, "Gold", "icon.coins", -290f);

            BuildRankPanel(sheet, screen, road);
            BuildRoad(sheet, screen, road);

            // ---- footer and toast
            RectTransform foot = Rect("Footer", sheet);
            foot.anchorMin = new Vector2(0f, 0f);
            foot.anchorMax = new Vector2(1f, 0f);
            foot.pivot = new Vector2(0.5f, 0f);
            foot.offsetMin = new Vector2(632f, 34f);
            foot.offsetMax = new Vector2(-40f, 124f);
            TextMeshProUGUI hint = Txt("Hint", foot, "A loss can cost trophies. It never costs a reward you have reached.",
                                       A.body, 18, C("muted"), TextAlignmentOptions.Left, false);
            Fill(hint.rectTransform, 0, 0, 340, 0);
            Image all = Img("Claim all", foot, S("btn.secondary"), null, true);
            RectTransform ar = all.rectTransform;
            ar.anchorMin = ar.anchorMax = ar.pivot = new Vector2(1f, 0.5f);
            ar.anchoredPosition = Vector2.zero;
            ar.sizeDelta = new Vector2(320f, 84f);
            screen.claimAllLabel = Txt("Label", ar, "Claim all", A.display, 24, C("text"));
            Fill(screen.claimAllLabel.rectTransform, 0, 0, 0, 6);
            Wire(Press(all.gameObject, all), screen.ClaimAll);
            screen.claimAll = all.gameObject;

            TextMeshProUGUI toast = Txt("Toast", sheet, "", A.display, 34, C("amber"));
            RectTransform tr = toast.rectTransform;
            tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0.5f, 0f);
            tr.anchoredPosition = new Vector2(240f, 170f);
            tr.sizeDelta = new Vector2(1000f, 50f);
            toast.gameObject.SetActive(false);
            screen.toast = toast;

            string entry = BuildEntry(scene, screen, art);

            rootGo.SetActive(false);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return $"Built '{RootName}' in {scene.name} with {road.Count} tiers; {entry}.";
        }

        // ------------------------------------------------------------------ the rank panel

        static void BuildRankPanel(RectTransform sheet, TrophyRoadScreen screen, TrophyRoad road)
        {
            Image panel = Img("Rank panel", sheet, S("panel"));
            RectTransform p = At(panel.rectTransform, 40, 136, 420, 904);

            At(Txt("Caption", p, "Current rank", A.bold, 13, C("faint")).rectTransform, 0, 26, 420, 20);
            Image emblem = Img("Emblem", p, S("rank.silver"));
            emblem.preserveAspect = true;
            At(emblem.rectTransform, 110, 54, 200, 200);
            screen.rankEmblem = emblem;
            screen.rankName = Txt("Rank", p, "Silver II", A.display, 40, C("text"));
            At(screen.rankName.rectTransform, 0, 258, 420, 50);

            RectTransform row = At(Rect("Trophies", p), 0, 314, 420, 52);
            HorizontalLayoutGroup h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleCenter;
            h.spacing = 8f;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            Image cup = Img("Cup", row, S("icon.cup"));
            LayoutElement le = cup.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = le.preferredHeight = 48f;
            screen.trophies = Txt("Value", row, "0", A.display, 38, C("amber"), TextAlignmentOptions.Left, false);

            Image track = Img("Bar", p, S("track"));
            At(track.rectTransform, 32, 380, 356, 18);
            Image fill = Img("Fill", track.rectTransform, S("fill"));
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            fill.fillAmount = 0.5f;
            Fill(fill.rectTransform, 2, 2, 2, 2);
            screen.rankFill = fill;
            screen.rankProgress = Txt("Progress", p, "0 / 500", A.bold, 18, C("muted"), TextAlignmentOptions.Left, false);
            At(screen.rankProgress.rectTransform, 32, 406, 200, 26);
            screen.nextRank = Txt("Next", p, "Next: Silver", A.bold, 13, C("muted"), TextAlignmentOptions.Right);
            At(screen.nextRank.rectTransform, 188, 409, 200, 22);

            At(Img("Divider", p, null, new Color(1f, 1f, 1f, 0.08f)).rectTransform, 32, 450, 356, 2);

            screen.nameplate = BuildNameplate(p, 32, 470);

            // premium, on offer
            RectTransform offer = At(Rect("Premium offer", p), 32, 584, 356, 300);
            Centre(Img("Crown", offer, S("glyph.crown"), C("amber")).rectTransform, 26, 13, 13);
            At(Txt("Header", offer, "Premium road", A.display, 20, C("amber"), TextAlignmentOptions.Left).rectTransform,
               36, 0, 320, 26);
            string[] perks = { "A second reward on every tier", "Champion's laurel at 5 000", "Every rank's frame" };
            for (int i = 0; i < perks.Length; i++)
            {
                Centre(Img("Tick", offer, S("glyph.check"), C("claimed")).rectTransform, 20, 10, 50 + i * 32);
                At(Txt("Perk", offer, perks[i], A.body, 17, C("text"), TextAlignmentOptions.Left, false).rectTransform,
                   32, 38 + i * 32, 320, 26);
            }
            At(Img("Coin", offer, S("icon.crystals")).rectTransform, 116, 148, 38, 38);
            screen.premiumPrice = Txt("Price", offer, road.premiumCrystals.ToString("N0"), A.display, 26, C("text"),
                                      TextAlignmentOptions.Left, false);
            At(screen.premiumPrice.rectTransform, 160, 150, 150, 34);
            Image buy = Img("Unlock", offer, S("btn.primary"), null, true);
            At(buy.rectTransform, 0, 200, 356, 84);
            Fill(Txt("Label", buy.transform, "Unlock premium", A.display, 26, C("amberInk")).rectTransform, 0, 0, 0, 6);
            Wire(Press(buy.gameObject, buy), screen.Unlock);
            screen.premiumOffer = offer.gameObject;

            // premium, owned
            RectTransform owned = At(Rect("Premium owned", p), 32, 584, 356, 120);
            Centre(Img("Tick", owned, S("glyph.check"), C("claimed")).rectTransform, 28, 14, 16);
            At(Txt("Header", owned, "Premium road unlocked", A.display, 20, C("claimed"), TextAlignmentOptions.Left)
               .rectTransform, 40, 2, 316, 28);
            At(Txt("Body", owned, "Both rows are yours. Keep climbing.", A.body, 17, C("muted"),
                   TextAlignmentOptions.Left, false).rectTransform, 0, 44, 356, 26);
            owned.gameObject.SetActive(false);
            screen.premiumOwned = owned.gameObject;
        }

        static NameplateView BuildNameplate(RectTransform parent, float x, float y)
        {
            RectTransform np = At(Rect("Nameplate", parent), x, y, 356, 89);
            NameplateView view = np.gameObject.AddComponent<NameplateView>();
            view.banner = Img("Banner", np, S("plate.default"));
            view.banner.type = Image.Type.Simple;
            Fill(view.banner.rectTransform);
            view.frame = Img("Frame", np, S("plate.frame.plain"));
            view.frame.type = Image.Type.Simple;
            Fill(view.frame.rectTransform);
            view.badge = Img("Badge", np, S("rank.silver"));
            view.badge.preserveAspect = true;
            At(view.badge.rectTransform, 10, 10, 68, 68);
            view.playerName = Txt("Name", np, "RUNNER", A.display, 26, C("text"), TextAlignmentOptions.Left, false);
            At(view.playerName.rectTransform, 86, 14, 260, 34);
            view.title = Txt("Title", np, "Silver II", A.bold, 14, C("amber"), TextAlignmentOptions.Left);
            At(view.title.rectTransform, 86, 50, 260, 22);
            return view;
        }

        // ------------------------------------------------------------------ the road

        static void BuildRoad(RectTransform sheet, TrophyRoadScreen screen, TrophyRoad road)
        {
            RectTransform area = Rect("Road", sheet);
            area.anchorMin = new Vector2(0f, 0f);
            area.anchorMax = new Vector2(1f, 1f);
            area.offsetMin = new Vector2(492f, 150f);
            area.offsetMax = new Vector2(0f, -136f);

            LaneTag(area, "Premium", true, PremiumY + CardH / 2f);
            LaneTag(area, "Free", false, FreeY + CardH / 2f);

            RectTransform view = Rect("Scroll", area);
            view.anchorMin = Vector2.zero;
            view.anchorMax = Vector2.one;
            view.offsetMin = new Vector2(140f, 0f);
            view.offsetMax = Vector2.zero;
            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
            Image hit = view.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            RectTransform viewport = Fill(Rect("Viewport", view));
            viewport.gameObject.AddComponent<RectMask2D>();

            int n = road.Count;
            float width = X0 + n * Step + 220f;
            RectTransform content = At(Rect("Content", viewport), 0, 0, width, ContentH);
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.inertia = true;
            scroll.decelerationRate = 0.12f;
            scroll.scrollSensitivity = 30f;
            screen.scroll = scroll;
            screen.content = content;

            At(Img("Track", content, S("track")).rectTransform, 0, LineY - 7f, width, 14);
            Image line = Img("Progress", content, S("fill"));
            screen.progressFill = At(line.rectTransform, 0, LineY - 7f, 300, 14);
            screen.lineStartX = 0f;
            screen.firstColumnX = X0 + CardW / 2f;
            screen.columnStep = Step;

            screen.tiers = new RoadTierView[n];
            for (int i = 0; i < n; i++)
                screen.tiers[i] = Column(content, screen, road, i);

            // the "you are here" marker goes over the columns so nothing covers it
            Image you = Img("You", content, S("btn.primary"));
            RectTransform yr = you.rectTransform;
            yr.anchorMin = yr.anchorMax = new Vector2(0f, 1f);
            yr.pivot = new Vector2(0.5f, 1f);
            yr.anchoredPosition = new Vector2(300f, -(LineY - 50f));
            yr.sizeDelta = new Vector2(150f, 30f);
            screen.youText = Txt("Label", yr, "Best · 0", A.bold, 14, C("amberInk"));
            Fill(screen.youText.rectTransform, 0, 0, 0, 2);
            At(Img("Stem", yr, S("fill")).rectTransform, 73, 30, 4, 14);
            screen.youMarker = yr;

            Image fade = Img("Edge fade", area, S("edgefade"));
            RectTransform fr = fade.rectTransform;
            fr.anchorMin = new Vector2(1f, 0f);
            fr.anchorMax = new Vector2(1f, 1f);
            fr.pivot = new Vector2(1f, 0.5f);
            fr.anchoredPosition = Vector2.zero;
            fr.sizeDelta = new Vector2(160f, 0f);
        }

        static void LaneTag(RectTransform area, string name, bool premium, float centreY)
        {
            Image tag = Img(name + " lane", area, S(premium ? "card.premium" : "card.free"));
            At(tag.rectTransform, 12, centreY - 60f, 116, 120);
            Centre(Img("Mark", tag.transform, S(premium ? "glyph.crown" : "icon.chest"),
                       premium ? C("amber") : Color.white).rectTransform, premium ? 34 : 46, 58, 44);
            At(Txt("Label", tag.transform, name, A.bold, 14, premium ? C("amber") : C("muted")).rectTransform,
               0, 80, 116, 22);
        }

        static RoadTierView Column(RectTransform content, TrophyRoadScreen screen, TrophyRoad road, int i)
        {
            RoadTier t = road.At(i);
            RectTransform col = At(Rect($"Tier {i + 1:00} · {t.trophies}", content), X0 + i * Step, 0, CardW, ContentH);
            RoadTierView v = col.gameObject.AddComponent<RoadTierView>();
            v.tier = i;

            int floor = System.Array.IndexOf(Trophies.Floors, t.trophies);
            Image flag = Img("Rank flag", col, S("pill"));
            At(flag.rectTransform, 0, 12, CardW, 44);
            v.rankEmblem = Img("Emblem", flag.transform, S(floor > 0 ? RewardArt.RankKey((Rank)floor) : "rank.silver"));
            v.rankEmblem.preserveAspect = true;
            At(v.rankEmblem.rectTransform, 10, 4, 36, 36);
            v.rankName = Txt("Rank", flag.transform, floor > 0 ? ((Rank)floor).ToString() : "", A.bold, 14, C("amber"),
                             TextAlignmentOptions.Left);
            At(v.rankName.rectTransform, 52, 10, 140, 24);
            v.rankFlag = flag.gameObject;
            flag.gameObject.SetActive(floor > 0);

            v.premium = Card(col, screen, i, Lane.Premium, PremiumY);
            Image dot = Img("Dot", col, S("dot.locked"));
            At(dot.rectTransform, CardW / 2f - 28f, LineY - 28f, 56, 56);
            v.dot = dot;
            v.trophies = Txt("Trophies", col, t.trophies.ToString("N0"), A.display, 20, C("text"),
                             TextAlignmentOptions.Center, false);
            At(v.trophies.rectTransform, 0, LineY + 30f, CardW, 26);
            v.free = Card(col, screen, i, Lane.Free, FreeY);
            return v;
        }

        static RewardCardView Card(RectTransform col, TrophyRoadScreen screen, int tier, Lane lane, float y)
        {
            bool prem = lane == Lane.Premium;
            RectTransform cr = At(Rect(prem ? "Premium" : "Free", col), 0, y, CardW, CardH);
            RewardCardView c = cr.gameObject.AddComponent<RewardCardView>();
            c.tier = tier;
            c.lane = lane;
            c.screen = screen;

            c.glow = Img("Glow", cr, S("card.glow"));
            Fill(c.glow.rectTransform, -32, -32, -32, -32);
            c.background = Img("Background", cr, S(prem ? "card.premium" : "card.free"), null, true);
            Fill(c.background.rectTransform);
            c.claimableRing = Img("Ring", cr, S("card.claimable"));
            Fill(c.claimableRing.rectTransform);

            c.tile = Img("Tile", cr, S(prem ? "tile.premium" : "tile.free"));
            RectTransform tile = At(c.tile.rectTransform, 12, 12, 176, 140);
            c.icon = Img("Icon", tile, null);
            At(c.icon.rectTransform, 20, 4, 136, 132);
            c.overlay = Img("Overlay", tile, null);
            At(c.overlay.rectTransform, 20, 4, 136, 132);
            // Not upper-cased: an ink is shown as "Aa" in its colour, and titles are written in
            // capitals in the catalogue already.
            TextMeshProUGUI big = Txt("Big", tile, "", A.display, 30, C("text"), TextAlignmentOptions.Center, false);
            Fill(big.rectTransform, 8, 8, 8, 8);
            big.textWrappingMode = TextWrappingModes.Normal;
            big.enableAutoSizing = true;
            big.fontSizeMin = 14;
            big.fontSizeMax = 36;
            c.bigText = big;

            c.rarityPill = Img("Rarity", tile, S("rarity"));
            At(c.rarityPill.rectTransform, 8, 8, 86, 22);
            c.rarityText = Txt("Label", c.rarityPill.transform, "Rare", A.bold, 11, C("text"));
            Fill(c.rarityText.rectTransform);
            c.rarity = c.rarityPill.gameObject;

            c.amount = Txt("Amount", tile, "", A.display, 28, C("text"), TextAlignmentOptions.Right, false);
            At(c.amount.rectTransform, 8, 98, 160, 36);

            TextMeshProUGUI label = Txt("Name", cr, "", A.bold, 15, C("muted"));
            At(label.rectTransform, 8, 162, 184, 66);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.enableAutoSizing = true;
            label.fontSizeMin = 11;
            label.fontSizeMax = 15;
            c.label = label;

            Image claim = Img("Claim", cr, S("btn.primary"));
            At(claim.rectTransform, 12, 166, 176, 58);
            Fill(Txt("Label", claim.transform, "Claim", A.display, 22, C("amberInk")).rectTransform, 0, 0, 0, 4);
            c.claimButton = claim.gameObject;

            Image check = Img("Claimed", cr, S("badge.check"));
            At(check.rectTransform, CardW / 2f - 30f, 52, 60, 60);
            c.claimedBadge = check.gameObject;

            Image lockBg = Img("Lock", cr, S("btn.secondary"));
            At(lockBg.rectTransform, CardW - 46f, -10, 42, 42);
            Centre(Img("Glyph", lockBg.transform, S("glyph.lock"), C("muted")).rectTransform, 20);
            c.lockBadge = lockBg.gameObject;

            if (prem)
            {
                Image crown = Img("Crown", cr, S("btn.primary"));
                At(crown.rectTransform, 6, -10, 40, 30);
                Centre(Img("Glyph", crown.transform, S("glyph.crown"), C("amberInk")).rectTransform, 18);
            }

            Wire(Press(cr.gameObject, c.background), c.Press);
            Button b = cr.GetComponent<Button>();
            b.transition = Selectable.Transition.None;
            return c;
        }

        // ------------------------------------------------------------------ the way in

        static string BuildEntry(Scene scene, TrophyRoadScreen screen, UiArt art)
        {
            GameObject league = null;
            GameObject menu = FindInScene(scene, "Menu UI");
            if (menu != null)
                foreach (Transform t in menu.GetComponentsInChildren<Transform>(true))
                    if (t.name == "League") { league = t.gameObject; break; }

            if (league == null)
            {
                if (menu == null) return "no 'Menu UI' to put a way in on -- open it with TrophyRoadScreen.Open()";
                Image btn = Img("Trophy Road Button", menu.transform, S("btn.secondary"), null, true);
                At(btn.rectTransform, 40, 120, 280, 70);
                At(Img("Cup", btn.transform, S("icon.cup")).rectTransform, 10, 8, 54, 54);
                At(Txt("Label", btn.transform, "Trophy road", A.display, 22, C("text"), TextAlignmentOptions.Left)
                   .rectTransform, 72, 16, 200, 34);
                league = btn.gameObject;
            }

            RoadEntry entry = league.GetComponent<RoadEntry>();
            if (entry == null) entry = league.AddComponent<RoadEntry>();
            entry.screen = screen;

            Graphic g = league.GetComponent<Graphic>();
            if (g == null)
            {
                Image hit = league.AddComponent<Image>();
                hit.color = new Color(0f, 0f, 0f, 0f);
                g = hit;
            }
            g.raycastTarget = true;
            Wire(Press(league, g), entry.Open);

            Transform badge = league.transform.Find("Badge");
            Transform host = badge != null ? badge : league.transform;
            Transform oldDot = host.Find("Road Dot");
            if (oldDot != null) Object.DestroyImmediate(oldDot.gameObject);
            Image dot = Img("Road Dot", host, S("dot.reached"), new Color(0.90f, 0.28f, 0.30f));
            RectTransform dr = dot.rectTransform;
            dr.anchorMin = dr.anchorMax = new Vector2(1f, 1f);
            dr.pivot = new Vector2(0.5f, 0.5f);
            dr.anchoredPosition = new Vector2(2f, 2f);
            dr.sizeDelta = new Vector2(30f, 30f);
            entry.waitingCount = Txt("Count", dr, "1", art.display, 14, Color.white, TextAlignmentOptions.Center, false);
            Fill(entry.waitingCount.rectTransform);
            entry.waitingDot = dot.gameObject;
            EditorUtility.SetDirty(entry);
            return $"opened from '{league.name}'";
        }

        /// <summary>A currency pill in the top-right corner, `right` px in from the edge.</summary>
        public static TextMeshProUGUI Wallet(RectTransform parent, string name, string icon, float right)
        {
            Image pill = Img(name, parent, S("pill"));
            RectTransform rt = pill.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(right, -34f);
            rt.sizeDelta = new Vector2(230f, 64f);
            At(Img("Icon", rt, S(icon)).rectTransform, 6, 6, 52, 52);
            TextMeshProUGUI amount = Txt("Amount", rt, "0", A.display, 26, C("text"), TextAlignmentOptions.Right, false);
            At(amount.rectTransform, 64, 10, 146, 44);
            return amount;
        }

        static RectTransform Centre(RectTransform rt, float size, float cx = -1f, float cy = -1f)
        {
            if (cx < 0f)
            {
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
            }
            else
            {
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(cx, -cy);
            }
            rt.sizeDelta = new Vector2(size, size);
            return rt;
        }
    }
}
