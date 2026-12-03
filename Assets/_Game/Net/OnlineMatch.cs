using System.Threading;
using UnityEngine;
using UnityEngine.Events;
using GulagRunners.Game;
using GulagRunners.Meta;

namespace GulagRunners.Net
{
    /// <summary>
    /// Bridges matchmaking in the menu to a live networked fight in the arena.
    /// Carries the open RelayTransport and agreed session role across the scene load.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineMatch : MonoBehaviour, IMatchGate
    {
        /// <summary>The live instance while the menu scene is loaded.</summary>
        public static OnlineMatch Live { get; private set; }

        static RelayTransport _carried;
        static MatchFound _carriedPairing;
        static bool _carriedHave;
        static bool _carriedHost;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            _carried = null;
            _carriedPairing = default;
            _carriedHave = false;
            _carriedHost = false;
        }

        [Header("Wiring")]
        [Tooltip("The search screen. Wire its Paired event to Begin, or leave empty to auto-find.")]
        public MatchSearch search;

        [Header("Debug")]
        public string state = "idle";
        public int localPlayer;
        public bool relayOpen;
        public bool weAreLoaded;
        public bool theyAreLoaded;

        [Header("Rules")]
        [Tooltip("Seconds to wait for the other device to report its arena is loaded before entering anyway.")]
        [Range(0f, 30f)] public float readyTimeout = 6f;

        [Tooltip("Seconds to spend opening the relay before giving up on the pairing.")]
        [Range(6f, 45f)] public float handshakeTimeout = RelayHandshake.DefaultBudget;

        RelayTransport _wire;
        readonly byte[] _loaded = { PacketLoaded };
        readonly byte[] _loadedAck = { PacketLoadedAck };
        float _nextSay;
        float _loadedAt;
        float _openingSince;
        CancellationTokenSource _cancel;
        MatchFound _pairing;
        bool _have;

        /// <summary>Signals that this device has finished loading the arena and is holding at the gate.</summary>
        public const byte PacketLoaded = 9;

        /// <summary>One-way acknowledgement so a peer waiting at the menu gate is released without ping-pong loops.</summary>
        public const byte PacketLoadedAck = 10;

        public bool OpponentReady =>
            _have && (_pairing.AgainstBot || theyAreLoaded || GaveUpWaiting);

        public string Broken { get; private set; } = "";

        public bool GaveUpWaiting =>
            weAreLoaded && relayOpen && readyTimeout > 0f &&
            Time.unscaledTime - _loadedAt > readyTimeout;

        void Awake()
        {
            if (Live != null && Live != this) { Destroy(this); return; }
            Live = this;

            if (search == null) search = FindFirstObjectByType<MatchSearch>();
        }

        void OnDestroy()
        {
            // Detach menu listener without closing the transport handed over to the arena.
            if (_wire != null) _wire.Received -= Heard;
            if (Live == this) Live = null;
        }

        void Update()
        {
            if (_wire == null && !relayOpen && _have && !_pairing.AgainstBot &&
                _cancel != null && string.IsNullOrEmpty(Broken) &&
                handshakeTimeout > 0f &&
                Time.unscaledTime - _openingSince > handshakeTimeout)
            {
                _cancel.Cancel();
                Fail("COULD NOT REACH THE OTHER PLAYER");
            }

            if (_wire == null) return;
            _wire.Pump();

            if (!weAreLoaded) return;

            if (Time.unscaledTime < _nextSay) return;
            _nextSay = Time.unscaledTime + (theyAreLoaded ? 0.5f : 0.2f);
            _wire.Send(_loaded, 1);
        }

        /// <summary>
        /// Called by the search screen when this device's arena is loaded and ready to activate.
        /// Immediately sends the ready datagram so the peer is notified even if this menu unloads on the same frame.
        /// </summary>
        public void WeHaveLoaded()
        {
            if (weAreLoaded) return;
            weAreLoaded = true;
            _loadedAt = Time.unscaledTime;
            _nextSay = 0f;

            if (_wire != null)
            {
                _wire.Pump();
                _wire.Send(_loaded, 1);
                if (theyAreLoaded) _wire.Send(_loadedAck, 1);
                _wire.Pump();
            }
        }

        public float WaitedFor =>
            weAreLoaded ? Time.unscaledTime - _loadedAt : 0f;

