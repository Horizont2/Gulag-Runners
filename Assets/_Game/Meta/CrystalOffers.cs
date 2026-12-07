using System;
using UnityEngine;
using GulagRunners.Game;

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

            [Header("A pack with more than crystals in it")]
            [Tooltip("Sold once per player: the starter pack.")]
            public bool once;
            [Tooltip("Gold that comes with it.")]
            public int gold;
            [Tooltip("Cosmetics that come with it, by id. May be ones sold nowhere else.")]
            public string[] cosmetics = Array.Empty<string>();
            [Tooltip("The name on the card when it is more than crystals: STARTER PACK.")]
            public string shown = "";

            public int Total => crystals + bonus;
            public bool IsBundle => once || gold > 0 || (cosmetics != null && cosmetics.Length > 0);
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

        /// <summary>The packs this player may still buy: a once-only pack disappears once bought.</summary>
        public bool Available(Pack p, PlayerProgress progress) =>
            p != null && !(p.once && progress != null && progress.boughtOnce.Contains(p.productId));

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
            if (progress == null || pack == null) { done?.Invoke(false, Loc.T("Nothing to buy.")); return; }
            if (pack.once && progress.boughtOnce.Contains(pack.productId)) { done?.Invoke(false, Loc.T("Already bought.")); return; }
            Store.Current.Buy(pack.productId, (ok, why) =>
            {
                if (ok) Grant(progress, pack);
                done?.Invoke(ok, why);
            });
        }

        /// <summary>Everything a paid pack holds, at once, saved once.</summary>
        public static void Grant(PlayerProgress progress, CrystalOffers.Pack pack)
        {
            progress.crystals += Math.Max(0, pack.Total);
            progress.gold += Math.Max(0, pack.gold);
            if (pack.cosmetics != null)
                foreach (string id in pack.cosmetics)
                    if (!string.IsNullOrEmpty(id) && !progress.owned.Contains(id)) progress.owned.Add(id);
            if (pack.once && !progress.boughtOnce.Contains(pack.productId)) progress.boughtOnce.Add(pack.productId);
            if (progress.persist) progress.Save();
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
