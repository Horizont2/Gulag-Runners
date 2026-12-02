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
    /// (which does the buying, equipping and trying on) and the save. The fighter stands
    /// in the open space on the left and wears whatever is picked.
    ///
    /// The last tab is the treasury: crystals for money, gold for crystals.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopScreen : MonoBehaviour
    {
        [Header("Wiring")]
        public ShopUI shop;
        public UiArt art;
        public CrystalOffers offers;
        [Tooltip("Opens and closes this as its Shop panel. Found in the scene when empty.")]
        public MenuUI menu;

        [Header("Top")]
        public SettingsScreen.Choice mode = new SettingsScreen.Choice();
        public TMP_Text gold;
        public TMP_Text crystals;

        [Header("Tabs -- one per slot, then the treasury")]
        public Image[] tabs = new Image[0];
        public Image[] tabIcons = new Image[0];
        public TMP_Text[] tabNames = new TMP_Text[0];
        public TMP_Text[] tabCounts = new TMP_Text[0];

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
        public Image detailStripe;
        public NameplateView plate;
        public Image actPlate;
        public TMP_Text actLabel;
        public GameObject actPrice;
        public TMP_Text actCost;
        public TMP_Text said;

        [Header("Treasury")]
        public GameObject treasury;
        public TMP_Text[] packAmount = new TMP_Text[0];
        public TMP_Text[] packBonus = new TMP_Text[0];
        public TMP_Text[] packPrice = new TMP_Text[0];
        public GameObject[] packRibbon = new GameObject[0];
        public TMP_Text[] packRibbonText = new TMP_Text[0];
        public TMP_Text[] dealGold = new TMP_Text[0];
        public TMP_Text[] dealCost = new TMP_Text[0];

        int _tab;
        readonly List<Cosmetic> _showing = new List<Cosmetic>();

        int TreasuryTab => CosmeticCatalogue.Slots.Length;
        PlayerProgress P => shop != null && shop.progress != null ? shop.progress : PlayerProgress.Instance;

        void Awake()
        {
            if (menu == null) menu = FindFirstObjectByType<MenuUI>(FindObjectsInactive.Include);
        }

        void OnEnable()
        {
            _tab = Mathf.Clamp(System.Array.IndexOf(CosmeticCatalogue.Slots, shop != null ? shop.slot : Slot.Runner), 0, TreasuryTab);
            Refresh();
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        // ------------------------------------------------------------------ what the buttons call

        public void Tab(int which)
        {
            _tab = Mathf.Clamp(which, 0, TreasuryTab);
            if (_tab < TreasuryTab && shop != null) shop.OpenSlot(_tab);
            Said("");
            Refresh();
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        public void Mode(int which)
        {
            if (shop != null) shop.ShowOwnedOnly(which == 1);
            if (_tab == TreasuryTab) Tab(0);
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

        /// <summary>Wired to ShopUI's line: what just happened.</summary>
        public void Said(string line)
        {
            if (said != null) said.text = line ?? "";
        }

        public void BuyPack(int i)
        {
            if (offers == null || i < 0 || i >= offers.packs.Length) return;
            CrystalOffers.Pack pack = offers.packs[i];
            Said("...");
            Treasury.Buy(P, pack, (ok, why) =>
            {
                Said(ok ? $"+{pack.Total:N0} CRYSTALS" : (why ?? "NOT BOUGHT").ToUpperInvariant());
                Refresh();
            });
        }

        public void Exchange(int i)
        {
            if (offers == null || i < 0 || i >= offers.gold.Length) return;
            CrystalOffers.GoldDeal deal = offers.gold[i];
            Said(Treasury.Exchange(P, deal) ? $"+{deal.gold:N0} GOLD" : "NOT ENOUGH CRYSTALS");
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
            if (gold != null) gold.text = p != null ? p.gold.ToString("N0") : "0";
            if (crystals != null) crystals.text = p != null ? p.crystals.ToString("N0") : "0";
            mode.Show(shop != null && shop.ownedOnly ? 1 : 0, art);

            CosmeticCatalogue cat = shop != null ? shop.catalogue : null;
            for (int i = 0; i < tabs.Length; i++)
            {
                bool on = i == _tab;
                if (tabs[i] != null) tabs[i].sprite = art.Get(on ? "seg.on" : "seg.off");
                if (i < tabIcons.Length && tabIcons[i] != null)
                    tabIcons[i].color = on ? art.Colour("amberInk", Color.black) : Color.white;
                if (i < tabNames.Length && tabNames[i] != null)
                    tabNames[i].color = on ? art.Colour("amberInk", Color.black) : art.Colour("text", Color.white);
                if (i < tabCounts.Length && tabCounts[i] != null && i < CosmeticCatalogue.Slots.Length)
                {
                    Slot s = CosmeticCatalogue.Slots[i];
                    tabCounts[i].text = $"{Wardrobe.OwnedIn(cat, p != null ? p.owned : null, s)}/{(cat != null ? cat.InSlot(s).Count : 0)}";
                    tabCounts[i].color = on ? art.Colour("amberInk", Color.black) : art.Colour("muted", Color.grey);
                }
            }

            bool vault = _tab == TreasuryTab;
            if (grid != null) grid.SetActive(!vault);
            if (detail != null) detail.SetActive(!vault);
            if (treasury != null) treasury.SetActive(vault);
            if (vault) DrawTreasury();
            else DrawGrid(p, cat);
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
            }
            if (empty != null)
            {
                empty.gameObject.SetActive(_showing.Count == 0);
                empty.text = shop != null && shop.ownedOnly ? "NOTHING OWNED HERE YET" : "NOTHING ON SALE HERE";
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
            detailKind.text = $"{Kind(picked)}  ·  <color=#{ColorUtility.ToHtmlStringRGB(tone)}>{picked.tier.ToString().ToUpperInvariant()}</color>";

            bool isPlate = picked.slot == Slot.Plate;
            if (plate != null)
            {
                plate.gameObject.SetActive(isPlate);
                if (isPlate) plate.Show(p, cat, art, picked.id);
            }

            string verb = Wardrobe.Verb(cat, owned, worn, parts, picked.id);
            bool buying = verb == "BUY";
            bool done = verb == "WORN" || verb == "FITTED";
            bool afford = p != null && p.gold >= picked.Cost;
            actLabel.text = buying ? "BUY" : verb;
            actLabel.alignment = buying ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
            actPrice.SetActive(buying);
            actCost.text = picked.Cost.ToString("N0");
            actPlate.sprite = art.Get(done ? "btn.secondary" : buying && !afford ? "btn.secondary" : "btn.primary");
            actLabel.color = done || (buying && !afford) ? art.Colour("muted", Color.grey) : art.Colour("amberInk", Color.black);
            actCost.color = afford ? art.Colour("amberInk", Color.black) : art.Colour("danger", Color.red);
        }

        void DrawTreasury()
        {
            if (offers == null) return;
            for (int i = 0; i < packAmount.Length; i++)
            {
                bool on = i < offers.packs.Length;
                Transform card = packAmount[i] != null ? packAmount[i].transform.parent : null;
                if (card != null) card.gameObject.SetActive(on);
                if (!on) continue;
                CrystalOffers.Pack pk = offers.packs[i];
                packAmount[i].text = pk.crystals.ToString("N0");
                if (i < packBonus.Length && packBonus[i] != null)
                    packBonus[i].text = pk.bonus > 0 ? $"+{pk.bonus:N0} BONUS" : "";
                string local = Store.Current.PriceOf(pk.productId);
                if (i < packPrice.Length && packPrice[i] != null)
                    packPrice[i].text = string.IsNullOrEmpty(local) ? pk.fallbackPrice : local;
                bool ribbon = !string.IsNullOrEmpty(pk.ribbon);
                if (i < packRibbon.Length && packRibbon[i] != null) packRibbon[i].SetActive(ribbon);
                if (ribbon && i < packRibbonText.Length && packRibbonText[i] != null) packRibbonText[i].text = pk.ribbon;
            }
            for (int i = 0; i < dealGold.Length; i++)
            {
                bool on = i < offers.gold.Length;
                Transform card = dealGold[i] != null ? dealGold[i].transform.parent : null;
                if (card != null) card.gameObject.SetActive(on);
                if (!on) continue;
                dealGold[i].text = offers.gold[i].gold.ToString("N0");
                if (i < dealCost.Length && dealCost[i] != null) dealCost[i].text = offers.gold[i].crystals.ToString("N0");
            }
        }

        static string Kind(Cosmetic c) => c.slot switch
        {
            Slot.Plate => "PLATE " + CosmeticCatalogue.Name(c.platePart),
            Slot.Lock => "LOCK " + CosmeticCatalogue.Name(c.part),
            Slot.Runner => "RUNNER",
            Slot.Weapon => "WEAPON FINISH",
            Slot.Knockout => "KNOCKOUT",
            _ => "POSE",
        };
    }
}
