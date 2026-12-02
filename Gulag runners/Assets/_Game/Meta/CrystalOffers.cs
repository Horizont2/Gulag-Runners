using System;
using UnityEngine;

namespace GulagRunners.Meta
{
    /// <summary>What the shop's treasury sells: crystals for money, and gold for crystals.</summary>
    [CreateAssetMenu(menuName = "Gulag Runners/Crystal offers", fileName = "CrystalOffers")]
    public sealed class CrystalOffers : ScriptableObject
    {
        [Serializable]
        public class Pack
        {
            [Tooltip("The product id in the app stores. Permanent once shipped.")]
            public string productId = "";
            public int crystals;
            [Tooltip("Extra crystals on top, shown as a bonus.")]
            public int bonus;
            [Tooltip("Shown until the store answers with its own local price.")]
            public string fallbackPrice = "";
            [Tooltip("A ribbon: BEST VALUE, POPULAR. Empty for none.")]
            public string ribbon = "";
            [Tooltip("The art key for its picture.")]
            public string art = "icon.crystals";

            public int Total => crystals + bonus;
        }

        [Serializable]
        public class GoldDeal
        {
            public int gold;
            public int crystals;
            public string art = "icon.coins";
        }

        public Pack[] packs = Array.Empty<Pack>();
        public GoldDeal[] gold = Array.Empty<GoldDeal>();

        public Pack Find(string productId)
        {
            foreach (Pack p in packs)
                if (p != null && p.productId == productId) return p;
            return null;
        }
    }

    public static class Treasury
    {
        /// <summary>Buys a crystal pack through the store; the crystals arrive when it says yes.</summary>
        public static void Buy(PlayerProgress progress, CrystalOffers.Pack pack, Action<bool, string> done)
        {
            if (progress == null || pack == null) { done?.Invoke(false, "Nothing to buy."); return; }
            Store.Current.Buy(pack.productId, (ok, why) =>
            {
                if (ok) progress.AddCrystals(pack.Total);
                done?.Invoke(ok, why);
            });
        }

        /// <summary>Gold for crystals, at the deal's rate.</summary>
        public static bool Exchange(PlayerProgress progress, CrystalOffers.GoldDeal deal)
        {
            if (progress == null || deal == null || !progress.SpendCrystals(deal.crystals)) return false;
            progress.gold += deal.gold;
            progress.Save();
            return true;
        }
    }
}
