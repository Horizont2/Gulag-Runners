using System.Collections;
using System.Collections.Generic;
using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The shop and the inventory: one screen, switched between them at the top. The cards
    /// and the panels are all built in the editor; this fills them from <see cref="ShopUI"/>
    /// (which buys, equips and tries on), from <see cref="ShopOffers"/> and from the save.
    /// The fighter stands in the open space on the left and wears whatever is picked.
    ///
    /// Tabs: the shop window first (the day's deals, crates, sets, the starter pack), then
    /// one per category, then the treasury (crystals for money, gold for crystals).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopScreen : MonoBehaviour
    {
        [Header("Wiring")]
        public ShopUI shop;
        public UiArt art;
        public CrystalOffers offers;
        public ShopOffers sales;
        public CrateReveal reveal;
        [Tooltip("Opens and closes this as its Shop panel. Found in the scene when empty.")]
        public MenuUI menu;

        [Header("Top")]
        public SettingsScreen.Choice mode = new SettingsScreen.Choice();
        public TMP_Text gold;
        public TMP_Text crystals;
        public TMP_Text notice;

        [Header("Tabs -- the window, one per slot, then the treasury")]
        public Image[] tabs = new Image[0];
        public Image[] tabIcons = new Image[0];
        public TMP_Text[] tabNames = new TMP_Text[0];
        public TMP_Text[] tabCounts = new TMP_Text[0];

        [Header("The window")]
        public GameObject window;
        public TMP_Text dealsClock;
        public ShopCardView[] deals = new ShopCardView[0];
        public TMP_Text[] crateName = new TMP_Text[0];
        public TMP_Text[] crateOdds = new TMP_Text[0];
        public TMP_Text[] cratePrice = new TMP_Text[0];
        public Image[] crateIcon = new Image[0];
        [Tooltip("Which of ShopOffers.crates each crate card sells.")]
        public int[] crateIndex = new int[0];
        public GameObject starter;
        public TMP_Text starterPrice;
        public TMP_Text starterContents;
        public int starterIndex = -1;
        public TMP_Text[] bundleName = new TMP_Text[0];
        public TMP_Text[] bundleSaving = new TMP_Text[0];
        public TMP_Text[] bundlePrice = new TMP_Text[0];
        public Image[] bundleArt = new Image[0];

        [Header("Grid")]
        public GameObject grid;
        public ScrollRect scroll;
        public ShopCardView[] cards = new ShopCardView[0];
        public TMP_Text empty;

        [Header("Detail")]
        public GameObject detail;
        public Image detailIcon;
        public Image detailOverlay;
        public TMP_Text detailBig;
        public TMP_Text detailName;
        public TMP_Text detailKind;
        [Tooltip("What the picked item changes and who sees it.")]
        public TMP_Text detailAbout;
        public Image detailStripe;
        public NameplateView plate;
        public Image actPlate;
        public TMP_Text actLabel;
        public GameObject actPrice;
        public TMP_Text actCost;
        public TMP_Text said;

        [Header("Treasury")]
        public GameObject treasury;
        [Tooltip("Which of CrystalOffers.packs each pack card sells.")]
        public int[] packIndex = new int[0];
        public TMP_Text[] packAmount = new TMP_Text[0];
        public TMP_Text[] packBonus = new TMP_Text[0];
        public TMP_Text[] packPrice = new TMP_Text[0];
        public GameObject[] packRibbon = new GameObject[0];
        public TMP_Text[] packRibbonText = new TMP_Text[0];
        public TMP_Text[] dealGold = new TMP_Text[0];
        public TMP_Text[] dealCost = new TMP_Text[0];

        int _tab;
        int _armed = -1;
        float _clockAt;
        Coroutine _notice;
        readonly List<Cosmetic> _showing = new List<Cosmetic>();

        const int WindowTab = 0;
        int TreasuryTab => CosmeticCatalogue.Slots.Length + 1;
        static int TabOf(Slot s) => System.Array.IndexOf(CosmeticCatalogue.Slots, s) + 1;
        PlayerProgress P => shop != null && shop.progress != null ? shop.progress : PlayerProgress.Instance;
        CosmeticCatalogue Cat => shop != null ? shop.catalogue : null;

        void Awake()
        {
            if (menu == null) menu = FindFirstObjectByType<MenuUI>(FindObjectsInactive.Include);
        }

        void OnEnable()
        {
            _tab = WindowTab;
            _armed = -1;
            Refresh();
        }

        void Update()
        {
            if (dealsClock != null && _tab == WindowTab && Time.unscaledTime >= _clockAt)
            {
                _clockAt = Time.unscaledTime + 1f;
                int s = Commerce.SecondsToNewDeals();
                dealsClock.text = Loc.F("NEW DEALS IN {0}", $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}");
                if (s <= 1) Refresh();
            }
        }

        // ------------------------------------------------------------------ what the buttons call

        public void Tab(int which)
        {
            _tab = Mathf.Clamp(which, 0, TreasuryTab);
            _armed = -1;
            if (_tab > WindowTab && _tab < TreasuryTab && shop != null) shop.OpenSlot(_tab - 1);
            Said("");
            Refresh();
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        /// <summary>The category a slot lives under, for screens that open the shop on one.</summary>
        public void TabFor(Slot slot) => Tab(TabOf(slot));
        public void OpenTreasury() => Tab(TreasuryTab);

        public void Mode(int which)
        {
            if (shop != null) shop.ShowOwnedOnly(which == 1);
            // The inventory has no window or treasury: nothing there is owned.
            if (which == 1 && (_tab == WindowTab || _tab == TreasuryTab)) Tab(1);
            else Refresh();
        }

        public void Tap(int index)
        {
            if (shop == null || index < 0 || index >= _showing.Count) return;
            shop.Pick(_showing[index].id);
            Refresh();
        }

        public void Act()
        {
            if (shop == null) return;
            shop.Act();
            Refresh();
        }

        /// <summary>
        /// A deal: the first tap tries it on and asks; the second buys. A deal is the one buy
        /// on this screen with no detail panel in front of it, so the question is the card.
        /// </summary>
        public void TapDeal(int index)
        {
            PlayerProgress p = P;
            CosmeticCatalogue cat = Cat;
            if (p == null || cat == null) return;
            List<string> today = p.TodaysDeals(cat, sales, PlayerProgress.Today);
            if (index < 0 || index >= today.Count) return;
            Cosmetic item = cat.Find(today[index]);
            if (item == null) return;
            if (shop != null) shop.Pick(item.id);
            if (Wardrobe.Owns(cat, p.owned, item.id)) { Notice(Loc.T("ALREADY YOURS")); _armed = -1; Refresh(); return; }

            int price = Commerce.DealPrice(item, index == 0, sales);
            if (_armed != index)
            {
                _armed = index;
                Notice(Loc.F("TAP AGAIN TO BUY {0} FOR {1:N0} GOLD", item.shown, price));
                Refresh();
                return;
            }
            _armed = -1;
            Sale s = p.BuyDeal(cat, sales, index, PlayerProgress.Today);
            Notice(s == Sale.Bought ? Loc.F("BOUGHT: {0}", item.shown) : Loc.T(s == Sale.NotEnoughGold ? "NOT ENOUGH GOLD" : "NOT BOUGHT"));
            if (s == Sale.Bought && shop != null) shop.Wear();
            Refresh();
        }

        public void OpenCrate(int card)
        {
            PlayerProgress p = P;
            if (p == null || sales == null || card < 0 || card >= crateIndex.Length) return;
            int i = crateIndex[card];
            if (i < 0 || i >= sales.crates.Length) return;
            CrateDraw d = p.OpenCrate(Cat, sales.crates[i]);
            switch (d.result)
            {
                case Sale.Bought:
                    if (reveal != null) reveal.Show(p.lastDraws);
                    else Notice(Loc.F("NEW: {0}", d.item));
                    break;
                case Sale.NotEnoughGold: Notice(Loc.F("NEEDS {0:N0} GOLD", sales.crates[i].gold)); break;
                case Sale.NothingLeft:
                    Notice(Loc.F("NOTHING {0} LEFT FOR YOU IN THIS CRATE",
                                 Loc.T(Commerce.MainTier(sales.crates[i]).ToString().ToUpperInvariant())));
                    break;
            }
            Refresh();
        }

        public void BuyBundle(int i)
        {
            PlayerProgress p = P;
            if (p == null || sales == null || i < 0 || i >= sales.bundles.Length) return;
            Sale s = p.BuyBundle(Cat, sales.bundles[i]);
            Notice(s switch
            {
                Sale.Bought => Loc.F("SET BOUGHT: {0}", sales.bundles[i].shown),
                Sale.NotEnoughCrystals => Loc.T("NOT ENOUGH CRYSTALS"),
                Sale.AlreadyOwned => Loc.T("YOU OWN THE WHOLE SET"),
                _ => Loc.T("NOT BOUGHT"),
            });
            Refresh();
        }

        /// <summary>Wired to ShopUI's line: what just happened.</summary>
        public void Said(string line)
        {
            if (said != null) said.text = line ?? "";
        }

        public void BuyPack(int i)
        {
            if (offers == null || i < 0 || i >= offers.packs.Length) return;
            CrystalOffers.Pack pack = offers.packs[i];
            Notice("...");
            Treasury.Buy(P, pack, (ok, why) =>
            {
                Notice(ok ? (pack.IsBundle ? Loc.T("THANK YOU -- IT IS ALL YOURS") : Loc.F("+{0:N0} CRYSTALS", pack.Total))
                          : (why ?? Loc.T("NOT BOUGHT")).ToUpperInvariant());
                Refresh();
            });
        }

        public void Exchange(int i)
        {
            if (offers == null || i < 0 || i >= offers.gold.Length) return;
            CrystalOffers.GoldDeal deal = offers.gold[i];
            Notice(Treasury.Exchange(P, deal) ? Loc.F("+{0:N0} GOLD", deal.gold) : Loc.T("NOT ENOUGH CRYSTALS"));
            Refresh();
        }

        public void Close()
        {
            if (shop != null) shop.Wear();
            if (menu != null) menu.Back();
            else gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ drawing

        public void Refresh()
        {
            if (art == null) return;
            PlayerProgress p = P;
            CosmeticCatalogue cat = Cat;
            if (gold != null) gold.text = p != null ? p.gold.ToString("N0") : "0";
            if (crystals != null) crystals.text = p != null ? p.crystals.ToString("N0") : "0";
            bool inventory = shop != null && shop.ownedOnly;
            mode.Show(inventory ? 1 : 0, art);

            for (int i = 0; i < tabs.Length; i++)
            {
                bool on = i == _tab;
                // The window and the treasury sell; there is nothing of theirs to own.
                bool usable = !inventory || (i != WindowTab && i != TreasuryTab);
                if (tabs[i] != null)
                {
                    tabs[i].sprite = art.Get(on ? "seg.on" : "seg.off");
                    tabs[i].color = usable ? Color.white : new Color(1f, 1f, 1f, 0.35f);
                    tabs[i].raycastTarget = usable;
                }
                if (i < tabIcons.Length && tabIcons[i] != null)
                    tabIcons[i].color = on ? art.Colour("amberInk", Color.black) : Color.white;
                if (i < tabNames.Length && tabNames[i] != null)
                    tabNames[i].color = on ? art.Colour("amberInk", Color.black) : art.Colour("text", Color.white);
                int slot = i - 1;
                if (i < tabCounts.Length && tabCounts[i] != null && slot >= 0 && slot < CosmeticCatalogue.Slots.Length)
                {
                    Slot s = CosmeticCatalogue.Slots[slot];
                    tabCounts[i].text = $"{Wardrobe.OwnedIn(cat, p != null ? p.owned : null, s)}/{(cat != null ? cat.InSlot(s).Count : 0)}";
                    tabCounts[i].color = on ? art.Colour("amberInk", Color.black) : art.Colour("muted", Color.grey);
                }
            }

            bool win = _tab == WindowTab, vault = _tab == TreasuryTab;
            if (window != null) window.SetActive(win);
            if (grid != null) grid.SetActive(!win && !vault);
            if (detail != null) detail.SetActive(!win && !vault);
            if (treasury != null) treasury.SetActive(vault);
            if (win) DrawWindow(p, cat);
            else if (vault) DrawTreasury(p);
            else DrawGrid(p, cat);
        }

        void DrawWindow(PlayerProgress p, CosmeticCatalogue cat)
        {
            _clockAt = 0f;
            List<string> today = p != null ? p.TodaysDeals(cat, sales, PlayerProgress.Today) : new List<string>();
            for (int i = 0; i < deals.Length; i++)
            {
                ShopCardView c = deals[i];
                if (c == null) continue;
                Cosmetic item = i < today.Count && cat != null ? cat.Find(today[i]) : null;
                c.gameObject.SetActive(item != null);
                if (item == null) continue;
                bool mine = Wardrobe.Owns(cat, p.owned, item.id);
                int price = Commerce.DealPrice(item, i == 0, sales);
                c.Show(RewardArt.Of(item, cat, art), price, mine, false, _armed == i, p.gold >= price, art);
                if (c.oldPrice != null) c.oldPrice.text = mine ? "" : item.Cost.ToString("N0");
                if (c.saleTag != null) c.saleTag.SetActive(!mine);
                if (c.saleText != null && sales != null)
                    c.saleText.text = $"-{(i == 0 ? sales.featuredDiscount : sales.dealDiscount)}%";
            }

            for (int i = 0; i < crateIndex.Length; i++)
            {
                ShopOffers.Crate crate = sales != null && crateIndex[i] >= 0 && crateIndex[i] < sales.crates.Length
                    ? sales.crates[crateIndex[i]] : null;
                if (crate == null) continue;
                if (i < crateName.Length) crateName[i].text = Loc.T(crate.shown);
                if (i < crateOdds.Length) crateOdds[i].text = crate.Odds;
                bool left = Commerce.CanDraw(cat, p != null ? p.owned : null, crate);
                if (i < cratePrice.Length)
                {
                    cratePrice[i].text = left ? crate.gold.ToString("N0") : Loc.T("SOLD OUT");
                    cratePrice[i].color = left && p != null && p.gold >= crate.gold
                        ? art.Colour("amberInk", Color.black) : art.Colour("danger", Color.red);
                }
                if (i < crateIcon.Length && crateIcon[i] != null)
                {
                    Sprite s = art.Get("icon." + crate.id);
                    if (s != null) crateIcon[i].sprite = s;
                }
            }

            CrystalOffers.Pack pack = offers != null && starterIndex >= 0 && starterIndex < offers.packs.Length
                ? offers.packs[starterIndex] : null;
            bool canStart = pack != null && offers.Available(pack, p);
            if (starter != null) starter.SetActive(canStart);
            if (canStart)
            {
                string local = Store.Current.PriceOf(pack.productId);
                if (starterPrice != null) starterPrice.text = string.IsNullOrEmpty(local) ? pack.fallbackPrice : local;
                if (starterContents != null) starterContents.text = Contents(pack, cat);
            }

            for (int i = 0; i < bundleName.Length; i++)
            {
                ShopOffers.Bundle b = sales != null && i < sales.bundles.Length ? sales.bundles[i] : null;
                Transform card = bundleName[i] != null ? bundleName[i].transform.parent : null;
                if (card != null) card.gameObject.SetActive(b != null);
                if (b == null) continue;
                bundleName[i].text = b.shown;
                int price = Commerce.BundlePrice(cat, p != null ? p.owned : null, b);
                if (i < bundleSaving.Length) bundleSaving[i].text = price == 0 ? Loc.T("ALL OWNED") : Loc.F("SAVE {0}%", Commerce.BundleSaving(cat, b));
                if (i < bundlePrice.Length)
                {
                    bundlePrice[i].text = price == 0 ? Loc.T("OWNED") : price.ToString("N0");
                    bundlePrice[i].color = p != null && p.crystals >= price ? art.Colour("ink", Color.black) : art.Colour("danger", Color.red);
                }
                if (i < bundleArt.Length && bundleArt[i] != null)
                {
                    Sprite s = art.Get(b.art);
                    bundleArt[i].sprite = s;
                    bundleArt[i].enabled = s != null;
                }
            }
        }

        static string Contents(CrystalOffers.Pack pack, CosmeticCatalogue cat)
        {
            List<string> parts = new List<string>();
            if (pack.Total > 0) parts.Add($"{pack.Total:N0} CRYSTALS");
            if (pack.gold > 0) parts.Add($"{pack.gold:N0} GOLD");
            if (pack.cosmetics != null)
                foreach (string id in pack.cosmetics)
                {
                    Cosmetic c = cat != null ? cat.Find(id) : null;
                    if (c != null) parts.Add(c.shown);
                }
            return string.Join("  ·  ", parts);
        }

        void DrawGrid(PlayerProgress p, CosmeticCatalogue cat)
        {
            _showing.Clear();
            if (shop != null) _showing.AddRange(shop.Showing());
            List<string> owned = p != null ? p.owned : null;
            List<string> worn = p != null ? p.equipped : null;
            List<string> parts = p != null ? p.parts : null;

            for (int i = 0; i < cards.Length; i++)
            {
                ShopCardView c = cards[i];
                if (c == null) continue;
                bool on = i < _showing.Count;
                c.gameObject.SetActive(on);
                if (!on) continue;
                Cosmetic item = _showing[i];
                bool mine = Wardrobe.Owns(cat, owned, item.id);
                bool wearing = Wardrobe.IsPieced(item.slot) ? Wardrobe.IsFitted(cat, parts, item.id)
                                                            : Wardrobe.IsWorn(cat, worn, item.id);
                c.Show(RewardArt.Of(item, cat, art), item.Cost, mine, wearing, shop.picked == item.id,
                       p != null && p.gold >= item.Cost, art);
                if (!mine && item.earned && c.ownedText != null) c.ownedText.text = Loc.T("ROAD ONLY");
            }
            if (empty != null)
            {
                empty.gameObject.SetActive(_showing.Count == 0);
                empty.text = Loc.T(shop != null && shop.ownedOnly ? "NOTHING OWNED HERE YET" : "NOTHING ON SALE HERE");
            }

            Cosmetic picked = cat != null && shop != null ? cat.Find(shop.picked) : null;
            if (detail != null) detail.SetActive(picked != null);
            if (picked == null) return;

            RewardLook look = RewardArt.Of(picked, cat, art);
            detailIcon.sprite = look.icon;
            detailIcon.color = look.iconTint;
            detailIcon.enabled = look.icon != null;
            detailOverlay.sprite = look.overlay;
            detailOverlay.enabled = look.overlay != null;
            detailBig.text = look.bigText ?? "";
            detailBig.color = look.bigTextColour;
            detailBig.gameObject.SetActive(!string.IsNullOrEmpty(look.bigText));
            detailName.text = picked.shown;
            Color tone = RewardArt.RarityColour((int)picked.tier, art);
            detailStripe.color = tone;
            detailKind.text = $"{CosmeticText.Kind(picked)}  ·  <color=#{ColorUtility.ToHtmlStringRGB(tone)}>{Loc.T(picked.tier.ToString().ToUpperInvariant())}</color>";
            if (detailAbout != null) detailAbout.text = CosmeticText.About(picked);

            bool isPlate = picked.slot == Slot.Plate;
            if (plate != null)
            {
                plate.gameObject.SetActive(isPlate);
                if (isPlate) plate.Show(p, cat, art, picked.id);
            }

            string verb = Wardrobe.Verb(cat, owned, worn, parts, picked.id);
            bool roadOnly = picked.earned && !Wardrobe.Owns(cat, owned, picked.id);
            bool buying = verb == "BUY" && !roadOnly;
            bool done = verb == "WORN" || verb == "FITTED" || roadOnly;
            bool afford = p != null && p.gold >= picked.Cost;
            actLabel.text = Loc.T(roadOnly ? "ON THE TROPHY ROAD" : buying ? "BUY" : verb);
            actLabel.alignment = buying ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
            actPrice.SetActive(buying);
            actCost.text = picked.Cost.ToString("N0");
            actPlate.sprite = art.Get(done ? "btn.secondary" : buying && !afford ? "btn.secondary" : "btn.primary");
            actLabel.color = done || (buying && !afford) ? art.Colour("muted", Color.grey) : art.Colour("amberInk", Color.black);
            actCost.color = afford ? art.Colour("amberInk", Color.black) : art.Colour("danger", Color.red);
        }

        void DrawTreasury(PlayerProgress p)
        {
            if (offers == null) return;
            for (int i = 0; i < packAmount.Length; i++)
            {
                int k = i < packIndex.Length ? packIndex[i] : i;
                bool on = k >= 0 && k < offers.packs.Length;
                Transform card = packAmount[i] != null ? packAmount[i].transform.parent : null;
                if (card != null) card.gameObject.SetActive(on);
                if (!on) continue;
                CrystalOffers.Pack pk = offers.packs[k];
                packAmount[i].text = pk.crystals.ToString("N0");
                if (i < packBonus.Length && packBonus[i] != null)
                    packBonus[i].text = pk.bonus > 0 ? Loc.F("+{0:N0} BONUS", pk.bonus) : "";
                string local = Store.Current.PriceOf(pk.productId);
                if (i < packPrice.Length && packPrice[i] != null)
                    packPrice[i].text = string.IsNullOrEmpty(local) ? pk.fallbackPrice : local;
                bool ribbon = !string.IsNullOrEmpty(pk.ribbon);
                if (i < packRibbon.Length && packRibbon[i] != null) packRibbon[i].SetActive(ribbon);
                if (ribbon && i < packRibbonText.Length && packRibbonText[i] != null) packRibbonText[i].text = Loc.T(pk.ribbon);
            }
            for (int i = 0; i < dealGold.Length; i++)
            {
                bool on = i < offers.gold.Length;
                Transform card = dealGold[i] != null ? dealGold[i].transform.parent : null;
                if (card != null) card.gameObject.SetActive(on);
                if (!on) continue;
                dealGold[i].text = offers.gold[i].gold.ToString("N0");
                if (i < dealCost.Length && dealCost[i] != null)
                {
                    dealCost[i].text = offers.gold[i].crystals.ToString("N0");
                    dealCost[i].color = p != null && p.crystals >= offers.gold[i].crystals
                        ? art.Colour("amberInk", Color.black) : art.Colour("danger", Color.red);
                }
            }
        }

        // ------------------------------------------------------------------ the line at the bottom

        void Notice(string line)
        {
            Said(line);
            if (notice == null) return;
            if (_notice != null) StopCoroutine(_notice);
            _notice = StartCoroutine(Fade(line));
        }

        IEnumerator Fade(string line)
        {
            notice.text = line;
            notice.gameObject.SetActive(true);
            for (float t = 0f; t < 2.4f; t += Time.unscaledDeltaTime)
            {
                notice.alpha = t < 0.12f ? t / 0.12f : t > 2f ? 1f - (t - 2f) / 0.4f : 1f;
                yield return null;
            }
            notice.gameObject.SetActive(false);
        }

    }
}
