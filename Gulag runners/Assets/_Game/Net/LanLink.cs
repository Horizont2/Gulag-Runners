using System;
using System.Collections.Generic;
using UnityEngine;
using GulagRunners.Game;
using GulagRunners.Sim;

namespace GulagRunners.Net
{
    /// <summary>Which end of the wire this device is.</summary>
    public enum LinkRole { Off, Host, Guest }

    /// <summary>
    /// Deterministic lockstep input transport over any INetTransport (LAN UDP or Unity Relay).
    /// Runs before NetMatch (-45) so incoming datagrams are pumped before the frame's tick steps.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-55)]
    public sealed class LanLink : MonoBehaviour
    {
        public const int Carried = 16;

        const int Ring = 256;
        const int Mask = Ring - 1;

        const byte PacketHello = 1;
        const byte PacketWelcome = 2;
        const byte PacketInput = 3;
        const byte PacketBeacon = 4;
        const byte PacketCheck = 5;
        const byte PacketRematch = 6;
        const byte PacketPing = 7;
        const byte PacketPong = 8;
        const byte PacketLoaded = 9;
        const byte PacketLoadedAck = 10;

        [Header("Ports")]
        public int matchPort = 47801;
        public int beaconPort = 47802;

        [Header("Lockstep")]
        [Range(2, 20)] public int inputDelay = 2;
        public bool measureDelay = true;
        [Range(4, 20)] public int maxDelay = 12;
        [Range(0, 600)] public int checkEvery = 60;
        [Range(10, 180)] public int rematchLead = 30;

        [Header("Debug")]
        public string state = "off";
        public int sent;
        public int received;
        public int stalls;

        public LinkRole Role => _role;
        public int LocalPlayer => _role == LinkRole.Guest ? 1 : 0;
        public int RemotePlayer => 1 - LocalPlayer;

        /// <summary>
        /// True when the wire is ready and either the greeting succeeded or the short
        /// post-ready greeting patience elapsed on an arranged match.
        /// </summary>
        public bool Connected =>
            _adopted
                ? _wire != null && _wire.Ready &&
                  (_connected || (_wireReadyAt >= 0f && Time.unscaledTime - _wireReadyAt > GreetingPatience))
                : _connected;

        const float GreetingPatience = 2f;

        public bool Arranged => _adopted;
        public uint MatchSeed => _seed;
        public string Desync => _desync;

        public void Refuse(string why)
        {
            if (string.IsNullOrEmpty(_desync) && !string.IsNullOrEmpty(why))
                _desync = why;
        }

        public uint WorldFingerprint;
        public int Now { get; set; }
        public int RoundTrip => _rtt;

        public int SuggestedDelay
        {
            get
            {
                if (!measureDelay || _rtt <= 0) return inputDelay;
                int ticks = (_rtt * 3 / 100) + 2;
                return Mathf.Clamp(ticks, inputDelay, Mathf.Max(inputDelay, maxDelay));
            }
        }

        public int FoundCount => Beacon != null ? Beacon.FoundCount : 0;

        public bool TryFound(out string address)
        {
            address = null;
            return Beacon != null && Beacon.TryFound(out address);
        }

        readonly TickInput[] _mine = new TickInput[Ring];
        readonly int[] _mineAt = new int[Ring];
        readonly TickInput[] _theirs = new TickInput[Ring];
        readonly int[] _theirsAt = new int[Ring];
        readonly Dictionary<int, uint> _theirChecks = new Dictionary<int, uint>();
        readonly Dictionary<int, uint> _myChecks = new Dictionary<int, uint>();
        readonly object _gate = new object();

        INetTransport _wire;
        INetDiscovery Beacon => _wire as INetDiscovery;

        volatile LinkRole _role = LinkRole.Off;
        volatile bool _connected;
        bool _adopted;
        volatile string _desync;
        volatile bool _desyncReported;
        uint _seed;
        volatile int _rematchAt = -1;
        volatile int _rematchDone = -1;
        uint _rematchSeed;
        volatile int _rtt;
        readonly int[] _trips = new int[8];
        int _tripAt;
        float _nextBeacon;
        float _nextPing;
        float _nextHello;
        float _askedAt;
        float _adoptedAt;
        float _wireReadyAt = -1f;

