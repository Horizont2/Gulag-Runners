using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>One card in the shop's grid. Built in the editor; the screen fills it.</summary>
    [DisallowMultipleComponent]
    public sealed class ShopCardView : MonoBehaviour
    {
        public ShopScreen screen;
        public int index;
        [Tooltip("One of the day's deals rather than a card in the grid.")]
        public bool deal;

        [Header("Parts")]
        public Image background;
        public Image selected;
        public Image icon;
        public Image overlay;
        public TMP_Text bigText;
        public TMP_Text label;
        public Image stripe;
        public TMP_Text rarity;
        public GameObject priceRow;
        public TMP_Text price;
        public GameObject ownedTag;
        public TMP_Text ownedText;

        [Header("A deal's extras (optional)")]
        public TMP_Text oldPrice;
        public GameObject saleTag;
        public TMP_Text saleText;

        public void Show(RewardLook look, int cost, bool owned, bool worn, bool picked, bool affordable, UiArt art)
        {
            icon.sprite = look.icon;
            icon.color = look.iconTint;
            icon.enabled = look.icon != null;
            overlay.sprite = look.overlay;
            overlay.enabled = look.overlay != null;
            bigText.text = look.bigText ?? "";
            bigText.color = look.bigTextColour;
            bigText.gameObject.SetActive(!string.IsNullOrEmpty(look.bigText));
            label.text = look.name ?? "";

            Color tone = RewardArt.RarityColour(Mathf.Max(0, look.rarity), art);
            stripe.color = tone;
            rarity.color = tone;
            string tier = Loc.T(((GulagRunners.Meta.Tier)Mathf.Max(0, look.rarity)).ToString().ToUpperInvariant());
            rarity.text = string.IsNullOrEmpty(look.kindShort) ? tier : tier + " · " + look.kindShort;

            selected.enabled = picked;
            priceRow.SetActive(!owned);
            price.text = cost.ToString("N0");
            price.color = affordable ? art.Colour("text", Color.white) : art.Colour("danger", Color.red);
            ownedTag.SetActive(owned);
            ownedText.text = Loc.T(worn ? "WORN" : "OWNED");
        }

        public void Press()
        {
            if (screen == null) return;
            if (deal) screen.TapDeal(index);
            else screen.Tap(index);
        }
    }
}
