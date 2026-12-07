using System;
using System.Collections.Generic;
using UnityEngine;
using GulagRunners.Game;

namespace GulagRunners.Meta
{
    /// <summary>
    /// What the shop sells besides single items: the day's deals, crates and sets.
    ///
    /// The economy in one paragraph. Gold is earned by playing (about 250-350 a day, Purse)
    /// and by climbing the trophy road; it buys every cosmetic, the day's deals and crates.
    /// Crystals are rare (the road, the store); they buy the premium road, sets and gold.
    /// Nothing anywhere sells power. Crates are GOLD-ONLY, show their odds, never repeat
    /// what you own, and are not sold once their main tier holds nothing new for you.
    /// </summary>
    [CreateAssetMenu(menuName = "Gulag Runners/Shop offers", fileName = "ShopOffers")]
    public sealed class ShopOffers : ScriptableObject
    {
        [Serializable]
        public class Crate
        {
            public string id = "";
            public string shown = "";
            public string art = "icon.crate";
            [Tooltip("Gold to open one. 0: not sold, only given (the trophy road's strongbox).")]
            public int gold;
            [Tooltip("Odds out of 100 for each tier. Shown on the card, as they are.")]
            public int common = 85, rare = 13, legendary = 2;
            [Tooltip("This many crates in a row with nothing better than common, and the next is rare at least. 0: off.")]
            public int pity = 10;

            public string Odds => Loc.F("{0}% COMMON  ·  {1}% RARE  ·  {2}% LEGENDARY", common, rare, legendary);
        }

        [Serializable]
        public class Bundle
        {
            public string id = "";
            public string shown = "";
            [Tooltip("The art key the card shows: usually the set's banner.")]
            public string art = "";
            public string[] items = Array.Empty<string>();
            [Tooltip("Crystals for the whole set. What is already owned comes off the price.")]
            public int crystals;
        }

        public Crate[] crates = Array.Empty<Crate>();
        public Bundle[] bundles = Array.Empty<Bundle>();

        [Header("The day's deals")]
        [Range(1, 8)] public int dealsPerDay = 6;
        [Tooltip("Per cent off every deal.")]
        [Range(0, 90)] public int dealDiscount = 20;
        [Tooltip("Per cent off the first deal of the day, the featured one.")]
        [Range(0, 90)] public int featuredDiscount = 40;

        public Crate FindCrate(string id)
        {
            foreach (Crate c in crates)
                if (c != null && c.id == id) return c;
            return null;
        }

        public Bundle FindBundle(string id)
        {
            foreach (Bundle b in bundles)
                if (b != null && b.id == id) return b;
            return null;
        }
    }

    public enum Sale : byte
    {
        Bought,
        NotEnoughGold,
        NotEnoughCrystals,
        AlreadyOwned,
        NothingLeft,
        NoSuchOffer,
    }

    /// <summary>What came out of a crate.</summary>
    public struct CrateDraw
    {
        public Sale result;
        public string crate;
        public string item;
        public Tier tier;
    }

    /// <summary>The shop's arithmetic, with no state of its own: the save passes in what it has.</summary>
    public static class Commerce
    {
        /// <summary>Everything a deal or a crate may hand out: on sale, not a default, not road-only.</summary>
        public static bool Sellable(Cosmetic c) => c != null && !c.isDefault && !c.earned && c.Cost > 0;

        /// <summary>
        /// The day's deals: a fixed draw for this day and this player, of things they do not
        /// own yet. The first is the featured one and the best tier the draw found.
        /// </summary>
        public static List<string> RollDeals(CosmeticCatalogue catalogue, List<string> owned, int day, int seed, int count)
        {
            List<Cosmetic> pool = new List<Cosmetic>();
            if (catalogue != null)
                foreach (Cosmetic c in catalogue.items)
                    if (Sellable(c) && !Wardrobe.Owns(catalogue, owned, c.id)) pool.Add(c);

            System.Random rnd = new System.Random(unchecked(day * 7919 + seed * 104729));
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            List<Cosmetic> picked = pool.GetRange(0, Math.Min(count, pool.Count));
            int best = 0;
            for (int i = 1; i < picked.Count; i++)
                if (picked[i].tier > picked[best].tier) best = i;
            if (best > 0) (picked[0], picked[best]) = (picked[best], picked[0]);

            List<string> ids = new List<string>();
            foreach (Cosmetic c in picked) ids.Add(c.id);
            return ids;
        }

