using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The player's nameplate, from its five pieces: banner behind, frame round, badge beside,
    /// the name in its ink, the title under it. The default badge is the player's rank.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NameplateView : MonoBehaviour
    {
        public Image banner;
        public Image frame;
        public Image badge;
        public TMP_Text playerName;
        public TMP_Text title;

        public void Show(PlayerProgress progress, CosmeticCatalogue catalogue, UiArt art) =>
            Show(progress, catalogue, art, null);

        /// <summary>The plate as it would be with `tryOn` fitted in its place -- the shop's try-on.</summary>
        public void Show(PlayerProgress progress, CosmeticCatalogue catalogue, UiArt art, string tryOn)
        {
            if (progress == null || art == null) return;
            var parts = progress.parts;
            Cosmetic tried = catalogue != null && !string.IsNullOrEmpty(tryOn) ? catalogue.Find(tryOn) : null;
            if (tried != null && tried.slot != Slot.Plate) tried = null;

            Cosmetic b = Part(catalogue, parts, PlatePart.Banner, tried);
            Cosmetic f = Part(catalogue, parts, PlatePart.Frame, tried);
            Cosmetic t = Part(catalogue, parts, PlatePart.Title, tried);
            Cosmetic i = Part(catalogue, parts, PlatePart.Ink, tried);
            Cosmetic g = Part(catalogue, parts, PlatePart.Badge, tried);

            Sprite bs = art.Get(b != null ? b.Key : "plate.default");
            banner.sprite = bs != null ? bs : art.Get("plate.default");

            Sprite fs = f != null ? art.Get(f.Key) : null;
            frame.sprite = fs;
            frame.enabled = fs != null;

            Sprite gs = g == null || g.isDefault
                ? art.Get(RewardArt.RankKey(progress.Rank))
                : art.Get(RewardArt.BadgeIcon(g.id));
            badge.sprite = gs;
            badge.enabled = gs != null;
            badge.preserveAspect = true;

            playerName.text = progress.playerName;
            playerName.color = i != null && i.Tints ? (Color)i.tint : art.Colour("text", Color.white);

            bool titled = t != null && !t.isDefault;
            title.text = titled ? t.shown : progress.LeagueName.ToUpperInvariant();
            title.color = titled ? art.Colour("amber", Color.white) : art.Colour("muted", Color.grey);
        }

        static Cosmetic Part(CosmeticCatalogue catalogue, System.Collections.Generic.List<string> parts,
                             PlatePart part, Cosmetic tried)
        {
            if (tried != null && tried.platePart == part) return tried;
            return catalogue != null ? catalogue.Find(Wardrobe.FittedTo(catalogue, parts, part)) : null;
        }
    }
}
