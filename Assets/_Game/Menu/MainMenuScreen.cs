using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The first screen, over the cell: who you are, where you stand, what you have, and
    /// PLAY. Built in the editor by the UI pack installer and set as MenuUI's home panel, so
    /// it steps aside whenever a panel opens. Every button calls into a screen that already
    /// exists; this only reads the save.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuScreen : MonoBehaviour
    {
        [Header("Wiring")]
        public UiArt art;
        public MenuUI menu;
        public TrophyRoadScreen road;
        public SettingsScreen settings;
        public ShopScreen shop;
        public CosmeticCatalogue catalogue;
        [Tooltip("Found at runtime when empty.")]
        public PlayerProgress progress;

        [Header("Who")]
        public NameplateView plate;

        [Header("Rank")]
        public Image rankEmblem;
        public TMP_Text rankName;
        public TMP_Text trophies;
        public RectTransform rankFill;
        public TMP_Text toNext;
        public GameObject roadDot;
        public TMP_Text roadCount;

        [Header("Purse")]
        public TMP_Text gold;
        public TMP_Text crystals;
        public TMP_Text contracts;

        [Header("Play")]
        public RectTransform playButton;
        public TMP_Text mode;

        [Header("Friends and squads")]
        public FriendsScreen friends;
        public GameObject friendsDot;
        public TMP_Text friendsCount;
        [Tooltip("Found when empty: the two-on-two queue PLAY uses when the mode says squads.")]
        public SquadQueue squads;

        const string ModeKey = "menu.mode.squads";
        float _next;
        FriendsHub _hub;

        /// <summary>PLAY is two on two rather than one on one. Kept on this phone.</summary>
        public bool Squads
        {
            get => PlayerPrefs.GetInt(ModeKey, 0) == 1;
            set { PlayerPrefs.SetInt(ModeKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        PlayerProgress P => progress != null ? progress : PlayerProgress.Instance;

        void Awake()
        {
            if (menu == null) menu = FindFirstObjectByType<MenuUI>(FindObjectsInactive.Include);
            if (squads == null) squads = FindFirstObjectByType<SquadQueue>(FindObjectsInactive.Include);
            if (friends == null) friends = FindFirstObjectByType<FriendsScreen>(FindObjectsInactive.Include);
            _hub = FindFirstObjectByType<FriendsHub>(FindObjectsInactive.Include);
        }

        void OnEnable()
        {
            Refresh();
            _next = Time.unscaledTime + 1f;
        }

        void Update()
        {
            // Screens that sit over this one (the road, the settings) change the save
            // without closing it, so it looks again once a second.
            if (Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + 1f;
                Refresh();
            }
            if (playButton != null)
            {
                // PLAY breathes, slowly: the one thing on this screen that wants a thumb.
                float s = 1f + 0.018f * Mathf.Sin(Time.unscaledTime * 2.2f);
                playButton.localScale = new Vector3(s, s, 1f);
            }
        }

        public void Refresh()
        {
            PlayerProgress p = P;
            if (p == null || art == null) return;

            if (plate != null) plate.Show(p, catalogue, art);
            Rank rank = p.Rank;
            if (rankEmblem != null) rankEmblem.sprite = art.Get(RewardArt.RankKey(rank));
            if (rankName != null) rankName.text = p.matchesPlayed < 5 ? Loc.T("IN TRAINING") : Trophies.Name(p.trophies).ToUpperInvariant();
            if (trophies != null) trophies.text = p.trophies.ToString("N0");
            if (rankFill != null) rankFill.anchorMax = new Vector2(Mathf.Clamp01((float)Trophies.Progress(p.trophies)), 1f);
            if (toNext != null)
                toNext.text = rank == Rank.Champion ? Loc.T("THE TOP OF THE YARD")
                    : Loc.F("{0:N0} TO {1}", Trophies.ToNextRank(p.trophies),
                            Loc.T(((Rank)((int)rank + 1)).ToString()).ToUpperInvariant());

            int waiting = road != null && road.road != null ? p.RoadWaiting(road.road) : 0;
            if (roadDot != null) roadDot.SetActive(waiting > 0);
            if (roadCount != null) roadCount.text = waiting.ToString();

            if (gold != null) gold.text = p.gold.ToString("N0");
            if (crystals != null) crystals.text = p.crystals.ToString("N0");
            if (contracts != null) contracts.text = $"{p.dailiesDone}/{Purse.DailiesPerDay}";
            if (mode != null)
                mode.text = Squads && squads != null ? Loc.T("SQUADS  2 V 2")
                    : p.matchesPlayed < 5 ? Loc.T("TRAINING  1 V 1") : Loc.T("RANKED  1 V 1");

            int asks = _hub != null ? _hub.Waiting : 0;
            if (friendsDot != null) friendsDot.SetActive(asks > 0);
            if (friendsCount != null) friendsCount.text = asks.ToString();
        }

        // ------------------------------------------------------------------ buttons

        public void Play()
        {
            if (menu == null) return;
            if (Squads && squads != null) menu.PlayWith(squads);
            else menu.Play();
        }

        /// <summary>The tag over PLAY: one on one, or two on two with whoever is looking.</summary>
        public void ToggleMode()
        {
            Squads = !Squads;
            Refresh();
        }

        public void OpenFriends()
        {
            if (friends != null) friends.Open();
        }

        public void OpenRoad()
        {
            if (road != null) road.Open();
        }

        public void OpenSettings()
        {
            if (settings != null) settings.Open();
        }

        public void OpenShop() => Shop(0, -1);
        public void OpenInventory() => Shop(1, -1);
        public void OpenTreasury() => Shop(0, CosmeticCatalogue.Slots.Length + 1);
        public void OpenPlates() => Shop(1, System.Array.IndexOf(CosmeticCatalogue.Slots, Slot.Plate) + 1);

        public void OpenProfile()
        {
            if (menu != null) menu.Profile();
        }

        public void OpenContracts()
        {
            if (menu != null) menu.Dailies();
        }

        void Shop(int mode, int tab)
        {
            if (menu == null) return;
            menu.Shop();
            if (shop == null || !shop.isActiveAndEnabled) return;
            shop.Mode(mode);
            if (tab >= 0) shop.Tab(tab);
        }
    }
}
