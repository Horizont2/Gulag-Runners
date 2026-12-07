using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The player's file: the nameplate, the rank and the whole ladder with where they stand
    /// on it, and the record -- matches, wins, best trophies, days in a row, what they own.
    /// MenuUI opens it as its profile panel. Read straight off the save.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProfileScreen : MonoBehaviour
    {
        public UiArt art;
        public MenuUI menu;
        public ShopScreen shop;
        public CosmeticCatalogue catalogue;
        [Tooltip("Found at runtime when empty.")]
        public PlayerProgress progress;

        [Header("Parts")]
        public NameplateView plate;
        public Image rank;
        public TMP_Text rankName;
        public TMP_Text trophies;
        public TMP_Text best;
        public TMP_Text[] stats = new TMP_Text[0];
        public Image[] ladder = new Image[0];
        public RectTransform you;

        PlayerProgress P => progress != null ? progress : PlayerProgress.Instance;

        void OnEnable() => Refresh();

        public void Refresh()
        {
            PlayerProgress p = P;
            if (p == null || art == null) return;
            if (plate != null) plate.Show(p, catalogue, art);
            Rank r = p.Rank;
            if (rank != null) rank.sprite = art.Get(RewardArt.RankKey(r));
            if (rankName != null) rankName.text = p.matchesPlayed < 5 ? Loc.T("IN TRAINING") : Trophies.Name(p.trophies).ToUpperInvariant();
            if (trophies != null) trophies.text = p.trophies.ToString("N0");
            if (best != null) best.text = Loc.F("BEST {0:N0}", p.bestTrophies);

            int owned = 0, all = 0;
            if (catalogue != null)
                foreach (Cosmetic c in catalogue.items)
                {
                    if (c == null || c.isDefault) continue;
                    all++;
                    if (Wardrobe.Owns(catalogue, p.owned, c.id)) owned++;
                }
            string[] values =
            {
                p.matchesPlayed.ToString("N0"),
                p.matchesWon.ToString("N0"),
                p.matchesPlayed > 0 ? Mathf.RoundToInt(100f * p.matchesWon / p.matchesPlayed) + "%" : "—",
                p.daysInARow.ToString(),
                $"{owned} / {all}",
                Loc.T(p.hasRoadPremium ? "PREMIUM" : "FREE"),
            };
            for (int i = 0; i < stats.Length && i < values.Length; i++)
                if (stats[i] != null) stats[i].text = values[i];

            for (int i = 0; i < ladder.Length; i++)
                if (ladder[i] != null) ladder[i].color = i <= (int)r ? Color.white : new Color(1f, 1f, 1f, 0.28f);
            if (you != null && (int)r < ladder.Length && ladder[(int)r] != null)
                you.anchoredPosition = new Vector2(((RectTransform)ladder[(int)r].transform).anchoredPosition.x, you.anchoredPosition.y);
        }

        public void EditPlate()
        {
            if (menu == null) return;
            menu.Shop();
            if (shop == null || !shop.isActiveAndEnabled) return;
            shop.Mode(1);
            shop.TabFor(Slot.Plate);
        }

        public void Close()
        {
            if (menu != null) menu.Back();
            else gameObject.SetActive(false);
        }
    }
}
