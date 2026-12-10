using UnityEngine;
using UnityEngine.SceneManagement;
using GulagRunners.Game;
using GulagRunners.Meta;
using GulagRunners.Sim;

namespace GulagRunners.Net
{
    /// <summary>
    /// The arena's clock for two on two. Wakes the two extra seats, then steps all four
    /// fighters itself, one tick at a time and only once every person's input for that tick
    /// is in. Seats nobody sits in are played by their FighterBrain, asked exactly once a
    /// tick on every device in seat order, so every phone computes the same fight.
    ///
    /// The session's host passes each person's inputs on to the others and decides when a
    /// silent seat is given to the computer, and from which tick. A guest that loses the
    /// host leaves for the menu with nothing scored. With nobody else in the squad there is
    /// no network at all and the same clock runs this player and three computer fighters.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-45)]
    public sealed class SquadMatch : MonoBehaviour
    {
        public const byte PacketInput = 50;
        public const byte PacketDrop = 51;
        const int Ring = 256;
        const int Carried = 16;

        [Header("Wiring")]
        public MatchState match;
        [Tooltip("Player 3 and Player 4: inactive in the scene, woken for two on two only.")]
        public PlayerController[] extraSeats = new PlayerController[2];
        public SideViewCamera view;
        public HudView hud;
        public MatchResultView result;
        public MatchRecorder recorder;

        [Header("Rules")]
        [Tooltip("Ticks between pressing and the press happening. Covers the round trip " +
                 "through the host to the furthest phone.")]
        [Range(2, 16)] public int inputDelay = 6;
        [Range(1, 16)] public int catchUpLimit = 6;
        [Tooltip("Seconds of silence before the host gives a seat to the computer.")]
        [Range(1f, 15f)] public float dropAfter = 3f;
        [Tooltip("Seconds a guest waits for a silent host before leaving.")]
        [Range(2f, 30f)] public float hostGiveUp = 6f;
        [Tooltip("Patience before anybody's first input, while the slowest phone is still " +
                 "starting its arena.")]
        [Range(2f, 30f)] public float firstContact = 12f;
        public string menuScene = "Menu";

        [Header("Debug")]
        public bool running;
        public int tick;
        public int seat;
        public string state = "not a squad";

        MatchFound _found;
        SquadHub _hub;
        PlayerController _controls;
        readonly FighterBrain[] _brains = new FighterBrain[SquadHub.Seats];
        readonly bool[] _human = new bool[SquadHub.Seats];
        readonly int[] _droppedFrom = { int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue };
        readonly TickInput[][] _inputs = new TickInput[SquadHub.Seats][];
        readonly int[][] _at = new int[SquadHub.Seats][];
        readonly int[] _have = new int[SquadHub.Seats];
        readonly float[] _heardAt = new float[SquadHub.Seats];
        readonly bool[] _everHeard = new bool[SquadHub.Seats];
        readonly TickInput[] _step = new TickInput[SquadHub.Seats];
        readonly byte[] _packet = new byte[8 + Carried * 8];
        readonly byte[] _go = new byte[3];
        int _absent;
        int _sentTo;
        float _hostHeardAt;
        bool _hostHeard;
        float _accumulator;
        float _startedAt;
        float _nextDropSay;
        float _leaveAt = -1f;

        void Awake()
        {
            if (match == null) match = FindFirstObjectByType<MatchState>();
            if (!MatchHandover.Waiting || !MatchHandover.Current.IsSquad || match == null)
            {
                enabled = false;
                return;
            }

            _found = MatchHandover.Current;
            if (!Seat()) { enabled = false; return; }

            if (view == null) view = FindFirstObjectByType<SideViewCamera>();
            if (hud == null) hud = FindFirstObjectByType<HudView>();
            if (result == null) result = FindFirstObjectByType<MatchResultView>();
            if (recorder == null) recorder = FindFirstObjectByType<MatchRecorder>();

            SquadGate.TryTake(out _hub, out _absent);
            if (_hub != null) _hub.Received += Heard;
            Application.runInBackground = true;

            seat = Mathf.Clamp(_found.LocalPlayer, 0, SquadHub.Seats - 1);
            for (int s = 0; s < SquadHub.Seats; s++)
            {
                bool person = _found.SeatBots != null && s < _found.SeatBots.Length && !_found.SeatBots[s];
                _human[s] = s == seat || (person && _hub != null && (_absent & (1 << s)) == 0);
                _inputs[s] = new TickInput[Ring];
                _at[s] = new int[Ring];
                for (int i = 0; i < Ring; i++) _at[s][i] = -1;
            }

            Begin();
        }

