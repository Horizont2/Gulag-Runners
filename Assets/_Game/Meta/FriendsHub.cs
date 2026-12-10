using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Scripting;
using Unity.Services.Authentication;
using GulagRunners.Game;
#if GULAG_FRIENDS
using Unity.Services.Friends;
using Unity.Services.Friends.Models;
using Unity.Services.Friends.Notifications;
using Unity.Services.Friends.Options;
#endif

namespace GulagRunners.Meta
{
    public enum FriendKind { Friend, Incoming, Outgoing }

    /// <summary>One line of the friends list, as the screen shows it.</summary>
    [Serializable]
    public struct FriendInfo
    {
        public string Id;
        public string Name;
        public string Status;
        public int Trophies;
        public double Rating;
        public bool Online;
        public FriendKind Kind;
    }

    /// <summary>A friend asked this player into their room.</summary>
    public struct RoomInvite
    {
        public string From;
        public string FromName;
        public string Code;
        public int Size;
    }

    /// <summary>What a player shows their friends: where they are and how good they are.</summary>
    [Preserve]
    public sealed class FriendActivity
    {
        [Preserve] public string status;
        [Preserve] public int trophies;
        [Preserve] public double rating;
        [Preserve] public FriendActivity() { }
    }

    /// <summary>The one kind of message friends send each other here: come to my room.</summary>
    [Preserve]
    public sealed class FriendMessage
    {
        [Preserve] public string kind;
        [Preserve] public string code;
        [Preserve] public int size;
        [Preserve] public string name;
        [Preserve] public FriendMessage() { }
    }

    /// <summary>
    /// The Friends service behind the friends screen: the list, requests both ways, who is
    /// on and what they are doing, and room invites. Players find each other by their
    /// service name, NAME#1234. Without the Friends package (the GULAG_FRIENDS define, set
    /// by the editor when it is installed) this stays empty and rooms still work by code.
    /// Sits on the search screen's object so it keeps listening while the menu changes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FriendsHub : MonoBehaviour
    {
        public const string InTheYard = "IN THE YARD";
        public const string Searching = "SEARCHING";
        public const string InARoom = "IN A ROOM";
        public const string InAMatch = "IN A MATCH";

        public static FriendsHub Live { get; private set; }

        /// <summary>Tells friends where this player is, if the hub is up. Safe to call any time.</summary>
        public static void Tell(string status)
        {
            if (Live != null) Live.Status(status);
        }

        [Tooltip("Seconds between fresh looks at the list, on top of the service's own events.")]
        [Range(5f, 120f)] public float refreshSeconds = 30f;

        [Header("Debug")]
        public string state = "off";

        public event Action Changed;
        public event Action<RoomInvite> Invited;

        public bool Ready { get; private set; }
        public string Said { get; private set; } = "";
        public string MyTag { get; private set; } = "";
        public IReadOnlyList<FriendInfo> List => _list;

        /// <summary>Requests to answer and invites not yet taken.</summary>
        public int Waiting
        {
            get
            {
                int n = _invites.Count;
                foreach (FriendInfo f in _list) if (f.Kind == FriendKind.Incoming) n++;
                return n;
            }
        }

        public bool Installed
        {
            get
            {
#if GULAG_FRIENDS
                return true;
#else
                return false;
#endif
            }
        }

        readonly List<FriendInfo> _list = new List<FriendInfo>();
        readonly List<RoomInvite> _invites = new List<RoomInvite>();
        string _status = InTheYard;
        float _next;
        bool _busy;

        void Awake()
        {
            if (Live != null && Live != this) { Destroy(this); return; }
            Live = this;
        }

        void Start() => _ = Boot();

        void OnDestroy()
        {
            if (Live == this) Live = null;
#if GULAG_FRIENDS
            Unhook();
            // The menu is going; if a match is what replaces it, friends should see so.
            if (Ready && MatchHandover.Waiting) _ = Present(InAMatch);
#endif
        }

        void Update()
        {
            if (!Ready || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + refreshSeconds;
            Rebuild();
        }

        // ------------------------------------------------------------------ what the screen calls

        /// <summary>Sends a friend request to NAME#1234.</summary>
        public void Add(string tag)
        {
            tag = (tag ?? "").Trim();
            if (tag.Length == 0 || tag.IndexOf('#') <= 0) { Say(Loc.T("TYPE THE FULL NAME, LIKE RUNNER#1234")); return; }
#if GULAG_FRIENDS
            _ = Run(async () =>
            {
                await FriendsService.Instance.AddFriendByNameAsync(tag);
                Say(Loc.F("REQUEST SENT TO {0}", tag.ToUpperInvariant()));
            });
#else
            Unavailable();
#endif
        }

        public void Accept(string id)
        {
#if GULAG_FRIENDS
            _ = Run(async () => { await FriendsService.Instance.AddFriendAsync(id); Say(Loc.T("FRIEND ADDED")); });
#endif
        }

        /// <summary>Declines a request, takes back one this player sent, or removes a friend.</summary>
        public void Drop(string id)
        {
#if GULAG_FRIENDS
            FriendKind kind = KindOf(id);
            _ = Run(async () =>
            {
                if (kind == FriendKind.Incoming) await FriendsService.Instance.DeleteIncomingFriendRequestAsync(id);
                else if (kind == FriendKind.Outgoing) await FriendsService.Instance.DeleteOutgoingFriendRequestAsync(id);
                else await FriendsService.Instance.DeleteFriendAsync(id);
            });
#endif
        }

        /// <summary>Asks a friend into this player's room.</summary>
        public void Invite(string id, string code, int size)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(code)) return;
#if GULAG_FRIENDS
            FriendMessage message = new FriendMessage
            {
                kind = "room", code = code, size = size,
                name = MyTag,
            };
            _ = Run(async () =>
            {
                await FriendsService.Instance.MessageAsync(id, message);
                Say(Loc.F("INVITE SENT TO {0}", NameOf(id)));
            });
#endif
        }

