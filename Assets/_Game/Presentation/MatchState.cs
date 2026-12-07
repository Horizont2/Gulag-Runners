using UnityEngine;
using GulagRunners.Meta;
using GulagRunners.Sim;

namespace GulagRunners.Game
{
    /// <summary>
    /// Shared deterministic match state: chests, floor loot, combat resolution, phases,
    /// series score and local fighter authority.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    [DisallowMultipleComponent]
    public sealed class MatchState : MonoBehaviour
    {
        public static MatchState Instance { get; private set; }

        [Header("Wiring")]
        public SimWorldBaker worldBaker;
        public ItemLibrary itemLibrary;

        [Header("Chest tuning (docs/03)")]
        public ChestTuning chests = new ChestTuning();

        [Header("Loot on the floor (docs/02, docs/03)")]
        public DropTuning drops = new DropTuning();
        [Range(1, 32)] public int groundItemCapacity = 6;
        public uint seed;
        public bool freshEachRun = true;

        [Header("The fight (docs/02)")]
        public CombatTuning combat = new CombatTuning();

        [Header("The shape of a match (docs/01)")]
        public float cageSeconds = 3f;
        public float scavengeSeconds = 22f;
        public float sirenSeconds = 1.5f;
        public float huntSeconds = 35f;
        public float closingSeconds = 80f;
        public float shutterSeconds = 60f;
        public float suddenDeathSeconds = 10f;

        [Header("The poison (docs/33)")]
        public PoisonTuning poison = new PoisonTuning();

        [Header("Series")]
        [Range(1, 5)] public int roundsToWin = 2;
        public float restartSeconds = 5f;

        public System.Collections.Generic.List<PlayerController> fighters =
            new System.Collections.Generic.List<PlayerController>();

        [Header("Debug")]
        public bool logOpenings = true;
        public bool logMatch = true;

        public ChestSimState[] ChestStates { get; private set; } = System.Array.Empty<ChestSimState>();
        public GroundItem[] GroundItems { get; private set; } = System.Array.Empty<GroundItem>();
        public ChestConfig Config { get; private set; }
        public DropConfig Drops { get; private set; }
        public CombatConfig Combat { get; private set; }
        public ArmConfig Arm { get; private set; } = ArmConfig.Default();
        public MatchConfig MatchRules { get; private set; }
        public PoisonConfig Poison { get; private set; } = PoisonConfig.Default();
        public MatchSimState Match => _match;

        public int LocalFighter { get; private set; }
        public bool LocalWasWired => _wiredLocal;
        public bool ShowTheOpening => Time.unscaledTime >= _liveFrom;

        bool _wiredLocal;
        float _liveFrom;
        MatchSimState _match = MatchSimState.Fresh();
        readonly int[] _wins = new int[2];
        PlayerSimState[] _scratch = System.Array.Empty<PlayerSimState>();
        PlayerSimState[] _stepStates = new PlayerSimState[2];
        PlayerController _tickOwner;
        bool _warnedNoFighters;
        uint _rollingSeed = 0x5EED1234u;

        readonly int[] _pryingAt = { -1, -1, -1, -1 };
        readonly int[] _pryingFor = new int[4];
        readonly bool[] _warnedStall = new bool[4];

        public event System.Action<MatchPhase> PhaseBegan;
        public event System.Action<int> Ended;
        public event System.Action<int> RoundBegan;
        public event System.Action<int> SeriesEnded;
        public event System.Action<int, int> ChestOpened;

        public void SetLocalFighter(int index)
        {
            int many = fighters.Count > 0 ? fighters.Count : 1;
            LocalFighter = Mathf.Clamp(index, 0, many - 1);
            _wiredLocal = true;
        }

        public void SnapToNow(float holdSeconds = 0.35f)
        {
            _liveFrom = Mathf.Max(_liveFrom, Time.unscaledTime + holdSeconds);

            foreach (SideViewCamera cam in FindObjectsByType<SideViewCamera>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (cam != null) cam.SnapToTarget();
            }
        }

        /// <summary>
        /// The fighter whose input this device's own controls feed: the first one no brain is
        /// driving. Not always LocalFighter -- a networked guest is fighter two, played through
        /// fighter one's controls, which NetMatch reads and sends.
        /// </summary>
        public int ControlsFighter => HumanFighter();

        int HumanFighter()
        {
            for (int i = 0; i < fighters.Count; i++)
            {
                PlayerController f = fighters[i];
                if (f == null) continue;
                FighterBrain brain = f.GetComponentInChildren<FighterBrain>(true);
                if (brain == null || !brain.TakingOver) return i;
            }
            return 0;
        }

        /// <summary>Rounds won by a side: 0 is fighter one's, 1 fighter two's.</summary>
        public int Wins(int side) =>
            side >= 0 && side < _wins.Length ? _wins[side] : 0;