        /// <summary>Wakes Player 3 and 4 and seats all four in MatchState in seat order.</summary>
        bool Seat()
        {
            if (match.fighters.Count < 2 || extraSeats == null || extraSeats.Length < 2 ||
                extraSeats[0] == null || extraSeats[1] == null)
            {
                Debug.LogError($"{name}: two on two needs Player 3 and Player 4 in this arena. " +
                               "Run Tools/Gulag Runners/Setup/Add 2v2 seats to every arena.", this);
                return false;
            }

            while (match.fighters.Count > 2) match.fighters.RemoveAt(match.fighters.Count - 1);
            for (int i = 0; i < 2; i++)
            {
                PlayerController extra = extraSeats[i];
                extra.playerIndex = 2 + i;
                if (!extra.gameObject.activeSelf) extra.gameObject.SetActive(true);
                match.fighters.Add(extra);
            }
            return true;
        }

        void Begin()
        {
            _controls = match.fighters[0];
            for (int s = 0; s < SquadHub.Seats; s++)
            {
                PlayerController f = match.fighters[s];
                f.ExternallyClocked = true;
                _brains[s] = f.GetComponentInChildren<FighterBrain>(true);
                if (_brains[s] == null) continue;
                _brains[s].takeOver = false;
                // Nobody is wired as its one opponent here: it fights the nearest enemy, and
                // with four fighters on several floors it has to go and find them.
                _brains[s].target = null;
                if (_brains[s].tuningFromSkill) _brains[s].skill = BotSkill.Hunter;
                _brains[s].Reseed();
            }

            BeMe();
            match.StartFresh(_found.Seed);
            foreach (SideViewCamera cam in FindObjectsByType<SideViewCamera>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                cam.SnapToTarget();

            // Nothing is pressed in the first few ticks: the delay has to start full.
            for (int s = 0; s < SquadHub.Seats; s++)
            {
                _have[s] = inputDelay - 1;
                for (int t = 0; t < inputDelay; t++) Put(s, t, default);
                _heardAt[s] = Time.unscaledTime;
            }
            _sentTo = inputDelay - 1;
            _startedAt = Time.unscaledTime;
            tick = 0;
            _accumulator = 0f;
            running = true;
            state = _hub == null ? "squad with the computer" : $"seat {seat + 1}, squad of {People()}";
        }

        void BeMe()
        {
            PlayerController mine = match.fighters[seat];
            SideViewCamera chosen = null;
            foreach (SideViewCamera cam in FindObjectsByType<SideViewCamera>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (cam.player == mine) { chosen = cam; break; }
                if (chosen == null && cam.player == match.fighters[seat & 1]) chosen = cam;
            }
            if (chosen == null) chosen = view;
            if (chosen != null) { view = chosen; view.SetTarget(mine); }

            match.SetLocalFighter(seat);

            if (hud != null)
            {
                int foe = (seat & 1) ^ 1;
                int[] order = { seat, seat ^ 2, foe, foe + 2 };
                string[] names = new string[order.Length];
                for (int i = 0; i < order.Length; i++) names[i] = NameAt(order[i]);
                hud.Squad(mine, match.fighters[seat ^ 2], match.fighters[foe], match.fighters[foe + 2], names);
            }

            if (result != null)
            {
                result.localPlayer = seat;
                if (_hub != null)
                {
                    // Four phones cannot agree on a rematch tick here; a new match is a new search.
                    result.someoneElseRestarts = true;
                    result.RematchAsked.AddListener(result.ToMenu);
                }
            }

            if (recorder != null)
            {
                recorder.localPlayer = seat;
                recorder.practiceCountsOnTheLadder = false;
                recorder.Rearm();
            }
        }

        // ------------------------------------------------------------------ the clock

        void Update()
        {
            if (_leaveAt > 0f)
            {
                if (Time.unscaledTime >= _leaveAt) Leave();
                return;
            }
            if (!running) return;

            if (_hub != null) _hub.Pump();

            _accumulator += Mathf.Min(Time.deltaTime, 0.1f);
            int ran = 0;
            while (_accumulator >= PlayerController.SecondsPerTick && ran < catchUpLimit)
            {
                while (_sentTo < tick + inputDelay)
                {
                    _sentTo++;
                    Put(seat, _sentTo, _controls != null ? _controls.TakeLocalInput() : default);
                    _have[seat] = _sentTo;
                }

                int missing = Missing();
                if (missing >= 0)
                {
                    if (_hub != null) _hub.Pump();
                    missing = Missing();
                }
                if (missing >= 0)
                {
                    Stalled(missing);
                    _accumulator = Mathf.Min(_accumulator, PlayerController.SecondsPerTick);
                    break;
                }

                Step();
                _accumulator -= PlayerController.SecondsPerTick;
                ran++;
            }
            if (ran == catchUpLimit) _accumulator = Mathf.Min(_accumulator, PlayerController.SecondsPerTick);

            Speak();

            for (int i = 0; i < match.fighters.Count; i++)
                if (match.fighters[i] != null)
                    match.fighters[i].RenderAt(_accumulator / PlayerController.SecondsPerTick);
        }

        /// <summary>A person's seat whose input for this tick has not arrived, or -1.</summary>
        int Missing()
        {
            for (int s = 0; s < SquadHub.Seats; s++)
            {
                if (!_human[s] || s == seat || _droppedFrom[s] <= tick) continue;
                if (!Has(s, tick)) return s;
            }
            return -1;
        }

        void Step()
        {
            // Every input first, from the states before anybody moves; then the moves, in
            // seat order. Seat zero steps first, so it owns the shared match clock everywhere.
            for (int s = 0; s < SquadHub.Seats; s++)
            {
                if (!_human[s] || _droppedFrom[s] <= tick)
                    _step[s] = _brains[s] != null ? _brains[s].Decide() : TickInput.None;
                else
                    _step[s] = _inputs[s][tick % Ring];
            }
            for (int s = 0; s < SquadHub.Seats; s++)
                match.fighters[s].StepOnce(_step[s]);
            tick++;
        }

        void Stalled(int waitingFor)
        {
            float now = Time.unscaledTime;
            if (_hub == null) return;

            if (_hub.IsHost)
            {
                float patience = _everHeard[waitingFor] ? dropAfter : firstContact;
                float since = _everHeard[waitingFor] ? _heardAt[waitingFor] : _startedAt;
                state = $"tick {tick}: waiting for seat {waitingFor + 1}";
                if (now - since < patience) return;

                // Everything this seat sent is already with the others or on its way: the
                // computer takes over from the first tick nobody has.
                _droppedFrom[waitingFor] = Mathf.Max(tick, _have[waitingFor] + 1);
                _nextDropSay = 0f;
                Debug.Log($"{name}: seat {waitingFor + 1} went quiet for {now - since:0.0}s; " +
                          $"the computer plays it from tick {_droppedFrom[waitingFor]}.", this);
            }
            else
            {
                float since = _hostHeard ? _hostHeardAt : _startedAt;
                float patience = _hostHeard ? hostGiveUp : firstContact;
                state = $"tick {tick}: waiting for seat {waitingFor + 1}";
                if (now - since >= patience) GiveUp("the host stopped answering");
            }
        }

        // ------------------------------------------------------------------ the wire

        void Speak()
        {
            if (_hub == null) return;

            if (_hub.IsHost)
            {
                // Every seat's last inputs to everybody, so a lost packet costs nothing and a
                // seat that goes quiet still has all it sent delivered before the computer
                // takes over.
                for (int s = 0; s < SquadHub.Seats; s++)
                {
                    if (!_human[s] || _have[s] < 0) continue;
                    int last = _droppedFrom[s] != int.MaxValue ? Mathf.Min(_have[s], _droppedFrom[s] - 1) : _have[s];
                    int length = Pack(s, last);
                    if (length > 0) _hub.SendAllBut(s, _packet, length);
                }

                if (Time.unscaledTime >= _nextDropSay)
                {
                    _nextDropSay = Time.unscaledTime + 0.25f;
                    for (int s = 0; s < SquadHub.Seats; s++)
                    {
                        if (_droppedFrom[s] == int.MaxValue) continue;
                        _packet[0] = PacketDrop;
                        _packet[1] = (byte)s;
                        WriteInt(_packet, 2, _droppedFrom[s]);
                        _hub.Send(_packet, 6);
                    }
                }
            }
            else
            {
                int length = Pack(seat, _have[seat]);
                if (length > 0) _hub.Send(_packet, length);
            }
            _hub.Flush();
        }

        int Pack(int s, int last)
        {
            int n = Mathf.Min(Carried, last + 1);
            if (n <= 0) return 0;
            _packet[0] = PacketInput;
            _packet[1] = (byte)s;
            WriteInt(_packet, 2, last);
            _packet[6] = (byte)n;
            int at = 7;
            for (int t = last - n + 1; t <= last; t++)
            {
                TickInput input = Has(s, t) ? _inputs[s][t % Ring] : default;
                WriteInt(_packet, at, (int)input.Flags);
                WriteShort(_packet, at + 4, input.AimX);
                WriteShort(_packet, at + 6, input.AimY);
                at += 8;
            }
            return at;
        }

        void Heard(int from, byte[] data, int length)
        {
            if (data == null || length < 2) return;
            int about = data[1];
            if (about >= SquadHub.Seats) return;

            if (_hub.IsHost && from >= 0) { _heardAt[from] = Time.unscaledTime; _everHeard[from] = true; }
            if (!_hub.IsHost) { _hostHeardAt = Time.unscaledTime; _hostHeard = true; }

            switch (data[0])
            {
                case PacketInput:
                    if (length < 7 || about == seat || !_human[about]) return;
                    int last = ReadInt(data, 2);
                    int n = data[6];
                    if (length < 7 + n * 8) return;
                    for (int i = 0; i < n; i++)
                    {
                        int t = last - n + 1 + i;
                        if (t < 0 || t < tick || t >= _droppedFrom[about]) continue;
                        int at = 7 + i * 8;
                        Put(about, t, new TickInput((InputFlags)ReadInt(data, at),
                                                    ReadShort(data, at + 4), ReadShort(data, at + 6)));
                    }
                    while (Has(about, _have[about] + 1)) _have[about]++;
                    break;

                case PacketDrop:
                    if (_hub.IsHost || length < 6) return;
                    int fromTick = ReadInt(data, 2);
                    if (about == seat) { GiveUp("the host gave your seat to the computer"); return; }
                    if (_droppedFrom[about] == int.MaxValue) _droppedFrom[about] = fromTick;
                    break;

                case SquadGate.PacketLoaded:
                    // Somebody's arena finished after the host left the menu: say go again.
                    if (_hub.IsHost) SquadGate.SayGo(_hub, seat, _absent, _go);
                    break;
            }
        }

        void Put(int s, int t, TickInput input)
        {
            if (t < 0) return;
            _inputs[s][t % Ring] = input;
            _at[s][t % Ring] = t;
        }

        bool Has(int s, int t) => t >= 0 && _at[s][t % Ring] == t;

        int People()
        {
            int n = 0;
            for (int s = 0; s < SquadHub.Seats; s++) if (_human[s]) n++;
            return n;
        }

        /// <summary>The name over a seat's bar: the save's for this player, the session's for the
        /// others, and BOT 1, BOT 2... in seat order for the computer's.</summary>
        string NameAt(int s)
        {
            string n = "";
            if (s == seat)
            {
                PlayerProgress me = PlayerProgress.Instance;
                n = me != null ? me.playerName : "";
                if (string.IsNullOrEmpty(n)) n = Loc.T("YOU");
            }
            else if (_found.SeatNames != null && s < _found.SeatNames.Length && !Bot(s))
                n = _found.SeatNames[s];

            if (string.IsNullOrEmpty(n))
            {
                int number = 0;
                for (int i = 0; i <= s; i++) if (i != seat && Bot(i)) number++;
                n = Loc.F("BOT {0}", Mathf.Max(1, number));
            }
            return Loc.Caps(n);
        }

        bool Bot(int s) => _found.SeatBots == null || s >= _found.SeatBots.Length || _found.SeatBots[s];

        // ------------------------------------------------------------------ leaving

        void GiveUp(string why)
        {
            if (_leaveAt > 0f) return;
            running = false;
            state = why;
            Debug.LogWarning($"{name}: {why}. Back to the menu, nothing scored.", this);
            if (recorder != null) recorder.enabled = false;
            _leaveAt = Time.unscaledTime + 2f;
        }

        void Leave()
        {
            _leaveAt = -1f;
            Time.timeScale = 1f;
            if (!string.IsNullOrEmpty(menuScene)) SceneManager.LoadScene(menuScene);
        }

        void OnDestroy()
        {
            if (_hub == null) return;
            _hub.Received -= Heard;
            _hub.Close();
            _hub = null;
        }

        static void WriteInt(byte[] b, int at, int v)
        {
            b[at] = (byte)v;
            b[at + 1] = (byte)(v >> 8);
            b[at + 2] = (byte)(v >> 16);
            b[at + 3] = (byte)(v >> 24);
        }

        static void WriteShort(byte[] b, int at, short v)
        {
            b[at] = (byte)v;
            b[at + 1] = (byte)(v >> 8);
        }

        static int ReadInt(byte[] b, int at) =>
            b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24);

        static short ReadShort(byte[] b, int at) => (short)(b[at] | (b[at + 1] << 8));
    }
}