        /// <summary>The oldest invite not yet answered, taken off the pile.</summary>
        public bool TryTakeInvite(out RoomInvite invite)
        {
            invite = default;
            if (_invites.Count == 0) return false;
            invite = _invites[0];
            _invites.RemoveAt(0);
            Changed?.Invoke();
            return true;
        }

        public void Status(string status)
        {
            if (string.IsNullOrEmpty(status) || status == _status) return;
            _status = status;
#if GULAG_FRIENDS
            if (Ready) _ = Present(status);
#endif
        }

        public string NameOf(string id)
        {
            foreach (FriendInfo f in _list) if (f.Id == id) return f.Name;
            return OnlineSession.NameFor(id);
        }

        public FriendKind KindOf(string id)
        {
            foreach (FriendInfo f in _list) if (f.Id == id) return f.Kind;
            return FriendKind.Friend;
        }

        // ------------------------------------------------------------------ the service

        async Task Boot()
        {
            try
            {
                if (!await OnlineSession.Ready()) { Say(Loc.T("NOT SIGNED IN")); return; }
                MyTag = await Tag();
                Changed?.Invoke();
#if GULAG_FRIENDS
                if (!_initialised)
                {
                    await FriendsService.Instance.InitializeAsync(new InitializeOptions()
                        .WithEvents(true).WithMemberPresence(true).WithMemberProfile(true));
                    _initialised = true;
                }
                Hook();
                Ready = true;
                state = "ready";
                await Present(_status);
                Rebuild();
#else
                state = "the Friends package is not installed";
#endif
            }
            catch (Exception e)
            {
                state = e.Message;
                Say(OnlineSession.Short(e));
                Debug.LogWarning($"{name}: friends are unavailable -- {e.Message}\n" +
                                 "Friends has to be enabled on the Unity dashboard.", this);
            }
        }

        /// <summary>
        /// This player's service name. The save's name is the one they chose, so the service
        /// is told it once; the service adds the #number that makes it unique.
        /// </summary>
        static async Task<string> Tag()
        {
            IAuthenticationService auth = AuthenticationService.Instance;
            string have = auth.PlayerName;
            if (string.IsNullOrEmpty(have)) have = await auth.GetPlayerNameAsync();

            PlayerProgress me = PlayerProgress.Instance;
            string wanted = OnlineSession.Clean(me != null ? me.playerName : "").Replace(' ', '_');
            string current = string.IsNullOrEmpty(have) ? "" : have.Split('#')[0];
            if (wanted.Length > 0 && !string.Equals(current, wanted, StringComparison.OrdinalIgnoreCase))
            {
                try { have = await auth.UpdatePlayerNameAsync(wanted); }
                catch (Exception) { }
            }
            return (have ?? "").ToUpperInvariant();
        }

        async Task Run(Func<Task> what)
        {
            if (_busy) return;
            _busy = true;
            Changed?.Invoke();
            try { await what(); }
            catch (Exception e)
            {
                Say(OnlineSession.Short(e));
                Debug.LogWarning($"{name}: {e.Message}", this);
            }
            finally
            {
                _busy = false;
                Rebuild();
            }
        }

        void Say(string said)
        {
            Said = said ?? "";
            Changed?.Invoke();
        }

        void Unavailable() => Say(Loc.T("THE FRIENDS LIST IS OFFLINE"));

#if GULAG_FRIENDS
        static bool _initialised;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => _initialised = false;