        /// <summary>The side this device's fighter is on.</summary>
        public int LocalSide => MatchMotor.TeamOf(LocalFighter);

        /// <summary>More than one fighter a side.</summary>
        public bool Squads => fighters.Count > 2;

        public int RoundsInSeries => Mathf.Max(1, roundsToWin) * 2 - 1;

        public bool SeriesOver =>
            _wins[0] >= Mathf.Max(1, roundsToWin) || _wins[1] >= Mathf.Max(1, roundsToWin);

        public int SeriesWinner =>
            _wins[0] >= Mathf.Max(1, roundsToWin) ? 0 :
            _wins[1] >= Mathf.Max(1, roundsToWin) ? 1 : -1;

        /// <summary>A side gives the series up: the side the fighter given is on.</summary>
        public void Concede(int loser)
        {
            if (loser < 0) return;
            loser = MatchMotor.TeamOf(loser);
            if (SeriesOver) return;

            int winner = 1 - loser;
            _wins[winner] = Mathf.Max(1, roundsToWin);
            _wins[loser] = Mathf.Min(_wins[loser], Mathf.Max(1, roundsToWin) - 1);

            if (logMatch)
                Debug.Log($"{name}: player {loser + 1} conceded, so the match goes to "
                          + $"player {winner + 1} ({_wins[0]}–{_wins[1]})", this);

            SeriesEnded?.Invoke(winner);
        }

        public void ResetSeries()
        {
            _wins[0] = _wins[1] = 0;
        }

        void Awake()
        {
            Instance = this;

            if (itemLibrary != null)
            {
                int applied = itemLibrary.Apply();
                if (logMatch) Debug.Log($"{name}: item library applied, {applied} item(s).", this);
            }

            Config = chests.ToConfig();

            if (seed == 0 && freshEachRun)
                _rollingSeed = (uint)System.DateTime.UtcNow.Ticks ^ 0x9E3779B9u;

            ResetSeries();
            ResetRound();
        }

        void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            if (ChestStates.Length == 0) ResetRound();
        }

        uint NextSeed()
        {
            if (seed != 0) return seed;
            _rollingSeed = _rollingSeed * 1664525u + 1013904223u;
            return _rollingSeed;
        }

        [ContextMenu("Next round")]
        public void NextRound()
        {
            Deal(_match.Round + 1);
            ResetFighters();

            if (logMatch) Debug.Log($"{name}: round {_match.Round} — dealt, back in the cages", this);

            RoundBegan?.Invoke(_match.Round);
            PhaseBegan?.Invoke(_match.Phase);
        }

        [ContextMenu("Reset round")]
        public void ResetRound() => Deal(_match.Round);

        /// <summary>
        /// Starts a deterministic fresh series dealt from the agreed network seed.
        /// </summary>
        public void StartFresh(uint dealtFrom)
        {
            if (seed == 0) _rollingSeed = dealtFrom;

            _liveFrom = 0f;
            ResetSeries();
            Deal(0);
            ResetFighters();

            if (logMatch) Debug.Log($"{name}: new match, dealt from {dealtFrom}", this);

            RoundBegan?.Invoke(_match.Round);
            PhaseBegan?.Invoke(_match.Phase);
        }

        void Deal(int round)
        {
            ApplyTuning();

            if (!_wiredLocal) LocalFighter = HumanFighter();

            for (int i = 0; i < _pryingAt.Length; i++)
            {
                _pryingAt[i] = -1;
                _pryingFor[i] = 0;
                _warnedStall[i] = false;
            }

            if (worldBaker == null) worldBaker = SimWorldBaker.Instance;
            SimWorld world = worldBaker != null ? worldBaker.World : null;
            if (worldBaker != null && (world == null || world.Solids.Length == 0))
                world = worldBaker.Bake();

            // Always reset dynamic world hazards so fighters never respawn into shut gates
            // or closed walls left over from a previous local/practice round.
            if (world != null)
            {
                world.GatesShut = 0;
                world.WallProgress = Fix.Zero;
                world.PoisonRise = Fix.Zero;
            }

            int count = world != null ? world.Chests.Length : 0;
            ChestStates = ChestSimState.FreshSet(count);
            _match = MatchSimState.Fresh(round);

            if (world != null)
            {
                LootTable.Deal(world.Chests, ChestStates, NextSeed());
                PuzzleBank.Deal(world.Chests, ChestStates, NextSeed());
            }

            GroundItems = GroundItem.Pool(groundItemCapacity);
            _tickOwner = null;
        }

        public void AdvanceShared(PlayerController caller, SimWorld world)
        {
            if (!Owns(caller)) return;

            LootMotor.StepGround(GroundItems, world, Drops);
            ResolveHits();
            BitePoison(world);
            WatchChests(world);
        }

