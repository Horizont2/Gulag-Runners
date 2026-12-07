using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.Multiplayer;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using GulagRunners.Game;
using GulagRunners.Meta;

namespace GulagRunners.Net
{
    /// <summary>
    /// The two-on-two door between the search screen and the arena. The session's host opens
    /// one relay for every other person in the squad and writes its code into the session;
    /// the others join it. Then everybody loads, and the host says go once all of them have
    /// -- or once it has waited long enough, and the computer plays whoever is missing.
    /// A squad with one person in it needs none of this and is ready at once.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SquadGate : MonoBehaviour, IMatchGate
    {
        public const string RelayKey = "squad-relay";
        public const byte PacketLoaded = 41;
        public const byte PacketGo = 42;

        static SquadHub _carried;
        static int _carriedAbsent;
        static bool _carriedHave;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            _carried = null;
            _carriedAbsent = 0;
            _carriedHave = false;
        }

        /// <summary>
        /// The squad's connection for the arena, and which seats never loaded. False when
        /// this squad is this device alone (or nothing was arranged), so the computer plays
        /// every other seat.
        /// </summary>
        public static bool TryTake(out SquadHub hub, out int absent)
        {
            hub = _carried;
            absent = _carriedAbsent;
            bool had = _carriedHave && _carried != null;
            Forget();
            return had;
        }

        [Header("Rules")]
        [Tooltip("Seconds the host waits for everybody's arena to load before starting with " +
                 "whoever is ready.")]
        [Range(2f, 30f)] public float readyTimeout = 8f;

        [Tooltip("Seconds to spend opening the relay before giving up.")]
        [Range(6f, 45f)] public float handshakeTimeout = 20f;

        [Header("Debug")]
        public string state = "idle";

        MatchFound _found;
        bool _have;
        bool _alone;
        SquadHub _hub;
        CancellationTokenSource _cancel;
        float _openingSince;
        bool _weLoaded;
        float _loadedAt;
        readonly bool[] _loaded = new bool[SquadHub.Seats];
        bool _go;
        float _goAt;
        int _absent;
        float _nextSay;
        readonly byte[] _out = new byte[3];

        public string Broken { get; private set; } = "";

        public bool OpponentReady
        {
            get
            {
                if (!_have) return false;
                if (_alone) return true;
                if (!_go) return false;
                // The host says go a few more times before it leaves the menu, so a lost
                // packet does not leave somebody behind.
                return _hub == null || !_hub.IsHost || Time.unscaledTime - _goAt >= 0.4f;
            }
        }

        public float SecondsLeft
        {
            get
            {
                if (!_have || _alone) return 0f;
                if (_hub == null) return Mathf.Max(0f, handshakeTimeout - (Time.unscaledTime - _openingSince));
                if (!_weLoaded) return 0f;
                float patience = _hub.IsHost ? readyTimeout : readyTimeout + 6f;
                return Mathf.Max(0f, patience - (Time.unscaledTime - _loadedAt));
            }
        }

        public void Begin(MatchFound found)
        {
            Drop();
            _found = found;
            _have = true;

            if (found.AgainstBot || SquadSeats.Humans(found) <= 1)
            {
                _alone = true;
                Say("one person in the squad, no relay needed");
                return;
            }

            Application.runInBackground = true;
            if (OnlineSession.Current == null) { Fail("MATCHED, BUT THE SESSION IS GONE"); return; }

            _cancel = new CancellationTokenSource();
            _openingSince = Time.unscaledTime;
            Say("opening the squad relay…");
            _ = Open(OnlineSession.Current, _cancel.Token);
        }

        async Task Open(ISession session, CancellationToken stop)
        {
            try
            {
                int others = SquadSeats.Humans(_found) - 1;
                SquadHub hub;
                if (session.IsHost)
                {
                    Allocation made = await RelayService.Instance.CreateAllocationAsync(others);
                    string code = await RelayService.Instance.GetJoinCodeAsync(made.AllocationId);
                    if (stop.IsCancellationRequested) return;

                    IHostSession owner = session.AsHost();
                    owner.SetProperty(RelayKey, new SessionProperty(code, VisibilityPropertyOptions.Member));
                    await owner.SavePropertiesAsync();
                    hub = new SquadHub(AllocationUtils.ToRelayServerData(made, "udp"), true, _found.LocalPlayer);
                }
                else
                {
                    string code = await WaitForCode(session, stop);
                    if (stop.IsCancellationRequested) return;
                    if (string.IsNullOrEmpty(code)) { Fail("COULD NOT REACH THE HOST"); return; }

                    JoinAllocation joined = await RelayService.Instance.JoinAllocationAsync(code);
                    if (stop.IsCancellationRequested) return;
                    hub = new SquadHub(AllocationUtils.ToRelayServerData(joined, "udp"), false, _found.LocalPlayer);
                }

                if (!hub.Open()) { Fail($"RELAY: {hub.Describe}"); return; }

                _hub = hub;
                _hub.Received += Heard;
                _carried = hub;
                _carriedHave = true;
                if (_weLoaded) _loadedAt = Time.unscaledTime;
                Say(hub.Describe);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Fail($"COULD NOT REACH THE SQUAD: {OnlineSession.Short(e)}");
            }
        }

