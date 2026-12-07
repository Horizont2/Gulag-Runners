using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>One reward on the trophy road. Built by the UI pack installer, drawn from state.</summary>
    [DisallowMultipleComponent]
    public sealed class RewardCardView : MonoBehaviour
    {
        public enum State
        {
            NotReached,
            NeedsPremium,
            Claimable,
            Claimed,
        }

        [Header("Which reward")]
        public int tier;
        public Lane lane;
        public TrophyRoadScreen screen;

        [Header("Parts")]
        public Image background;
        public Image glow;
        public Image claimableRing;
        public Image tile;
        public Image icon;
        public Image overlay;
        public TMP_Text bigText;
        public TMP_Text amount;
        public TMP_Text label;
        public GameObject rarity;
        public Image rarityPill;
        public TMP_Text rarityText;
        public GameObject claimedBadge;
        public GameObject lockBadge;
        public GameObject claimButton;

        public State Current { get; private set; }

        public void Show(RewardLook look, State state, UiArt art)
        {
            Current = state;

            icon.sprite = look.icon;
            icon.color = look.iconTint;
            icon.enabled = look.icon != null;
            icon.preserveAspect = true;

            overlay.sprite = look.overlay;
            overlay.enabled = look.overlay != null;
            overlay.preserveAspect = true;

            bigText.text = look.bigText ?? "";
            bigText.color = look.bigTextColour;
            bigText.gameObject.SetActive(!string.IsNullOrEmpty(look.bigText));

            amount.text = look.amount ?? "";
            amount.gameObject.SetActive(!string.IsNullOrEmpty(look.amount));
            label.text = look.name ?? "";

            rarity.SetActive(look.rarity >= 0);
            if (look.rarity >= 0)
            {
                Color tone = RewardArt.RarityColour(look.rarity, art);
                rarityPill.color = tone;
                rarityText.color = tone;
                // The kind rather than the tier word: the colour already says the tier, and
                // "RARE" alone does not say whether the thing is a colour, an effect or a lock part.
                rarityText.text = string.IsNullOrEmpty(look.kindShort)
                    ? Loc.T(((Tier)look.rarity).ToString().ToUpperInvariant())
                    : look.kindShort;
            }

            bool claimable = state == State.Claimable;
            glow.enabled = claimable;
            claimableRing.enabled = claimable;
            claimButton.SetActive(claimable);
            label.gameObject.SetActive(!claimable);
            claimedBadge.SetActive(state == State.Claimed);
            lockBadge.SetActive(state == State.NotReached || state == State.NeedsPremium);

            // What is already taken, and what is not yet within reach, step back.
            float a = state == State.Claimed ? 0.3f : state == State.NotReached ? 0.6f : 1f;
            Color c = icon.color; c.a = a * look.iconTint.a; icon.color = c;
            Color o = overlay.color; o.a = a; overlay.color = o;
            Color b = bigText.color; b.a = a; bigText.color = b;
        }

        /// <summary>Wired to the card's button by the installer.</summary>
        public void Press()
        {
            if (screen != null) screen.Press(this);
        }
    }
}