        void WatchChests(SimWorld world)
        {
            if (world == null || ChestStates == null || ChestStates.Length == 0) return;

            int watched = fighters.Count < _pryingAt.Length ? fighters.Count : _pryingAt.Length;
            for (int i = 0; i < watched; i++)
            {
                PlayerController f = fighters[i];
                if (f == null) continue;

                int chest = f.State.OpeningChest;
                if (chest < 0 || chest >= world.Chests.Length)
                {
                    _pryingAt[i] = -1;
                    _pryingFor[i] = 0;
                    continue;
                }

                if (_pryingAt[i] != chest) { _pryingAt[i] = chest; _pryingFor[i] = 0; }
                _pryingFor[i]++;

                int should = LootMotor.FramesToOpen(world.Chests[chest].Kind,
                                                    f.State.Inventory.Weapon, Config);
                if (_pryingFor[i] <= should * 3 + 60 || _warnedStall[i]) continue;

                _warnedStall[i] = true;
                int gain = ItemTable.WeaponOrFists(f.State.Inventory.Weapon).PrySpeed.ToMilli();
                Debug.LogError(
                    $"{name}: player {i + 1} has been prying at chest {chest} " +
                    $"({world.Chests[chest].Kind}) for {_pryingFor[i] / 60f:0.0} s and it has " +
                    $"not opened. It should take {should / 60f:0.0} s.\n" +
                    $"  progress {ChestStates[chest].Progress} of " +
                    $"{Config.For(world.Chests[chest].Kind).BareFrames * 1000} needed, " +
                    $"+{gain} a tick from {f.State.Inventory.Weapon}, claimed by player " +
                    $"{ChestStates[chest].Opener + 1}.", this);
            }
        }

        void BitePoison(SimWorld world)
        {
            if (world == null || !world.HasPoison || fighters.Count < 2) return;

            PoisonConfig venom = Poison;
            MatchConfig rules = MatchRules;
            if (!PoisonMotor.Bites(_match.Frame, in rules, in venom)) return;
            if (_match.Finished) return;

            if (_scratch.Length != fighters.Count) _scratch = new PlayerSimState[fighters.Count];
            for (int i = 0; i < fighters.Count; i++)
            {
                if (fighters[i] == null) return;
                _scratch[i] = fighters[i].State;
            }

            PoisonMotor.Bite(_scratch, world, in venom, fighters[0].Config);

            for (int i = 0; i < fighters.Count; i++) fighters[i].OverwriteState(in _scratch[i]);
        }

        public void BeginTick(PlayerController caller, SimWorld world)
        {
            if (!Owns(caller)) return;
            StepMatch(world);
        }

        bool Owns(PlayerController caller)
        {
            if (caller == null) return false;
            if (_tickOwner == null || !_tickOwner.isActiveAndEnabled) _tickOwner = caller;
            return _tickOwner == caller;
        }

        static int Ticks(float seconds) =>
            Mathf.Max(0, Mathf.RoundToInt(seconds * PlayerMotor.TicksPerSecond));

        MatchConfig BuildRules() => new MatchConfig
        {
            CageFrames        = Ticks(cageSeconds),
            ScavengeFrames    = Ticks(scavengeSeconds),
            SirenFrames       = Ticks(sirenSeconds),
            HuntFrames        = Mathf.Max(0, Ticks(huntSeconds) - Ticks(sirenSeconds)),
            ClosingFrames     = Ticks(closingSeconds),
            SuddenDeathFrames = Ticks(suddenDeathSeconds),
            RestartFrames     = Ticks(restartSeconds),
            ShutterFrames     = Ticks(shutterSeconds),
        };