        bool OnALocalNetwork => !_adopted;

        // ----------------------------------------------------------------- opening up

        public void Host()
        {
            Stop();
            _role = LinkRole.Host;
            _seed = unchecked((uint)DateTime.UtcNow.Ticks) * 2654435761u + 1u;

            if (!Wire().Open(learnPeer: true)) { _role = LinkRole.Off; return; }
            state = $"hosting on {LanTransport.LocalAddress()}:{matchPort}";
        }

        public void Join(string address)
        {
            Stop();
            _role = LinkRole.Guest;

            LanTransport lan = Wire();
            if (!lan.Open(learnPeer: false)) { _role = LinkRole.Off; return; }
            if (!lan.PointAt(address))
            {
                state = lan.Describe;
                Stop();
                return;
            }

            _askedAt = Time.unscaledTime;
            _nextHello = 0f;
            state = $"joining {address}:{matchPort}";
        }

        public void Discover()
        {
            Wire().Discover();
            state = _wire.Describe;
        }

        public void Stop()
        {
            _connected = false;
            _adopted = false;
            _role = LinkRole.Off;
            _rematchAt = -1;
            _rematchDone = -1;
            _wireReadyAt = -1f;
            _desync = null;
            _desyncReported = false;
            Now = 0;

            if (_wire != null)
            {
                _wire.Received -= Take;
                _wire.Close();
                _wire = null;
            }

            lock (_gate)
            {
                for (int i = 0; i < Ring; i++) { _mineAt[i] = -1; _theirsAt[i] = -1; }
                _theirChecks.Clear();
                _myChecks.Clear();
                Array.Clear(_trips, 0, _trips.Length);
                _tripAt = 0;
                _rtt = 0;
            }
            state = "off";
        }

        LanTransport Wire()
        {
            if (_wire is LanTransport had) return had;

            LanTransport made = new LanTransport(matchPort, beaconPort);
            Hold(made);
            return made;
        }

        void Hold(INetTransport wire)
        {
            if (_wire != null) _wire.Received -= Take;
            _wire = wire;
            if (_wire != null) _wire.Received += Take;
        }

        public void Adopt(INetTransport wire, bool host, uint dealtFrom)
        {
            Stop();
            if (wire == null) return;

            _role = host ? LinkRole.Host : LinkRole.Guest;
            _seed = dealtFrom;
            Hold(wire);
            _adopted = true;
            _adoptedAt = Time.unscaledTime;
            _askedAt = _adoptedAt;
            _wireReadyAt = wire.Ready ? _adoptedAt : -1f;
            _nextHello = 0f;
            state = $"matched, as player {LocalPlayer + 1}";
        }

        void Awake()
        {
            lock (_gate)
                for (int i = 0; i < Ring; i++) { _mineAt[i] = -1; _theirsAt[i] = -1; }
        }

        void OnDestroy() => Stop();
        void OnApplicationQuit() => Stop();

        // ------------------------------------------------------------------ the thumbs

        /// <summary>
        /// Stores local input for a tick without transmitting immediately.
        /// Used to fill intermediate ticks cleanly when SuggestedDelay grows.
        /// </summary>
        public void RecordLocal(int tick, TickInput input)
        {
            if (tick < 0) return;
            lock (_gate)
            {
                int slot = tick & Mask;
                if (_mineAt[slot] != tick)
                {
                    _mine[slot] = input;
                    _mineAt[slot] = tick;
                }
            }
        }

        public void SendLocal(int tick, TickInput input)
        {
            if (tick < 0) return;

            RecordLocal(tick, input);

            if (_wire == null || !_wire.Ready) return;

            byte[] packet = new byte[2 + 4 + Carried * 8];
            int at = 0;
            packet[at++] = PacketInput;
            packet[at++] = (byte)Carried;
            Write(packet, ref at, tick);

            lock (_gate)
            {
                for (int i = 0; i < Carried; i++)
                {
                    int t = tick - i;
                    int slot = t & Mask;
                    TickInput one = t >= 0 && _mineAt[slot] == t ? _mine[slot] : default;
                    Write(packet, ref at, (int)one.Flags);
                    Write(packet, ref at, one.AimX);
                    Write(packet, ref at, one.AimY);
                }
            }

            _wire.Send(packet, at);
            sent++;
        }

