using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Multiplayer;

namespace GulagRunners.Meta
{
    /// <summary>
    /// Who sits where in two on two. The session's host decides once and writes it into the
    /// session; everybody else reads it back, so four phones agree on four seats without
    /// working anything out for themselves. Seats alternate sides: 0 and 2 against 1 and 3.
    /// </summary>
    public static class SquadSeats
    {
        public const int Count = 4;
        public const string Key = "seats";
        public const string Bot = "bot";

        /// <summary>
        /// Seats for the people in the order given. Friends fill one side first, so a room
        /// of two plays together; strangers from the queue are spread across both sides.
        /// </summary>
        public static string[] Arrange(IList<string> ids, bool together)
        {
            int[] order = together ? new[] { 0, 2, 1, 3 } : new[] { 0, 1, 2, 3 };
            string[] seats = { Bot, Bot, Bot, Bot };
            for (int i = 0; i < ids.Count && i < Count; i++) seats[order[i]] = ids[i];
            return seats;
        }

        public static async Task Publish(ISession session, string[] seats)
        {
            IHostSession owner = session.AsHost();
            owner.SetProperty(Key, new SessionProperty(string.Join(",", seats), VisibilityPropertyOptions.Member));
            await owner.SavePropertiesAsync();
        }

        public static bool TryRead(ISession session, out string[] seats)
        {
            seats = null;
            string said = OnlineSession.SessionSaid(session, Key);
            if (string.IsNullOrEmpty(said)) return false;
            string[] got = said.Split(',');
            if (got.Length != Count) return false;
            seats = got;
            return true;
        }

        /// <summary>The pairing as this device sees it, or false when it has no seat.</summary>
        public static bool Found(ISession session, string[] seats, string me, bool friendly,
                                 out MatchFound found)
        {
            found = default;
            int mine = Array.IndexOf(seats, me);
            if (mine < 0) return false;

            string[] names = new string[Count];
            string[] looks = new string[Count];
            bool[] bots = new bool[Count];
            List<string> them = new List<string>();
            double rating = 0;
            int rated = 0;
            for (int s = 0; s < Count; s++)
            {
                bots[s] = seats[s] == Bot;
                names[s] = bots[s] ? "" : OnlineSession.Called(session, seats[s]);
                looks[s] = bots[s] ? "" : OnlineSession.Said(session, seats[s], OnlineSession.LookKey);
                if ((s & 1) == (mine & 1) || bots[s]) continue;
                them.Add(names[s]);
                rating += OnlineSession.RatingOf(session, seats[s]);
                rated++;
            }

            found = new MatchFound
            {
                LocalPlayer = mine,
                Seed = MatchAgreement.Seed(session.Id),
                OpponentName = them.Count > 0 ? string.Join(" & ", them) : "",
                OpponentRating = rated > 0 ? rating / rated : 1500.0,
                AgainstBot = false,
                Join = session.Id,
                Friendly = friendly,
                Seats = Count,
                SeatNames = names,
                SeatLooks = looks,
                SeatBots = bots,
            };
            return true;
        }

        /// <summary>A match for this player alone with the computer on the other three seats.</summary>
        public static MatchFound Practice(uint seed)
        {
            PlayerProgress me = PlayerProgress.Instance;
            return new MatchFound
            {
                LocalPlayer = 0,
                Seed = seed,
                OpponentName = "",
                OpponentRating = 1500.0,
                AgainstBot = true,
                Friendly = true,
                Seats = Count,
                SeatNames = new[] { me != null ? me.playerName : "", "", "", "" },
                SeatLooks = new[] { me != null ? Looks.Encode(me.equipped) : "", "", "", "" },
                SeatBots = new[] { false, true, true, true },
            };
        }

        public static int Humans(in MatchFound found)
        {
            if (!found.IsSquad || found.SeatBots == null) return 2;
            int n = 0;
            foreach (bool b in found.SeatBots) if (!b) n++;
            return n;
        }
    }
}
