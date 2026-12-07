using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;

namespace GulagRunners.Meta
{
    /// <summary>
    /// The one session this device is in, whoever made it -- the ranked queue, a friend's
    /// room or the two-on-two queue -- so the relay opens on whichever it is. And the few
    /// things every one of them does the same way: sign in, say who this player is, read
    /// back who the others are.
    /// </summary>
    public static class OnlineSession
    {
        public const string NameKey = "name";
        public const string LookKey = "look";
        public const string RatingKey = "rating";
        public const string TrophiesKey = "trophies";

        /// <summary>The session the relay is opened on. Null when there is none.</summary>
        public static ISession Current { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => Current = null;

        /// <summary>Services up and this device signed in; false when either cannot be had.</summary>
        public static async Task<bool> Ready()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            return AuthenticationService.Instance.IsSignedIn;
        }

        public static string MyId =>
            UnityServices.State == ServicesInitializationState.Initialized &&
            AuthenticationService.Instance.IsSignedIn
                ? AuthenticationService.Instance.PlayerId : "";

        /// <summary>What this player tells a session about themselves.</summary>
        public static Dictionary<string, PlayerProperty> AboutMe()
        {
            PlayerProgress me = PlayerProgress.Instance;
            Dictionary<string, PlayerProperty> said = new Dictionary<string, PlayerProperty>();
            double rating = me != null ? me.rating : 1500.0;
            said[RatingKey] = new PlayerProperty(rating.ToString("0.###", CultureInfo.InvariantCulture),
                                                 VisibilityPropertyOptions.Public);
            said[TrophiesKey] = new PlayerProperty((me != null ? me.trophies : 0).ToString(CultureInfo.InvariantCulture),
                                                   VisibilityPropertyOptions.Public);
            string look = me != null ? Looks.Encode(me.equipped) : "";
            if (look.Trim('|').Length > 0) said[LookKey] = new PlayerProperty(look, VisibilityPropertyOptions.Public);
            string called = Clean(me != null ? me.playerName : "");
            if (called.Length > 0) said[NameKey] = new PlayerProperty(called, VisibilityPropertyOptions.Public);
            return said;
        }

        public static string Said(ISession session, string id, string key)
        {
            if (session == null || session.Players == null || string.IsNullOrEmpty(key)) return "";
            IReadOnlyList<IReadOnlyPlayer> players = session.Players;
            for (int i = 0; i < players.Count; i++)
            {
                IReadOnlyPlayer p = players[i];
                if (p == null || p.Id != id || p.Properties == null) continue;
                if (p.Properties.TryGetValue(key, out PlayerProperty v) && v != null) return v.Value ?? "";
            }
            return "";
        }

        public static double RatingOf(ISession session, string id)
        {
            string said = Said(session, id, RatingKey);
            return double.TryParse(said, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) ? r : 1500.0;
        }

        /// <summary>The name a player chose, or one made from their id.</summary>
        public static string Called(ISession session, string id)
        {
            string chosen = Clean(Said(session, id, NameKey));
            return chosen.Length > 0 ? chosen : NameFor(id);
        }

        public static string SessionSaid(ISession session, string key)
        {
            if (session == null || session.Properties == null) return "";
            return session.Properties.TryGetValue(key, out SessionProperty p) && p != null ? p.Value ?? "" : "";
        }

        public static List<string> Ids(ISession session)
        {
            List<string> ids = new List<string>();
            if (session == null || session.Players == null) return ids;
            foreach (IReadOnlyPlayer p in session.Players)
                if (p != null && !string.IsNullOrEmpty(p.Id)) ids.Add(p.Id);
            return ids;
        }

        /// <summary>A name as it may be shown: letters, digits, space and _-, sixteen at most, upper case.</summary>
        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            System.Text.StringBuilder b = new System.Text.StringBuilder(16);
            foreach (char c in name.Trim())
            {
                if (b.Length >= 16) break;
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-') b.Append(char.ToUpperInvariant(c));
            }
            return b.ToString().Trim();
        }

        public static string NameFor(string id)
        {
            if (string.IsNullOrEmpty(id)) return "AN OPPONENT";
            string tail = id.Length <= 4 ? id : id.Substring(id.Length - 4);
            return $"RUNNER_{tail.ToUpperInvariant()}";
        }

        public static string Short(Exception e)
        {
            string said = e != null ? e.Message ?? "" : "";
            if (said.Length > 60) said = said.Substring(0, 60) + "…";
            return said.ToUpperInvariant();
        }

        /// <summary>The menu is back, so the session the last match was played in is done with.</summary>
        public static void LeaveLeftover()
        {
            ISession left = Current;
            if (left != null) _ = Leave(left);
        }

        public static async Task Leave(ISession session)
        {
            if (session == null) return;
            if (Current == session) Current = null;
            try { await session.LeaveAsync(); } catch (Exception) { }
        }
    }
}