        public bool TryRemote(int tick, out TickInput input)
        {
            if (tick < 0) { input = default; return true; }
            lock (_gate)
            {
                bool got = _theirsAt[tick & Mask] == tick;
                input = got ? _theirs[tick & Mask] : default;
                return got;
            }
        }

        public TickInput Local(int tick)
        {
            if (tick < 0) return default;
            lock (_gate)
                return _mineAt[tick & Mask] == tick ? _mine[tick & Mask] : default;
        }

        // ------------------------------------------------------------- the round trip

        void Ping()
        {
            if (_wire == null || !_wire.Ready) return;

            byte[] packet = new byte[1 + 4];
            int at = 0;
            packet[at++] = PacketPing;
            Write(packet, ref at, Stamp());
            _wire.Send(packet, at);
        }

        void TakePong(byte[] data)
        {
            if (data.Length < 5) return;
            int at = 1;
            int sentStamp = ReadInt(data, ref at);
            int trip = Stamp() - sentStamp;

            if (trip < 0 || trip > 10000) return;

            lock (_gate)
            {
                _trips[_tripAt] = trip;
                _tripAt = (_tripAt + 1) % _trips.Length;

                // The second-worst trip of the last eight, not the worst. One frame hitch
                // -- a GC, the editor repainting, one late relay packet -- used to set the
                // input delay for the next two seconds, and on a machine that hitches every
                // second or so it never came down. Dropping the one outlier still covers
                // ordinary jitter; the +2 ticks in SuggestedDelay cover the rest.
                int worst = 0, second = 0;
                for (int i = 0; i < _trips.Length; i++)
                {
                    int t = _trips[i];
                    if (t > worst) { second = worst; worst = t; }
                    else if (t > second) second = t;
                }
                _rtt = second > 0 ? second : worst;
            }
        }

        static int Stamp() => (int)(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond
                                    & 0x3FFFFFFF);

        // ---------------------------------------------------------------- the rematch

        public void AskRematch()
        {
            if (_role == LinkRole.Host) ScheduleRematch();
            else SendRematch(-1, 0u);
        }

        void ScheduleRematch()
        {
            if (_rematchAt >= 0) return;
            _rematchSeed = unchecked((uint)DateTime.UtcNow.Ticks) * 2654435761u + 1u;
            _rematchAt = Now + Mathf.Max(10, rematchLead);
            SendRematch(_rematchAt, _rematchSeed);
        }

        public bool TryRematch(int tick, out uint dealtFrom)
        {
            dealtFrom = _rematchSeed;
            int at = _rematchAt;
            if (at < 0 || tick < at) return false;
            _rematchAt = -1;
            _rematchDone = at;
            return true;
        }

        void SendRematch(int at, uint dealtFrom)
        {
            if (_wire == null || !_wire.Ready) return;

            byte[] packet = new byte[1 + 4 + 4];
            int cursor = 0;
            packet[cursor++] = PacketRematch;
            Write(packet, ref cursor, at);
            Write(packet, ref cursor, unchecked((int)dealtFrom));
            _wire.Send(packet, cursor);
        }

        // ---------------------------------------------------------------- the checksum

        public void Checkpoint(int tick, uint hash)
        {
            if (checkEvery <= 0) return;

            lock (_gate)
            {
                _myChecks[tick] = hash;
                Forget(_myChecks, tick);
                Compare(tick);
            }

            if (_wire == null || !_wire.Ready) return;

            byte[] packet = new byte[1 + 4 + 4];
            int at = 0;
            packet[at++] = PacketCheck;
            Write(packet, ref at, tick);
            Write(packet, ref at, unchecked((int)hash));
            _wire.Send(packet, at);
        }

