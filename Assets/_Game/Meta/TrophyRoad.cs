using System;
using System.Collections.Generic;
using UnityEngine;

namespace GulagRunners.Meta
{
    public enum RewardKind : byte
    {
        Gold = 0,
        Cosmetic = 1,
        Crystals = 2,
        /// <summary>A crate from ShopOffers, by id in `cosmetic`; `amount` of them. Opened on the spot.</summary>
        Crate = 3,
    }

    /// <summary>The two rows of the road: one everybody has, one that is unlocked.</summary>
    public enum Lane : byte
    {
        Free = 0,
        Premium = 1,
    }

    public enum Claim : byte
    {
        Claimed,
        NotReached,
        AlreadyClaimed,
        NeedsPremium,
        NoSuchTier,
        NotEnoughGold,
        NotEnoughCrystals,
        Unlocked,
        AlreadyUnlocked,
    }

    [Serializable]
    public class RoadReward
    {
        public RewardKind kind = RewardKind.Gold;

        [Tooltip("Gold or crystals: how many.")]
        public int amount;

        [Tooltip("Cosmetic: its id in the catalogue.")]
        public string cosmetic = "";

        [Tooltip("Cosmetic: given with it, as one reward -- the Champion sets at 5000.")]
        public string[] more = Array.Empty<string>();
    }

    [Serializable]
    public class RoadTier
    {
        [Tooltip("Reached when the player's BEST trophies get here. Ascending.")]
        public int trophies;

        public RoadReward free = new RoadReward();
        public RoadReward premium = new RoadReward();
    }

    /// <summary>
    /// The trophy road: a reward every hundred trophies from 100 to Champion at 5000, in two
    /// rows. It is paid by the player's BEST trophies, so losing a match or the season reset
    /// never takes back a tier already reached -- and each reward is taken once, ever.
    /// </summary>
    [CreateAssetMenu(menuName = "Gulag Runners/Trophy road", fileName = "TrophyRoad")]
    public sealed class TrophyRoad : ScriptableObject
    {
        [Tooltip("What unlocking the premium row costs, in CRYSTALS -- the paid currency. " +
                 "Once, for good.")]
        public int premiumCrystals = 600;

        public RoadTier[] tiers = Array.Empty<RoadTier>();

        [Tooltip("Where the road's crates are defined.")]
        public ShopOffers offers;

        public int Count => tiers?.Length ?? 0;

        public RoadTier At(int index) =>
            tiers != null && index >= 0 && index < tiers.Length ? tiers[index] : null;

        public static RoadReward Of(RoadTier tier, Lane lane) =>
            tier == null ? null : lane == Lane.Premium ? tier.premium : tier.free;

        /// <summary>How many tiers these trophies have reached.</summary>
        public int ReachedBy(int best)
        {
            int n = 0;
            if (tiers != null)
                foreach (RoadTier t in tiers)
                    if (t != null && best >= t.trophies) n++;
            return n;
        }
    }

    /// <summary>
    /// The road's rules, apart from any screen. Claims are two bit masks, one per row: tier
    /// n is bit n, which is why the road stops at 64 tiers.
    /// </summary>
    public static class Road
    {
        public const int MaxTiers = 64;

        public static bool IsClaimed(ulong mask, int tier) =>
            tier >= 0 && tier < MaxTiers && ((mask >> tier) & 1UL) != 0;

        public static bool IsReached(TrophyRoad road, int tier, int best)
        {
            RoadTier t = road != null ? road.At(tier) : null;
            return t != null && best >= t.trophies;
        }

        public static Claim Check(TrophyRoad road, int tier, Lane lane, int best,
                                  ulong free, ulong premium, bool hasPremium)
        {
            RoadTier t = road != null ? road.At(tier) : null;
            if (t == null || tier >= MaxTiers) return Claim.NoSuchTier;
            if (IsClaimed(lane == Lane.Premium ? premium : free, tier)) return Claim.AlreadyClaimed;
            if (best < t.trophies) return Claim.NotReached;
            if (lane == Lane.Premium && !hasPremium) return Claim.NeedsPremium;
            return Claim.Claimed;
        }

        /// <summary>
        /// Gives one reward. A cosmetic the player already owns -- bought before the road got
        /// to it -- pays half its price in gold instead, so it is never a wasted tier.
        /// </summary>
        public static Claim Take(TrophyRoad road, CosmeticCatalogue catalogue, int tier, Lane lane,
                                 int best, ref ulong free, ref ulong premium, bool hasPremium,
                                 ref int gold, ref int crystals, List<string> owned) =>
            Take(road, catalogue, tier, lane, best, ref free, ref premium, hasPremium, ref gold, ref crystals,
                 owned, null);

        /// <summary>
        /// The same, with somewhere to put crates: their ids go into `crates`, once per crate,
        /// for the caller to open. Without a list a crate is still marked taken -- so a road
        /// that gives crates must be claimed through PlayerProgress, which opens them.
        /// </summary>
        public static Claim Take(TrophyRoad road, CosmeticCatalogue catalogue, int tier, Lane lane,
                                 int best, ref ulong free, ref ulong premium, bool hasPremium,
                                 ref int gold, ref int crystals, List<string> owned, List<string> crates)
        {
            Claim can = Check(road, tier, lane, best, free, premium, hasPremium);
            if (can != Claim.Claimed) return can;

            RoadReward r = TrophyRoad.Of(road.At(tier), lane);
            if (r != null)
            {
                if (r.kind == RewardKind.Gold)
                {
                    gold += Math.Max(0, r.amount);
                }
                else if (r.kind == RewardKind.Crystals)
                {
                    crystals += Math.Max(0, r.amount);
                }
                else if (r.kind == RewardKind.Crate)
                {
                    for (int i = 0; i < Math.Max(1, r.amount); i++) crates?.Add(r.cosmetic);
                }
                else
                {
                    Give(catalogue, r.cosmetic, ref gold, owned);
                    if (r.more != null)
                        foreach (string id in r.more) Give(catalogue, id, ref gold, owned);
                }
            }

            if (lane == Lane.Premium) premium |= 1UL << tier;
            else free |= 1UL << tier;
            return Claim.Claimed;
        }

        static void Give(CosmeticCatalogue catalogue, string id, ref int gold, List<string> owned)
        {
            Cosmetic item = catalogue != null ? catalogue.Find(id) : null;
            if (item == null) return;
            if (!Wardrobe.Owns(catalogue, owned, item.id)) owned.Add(item.id);
            else gold += item.Cost / 2;
        }

        /// <summary>How many rewards are waiting to be taken.</summary>
        public static int Waiting(TrophyRoad road, int best, ulong free, ulong premium, bool hasPremium)
        {
            int n = 0;
            int count = road != null ? Math.Min(road.Count, MaxTiers) : 0;
            for (int i = 0; i < count; i++)
            {
                if (Check(road, i, Lane.Free, best, free, premium, hasPremium) == Claim.Claimed) n++;
                if (Check(road, i, Lane.Premium, best, free, premium, hasPremium) == Claim.Claimed) n++;
            }
            return n;
        }
    }
}