        /// <summary>A deal's price: off by the day's discount, to the nearest ten.</summary>
        public static int DealPrice(Cosmetic c, bool featured, ShopOffers offers)
        {
            if (c == null) return 0;
            int off = offers == null ? 0 : featured ? offers.featuredDiscount : offers.dealDiscount;
            return Math.Max(10, (int)Math.Round(c.Cost * (100 - off) / 1000.0) * 10);
        }

        /// <summary>
        /// One crate. A crate is about its MAIN tier (the likeliest one) and is sold only
        /// while the player still lacks something of it -- otherwise a common crate would
        /// start paying out rares for the price of a common once the commons ran out. The
        /// tier is rolled by the odds (a run of commons is lifted to rare by the pity
        /// count); if that tier is used up the draw steps DOWN, never up.
        /// </summary>
        public static CrateDraw Draw(CosmeticCatalogue catalogue, List<string> owned, ShopOffers.Crate crate,
                                     int sinceRare, System.Random rnd)
        {
            CrateDraw d = new CrateDraw { result = Sale.NoSuchOffer, crate = crate != null ? crate.id : "" };
            if (catalogue == null || crate == null) return d;
            if (!CanDraw(catalogue, owned, crate)) { d.result = Sale.NothingLeft; return d; }

            int total = Math.Max(1, crate.common + crate.rare + crate.legendary);
            int roll = rnd.Next(total);
            Tier tier = roll < crate.legendary ? Tier.Legendary
                      : roll < crate.legendary + crate.rare ? Tier.Rare : Tier.Common;
            if (tier == Tier.Common && crate.pity > 0 && sinceRare + 1 >= crate.pity) tier = Tier.Rare;

            for (int t = (int)tier; t >= 0; t--)
            {
                List<Cosmetic> left = Left(catalogue, owned, (Tier)t);
                if (left.Count == 0) continue;
                Cosmetic got = left[rnd.Next(left.Count)];
                d.result = Sale.Bought;
                d.item = got.id;
                d.tier = got.tier;
                return d;
            }
            d.result = Sale.NothingLeft;
            return d;
        }

        /// <summary>The tier a crate is mostly made of.</summary>
        public static Tier MainTier(ShopOffers.Crate crate) =>
            crate.legendary >= crate.rare && crate.legendary >= crate.common ? Tier.Legendary
            : crate.rare >= crate.common ? Tier.Rare : Tier.Common;

        /// <summary>Whether this player still lacks something of the crate's main tier.</summary>
        public static bool CanDraw(CosmeticCatalogue catalogue, List<string> owned, ShopOffers.Crate crate) =>
            catalogue != null && crate != null && Left(catalogue, owned, MainTier(crate)).Count > 0;

        static List<Cosmetic> Left(CosmeticCatalogue catalogue, List<string> owned, Tier t)
        {
            List<Cosmetic> left = new List<Cosmetic>();
            foreach (Cosmetic c in catalogue.items)
                if (Sellable(c) && c.tier == t && !Wardrobe.Owns(catalogue, owned, c.id)) left.Add(c);
            return left;
        }

        /// <summary>What is left to pay for a set: its price, less the share already owned.</summary>
        public static int BundlePrice(CosmeticCatalogue catalogue, List<string> owned, ShopOffers.Bundle b)
        {
            if (catalogue == null || b == null || b.items.Length == 0) return 0;
            int all = 0, missing = 0;
            foreach (string id in b.items)
            {
                Cosmetic c = catalogue.Find(id);
                if (c == null) continue;
                all += c.Cost;
                if (!Wardrobe.Owns(catalogue, owned, id)) missing += c.Cost;
            }
            if (missing == 0 || all == 0) return 0;
            return Math.Max(5, (int)Math.Ceiling(b.crystals * (double)missing / all / 5.0) * 5);
        }

        /// <summary>The set's own discount against its items' gold, at the treasury's 10 gold a crystal.</summary>
        public static int BundleSaving(CosmeticCatalogue catalogue, ShopOffers.Bundle b)
        {
            if (catalogue == null || b == null) return 0;
            int gold = 0;
            foreach (string id in b.items)
            {
                Cosmetic c = catalogue.Find(id);
                if (c != null) gold += c.Cost;
            }
            return gold <= 0 ? 0 : (int)Math.Round(100.0 - b.crystals * 1000.0 / gold);
        }

        /// <summary>Seconds until the next day's deals, by the same UTC day PlayerProgress counts.</summary>
        public static int SecondsToNewDeals()
        {
            DateTime now = DateTime.UtcNow;
            return (int)(now.Date.AddDays(1) - now).TotalSeconds;
        }
    }
}