        void Compare(int tick)
        {
            if (_desync != null) return;
            if (!_myChecks.TryGetValue(tick, out uint mine)) return;
            if (!_theirChecks.TryGetValue(tick, out uint theirs)) return;
            if (mine == theirs) return;

            _desync = $"the two matches stopped agreeing at tick {tick}: "
                      + $"this device has {mine:X8}, the other has {theirs:X8}";
        }

        static void Forget(Dictionary<int, uint> checks, int now)
        {
            if (checks.Count < 64) return;
            List<int> stale = new List<int>();
            foreach (KeyValuePair<int, uint> pair in checks)
                if (pair.Key < now - 3600) stale.Add(pair.Key);
            for (int i = 0; i < stale.Count; i++) checks.Remove(stale[i]);
        }

        // -------------------------------------------------------------------- the wire

        /// <summary>
        /// Read the wire again, now. NetMatch asks when the other side's input for this tick
        /// is not here yet: it may have arrived since this frame's Pump, and a second look
        /// is cheaper than freezing the frame for it.
        /// </summary>
        public void PumpNow() => _wire?.Pump();

        void LateUpdate()
        {
            // Everything this frame queued -- inputs from NetMatch, pongs, pings -- goes out
            // now rather than with the next frame's Pump.
            _wire?.Flush();
        }

        void Update()
        {
            if (_desync != null && !_desyncReported)
            {
                _desyncReported = true;
                Debug.LogError($"{name}: {_desync}\nEverything after this point is two "
                               + "different fights. Something in the simulation is not "
                               + "deterministic -- a float, a Time, a Random, or an "
                               + "iteration order that is not the same on both.", this);
            }

            if (_wire == null) return;

            _wire.Pump();

            // Start the greeting patience clock only once the relay link is actually up.
            if (_adopted && _wire.Ready && _wireReadyAt < 0f)
                _wireReadyAt = Time.unscaledTime;

            // Measure RTT as soon as Connected is true (including adopted guests after timeout).
            if (Connected && Time.unscaledTime >= _nextPing)
            {
                _nextPing = Time.unscaledTime + 0.25f;
                Ping();
            }

            if (_role == LinkRole.Host)
            {
                if (_rematchAt >= 0) SendRematch(_rematchAt, _rematchSeed);

                if (Time.unscaledTime < _nextBeacon) return;
                _nextBeacon = Time.unscaledTime + 1f;
                Shout();
                return;
            }

            if (_role == LinkRole.Guest && !_connected)
            {
                if (!_wire.Ready) return;
                if (Time.unscaledTime < _nextHello) return;
                _nextHello = Time.unscaledTime + 0.25f;
                Say(PacketHello);

                if (OnALocalNetwork && Time.unscaledTime - _askedAt > 8f)
                    state = "no answer. Is the other phone hosting, and on this Wi-Fi?";
            }
        }

        void Shout() => Beacon?.Shout();

