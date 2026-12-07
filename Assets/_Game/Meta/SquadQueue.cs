using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.Multiplayer;
using GulagRunners.Game;

namespace GulagRunners.Meta
{
    /// <summary>
    /// Two on two with whoever is looking. The Matchmaker puts up to four players in one
    /// session; its host seats them, strangers spread across both sides, and the computer
    /// takes any seat nobody came for. When the queue is empty or the service cannot be
    /// reached the search still ends in a match: this player and three computer fighters.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SquadQueue : MonoBehaviour, IMatchQueue
    {
        [Tooltip("The Matchmaker queue for two on two, exactly as on the dashboard. Its rule " +
                 "should make one team of two to four players; the host seats them.")]
        public string queueName = "squad-2v2";

        [Tooltip("Seconds the session's host waits for the session to fill before it seats " +
                 "whoever came.")]
        [Range(2f, 30f)] public float gatherSeconds = 10f;

        [Tooltip("Seconds of searching before this player is given computer team-mates and " +
                 "opponents instead.")]
        [Range(10f, 180f)] public float giveUpAfter = 45f;

        [Header("Debug")]
        public string state = "idle";

        volatile int _state = (int)QueueState.Idle;
        volatile string _status = "";
        MatchFound _found;
        volatile bool _waiting;
        bool _taken;
        ISession _mine;
        CancellationTokenSource _cancel;

        public QueueState State => (QueueState)_state;
        public string Status => _status;

        public void Begin(double rating, int matchesPlayed)
        {
            Cancel();
            _taken = false;
            _cancel = new CancellationTokenSource();
            Set(QueueState.Looking, "");
            _ = Look(_cancel.Token);
        }

        public void Poll(float seconds)
        {
            state = $"{State}: {_status}";
            if (_waiting || State == QueueState.Found) return;
            if (seconds >= giveUpAfter || State == QueueState.Failed) Practice();
        }

        public bool TryTake(out MatchFound found)
        {
            found = _found;
            if (!_waiting || _taken) return false;
            _taken = true;
            return true;
        }

        public void Cancel()
        {
            _waiting = false;
            if (_cancel != null)
            {
                try { _cancel.Cancel(); } catch (Exception) { }
                _cancel.Dispose();
                _cancel = null;
            }
            ISession session = _mine;
            _mine = null;
            if (session != null) _ = OnlineSession.Leave(session);
            Set(QueueState.Idle, "");
        }

        void OnDestroy()
        {
            if (_cancel != null) { try { _cancel.Cancel(); } catch (Exception) { } }
        }

        async Task Look(CancellationToken stop)
        {
            try
            {
                if (!await OnlineSession.Ready()) { Set(QueueState.Failed, "NOT SIGNED IN"); return; }
                if (stop.IsCancellationRequested) return;

                MatchmakerOptions ticket = new MatchmakerOptions
                {
                    QueueName = queueName,
                    PlayerProperties = OnlineSession.AboutMe(),
                };
                ISession session = await MultiplayerService.Instance.MatchmakeSessionAsync(
                    ticket, new SessionOptions { MaxPlayers = SquadSeats.Count }, stop);
                if (stop.IsCancellationRequested || session == null) return;

                _mine = session;
                OnlineSession.Current = session;

                string[] seats = session.IsHost ? await Gather(session, stop) : await Seated(session, stop);
                if (stop.IsCancellationRequested) return;
                if (seats == null) { Set(QueueState.Failed, "THE OTHER PLAYERS NEVER ARRIVED"); return; }

                if (!SquadSeats.Found(session, seats, OnlineSession.MyId, true, out MatchFound found))
                {
                    Set(QueueState.Failed, "THE SERVICE PAIRED NOBODY");
                    return;
                }
                Take(found);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Set(QueueState.Failed, OnlineSession.Short(e));
                Debug.LogWarning($"{name}: two-on-two matchmaking failed -- {e.Message}\n" +
                                 $"The queue \"{queueName}\" has to exist on the dashboard.", this);
            }
        }

        async Task<string[]> Gather(ISession session, CancellationToken stop)
        {
            for (float waited = 0f; waited < gatherSeconds; waited += 0.5f)
            {
                Set(QueueState.Looking, Loc.F("{0}/4 IN THE SQUAD", Math.Max(1, session.PlayerCount)));
                if (session.PlayerCount >= SquadSeats.Count) break;
                await Task.Delay(500, stop);
                try { await session.RefreshAsync(); } catch (Exception) { }
            }
            string[] seats = SquadSeats.Arrange(OnlineSession.Ids(session), false);
            await SquadSeats.Publish(session, seats);
            return seats;
        }

        async Task<string[]> Seated(ISession session, CancellationToken stop)
        {
            for (float waited = 0f; waited < gatherSeconds + 15f; waited += 0.5f)
            {
                if (SquadSeats.TryRead(session, out string[] seats)) return seats;
                Set(QueueState.Looking, Loc.T("THE HOST IS SEATING THE SQUAD"));
                await Task.Delay(500, stop);
                try { await session.RefreshAsync(); } catch (Exception) { }
            }
            return null;
        }

        void Practice()
        {
            string why = _status;
            Cancel();
            _found = SquadSeats.Practice((uint)Environment.TickCount);
            Take(_found);
            Set(QueueState.Found, string.IsNullOrEmpty(why)
                ? Loc.T("COMPUTER SQUADS WHILE THE QUEUE IS THIN")
                : Loc.F("{0} · PRACTICE MATCH INSTEAD", Loc.T(why)));
        }

        void Take(MatchFound found)
        {
            _found = found;
            _waiting = true;
            Set(QueueState.Found, found.OpponentName);
        }

        void Set(QueueState next, string said)
        {
            _state = (int)next;
            _status = said ?? "";
            state = $"{next}: {_status}";
        }
    }
}
