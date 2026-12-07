using System;
using GulagRunners.Game;

namespace GulagRunners.Meta
{
    /// <summary>The visible ranks, by trophies. Champion is 5000 and up.</summary>
    public enum Rank : byte
    {
        Bronze = 0,
        Silver = 1,
        Gold = 2,
        Platinum = 3,
        Diamond = 4,
        Master = 5,
        Grandmaster = 6,
        Champion = 7,
    }

    /// <summary>
    /// Trophies: the number a player sees, earns and loses.
    ///
    /// The hidden Glicko-2 rating still picks opponents -- it is the better estimate of
    /// skill -- and that is exactly why trophies cannot be a plain win/loss table. Matched by
    /// skill, everyone wins about half their games, so a table alone sends every player to
    /// the one bracket where a win and a loss are worth the same, whoever they are. So each
    /// match is ALSO pulled toward the trophies the player's rating says they deserve:
    /// below that, wins count for more and losses for less; above it, the reverse. Skill
    /// decides where a player ends up, the brackets decide how it feels on the way.
    ///
    /// Tuned on a simulated 3000-player, 90-day season (docs/refs/trophy_test.py):
    ///   champion (5000+)       about 1.5% of active players, 600+ matches to first reach
    ///   median player          about 1600 (Platinum)
    ///   average skill, 12/day  stops near 2500 -- playing more is not a way to the top
    ///   per match              +18 typical, +36 at most; -16 typical, -28 at most
    /// </summary>
    public static class Trophies
    {
        public const int Champion = 5000;

        /// <summary>Where each rank starts.</summary>
        public static readonly int[] Floors = { 0, 500, 1000, 1600, 2300, 3100, 4000, Champion };

        // Brackets: from this many trophies, a win is worth Win and a loss costs Loss, before
        // the pull. Nothing is lost below 300 -- a new player's first steps only go up -- and
        // at the top a loss costs twice a win, so holding Champion takes winning two in three.
        static readonly int[] From = { 0, 300, 600, 1000, 1600, 2300, 3100, 4000, 5000 };
        static readonly int[] Win = { 26, 25, 24, 22, 20, 18, 16, 14, 12 };
        static readonly int[] Loss = { 0, 6, 10, 13, 16, 18, 19, 21, 24 };

        // What a hidden rating is worth in trophies. 2000 -- about the top one per cent of a
        // population centred on 1500 -- is Champion.
        static readonly double[] Mmr = { 1150, 1500, 1700, 1850, 2000, 2200 };
        static readonly double[] Worth = { 0, 1600, 2800, 3800, 5000, 6000 };

        const double Pull = 2000.0, PullMin = 0.6, PullMax = 1.4;

        /// <summary>Where the season reset starts compressing.</summary>
        public const int ResetAbove = 2000;

        /// <summary>The trophies a hidden rating says the player belongs at.</summary>
        public static int Target(double rating)
        {
            if (rating <= Mmr[0]) return (int)Worth[0];
            for (int i = 1; i < Mmr.Length; i++)
            {
                if (rating > Mmr[i]) continue;
                double t = (rating - Mmr[i - 1]) / (Mmr[i] - Mmr[i - 1]);
                return (int)Math.Round(Worth[i - 1] + (Worth[i] - Worth[i - 1]) * t,
                                       MidpointRounding.AwayFromZero);
            }
            return (int)Worth[Worth.Length - 1];
        }

        /// <summary>
        /// What one ranked match changes the trophies by. <paramref name="rating"/> is the
        /// hidden rating BEFORE this match is recorded.
        /// </summary>
        public static int Change(int trophies, bool won, double rating)
        {
            int b = 0;
            for (int i = 0; i < From.Length; i++)
                if (trophies >= From[i]) b = i;

            double m = 1.0 + (Target(rating) - trophies) / Pull;
            m = m < PullMin ? PullMin : m > PullMax ? PullMax : m;

            int delta = won
                ? (int)Math.Round(Win[b] * m, MidpointRounding.AwayFromZero)
                : -(int)Math.Round(Loss[b] / m, MidpointRounding.AwayFromZero);

            // Never below zero.
            return trophies + delta < 0 ? -trophies : delta;
        }

        public static Rank RankOf(int trophies)
        {
            for (int i = Floors.Length - 1; i >= 0; i--)
                if (trophies >= Floors[i]) return (Rank)i;
            return Rank.Bronze;
        }

        /// <summary>III, II or I within the rank (1 is the top); Champion has none.</summary>
        public static int DivisionOf(int trophies)
        {
            Rank rank = RankOf(trophies);
            if (rank == Rank.Champion) return 1;
            int lo = Floors[(int)rank], hi = Floors[(int)rank + 1];
            int step = (int)((trophies - lo) * 3L / (hi - lo));
            return 3 - Math.Min(2, Math.Max(0, step));
        }

        public static string Name(int trophies)
        {
            Rank rank = RankOf(trophies);
            if (rank == Rank.Champion) return Loc.T("Champion");
            return $"{Loc.T(rank.ToString())} {Roman(DivisionOf(trophies))}";
        }

        /// <summary>How far through the current rank, 0 to 1. Champion is always full.</summary>
        public static double Progress(int trophies)
        {
            Rank rank = RankOf(trophies);
            if (rank == Rank.Champion) return 1.0;
            int lo = Floors[(int)rank], hi = Floors[(int)rank + 1];
            double share = (trophies - lo) / (double)(hi - lo);
            return share < 0.0 ? 0.0 : share > 1.0 ? 1.0 : share;
        }

        /// <summary>Trophies to the next rank, or 0 at Champion.</summary>
        public static int ToNextRank(int trophies)
        {
            Rank rank = RankOf(trophies);
            return rank == Rank.Champion ? 0 : Floors[(int)rank + 1] - trophies;
        }

        /// <summary>
        /// The end of a season: everything above 2000 is halved, so the top is earned again
        /// every season. Without it a 180-day run tripled the share of Champions.
        /// </summary>
        public static int SeasonReset(int trophies) =>
            trophies <= ResetAbove ? trophies : ResetAbove + (trophies - ResetAbove) / 2;

        static string Roman(int division) => division switch
        {
            1 => "I",
            2 => "II",
            _ => "III"
        };
    }
}