        bool _hooked;

        void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            FriendsService.Instance.RelationshipAdded += OnAdded;
            FriendsService.Instance.RelationshipDeleted += OnDeleted;
            FriendsService.Instance.PresenceUpdated += OnPresence;
            FriendsService.Instance.MessageReceived += OnMessage;
        }

        void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;
            FriendsService.Instance.RelationshipAdded -= OnAdded;
            FriendsService.Instance.RelationshipDeleted -= OnDeleted;
            FriendsService.Instance.PresenceUpdated -= OnPresence;
            FriendsService.Instance.MessageReceived -= OnMessage;
        }

        void OnAdded(IRelationshipAddedEvent e) => Rebuild();
        void OnDeleted(IRelationshipDeletedEvent e) => Rebuild();
        void OnPresence(IPresenceUpdatedEvent e) => Rebuild();

        void OnMessage(IMessageReceivedEvent e)
        {
            FriendMessage m;
            try { m = e.GetAs<FriendMessage>(); }
            catch (Exception) { return; }
            if (m == null || m.kind != "room" || string.IsNullOrEmpty(m.code)) return;

            RoomInvite invite = new RoomInvite
            {
                From = e.UserId,
                FromName = string.IsNullOrEmpty(m.name) ? NameOf(e.UserId) : m.name,
                Code = m.code,
                Size = m.size == 4 ? 4 : 2,
            };
            _invites.RemoveAll(i => i.From == invite.From);
            _invites.Add(invite);
            Invited?.Invoke(invite);
            Changed?.Invoke();
        }

        async Task Present(string status)
        {
            try
            {
                PlayerProgress me = PlayerProgress.Instance;
                FriendActivity activity = new FriendActivity
                {
                    status = status,
                    trophies = me != null ? me.trophies : 0,
                    rating = me != null ? me.rating : 1500.0,
                };
                await FriendsService.Instance.SetPresenceAsync(Availability.Online, activity);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"FriendsHub: presence not set -- {e.Message}");
            }
        }

        void Rebuild()
        {
            if (!Ready) return;
            _list.Clear();
            try
            {
                foreach (Relationship r in FriendsService.Instance.Friends) _list.Add(Read(r, FriendKind.Friend));
                foreach (Relationship r in FriendsService.Instance.IncomingFriendRequests) _list.Add(Read(r, FriendKind.Incoming));
                foreach (Relationship r in FriendsService.Instance.OutgoingFriendRequests) _list.Add(Read(r, FriendKind.Outgoing));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{name}: the list could not be read -- {e.Message}", this);
            }

            // Requests to answer first, then whoever is on, then everybody else by name.
            _list.Sort((a, b) =>
            {
                int ka = a.Kind == FriendKind.Incoming ? 0 : a.Online ? 1 : a.Kind == FriendKind.Friend ? 2 : 3;
                int kb = b.Kind == FriendKind.Incoming ? 0 : b.Online ? 1 : b.Kind == FriendKind.Friend ? 2 : 3;
                return ka != kb ? ka.CompareTo(kb) : string.CompareOrdinal(a.Name, b.Name);
            });
            Changed?.Invoke();
        }

        static FriendInfo Read(Relationship r, FriendKind kind)
        {
            Member m = r.Member;
            string id = m != null ? m.Id : "";
            string called = m != null && m.Profile != null && !string.IsNullOrEmpty(m.Profile.Name)
                ? m.Profile.Name.ToUpperInvariant() : OnlineSession.NameFor(id);

            FriendInfo f = new FriendInfo { Id = id, Name = called, Kind = kind, Rating = 1500.0 };
            if (kind == FriendKind.Incoming) { f.Status = Loc.T("WANTS TO BE YOUR FRIEND"); return f; }
            if (kind == FriendKind.Outgoing) { f.Status = Loc.T("REQUEST SENT"); return f; }

            Presence p = m != null ? m.Presence : null;
            f.Online = p != null && (p.Availability == Availability.Online ||
                                     p.Availability == Availability.Busy ||
                                     p.Availability == Availability.Away);
            FriendActivity a = null;
            try { a = p != null ? p.GetActivity<FriendActivity>() : null; } catch (Exception) { }
            if (a != null)
            {
                f.Trophies = a.trophies;
                f.Rating = a.rating > 0 ? a.rating : 1500.0;
            }
            f.Status = !f.Online ? Loc.T("OFFLINE")
                : a != null && !string.IsNullOrEmpty(a.status) ? Loc.T(a.status) : Loc.T("ONLINE");
            return f;
        }
#else
        void Rebuild() => Changed?.Invoke();
#endif
    }
}
