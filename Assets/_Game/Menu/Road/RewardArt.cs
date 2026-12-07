using GulagRunners.Meta;
using UnityEngine;

namespace GulagRunners.Game
{
    /// <summary>How one reward is drawn on a card: which picture, what text, what rarity.</summary>
    public struct RewardLook
    {
        public Sprite icon;
        public Color iconTint;
        public Sprite overlay;
        public string bigText;
        public Color bigTextColour;
        public string name;
        public string amount;
        public int rarity;          // -1 none, else Tier
        public string kind;         // "WEAPON FINISH" -- empty for gold, crystals and crates
        public string kindShort;    // "FINISH"
        public string about;        // one line: what it changes and who sees it
    }

    /// <summary>
    /// Turns a reward into a picture. Everything that has art of its own shows it -- a
    /// banner shows the banner, a frame shows itself on a bare plate -- and what is only words
    /// or a colour is shown AS words or colour: a title is its text, an ink is "Aa" in it.
    /// </summary>
    public static class RewardArt
    {
        public static RewardLook Look(RoadReward r, CosmeticCatalogue catalogue, UiArt art)
        {
            RewardLook look = new RewardLook
            {
                iconTint = Color.white, bigTextColour = Color.white, rarity = -1,
                name = "", amount = "", bigText = "", kind = "", kindShort = "", about = "",
            };
            if (r == null || art == null) return look;

            if (r.kind == RewardKind.Crystals)
            {
                look.icon = art.Get("icon.crystals");
                look.name = Loc.T("CRYSTALS");
                look.amount = "×" + r.amount.ToString("N0");
                look.rarity = 2;
                return look;
            }

            if (r.kind == RewardKind.Crate)
            {
                // A crate's art is keyed by its id: "crate.strongbox" is drawn with "icon.crate.strongbox".
                look.icon = art.Get("icon." + r.cosmetic);
                if (look.icon == null) look.icon = art.Get("icon.chest");
                string id = r.cosmetic ?? "";
                look.name = id.Contains("strongbox") ? Loc.T("STRONGBOX")
                    : Loc.F("{0} CRATE", Loc.T(id.Substring(id.LastIndexOf('.') + 1).ToUpperInvariant()));
                look.amount = r.amount > 1 ? "×" + r.amount : "";
                look.rarity = id.Contains("strongbox") ? 2 : id.Contains("contraband") ? 1 : 0;
                return look;
            }

            if (r.kind == RewardKind.Gold)
            {
                look.icon = art.Get(r.amount >= 500 ? "icon.pouch" : "icon.coins");
                look.name = Loc.T("GOLD");
                look.amount = "×" + r.amount.ToString("N0");
                return look;
            }

            Cosmetic item = catalogue != null ? catalogue.Find(r.cosmetic) : null;
            if (item == null)
            {
                look.name = r.cosmetic;
                return look;
            }

            look.name = item.shown;
            look.rarity = (int)item.tier;
            look.kind = CosmeticText.Kind(item);
            look.kindShort = CosmeticText.Short(item);
            look.about = CosmeticText.About(item);
            int extra = r.more != null ? r.more.Length : 0;
            if (extra > 0) look.amount = "+" + extra;

            // A picture of the thing itself, drawn for every item that is not already a
            // picture (banners and frames are): the runner in that colour, the blade in that
            // finish, the effect over a fallen man, the lock with that piece fitted.
            bool pictured = item.slot == Slot.Plate &&
                            (item.platePart == PlatePart.Banner || item.platePart == PlatePart.Frame ||
                             (item.platePart == PlatePart.Badge && !item.isDefault));
            Sprite own = pictured ? null : art.Get("item." + item.id);
            if (own != null)
            {
                look.icon = own;
                return look;
            }

            switch (item.slot)
            {
                case Slot.Plate:
                    switch (item.platePart)
                    {
                        case PlatePart.Banner:
                            look.icon = art.Get(item.id);
                            if (look.icon == null) look.icon = art.Get("icon.banner");
                            break;
                        case PlatePart.Frame:
                            look.icon = art.Get("plate.default");
                            look.overlay = art.Get(item.id);
                            break;
                        case PlatePart.Title:
                            look.bigText = item.shown;
                            look.bigTextColour = art.Colour("amber", Color.white);
                            look.name = Loc.T("TITLE");
                            break;
                        case PlatePart.Ink:
                            look.bigText = "Aa";
                            look.bigTextColour = item.Tints ? (Color)item.tint : Color.white;
                            look.name = Loc.F("{0} INK", item.shown);
                            break;
                        default:
                            look.icon = art.Get(BadgeIcon(item.id));
                            break;
                    }
                    break;
                case Slot.Runner:
                case Slot.Pose:
                    look.icon = art.Get("icon.runner");
                    if (item.Tints) look.iconTint = Color.Lerp(Color.white, item.tint, 0.65f);
                    break;
                case Slot.Weapon:
                    look.icon = art.Get("icon.swords");
                    if (item.Tints) look.iconTint = Color.Lerp(Color.white, item.tint, 0.65f);
                    break;
                case Slot.Knockout:
                    look.icon = art.Get("icon.knockout");
                    break;
                default:
                    look.icon = art.Get("icon.padlock");
                    break;
            }
            return look;
        }

        /// <summary>How one cosmetic is drawn on a card -- the shop's cards and the road's share it.</summary>
        public static RewardLook Of(Cosmetic item, CosmeticCatalogue catalogue, UiArt art) =>
            Look(item == null ? null : new RoadReward { kind = RewardKind.Cosmetic, cosmetic = item.id }, catalogue, art);

        /// <summary>"plate.badge.swords" is drawn with "icon.swords".</summary>
        public static string BadgeIcon(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            int dot = id.LastIndexOf('.');
            return "icon." + (dot >= 0 ? id.Substring(dot + 1) : id);
        }

        public static string RankKey(Rank rank) => "rank." + rank.ToString().ToLowerInvariant();

        public static Color RarityColour(int tier, UiArt art) => tier switch
        {
            2 => art != null ? art.Colour("legendary", new Color(1f, .54f, .24f)) : new Color(1f, .54f, .24f),
            1 => art != null ? art.Colour("rare", new Color(.3f, .78f, .98f)) : new Color(.3f, .78f, .98f),
            _ => art != null ? art.Colour("common", new Color(.74f, .78f, .8f)) : new Color(.74f, .78f, .8f),
        };
    }
}
