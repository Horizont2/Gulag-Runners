using GulagRunners.Game;
using GulagRunners.Meta;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GulagRunners.GameEditor.UiPackInstaller;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// Builds the shop-and-inventory screen into the menu. The fighter keeps the left of the
    /// screen (MenuShopView walks the camera to him); everything else sits on a dark sheet
    /// to his right: the categories, a grid of cards, the picked item with its one button,
    /// and the treasury behind the last tab. Every card the largest category could need is
    /// built here, so the screen only switches them on and off.
    /// </summary>
    public static class ShopScreenBuilder
    {
        public const string CanvasName = "Shop Canvas";
        public const string RootName = "Shop UI";
        const string CatalogueAsset = "Assets/_Game/Shop/Cosmetics.asset";
        const string OffersAsset = "Assets/_Game/Shop/CrystalOffers.asset";
        const string SalesAsset = "Assets/_Game/Shop/ShopOffers.asset";
        public const string RevealName = "Crate Reveal UI";

        const float BlockW = 1300f, BlockH = 910f, TabH = 84f, Body = 100f;
        const float CardW = 200f, CardH = 250f, Gap = 20f, GridW = 4 * CardW + 3 * Gap, DetailW = 420f;

        static UiArt A;
        static Color C(string key) => A.Colour(key, Color.white);
        static Sprite S(string key) => A.Get(key);

        public static string Build(string scenePath, UiArt art)
        {
            A = art;
            CosmeticCatalogue catalogue = AssetDatabase.LoadAssetAtPath<CosmeticCatalogue>(CatalogueAsset);
            CrystalOffers offers = AssetDatabase.LoadAssetAtPath<CrystalOffers>(OffersAsset);
            ShopOffers sales = AssetDatabase.LoadAssetAtPath<ShopOffers>(SalesAsset);
            if (catalogue == null) return $"stopped: {CatalogueAsset} is missing";

            Scene scene = OpenMenu(scenePath);
            // The old shop screen, if the earlier builder made one.
            GameObject old = FindInScene(scene, RootName);
            if (old != null) Object.DestroyImmediate(old);

            GameObject canvasGo = Overlay(scene, CanvasName, art, 40, out CanvasGroup cg, out RectTransform sheetIn, false);
            cg.alpha = 1f;
            cg.blocksRaycasts = true;
            Object.DestroyImmediate(sheetIn.gameObject);

            // The panel MenuUI opens and closes; PanelRise brings it in.
            RectTransform root = Fill(Rect(RootName, canvasGo.transform));
            root.gameObject.AddComponent<CanvasGroup>();
            root.gameObject.AddComponent<PanelRise>();
            ShopUI shop = root.gameObject.AddComponent<ShopUI>();
            shop.catalogue = catalogue;
            shop.fighter = FindInScene<MenuFighter>(scene);
            ShopScreen screen = root.gameObject.AddComponent<ShopScreen>();
            screen.shop = shop;
            screen.art = art;
            screen.offers = offers;
            screen.sales = sales;
            screen.reveal = Reveal(scene, art, catalogue);
            MenuUI ui = FindInScene<MenuUI>(scene);
            screen.menu = ui;
            // A component added from code has not been through Unity's serialiser yet, so its
            // events may still be null here.
            if (shop.saidChanged == null) shop.saidChanged = new UnityEngine.Events.UnityEvent<string>();
            UnityEventTools.AddPersistentListener(shop.saidChanged, screen.Said);

            // ---- the dark sheet on the right, fading in from the fighter's side
            Image back = Img("Backing", root, null, new Color(0.035f, 0.04f, 0.045f, 0.9f), true);
            RectTransform br = back.rectTransform;
            br.anchorMin = new Vector2(1f, 0f);
            br.anchorMax = Vector2.one;
            br.pivot = new Vector2(1f, 0.5f);
            br.sizeDelta = new Vector2(BlockW + 80f, 0f);
            br.anchoredPosition = Vector2.zero;
            Image fade = Img("Fade", root, S("edgefade"));
            fade.type = Image.Type.Simple;
            RectTransform fr = fade.rectTransform;
            fr.anchorMin = new Vector2(1f, 0f);
            fr.anchorMax = Vector2.one;
            fr.pivot = new Vector2(1f, 0.5f);
            fr.sizeDelta = new Vector2(300f, 0f);
            fr.anchoredPosition = new Vector2(-(BlockW + 80f), 0f);
            fr.localScale = new Vector3(1f, 1f, 1f);
            fade.color = new Color(0.035f, 0.04f, 0.045f, 0.9f);

            TitleBar(root, art, "Shop", null, screen.Close);
            screen.mode = new SettingsScreen.Choice { plates = new Image[2], labels = new TMP_Text[2] };
            string[] modes = { "Shop", "Inventory" };
            for (int i = 0; i < 2; i++)
            {
                Image seg = Img(modes[i], root, S(i == 0 ? "seg.on" : "seg.off"), null, true);
                At(seg.rectTransform, 136 + i * 196, 96, 188, 56);
                TextMeshProUGUI t = Txt("Label", seg.transform, modes[i], A.display, 22, C("muted"));
                Fill(t.rectTransform, 0, 0, 0, 4);
                Wire(Press(seg.gameObject, seg), screen.Mode, i);
                screen.mode.plates[i] = seg;
                screen.mode.labels[i] = t;
            }
            screen.crystals = Wallet(root, art, "Crystals", "icon.crystals", -40f);
            screen.gold = Wallet(root, art, "Gold", "icon.coins", -290f);

            RectTransform block = Pin(Rect("Block", root), new Vector2(1f, 1f), new Vector2(-40f, -130f), new Vector2(BlockW, BlockH));
            Tabs(block, screen, catalogue);
            Window(block, screen, offers, sales);
            int pool = Grid(block, screen, catalogue);
            Detail(block, screen);
            Treasury(block, screen, offers);

            TextMeshProUGUI notice = Txt("Notice", root, "", A.display, 30, C("amber"));
            Pin(notice.rectTransform, new Vector2(1f, 0f), new Vector2(-40f - BlockW / 2f, 6f), new Vector2(BlockW, 40f));
            notice.rectTransform.pivot = new Vector2(0.5f, 0f);
            notice.gameObject.SetActive(false);
            screen.notice = notice;

            if (ui != null)
            {
                Undo.RecordObject(ui, "Build the shop");
                ui.shopPanel = root.gameObject;
                EditorUtility.SetDirty(ui);
            }
            root.gameObject.SetActive(false);
            Save(scene);
            return $"built '{RootName}' with {pool} cards" + (ui == null ? " -- no MenuUI to open it" : ", opened by MenuUI.Shop");
        }

        // ------------------------------------------------------------------ tabs

        static readonly string[] TabIcon = { "icon.runner", "icon.swords", "icon.knockout", "icon.banner", "icon.padlock", "icon.prisoner" };

        static void Tabs(RectTransform block, ShopScreen screen, CosmeticCatalogue catalogue)
        {
            int slots = CosmeticCatalogue.Slots.Length, n = slots + 2;
            float w = (BlockW - (n - 1) * 8f) / n;
            screen.tabs = new Image[n];
            screen.tabIcons = new Image[n];
            screen.tabNames = new TMP_Text[n];
            screen.tabCounts = new TMP_Text[n];
            for (int i = 0; i < n; i++)
            {
                bool shopWindow = i == 0, vault = i == n - 1;
                int s = i - 1;
                string name = shopWindow ? "Window" : vault ? "Treasury" : CosmeticCatalogue.Name(CosmeticCatalogue.Slots[s]);
                string ic = shopWindow ? "icon.price-tag" : vault ? "icon.crystals" : s < TabIcon.Length ? TabIcon[s] : "icon.chest";
                Image tab = Img(name, block, S(i == 0 ? "seg.on" : "seg.off"), null, true);
                At(tab.rectTransform, i * (w + 8f), 0, w, TabH);
                Image icon = Pic("Icon", tab.transform, S(ic));
                At(icon.rectTransform, 10, 20, 44, 44);
                TextMeshProUGUI label = Txt("Name", tab.transform, name, A.display, 19, C("text"), TextAlignmentOptions.Left);
                At(label.rectTransform, 60, shopWindow || vault ? 26 : 12, w - 66f, 30);
                label.enableAutoSizing = true;
                label.fontSizeMin = 12;
                label.fontSizeMax = 19;
                if (!shopWindow && !vault)
                {
                    TextMeshProUGUI count = Txt("Count", tab.transform, "0/0", A.bold, 16, C("muted"), TextAlignmentOptions.Left, false);
                    At(count.rectTransform, 60, 44, w - 66f, 26);
                    screen.tabCounts[i] = count;
                }
                Wire(Press(tab.gameObject, tab), screen.Tab, i);
                screen.tabs[i] = tab;
                screen.tabIcons[i] = icon;
                screen.tabNames[i] = label;
            }
        }

        // ------------------------------------------------------------------ the window

        static void Window(RectTransform block, ShopScreen screen, CrystalOffers offers, ShopOffers sales)
        {
            RectTransform win = At(Rect("Window", block), 0, Body, BlockW, BlockH - Body);
            screen.window = win.gameObject;

            // ---- the day's deals: six cards, the first one featured
            Section(win, "Today's deals", "icon.price-tag", 0);
            screen.dealsClock = Txt("Clock", win, "New deals in 00:00:00", A.bold, 20, C("muted"), TextAlignmentOptions.Right, false);
            At(screen.dealsClock.rectTransform, BlockW - 420f, 6, 420, 30);
            int n = sales != null ? sales.dealsPerDay : 6;
            float dw = (BlockW - (n - 1) * Gap) / n;
            screen.deals = new ShopCardView[n];
            for (int i = 0; i < n; i++)
            {
                RectTransform slot = At(Rect($"Deal {i + 1}", win), i * (dw + Gap), 46, dw, CardH);
                ShopCardView c = Card(slot, screen, i);
                Fill((RectTransform)c.transform);
                c.deal = true;
                screen.deals[i] = c;
                if (i == 0) c.background.sprite = S("card.premium");

                Image tag = Img("Sale", c.transform, S("tag.paper"));
                RectTransform tr = tag.rectTransform;
                tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(1f, 1f);
                tr.anchoredPosition = new Vector2(8f, 12f);
                tr.sizeDelta = new Vector2(78f, 34f);
                tr.localEulerAngles = new Vector3(0f, 0f, -6f);
                c.saleText = Txt("Label", tag.transform, "-20%", A.display, 22, C("danger"), TextAlignmentOptions.Center, false);
                Fill(c.saleText.rectTransform, 0, 0, 0, 2);
                c.saleTag = tag.gameObject;

                c.oldPrice = Txt("Was", c.priceRow.transform, "800", A.bold, 16, C("faint"), TextAlignmentOptions.Right, false);
                At(c.oldPrice.rectTransform, 112, -14, 64, 22);
                c.oldPrice.fontStyle = FontStyles.Strikethrough;
            }

            // ---- crates, and the starter pack beside them
            Section(win, "Crates", "icon.crate.cell", 318);
            TextMeshProUGUI rule = Txt("Rule", win, "Gold only. Never a duplicate. The odds are on the box.", A.body, 17, C("muted"),
                                       TextAlignmentOptions.Right, false);
            At(rule.rectTransform, BlockW - 620f, 324, 620, 28);
            const float bw = (BlockW - 2 * Gap) / 3f;
            System.Collections.Generic.List<int> sold = new System.Collections.Generic.List<int>();
            if (sales != null)
                for (int i = 0; i < sales.crates.Length; i++)
                    if (sales.crates[i] != null && sales.crates[i].gold > 0 && sold.Count < 2) sold.Add(i);
            screen.crateIndex = sold.ToArray();
            screen.crateName = new TMP_Text[sold.Count];
            screen.crateOdds = new TMP_Text[sold.Count];
            screen.cratePrice = new TMP_Text[sold.Count];
            screen.crateIcon = new Image[sold.Count];
            for (int i = 0; i < sold.Count; i++)
            {
                Image card = Img($"Crate {i + 1}", win, S(i == 0 ? "card.free" : "card.premium"));
                RectTransform cr = At(card.rectTransform, i * (bw + Gap), 364, bw, 200);
                screen.crateIcon[i] = Pic("Icon", cr, S("icon." + sales.crates[sold[i]].id));
                At(screen.crateIcon[i].rectTransform, 16, 20, 160, 160);
                screen.crateName[i] = Txt("Name", cr, sales.crates[sold[i]].shown, A.display, 30, C("text"), TextAlignmentOptions.Left);
                At(screen.crateName[i].rectTransform, 188, 18, bw - 204f, 40);
                screen.crateName[i].enableAutoSizing = true;
                screen.crateName[i].fontSizeMin = 18;
                screen.crateName[i].fontSizeMax = 30;
                screen.crateOdds[i] = Txt("Odds", cr, "", A.body, 14, C("muted"), TextAlignmentOptions.TopLeft, false);
                At(screen.crateOdds[i].rectTransform, 188, 60, bw - 204f, 40);
                screen.crateOdds[i].textWrappingMode = TextWrappingModes.Normal;
                Image btn = Img("Open", cr, S("btn.primary"), null, true);
                At(btn.rectTransform, 188, 116, bw - 206f, 64);
                At(Pic("Coin", btn.transform, S("icon.coins")).rectTransform, 18, 12, 40, 40);
                screen.cratePrice[i] = Txt("Price", btn.transform, "0", A.display, 30, C("amberInk"), TextAlignmentOptions.Left, false);
                At(screen.cratePrice[i].rectTransform, 66, 6, bw - 290f, 50);
                Wire(Press(btn.gameObject, btn), screen.OpenCrate, i);
            }

            int starter = -1;
            if (offers != null)
                for (int i = 0; i < offers.packs.Length; i++)
                    if (offers.packs[i] != null && offers.packs[i].once) { starter = i; break; }
            screen.starterIndex = starter;
            if (starter >= 0)
            {
                Image card = Img("Starter pack", win, S("card.premium"));
                RectTransform cr = At(card.rectTransform, 2 * (bw + Gap), 364, bw, 200);
                Image rib = Img("Ribbon", cr, S("tag.paper"));
                RectTransform rr = rib.rectTransform;
                rr.anchorMin = rr.anchorMax = rr.pivot = new Vector2(1f, 1f);
                rr.anchoredPosition = new Vector2(10f, 14f);
                rr.sizeDelta = new Vector2(130f, 34f);
                rr.localEulerAngles = new Vector3(0f, 0f, 4f);
                Fill(Txt("Label", rib.transform, "Once only", A.bold, 18, C("danger")).rectTransform, 0, 0, 0, 2);
                At(Pic("Icon", cr, S("icon.present")).rectTransform, 16, 20, 150, 150);
                At(Txt("Name", cr, offers.packs[starter].shown.Length > 0 ? offers.packs[starter].shown : "Starter pack",
                       A.display, 30, C("brass"), TextAlignmentOptions.Left).rectTransform, 180, 18, bw - 196f, 40);
                screen.starterContents = Txt("Contents", cr, "", A.body, 15, C("text"), TextAlignmentOptions.TopLeft, false);
                At(screen.starterContents.rectTransform, 180, 60, bw - 196f, 50);
                screen.starterContents.textWrappingMode = TextWrappingModes.Normal;
                Button buy = Btn("Buy", cr, A, "btn.blue", "$2.99", 30, C("ink"));
                At((RectTransform)buy.transform, 180, 116, bw - 198f, 64);
                screen.starterPrice = buy.GetComponentInChildren<TMP_Text>();
                Wire(buy, screen.BuyPack, starter);
                screen.starter = card.gameObject;
            }

            // ---- sets, for crystals
            Section(win, "Sets", "icon.crystals", 584);
            int b = sales != null ? Mathf.Min(3, sales.bundles.Length) : 3;
            screen.bundleName = new TMP_Text[b];
            screen.bundleSaving = new TMP_Text[b];
            screen.bundlePrice = new TMP_Text[b];
            screen.bundleArt = new Image[b];
            for (int i = 0; i < b; i++)
            {
                Image card = Img($"Set {i + 1}", win, S("card.free"));
                RectTransform cr = At(card.rectTransform, i * (bw + Gap), 626, bw, 180);
                screen.bundleArt[i] = Img("Banner", cr, S("plate.default"));
                screen.bundleArt[i].type = Image.Type.Simple;
                screen.bundleArt[i].preserveAspect = true;
                At(screen.bundleArt[i].rectTransform, 16, 18, bw - 32f, (bw - 32f) / 4f);
                screen.bundleName[i] = Txt("Name", cr, "Set", A.display, 26, C("text"), TextAlignmentOptions.Left);
                At(screen.bundleName[i].rectTransform, 18, 18 + (bw - 32f) / 4f + 6f, bw - 190f, 34);
                screen.bundleSaving[i] = Txt("Saving", cr, "Save 30%", A.bold, 18, C("claimed"), TextAlignmentOptions.Left);
                At(screen.bundleSaving[i].rectTransform, 18, 18 + (bw - 32f) / 4f + 40f, bw - 190f, 26);
                Image btn = Img("Buy", cr, S("btn.blue"), null, true);
                At(btn.rectTransform, bw - 166f, 18 + (bw - 32f) / 4f + 10f, 150, 60);
                At(Pic("Crystal", btn.transform, S("icon.crystals")).rectTransform, 14, 10, 40, 40);
                screen.bundlePrice[i] = Txt("Price", btn.transform, "0", A.display, 28, C("ink"), TextAlignmentOptions.Left, false);
                At(screen.bundlePrice[i].rectTransform, 58, 6, 86, 48);
                Wire(Press(btn.gameObject, btn), screen.BuyBundle, i);
            }
            win.gameObject.SetActive(true);
        }

        // ------------------------------------------------------------------ the crate reveal

        static CrateReveal Reveal(Scene scene, UiArt art, CosmeticCatalogue catalogue)
        {
            GameObject rootGo = Overlay(scene, RevealName, art, 150, out CanvasGroup group, out RectTransform sheet, false);
            CrateReveal r = rootGo.AddComponent<CrateReveal>();
            r.art = art;
            r.catalogue = catalogue;
            r.group = group;

            Image dim = Img("Dim", rootGo.transform, null, new Color(0.02f, 0.025f, 0.03f, 0.88f), true);
            Fill(dim.rectTransform);
            dim.transform.SetAsFirstSibling();

            RectTransform crate = Pin(Rect("Crate", sheet), new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(320f, 320f));
            r.crate = crate;
            r.crateIcon = Pic("Icon", crate, S("icon.crate.cell"));
            Fill(r.crateIcon.rectTransform);

            RectTransform card = Pin(Rect("Card", sheet), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(420f, 500f));
            r.card = card;
            r.glow = Img("Glow", card, S("card.glow"));
            Fill(r.glow.rectTransform, -90, -90, -90, -90);
            Fill(Img("Background", card, S("card.premium")).rectTransform);
            Image tile = Img("Tile", card, S("tile.premium"));
            RectTransform tr = At(tile.rectTransform, 24, 24, 372, 300);
            r.icon = Pic("Icon", tr, null);
            At(r.icon.rectTransform, 46, 24, 280, 252);
            r.overlay = Pic("Overlay", tr, null);
            At(r.overlay.rectTransform, 46, 24, 280, 252);
            r.big = Txt("Big", tr, "", A.display, 60, C("text"), TextAlignmentOptions.Center, false);
            Fill(r.big.rectTransform, 16, 16, 16, 16);
            r.big.textWrappingMode = TextWrappingModes.Normal;
            r.big.enableAutoSizing = true;
            r.big.fontSizeMin = 20;
            r.big.fontSizeMax = 64;
            r.stripe = Img("Stripe", card, S("rarity"));
            At(r.stripe.rectTransform, 24, 324, 372, 6);
            r.itemName = Txt("Name", card, "Item", A.display, 40, C("text"), TextAlignmentOptions.Center, false);
            At(r.itemName.rectTransform, 20, 346, 380, 54);
            r.itemName.enableAutoSizing = true;
            r.itemName.fontSizeMin = 20;
            r.itemName.fontSizeMax = 40;
            r.rarity = Txt("Rarity", card, "Rare", A.bold, 24, C("rare"));
            At(r.rarity.rectTransform, 20, 400, 380, 32);
            r.rarity.enableAutoSizing = true;
            r.rarity.fontSizeMin = 16;
            r.rarity.fontSizeMax = 24;
            r.about = Txt("About", card, "", A.body, 18, C("muted"), TextAlignmentOptions.Center, false);
            At(r.about.rectTransform, 24, 434, 372, 56);
            r.about.textWrappingMode = TextWrappingModes.Normal;
            r.about.enableAutoSizing = true;
            r.about.fontSizeMin = 13;
            r.about.fontSizeMax = 18;

            Image stamp = Pic("New", card, S("badge.new"));
            RectTransform sr = stamp.rectTransform;
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(1f, 1f);
            sr.anchoredPosition = new Vector2(70f, 46f);
            sr.sizeDelta = new Vector2(190f, 104f);
            r.stamp = sr;
            stamp.color = Color.white;
            r.stampText = null;

            Button take = Btn("Take", sheet, A, "btn.primary", "Take it", 32, C("amberInk"));
            RectTransform tk = (RectTransform)take.transform;
            Pin(tk, new Vector2(0.5f, 0.5f), new Vector2(0f, -280f), new Vector2(360f, 90f));
            r.take = take.gameObject;
            r.takeLabel = take.GetComponentInChildren<TMP_Text>();
            Wire(take, r.Take);
            r.count = Txt("Count", sheet, "", A.bold, 22, C("muted"));
            Pin(r.count.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 330f), new Vector2(300f, 34f));

            Image flash = Img("Flash", rootGo.transform, null, new Color(1f, 1f, 1f, 0f));
            Fill(flash.rectTransform);
            r.flash = flash;
            rootGo.SetActive(false);
            return r;
        }

        // ------------------------------------------------------------------ the grid

        static int Grid(RectTransform block, ShopScreen screen, CosmeticCatalogue catalogue)
        {
            int pool = 0;
            foreach (Slot s in CosmeticCatalogue.Slots) pool = Mathf.Max(pool, catalogue.InSlot(s).Count);

            RectTransform area = At(Rect("Grid", block), 0, Body, GridW + 16f, BlockH - Body);
            screen.grid = area.gameObject;
            ScrollRect scroll = area.gameObject.AddComponent<ScrollRect>();
            Image hit = area.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            RectTransform viewport = Fill(Rect("Viewport", area));
            viewport.gameObject.AddComponent<RectMask2D>();
            RectTransform content = Rect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            GridLayoutGroup g = content.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(CardW, CardH);
            g.spacing = new Vector2(Gap, Gap);
            g.padding = new RectOffset(8, 8, 8, 40);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 4;
            ContentSizeFitter fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.decelerationRate = 0.12f;
            scroll.scrollSensitivity = 30f;
            screen.scroll = scroll;

            screen.cards = new ShopCardView[pool];
            for (int i = 0; i < pool; i++) screen.cards[i] = Card(content, screen, i);

            TextMeshProUGUI empty = Txt("Empty", area, "Nothing here yet", A.display, 30, C("faint"));
            At(empty.rectTransform, 0, 200, GridW, 60);
            empty.gameObject.SetActive(false);
            screen.empty = empty;
            return pool;
        }

        static ShopCardView Card(RectTransform content, ShopScreen screen, int i)
        {
            RectTransform cr = Rect($"Card {i + 1:00}", content);
            ShopCardView c = cr.gameObject.AddComponent<ShopCardView>();
            c.screen = screen;
            c.index = i;
            c.background = Img("Background", cr, S("card.free"), null, true);
            Fill(c.background.rectTransform);
            c.selected = Img("Selected", cr, S("card.selected"));
            Fill(c.selected.rectTransform);
            c.selected.enabled = false;

            Image tile = Img("Tile", cr, S("tile.free"));
            RectTransform tr = At(tile.rectTransform, 12, 12, CardW - 24f, 140);
            c.icon = Pic("Icon", tr, null);
            At(c.icon.rectTransform, 20, 8, CardW - 64f, 124);
            c.overlay = Pic("Overlay", tr, null);
            At(c.overlay.rectTransform, 20, 8, CardW - 64f, 124);
            c.bigText = Txt("Big", tr, "", A.display, 30, C("text"), TextAlignmentOptions.Center, false);
            Fill(c.bigText.rectTransform, 8, 8, 8, 8);
            c.bigText.textWrappingMode = TextWrappingModes.Normal;
            c.bigText.enableAutoSizing = true;
            c.bigText.fontSizeMin = 14;
            c.bigText.fontSizeMax = 34;
            c.stripe = Img("Stripe", tr, S("rarity"));
            At(c.stripe.rectTransform, 0, 136, CardW - 24f, 4);
            c.rarity = Txt("Rarity", tr, "Common", A.bold, 13, C("common"), TextAlignmentOptions.Left);
            At(c.rarity.rectTransform, 8, 2, CardW - 40f, 20);
            c.rarity.enableAutoSizing = true;
            c.rarity.fontSizeMin = 10;
            c.rarity.fontSizeMax = 13;

            c.label = Txt("Name", cr, "", A.bold, 17, C("muted"));
            At(c.label.rectTransform, 8, 158, CardW - 16f, 34);
            c.label.enableAutoSizing = true;
            c.label.fontSizeMin = 11;
            c.label.fontSizeMax = 17;

            RectTransform price = At(Rect("Price", cr), 12, 198, CardW - 24f, 40);
            At(Pic("Coin", price, S("icon.coins")).rectTransform, 28, 4, 32, 32);
            c.price = Txt("Amount", price, "800", A.display, 26, C("text"), TextAlignmentOptions.Left, false);
            At(c.price.rectTransform, 66, 0, 100, 40);
            c.priceRow = price.gameObject;

            Image tag = Img("Owned", cr, S("tag.paper"));
            At(tag.rectTransform, 40, 200, CardW - 80f, 36);
            c.ownedText = Txt("Label", tag.transform, "Owned", A.bold, 18, C("ink"));
            Fill(c.ownedText.rectTransform, 0, 0, 0, 2);
            c.ownedTag = tag.gameObject;

            Button b = Press(cr.gameObject, c.background);
            b.transition = Selectable.Transition.None;
            Wire(b, c.Press);
            return c;
        }

        // ------------------------------------------------------------------ the picked item

        static void Detail(RectTransform block, ShopScreen screen)
        {
            Image panel = Img("Detail", block, S("panel"));
            RectTransform p = At(panel.rectTransform, BlockW - DetailW, Body, DetailW, BlockH - Body);
            screen.detail = panel.gameObject;
            float inner = DetailW - 48f;

            screen.detailKind = Txt("Kind", p, "Runner", A.bold, 18, C("muted"), TextAlignmentOptions.Left);
            At(screen.detailKind.rectTransform, 24, 26, inner, 26);
            screen.detailKind.richText = true;
            screen.detailName = Txt("Name", p, "Item", A.display, 40, C("text"), TextAlignmentOptions.Left, false);
            At(screen.detailName.rectTransform, 24, 54, inner, 56);
            screen.detailName.enableAutoSizing = true;
            screen.detailName.fontSizeMin = 22;
            screen.detailName.fontSizeMax = 40;

            Image tile = Img("Tile", p, S("tile.free"));
            RectTransform tr = At(tile.rectTransform, 24, 120, inner, 262);
            screen.detailIcon = Pic("Icon", tr, null);
            At(screen.detailIcon.rectTransform, 40, 16, inner - 80f, 230);
            screen.detailOverlay = Pic("Overlay", tr, null);
            At(screen.detailOverlay.rectTransform, 40, 16, inner - 80f, 230);
            screen.detailBig = Txt("Big", tr, "", A.display, 56, C("text"), TextAlignmentOptions.Center, false);
            Fill(screen.detailBig.rectTransform, 16, 16, 16, 16);
            screen.detailBig.textWrappingMode = TextWrappingModes.Normal;
            screen.detailBig.enableAutoSizing = true;
            screen.detailBig.fontSizeMin = 20;
            screen.detailBig.fontSizeMax = 60;
            screen.detailStripe = Img("Stripe", p, S("rarity"));
            At(screen.detailStripe.rectTransform, 24, 382, inner, 5);

            // What it is for, in a sentence: the name alone ("EMBER") does not say whether it
            // is a colour, an effect or a piece of the lock.
            screen.detailAbout = Txt("About", p, "", A.body, 19, C("muted"), TextAlignmentOptions.TopLeft, false);
            At(screen.detailAbout.rectTransform, 24, 396, inner, 84);
            screen.detailAbout.textWrappingMode = TextWrappingModes.Normal;
            screen.detailAbout.enableAutoSizing = true;
            screen.detailAbout.fontSizeMin = 14;
            screen.detailAbout.fontSizeMax = 19;

            screen.plate = Nameplate(p, A, (DetailW - 356f) / 2f, 486);

            screen.said = Txt("Said", p, "", A.bold, 20, C("amber"), TextAlignmentOptions.Center);
            At(screen.said.rectTransform, 24, 588, inner, 60);
            screen.said.textWrappingMode = TextWrappingModes.Normal;

            Image act = Img("Act", p, S("btn.primary"), null, true);
            At(act.rectTransform, 24, BlockH - Body - 118f, inner, 92);
            screen.actPlate = act;
            screen.actLabel = Txt("Label", act.transform, "Buy", A.display, 34, C("amberInk"), TextAlignmentOptions.Left);
            Fill(screen.actLabel.rectTransform, 30, 0, 30, 6);
            RectTransform cost = Rect("Price", act.transform);
            cost.anchorMin = cost.anchorMax = cost.pivot = new Vector2(1f, 0.5f);
            cost.anchoredPosition = new Vector2(-26f, 2f);
            cost.sizeDelta = new Vector2(170f, 56f);
            At(Pic("Coin", cost, S("icon.coins")).rectTransform, 0, 8, 40, 40);
            screen.actCost = Txt("Amount", cost, "800", A.display, 32, C("amberInk"), TextAlignmentOptions.Right, false);
            At(screen.actCost.rectTransform, 44, 2, 126, 52);
            screen.actPrice = cost.gameObject;
            Wire(Press(act.gameObject, act), screen.Act);
        }

        // ------------------------------------------------------------------ the treasury

        static void Treasury(RectTransform block, ShopScreen screen, CrystalOffers offers)
        {
            RectTransform t = At(Rect("Treasury", block), 0, Body, BlockW, BlockH - Body);
            screen.treasury = t.gameObject;
            int packs = offers != null ? offers.packs.Length : 5;
            int deals = offers != null ? offers.gold.Length : 3;

            Section(t, "Crystals", "icon.crystals", 0);
            float pw = (BlockW - (packs - 1) * Gap) / Mathf.Max(1, packs);
            screen.packAmount = new TMP_Text[packs];
            screen.packBonus = new TMP_Text[packs];
            screen.packPrice = new TMP_Text[packs];
            screen.packRibbon = new GameObject[packs];
            screen.packRibbonText = new TMP_Text[packs];
            for (int i = 0; i < packs; i++)
            {
                Image card = Img($"Pack {i + 1}", t, S("card.premium"));
                RectTransform cr = At(card.rectTransform, i * (pw + Gap), 60, pw, 340);
                At(Pic("Icon", cr, S("icon.crystals")).rectTransform, pw / 2f - 62f - i * 4f, 36 - i * 4f, 124 + i * 8f, 124 + i * 8f);
                screen.packAmount[i] = Txt("Amount", cr, "0", A.display, 46, C("text"), TextAlignmentOptions.Center, false);
                At(screen.packAmount[i].rectTransform, 0, 178, pw, 54);
                screen.packBonus[i] = Txt("Bonus", cr, "", A.bold, 19, C("claimed"));
                At(screen.packBonus[i].rectTransform, 0, 230, pw, 28);
                Button buy = Btn("Buy", cr, A, "btn.blue", "$0.99", 28, C("ink"));
                At((RectTransform)buy.transform, 16, 268, pw - 32f, 60);
                screen.packPrice[i] = buy.GetComponentInChildren<TMP_Text>();
                Wire(buy, screen.BuyPack, i);

                Image rib = Img("Ribbon", cr, S("tag.paper"));
                RectTransform rr = rib.rectTransform;
                rr.anchorMin = rr.anchorMax = rr.pivot = new Vector2(0.5f, 1f);
                rr.anchoredPosition = new Vector2(0f, 16f);
                rr.sizeDelta = new Vector2(Mathf.Min(pw - 20f, 190f), 38f);
                rr.localEulerAngles = new Vector3(0f, 0f, -3f);
                screen.packRibbonText[i] = Txt("Label", rib.transform, "Best value", A.bold, 19, C("ink"));
                Fill(screen.packRibbonText[i].rectTransform, 0, 0, 0, 2);
                screen.packRibbon[i] = rib.gameObject;
                rib.gameObject.SetActive(false);
            }

            Section(t, "Gold for crystals", "icon.coins", 440);
            float dw = (BlockW - (deals - 1) * Gap) / Mathf.Max(1, deals);
            screen.dealGold = new TMP_Text[deals];
            screen.dealCost = new TMP_Text[deals];
            for (int i = 0; i < deals; i++)
            {
                Image card = Img($"Deal {i + 1}", t, S("card.free"));
                RectTransform cr = At(card.rectTransform, i * (dw + Gap), 500, dw, 170);
                At(Pic("Icon", cr, S(i == 0 ? "icon.coins" : "icon.pouch")).rectTransform, 22, 30, 110, 110);
                screen.dealGold[i] = Txt("Gold", cr, "0", A.display, 40, C("text"), TextAlignmentOptions.Left, false);
                At(screen.dealGold[i].rectTransform, 150, 22, dw - 170f, 52);
                Image btn = Img("Exchange", cr, S("btn.primary"), null, true);
                At(btn.rectTransform, 150, 88, dw - 172f, 60);
                At(Pic("Crystal", btn.transform, S("icon.crystals")).rectTransform, 22, 10, 40, 40);
                screen.dealCost[i] = Txt("Cost", btn.transform, "0", A.display, 28, C("amberInk"), TextAlignmentOptions.Left, false);
                At(screen.dealCost[i].rectTransform, 70, 6, dw - 260f, 46);
                Wire(Press(btn.gameObject, btn), screen.Exchange, i);
            }

            TextMeshProUGUI note = Txt("Note", t, "Crystals unlock the premium trophy road and trade for gold. They never buy power.",
                                       A.body, 18, C("muted"), TextAlignmentOptions.Left, false);
            At(note.rectTransform, 0, 700, BlockW, 30);
            t.gameObject.SetActive(false);
        }

        static void Section(RectTransform parent, string text, string icon, float y)
        {
            At(Pic("Icon", parent, S(icon)).rectTransform, 0, y, 40, 40);
            At(Txt("Header", parent, text, A.display, 28, C("amber"), TextAlignmentOptions.Left).rectTransform, 52, y, 700, 40);
        }
    }
}
