using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.Multiplayer;
using GulagRunners.Game;

namespace GulagRunners.Meta
{
    /// <summary>
    /// A room friends meet in: one player opens it and gets a code, the others type the
    /// code (or take an invite that carries it) and are in. A room of two is a one-on-one
    /// that starts the moment the second player arrives; a room of four is two on two that
    /// its host starts, with the computer in every empty seat. Nothing played here moves
    /// the ladder.
    ///
    /// Once it is ready it is the search screen's queue for one search (MatchSearch.BeginWith),
    /// and from there on the match is made exactly like a ranked one.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FriendRoom : MonoBehaviour, IMatchQueue
    {
        [Tooltip("Seconds between looks at who is in the room.")]
        [Range(0.5f, 5f)] public float refreshSeconds = 1f;

        [Header("Debug")]
        public string state = "no room";

        /// <summary>Raised when the room changes: opened, joined, somebody came or went, ready.</summary>
        public event Action Changed;

        public bool Open => _session != null;
        public bool IsHost => _session != null && _session.IsHost;
        public int Size => _size;
        public string Code => _session != null ? _session.Code ?? "" : "";
        public bool Busy => _busy;

        /// <summary>The room is full (one-on-one) or has been started (two on two).</summary>
        public bool Ready => _waiting;

        /// <summary>The search screen has the match: nothing more to hand over.</summary>
        public bool Taken => _taken;

        public IReadOnlyList<string> Members => _members;

        ISession _session;
        int _size;
        bool _busy;
        bool _waiting;
        bool _taken;
        MatchFound _found;
        float _next;
        readonly List<string> _members = new List<string>();
        volatile int _qstate = (int)QueueState.Idle;
        string _status = "";

        // ------------------------------------------------------------------ opening and joining

        /// <summary>Opens a room for two or for four.</summary>
        public void Host(int size) => _ = Run(() => Create(size == 4 ? 4 : 2));

        /// <summary>Joins the room with this code.</summary>
        public void Join(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { Say(Loc.T("TYPE THE ROOM CODE FIRST")); return; }
            _ = Run(() => Enter(code));
        }

        /// <summary>Two on two: the host starts with whoever is in, the computer in the rest.</summary>
        public void StartSquad()
        {
            if (_session == null || !_session.IsHost || _size != 4 || _waiting) return;
            _ = Run(StartNow);
        }

        public void Leave()
        {
            ISession left = _session;
            _session = null;
            _size = 0;
            _waiting = false;
            _taken = false;
            _members.Clear();
            Set(QueueState.Idle, "");
            Say("no room");
            if (left != null)
            {
                _ = OnlineSession.Leave(left);
                FriendsHub.Tell(FriendsHub.InTheYard);
            }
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
                Debug.LogWarning($"{name}: the room failed -- {e.Message}", this);
            }
            finally
            {
                _busy = false;
                Changed?.Invoke();
            }
        }

        async Task Create(int size)
        {
            Leave();
            Say(Loc.T("OPENING A ROOM…"));
            if (!await OnlineSession.Ready()) { Say(Loc.T("NOT SIGNED IN")); return; }

            SessionOptions options = new SessionOptions
            {
                MaxPlayers = size,
                PlayerProperties = OnlineSession.AboutMe(),
            };
            ISession made = await MultiplayerService.Instance.CreateSessionAsync(options);
            Took(made, size);
        }

        async Task Enter(string code)
        {
            Leave();
            Say(Loc.T("JOINING…"));
            if (!await OnlineSession.Ready()) { Say(Loc.T("NOT SIGNED IN")); return; }

            JoinSessionOptions options = new JoinSessionOptions { PlayerProperties = OnlineSession.AboutMe() };
            ISession joined = await MultiplayerService.Instance.JoinSessionByCodeAsync(code, options);
            int room = joined != null ? joined.PlayerCount + joined.AvailableSlots : 2;
            Took(joined, room >= 4 ? 4 : 2);
        }

        void Took(ISession session, int size)
        {
            _session = session;
            _size = size;
            OnlineSession.Current = session;
            FriendsHub.Tell(FriendsHub.InARoom);
            Look();
        }

        async Task StartNow()
        {
            await _session.RefreshAsync();
            string[] seats = SquadSeats.Arrange(OnlineSession.Ids(_session), true);
            await SquadSeats.Publish(_session, seats);
            Look();
        }

        // ------------------------------------------------------------------ watching the room

        void Update()
        {
            if (_session == null || _busy || _taken) return;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + refreshSeconds;
            _ = Refresh();
        }

        async Task Refresh()
        {
            ISession session = _session;
            if (session == null) return;
            try { await session.RefreshAsync(); }
            catch (Exception) { }
            if (session != _session) return;
            Look();
        }

        void Look()
        {
            if (_session == null) return;

            _members.Clear();
            foreach (string id in OnlineSession.Ids(_session))
                _members.Add(OnlineSession.Called(_session, id));

            string me = OnlineSession.MyId;
            if (!_waiting && _size == 2 && _members.Count >= 2)
            {
                string them = "";
                foreach (string id in OnlineSession.Ids(_session))
                    if (id != me) { them = id; break; }
                _found = new MatchFound
                {
                    LocalPlayer = _session.IsHost ? 0 : 1,
                    Seed = MatchAgreement.Seed(_session.Id),
                    OpponentName = OnlineSession.Called(_session, them),
                    OpponentRating = OnlineSession.RatingOf(_session, them),
                    AgainstBot = false,
                    Join = _session.Id,
                    OpponentLook = OnlineSession.Said(_session, them, OnlineSession.LookKey),
                    Friendly = true,
                    Seats = 2,
                };
                Matched(_found.OpponentName);
            }
            else if (!_waiting && _size == 4 && SquadSeats.TryRead(_session, out string[] seats))
            {
                if (SquadSeats.Found(_session, seats, me, true, out _found)) Matched(Loc.T("THE ROOM IS STARTING"));
                else Say(Loc.T("THE ROOM STARTED WITHOUT YOU"));
            }
            else if (!_waiting)
            {
                Say(Loc.F("ROOM {0}  ·  {1}/{2}", Code, _members.Count, _size));
            }
            Changed?.Invoke();
        }

        void Matched(string said)
        {
            _waiting = true;
            Set(QueueState.Found, said);
            Say(said);
            Changed?.Invoke();
        }

        void Say(string said)
        {
            _status = said ?? "";
            state = _status;
            Changed?.Invoke();
        }

        public string Said => _status;

        // ------------------------------------------------------------------ IMatchQueue

        public QueueState State => (QueueState)_qstate;
        public string Status => _status;

        public void Begin(double rating, int matchesPlayed)
        {
            // Already matched by the time the search screen asks: nothing to look for.
            if (!_waiting) Set(QueueState.Failed, Loc.T("THE ROOM IS NOT READY"));
        }

        public void Poll(float seconds) { }

        public bool TryTake(out MatchFound found)
        {
            found = _found;
            if (!_waiting || _taken) return false;
            _taken = true;
            return true;
        }

        /// <summary>The search was cancelled: the room is left, so the others are not kept waiting.</summary>
        public void Cancel() => Leave();

        void Set(QueueState next, string said)
        {
            _qstate = (int)next;
            if (said != null) _status = said;
        }
    }
}