        void StepMatch(SimWorld world)
        {
            if (fighters.Count < 2 || fighters[0] == null || fighters[1] == null)
            {
                if (!_warnedNoFighters)
                {
                    _warnedNoFighters = true;
                    int live = 0;
                    for (int i = 0; i < fighters.Count; i++) if (fighters[i] != null) live++;
                    Debug.LogError(
                        $"{name}: Fighters needs both players and has {live} of {fighters.Count}. " +
                        "The match clock cannot step without them.", this);
                }
                return;
            }

            _warnedNoFighters = false;

            GateDef[] gates = world != null ? world.Gates : null;
            if (_stepStates.Length != fighters.Count) _stepStates = new PlayerSimState[fighters.Count];
            for (int i = 0; i < fighters.Count; i++)
                _stepStates[i] = fighters[i] != null ? fighters[i].State : default;
            MatchConfig rules = MatchRules;
            MatchMotor.Step(ref _match, in rules, _stepStates, gates);

            if (world != null)
            {
                world.GatesShut = _match.GatesShut;
                world.WallProgress = _match.ClosingProgress(rules);

                PoisonConfig venom = Poison;
                world.PoisonRise = PoisonMotor.RiseAt(_match.Frame, in rules, in venom);
            }

            if (_match.GatesJustShut != 0)
            {
                GateMotor.Shove(_stepStates, gates, _match.GatesJustShut, fighters[0].Config);
                for (int i = 0; i < fighters.Count; i++)
                    if (fighters[i] != null) fighters[i].OverwriteState(in _stepStates[i]);

                if (logMatch)
                    Debug.Log($"{name}: gate(s) shut — mask {_match.GatesShut:x}", this);
            }

            if (_match.PhaseChanged)
            {
                if (logMatch) Debug.Log($"{name}: round {_match.Round} — " +
                                        $"{_match.Phase} at {Clock(_match.Frame)}", this);
                PhaseBegan?.Invoke(_match.Phase);
            }

            if (_match.JustEnded)
            {
                if (_match.Winner == 0 || _match.Winner == 1) _wins[_match.Winner]++;

                if (logMatch) Debug.Log($"{name}: round {_match.Round} — {Result()} " +
                                        $"at {Clock(_match.Frame)} " +
                                        $"({_wins[0]}–{_wins[1]}, first to {roundsToWin})",
                                        this);
                Ended?.Invoke(_match.Winner);
                if (SeriesOver) SeriesEnded?.Invoke(SeriesWinner);
            }

            if (_match.WantsRestart && !SeriesOver) NextRound();
        }

        void ResolveHits()
        {
            if (fighters.Count < 2) return;
            if (_scratch.Length != fighters.Count) _scratch = new PlayerSimState[fighters.Count];

            for (int i = 0; i < fighters.Count; i++)
            {
                if (fighters[i] == null) return;
                _scratch[i] = fighters[i].State;
            }

            ArmMotor.Resolve(_scratch, fighters[0].Config, Arm, Combat,
                             _match.Phase == MatchPhase.SuddenDeath);

            for (int i = 0; i < fighters.Count; i++) fighters[i].OverwriteState(in _scratch[i]);
        }

        /// <summary>
        /// The living fighter on the other side nearest to this one -- in a one-on-one,
        /// simply the other fighter. Read inside the tick, so it is decided from sim state
        /// alone and ties go to the lower index: every device picks the same foe.
        /// </summary>
        public PlayerController Opponent(PlayerController mine)
        {
            int me = fighters.IndexOf(mine);
            PlayerController best = null;
            long bestDistance = long.MaxValue;
            for (int i = 0; i < fighters.Count; i++)
            {
                PlayerController p = fighters[i];
                if (p == null || p == mine || p.State.Dead) continue;
                if (me >= 0 && MatchMotor.SameSide(me, i)) continue;
                if (mine == null) return p;
                long dx = (long)p.State.Position.X.Raw - mine.State.Position.X.Raw;
                long dy = (long)p.State.Position.Y.Raw - mine.State.Position.Y.Raw;
                long d = (dx < 0 ? -dx : dx) + (dy < 0 ? -dy : dy);
                if (d < bestDistance) { bestDistance = d; best = p; }
            }
            return best;
        }

        /// <summary>The fighters on one side, living or not.</summary>
        public void Side(int side, System.Collections.Generic.List<PlayerController> into)
        {
            into.Clear();
            for (int i = side; i < fighters.Count; i += 2)
                if (fighters[i] != null) into.Add(fighters[i]);
        }

        [ContextMenu("Reset fighters")]
        public void ResetFighters()
        {
            foreach (PlayerController p in fighters)
                if (p != null) p.Respawn();
        }

        public void ApplyTuning()
        {
            Config = chests.ToConfig();
            Drops = drops.ToConfig();
            Combat = combat.ToConfig();
            Arm = combat.ToArmConfig();
            Poison = poison.ToConfig();
            MatchRules = BuildRules();
        }

        string Result()
        {
            if (_match.Winner == 2) return "a draw";

            int winner = _match.Winner;
            if (winner < 0 || winner >= fighters.Count || fighters[winner] == null)
                return $"player {winner + 1} wins";

            PlayerController p = fighters[winner];
            return $"player {winner + 1} wins with {p.State.Health}/{p.MaxHealth} left";
        }

        static string Clock(int frame)
        {
            int seconds = frame / PlayerMotor.TicksPerSecond;
            return $"{seconds / 60}:{seconds % 60:00}";
        }

        public void ReportOpened(int playerIndex, int chestIndex)
        {
            ChestOpened?.Invoke(playerIndex, chestIndex);

            if (!logOpenings) return;

            SimWorld world = worldBaker != null ? worldBaker.World : null;
            if (world == null || chestIndex < 0 || chestIndex >= world.Chests.Length) return;

            ChestDef def = world.Chests[chestIndex];
            Debug.Log($"{name}: player {playerIndex + 1} opened {def.Kind} #{chestIndex} " +
                      $"-> {def.Contents}", this);
        }
    }
}