        void Heard(byte[] data, int length)
        {
            if (length <= 0 || data == null) return;

            if (data[0] == PacketLoaded)
            {
                theyAreLoaded = true;
                // Reply immediately if we are already loaded so the peer is released on the next frame.
                if (weAreLoaded && _wire != null && _wire.Ready)
                    _wire.Send(_loadedAck, 1);
            }
            else if (data[0] == PacketLoadedAck)
            {
                theyAreLoaded = true;
            }
        }

        /// <summary>Wire MatchSearch's Paired event here. Opens the relay while the arena loads.</summary>
        public void Begin()
        {
            Drop();

            if (search == null) { Fail("no search screen"); return; }

            _pairing = search.Opponent;
            _have = true;
            localPlayer = _pairing.LocalPlayer;

            if (_pairing.AgainstBot) { Say("practice opponent, no relay needed"); return; }

            // Essential for two-PC testing so an unfocused window keeps pumping the relay.
            Application.runInBackground = true;

            if (UgsQueue.Current == null)
            {
                Fail("MATCHED, BUT THE SESSION IS GONE");
                return;
            }

            _cancel = new CancellationTokenSource();
            _openingSince = Time.unscaledTime;
            Say("opening the relay…");
            _ = Open(_cancel.Token);
        }

        public float SecondsLeft
        {
            get
            {
                if (!_have || _pairing.AgainstBot) return 0f;

                if (!relayOpen)
                    return handshakeTimeout <= 0f ? 0f
                        : Mathf.Max(0f, handshakeTimeout -
                                        (Time.unscaledTime - _openingSince));

                if (!weAreLoaded || readyTimeout <= 0f) return 0f;
                return Mathf.Max(0f, readyTimeout - WaitedFor);
            }
        }

        async System.Threading.Tasks.Task Open(CancellationToken stop)
        {
            RelayHandshake.Opened opened =
                await RelayHandshake.Open(UgsQueue.Current, stop, handshakeTimeout);

            if (stop.IsCancellationRequested) return;

            if (!opened.Ok) { Fail($"COULD NOT REACH THE OTHER PLAYER: {opened.Said}"); return; }

            bool host = opened.Host;
            localPlayer = host ? 0 : 1;
            _pairing.LocalPlayer = localPlayer;

            _wire = new RelayTransport(opened.Relay, host);
            if (!_wire.Open()) { Fail($"RELAY: {_wire.Describe}"); _wire = null; return; }

            _wire.Received += Heard;

            relayOpen = true;
            _carried = _wire;
            _carriedPairing = _pairing;
            _carriedHost = host;
            _carriedHave = true;

            // If the arena already finished loading before the relay opened, announce right away.
            if (weAreLoaded)
            {
                _loadedAt = Time.unscaledTime;
                _nextSay = 0f;
            }

            Say(opened.Said);
            Ready?.Invoke();
        }

        /// <summary>
        /// Consumes and hands over the arranged match to the arena.
        /// Clears static handover state so subsequent solo/practice scenes never re-adopt a closed relay.
        /// </summary>
        public static bool TryTake(out INetTransport wire, out bool host, out uint seed,
                                   out int player)
        {
            if (!_carriedHave || _carried == null)
            {
                wire = null;
                host = false;
                seed = 0u;
                player = 0;
                return false;
            }

            wire = _carried;
            host = _carriedHost;
            seed = _carriedPairing.Seed;
            player = _carriedHost ? 0 : 1;

            // Consume handover so it is taken exactly once.
            Forget();
            return true;
        }

        /// <summary>Fired once the relay is up and the match can start.</summary>
        public UnityEvent Ready;

        /// <summary>Cancels or closes any open relay and resets state.</summary>
        public void Drop()
        {
            if (_cancel != null)
            {
                _cancel.Cancel();
                _cancel.Dispose();
                _cancel = null;
            }

            if (_wire != null)
            {
                _wire.Received -= Heard;
                _wire.Close();
                _wire = null;
            }

            if (_carried != null) _carried.Close();
            Forget();

            Broken = "";
            relayOpen = false;
            weAreLoaded = false;
            theyAreLoaded = false;
            _loadedAt = 0f;
            _have = false;
            Say("idle");
        }

        void Say(string said) => state = said;

        void Fail(string why)
        {
            Broken = why;
            Say(why);
            Debug.LogWarning($"{name}: {why}. Relay and Matchmaker both have to be "
                             + "enabled on the Unity dashboard, and both devices have to "
                             + "be signed in and on the same build.", this);
        }
    }
}