        void Take(byte[] data, int length)
        {
            if (data == null || length < 1) return;

            switch (data[0])
            {
                case PacketHello:
                    if (_role != LinkRole.Host) break;
                    Welcome();
                    _connected = true;
                    break;

                case PacketWelcome:
                {
                    if (_role != LinkRole.Guest || _connected) break;
                    if (length < 5) break;
                    int at = 1;
                    uint seed = unchecked((uint)ReadInt(data, ref at));

                    if (length >= 9 && WorldFingerprint != 0u)
                    {
                        uint theirs = unchecked((uint)ReadInt(data, ref at));
                        if (theirs != 0u && theirs != WorldFingerprint)
                        {
                            _desync =
                                "the other device is in a different arena, or has baked "
                                + $"the same one differently (theirs {theirs:X8}, ours "
                                + $"{WorldFingerprint:X8}). Playing anyway, but the two "
                                + "are stepping the same inputs against different ground: "
                                + "expect fighters walking through walls and falling "
                                + "through floors."
                                + (SimWorldBaker.FirstDifference() is string d && d.Length > 0
                                       ? " " + d : "");
                            state = "connected, but the two arenas do not match";
                        }
                    }

                    // On an arranged match both sides already hold the agreed seed; keep it if non-zero.
                    if (!_adopted || _seed == 0u) _seed = seed;
                    _connected = true;
                    break;
                }

                case PacketInput:
                    // On an arranged match the guest already has the seed, so receiving input
                    // proves the link and enables RTT measurement immediately.
                    if (_role == LinkRole.Host || _adopted) _connected = true;
                    TakeInput(data);
                    break;

                case PacketCheck:
                    TakeCheck(data);
                    break;

                case PacketPing:
                {
                    if (length < 5) break;
                    byte[] pong = new byte[5];
                    pong[0] = PacketPong;
                    Array.Copy(data, 1, pong, 1, 4);
                    if (_wire != null && _wire.Ready) _wire.Send(pong, 5);
                    break;
                }

                case PacketPong:
                    TakePong(data);
                    break;

                case PacketRematch:
                    if (length < 9) break;
                    int cursor = 1;
                    int when = ReadInt(data, ref cursor);
                    uint dealt = unchecked((uint)ReadInt(data, ref cursor));
                    if (when < 0) { if (_role == LinkRole.Host) ScheduleRematch(); }
                    else if (_role == LinkRole.Guest && when > _rematchDone)
                    {
                        _rematchSeed = dealt;
                        _rematchAt = when;
                    }
                    break;

                case PacketLoaded:
                    // Release a peer that is still waiting at the menu search gate.
                    if (_adopted) Say(PacketLoadedAck);
                    break;
            }
        }

        void Welcome()
        {
            if (_wire == null || !_wire.Ready) return;

            byte[] packet = new byte[1 + 4 + 4];
            int at = 0;
            packet[at++] = PacketWelcome;
            Write(packet, ref at, unchecked((int)_seed));
            Write(packet, ref at, unchecked((int)WorldFingerprint));
            _wire.Send(packet, at);
        }

        void TakeInput(byte[] data)
        {
            int at = 1;
            int carried = data[at++];
            if (carried <= 0 || data.Length < 2 + 4 + carried * 8) return;

            int newest = ReadInt(data, ref at);
            lock (_gate)
            {
                for (int i = 0; i < carried; i++)
                {
                    int flags = ReadInt(data, ref at);
                    short x = ReadShort(data, ref at);
                    short y = ReadShort(data, ref at);
                    int t = newest - i;
                    if (t < 0) continue;

                    int slot = t & Mask;
                    if (_theirsAt[slot] >= t) continue;
                    _theirs[slot] = new TickInput((InputFlags)flags, x, y);
                    _theirsAt[slot] = t;
                }
            }
            received++;
        }

        void TakeCheck(byte[] data)
        {
            if (data.Length < 9) return;
            int at = 1;
            int tick = ReadInt(data, ref at);
            uint hash = unchecked((uint)ReadInt(data, ref at));
            lock (_gate)
            {
                _theirChecks[tick] = hash;
                Forget(_theirChecks, tick);
                Compare(tick);
            }
        }

        void Say(byte kind)
        {
            if (_wire == null || !_wire.Ready) return;
            _wire.Send(new[] { kind }, 1);
        }

        // ------------------------------------------------------------------- plumbing

        static void Write(byte[] into, ref int at, int value)
        {
            into[at++] = (byte)(value & 0xFF);
            into[at++] = (byte)((value >> 8) & 0xFF);
            into[at++] = (byte)((value >> 16) & 0xFF);
            into[at++] = (byte)((value >> 24) & 0xFF);
        }

        static void Write(byte[] into, ref int at, short value)
        {
            into[at++] = (byte)(value & 0xFF);
            into[at++] = (byte)((value >> 8) & 0xFF);
        }

        static int ReadInt(byte[] from, ref int at)
        {
            int v = from[at] | (from[at + 1] << 8) | (from[at + 2] << 16) | (from[at + 3] << 24);
            at += 4;
            return v;
        }

        static short ReadShort(byte[] from, ref int at)
        {
            short v = (short)(from[at] | (from[at + 1] << 8));
            at += 2;
            return v;
        }
    }
}