        async Task<string> WaitForCode(ISession session, CancellationToken stop)
        {
            while (Time.unscaledTime - _openingSince < handshakeTimeout)
            {
                string code = OnlineSession.SessionSaid(session, RelayKey);
                if (!string.IsNullOrEmpty(code)) return code;
                await Task.Delay(500, stop);
                try { await session.RefreshAsync(); } catch (Exception) { }
            }
            return null;
        }

        public void WeHaveLoaded()
        {
            if (_weLoaded) return;
            _weLoaded = true;
            _loadedAt = Time.unscaledTime;
            _nextSay = 0f;
        }

        void Update()
        {
            if (!_have || _alone || !string.IsNullOrEmpty(Broken)) return;

            if (_hub == null)
            {
                if (_cancel != null && Time.unscaledTime - _openingSince > handshakeTimeout + 2f)
                {
                    _cancel.Cancel();
                    Fail("COULD NOT REACH THE SQUAD");
                }
                return;
            }

            _hub.Pump();
            if (!_weLoaded) return;

            if (_hub.IsHost) HostWaits();
            else GuestWaits();
            _hub.Flush();
        }

        void HostWaits()
        {
            if (!_go)
            {
                bool all = true;
                for (int s = 0; s < SquadHub.Seats; s++)
                    if (Human(s) && s != _found.LocalPlayer && !_loaded[s]) all = false;

                if (!all && Time.unscaledTime - _loadedAt < readyTimeout) return;

                _absent = 0;
                for (int s = 0; s < SquadHub.Seats; s++)
                    if (Human(s) && s != _found.LocalPlayer && !_loaded[s]) _absent |= 1 << s;
                _go = true;
                _goAt = Time.unscaledTime;
                _carriedAbsent = _absent;
                _nextSay = 0f;
                Say(_absent == 0 ? "everybody is in" : $"starting without mask {_absent:x}");
            }

            if (Time.unscaledTime < _nextSay) return;
            _nextSay = Time.unscaledTime + 0.1f;
            SayGo(_hub, _found.LocalPlayer, _absent, _out);
        }

        void GuestWaits()
        {
            if (_go) return;
            if (Time.unscaledTime - _loadedAt > readyTimeout + 6f)
            {
                Fail("COULD NOT REACH THE HOST");
                return;
            }
            if (Time.unscaledTime < _nextSay) return;
            _nextSay = Time.unscaledTime + 0.2f;
            _out[0] = PacketLoaded;
            _out[1] = (byte)_found.LocalPlayer;
            _hub.Send(_out, 2);
        }

        void Heard(int seat, byte[] data, int length)
        {
            if (data == null || length < 2) return;

            if (data[0] == PacketLoaded && _hub != null && _hub.IsHost && seat >= 0)
            {
                _loaded[seat] = true;
                if (_go) SayGo(_hub, _found.LocalPlayer, _absent, _out);
            }
            else if (data[0] == PacketGo && length >= 3 && _hub != null && !_hub.IsHost && !_go)
            {
                _absent = data[2];
                if ((_absent & (1 << _found.LocalPlayer)) != 0)
                {
                    Fail("THE MATCH STARTED WITHOUT YOU");
                    return;
                }
                _go = true;
                _goAt = Time.unscaledTime;
                _carriedAbsent = _absent;
                Say("the host said go");
            }
        }

        /// <summary>Go, with the seats the computer takes because nobody loaded into them.</summary>
        public static void SayGo(SquadHub hub, int hostSeat, int absent, byte[] scratch)
        {
            if (hub == null || scratch == null || scratch.Length < 3) return;
            scratch[0] = PacketGo;
            scratch[1] = (byte)hostSeat;
            scratch[2] = (byte)absent;
            hub.Send(scratch, 3);
        }

        bool Human(int seat) =>
            _found.SeatBots != null && seat < _found.SeatBots.Length && !_found.SeatBots[seat];

        public void Drop()
        {
            if (_cancel != null)
            {
                try { _cancel.Cancel(); } catch (Exception) { }
                _cancel.Dispose();
                _cancel = null;
            }
            if (_hub != null)
            {
                _hub.Received -= Heard;
                _hub.Close();
                _hub = null;
            }
            if (_carried != null) _carried.Close();
            Forget();

            _have = false;
            _alone = false;
            _weLoaded = false;
            _go = false;
            _absent = 0;
            for (int s = 0; s < _loaded.Length; s++) _loaded[s] = false;
            Broken = "";
            Say("idle");
        }

        void OnDestroy()
        {
            // The hub crosses into the arena; only this screen's ear comes off it.
            if (_hub != null) _hub.Received -= Heard;
            if (_cancel != null) { try { _cancel.Cancel(); } catch (Exception) { } }
        }

        void Say(string said) => state = said;

        void Fail(string why)
        {
            Broken = Loc.T(why.Split(':')[0]) + (why.Contains(":") ? why.Substring(why.IndexOf(':')) : "");
            Say(why);
            Debug.LogWarning($"{name}: {why}. Relay and Multiplayer Services have to be enabled " +
                             "on the dashboard, and every device has to be on the same build.", this);
        }
    }
}
