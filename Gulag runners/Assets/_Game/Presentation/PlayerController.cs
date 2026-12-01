using System;
using UnityEngine;
using GulagRunners.Sim;

namespace GulagRunners.Game
{
    public enum ModelForward
    {
        PlusZ = 0,
        MinusZ = 1,
        PlusX = 2,
        MinusX = 3
    }

    /// <summary>
    /// Samples player input, drives or accepts fixed 60 Hz deterministic simulation ticks,
    /// and renders the interpolated visual representation.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerController : MonoBehaviour
    {
        [Header("Wiring (assign these in the inspector)")]
        public MonoBehaviour inputSourceBehaviour;
        public SimWorldBaker worldBaker;
        public MatchState matchState;
        public int playerIndex;
        public Transform visualRoot;
        public DeathFall deathFall;
        public float modelSoleOffset;

        [Header("Tuning")]
        public MovementTuning tuning = new MovementTuning();

        [Header("Placement")]
        public float planeZ;
        public bool depthFromScene = true;
        public float depthSmoothTime = 0f;
        public float visualYOffset = 0.9f;
        [Range(0f, 0.3f)] public float stepSmoothTime = 0.07f;
        public float stepSmoothMax = 0.4f;
        public bool squashOnCrouch = true;

        [Header("Facing")]
        public ModelForward modelForward = ModelForward.PlusZ;
        [Range(0f, 0.4f)] public float turnSmoothTime = 0.07f;
        public int spawnFacing = 1;
        public Transform spawnPoint;
        public bool faceLadderWhenClimbing = true;
        public bool matchLadderTilt = true;
        [Range(0f, 1f)] public float ladderTiltAmount = 1f;
        [Range(0f, 60f)] public float ladderViewAngle = 25f;
        public bool faceChestWhenLooting = true;
        [Range(0f, 60f)] public float chestViewAngle = 30f;

        [Header("Safety")]
        public bool snapToGroundOnSpawn = true;
        public float snapSearchDistance = 6f;
        public float killY = -25f;

        [Header("Debug")]
        public bool drawBody = true;

        public event Action<NoiseLevel, Vector2> Noise;
        public event Action<float> Landed;
        public event Action<ItemId> PickedUp;
        public event Action<ItemId> Dropped;
        public event Action<int> Hurt;
        public event Action Parried;
        public event Action Died;
        public event Action Teleported;

        public float GroundedY { get; private set; }
        public PlayerSimState State => _state;

        public int MaxHealth => matchState != null && matchState.Combat.MaxHealth > 0
            ? matchState.Combat.MaxHealth
            : 100;

        public MoveConfig Config => _config;
        public ArmConfig ArmSettings => matchState != null ? matchState.Arm : ArmConfig.Default();
        public SimWorld World => _world;
        public float Alpha => _alpha;

        public Vector2 FeetPosition => new Vector2(_state.Position.X.Raw / (float)Fix.RawOne,
                                                   _state.Position.Y.Raw / (float)Fix.RawOne);

        IPlayerInputSource _input;
        SimWorld _world;
        MoveConfig _config;
        PlayerSimState _state;
        PlayerSimState _previous;

        float _accumulator;
        float _alpha = 1f;
        float _tilt;
        float _tiltRoll, _tiltLean;
        TickInput _held;
        TickInput _pending;
        Vector3 _baseVisualScale = Vector3.one;
        Vector3 _baseVisualPos;
        Vector2 _spawnPoint;
        bool _warnedEmptyWorld;
        float _yaw;
        float _yawVelocity;
        bool _externallyClocked;

        const float TickSeconds = 1f / PlayerMotor.TicksPerSecond;
        const int MaxTicksPerFrame = 8;
        const int StallTicks = 2 * PlayerMotor.TicksPerSecond;

        int _lockedTicks;
        int _lockedAt = -1;

        float _depth;
        float _depthVelocity;
        float _drawnY;
        float _drawnYVelocity;
        bool _drawnYValid;

        void Awake()
        {
            _config = tuning.ToConfig();

            _input = inputSourceBehaviour as IPlayerInputSource;
            if (_input == null)
            {
                _input = GetComponentInChildren<IPlayerInputSource>(true);
                if (_input != null)
                    Debug.LogWarning($"{name}: Input Source Behaviour is empty, using component on this object.", this);
                else
                    Debug.LogError($"{name}: no input source assigned.", this);
            }

            if (worldBaker == null) worldBaker = SimWorldBaker.Instance;
            _world = worldBaker != null ? (worldBaker.World ?? worldBaker.Bake()) : new SimWorld();

            if (matchState == null) matchState = MatchState.Instance;

            if (visualRoot == null) visualRoot = transform;
            _baseVisualScale = visualRoot.localScale;

            PlaceVisualRoot();

            if (visualRoot != null) _baseVisualPos = visualRoot.localPosition;
            if (deathFall == null) deathFall = GetComponent<DeathFall>();

            Vector3 p = SpawnFeet();
            if (depthFromScene) planeZ = p.z;

            ApplyTuning();
            _depth = planeZ;
            _spawnPoint = new Vector2(p.x, p.y);
            SpawnAt(_spawnPoint, spawnFacing);
        }

        void SpawnAt(Vector2 feet, int facing, bool keepLoadout = false)
        {
            // Ensure we spawn against the latest baked world, even if Awake order rebaked in Start.
            if (worldBaker == null) worldBaker = SimWorldBaker.Instance;
            if (worldBaker != null && (worldBaker.World != null || _world == null || _world.Solids.Length == 0))
                _world = worldBaker.World ?? worldBaker.Bake();

            if (deathFall != null)
            {
                deathFall.Clear();
                Transform v = visualRoot != null ? visualRoot : transform;
                if (v != transform) v.localPosition = _baseVisualPos;
            }

            Inventory carried = _state.Inventory;
            short health = _state.Health;

            FixVec2 position = new FixVec2(ToFix(feet.x), ToFix(feet.y));
            Fix depth = ToFix(planeZ);

            if (snapToGroundOnSpawn && _world != null &&
                PlayerMotor.TryFindGroundBelow(position, depth, _world, in _config,
                                               ToFix(snapSearchDistance), out Fix groundY))
            {
                position.Y = groundY;
            }

            _state = PlayerSimState.Spawn(position, (sbyte)(facing >= 0 ? 1 : -1), in _config,
                                          ArmSettings);
            _state.Depth = depth;

            if (keepLoadout)
            {
                _state.Inventory = carried;
                if (health > 0) _state.Health = health;
            }

            if (_world != null &&
                PlayerMotor.TryLiftClear(ref _state, _world, in _config, out Aabb stuckIn))
            {
                Debug.LogWarning(
                    $"{name}: spawned inside a baked solid " +
                    $"(x {stuckIn.MinX.ToMilli() / 1000f:0.00}..{stuckIn.MaxX.ToMilli() / 1000f:0.00}, " +
                    $"y {stuckIn.MinY.ToMilli() / 1000f:0.00}..{stuckIn.MaxY.ToMilli() / 1000f:0.00}) " +
                    $"and was lifted out to y {_state.Position.Y.ToMilli() / 1000f:0.00}.\n" +
                    "  that box came from: " +
                    (worldBaker != null ? worldBaker.Blame(stuckIn) : "no baker"), this);
            }
            else if (_world != null && _world.Solids.Length > 0 &&
                     !PlayerMotor.TryFindGroundBelow(_state.Position, _state.Depth, _world,
                                                     in _config,
                                                     ToFix(snapSearchDistance), out _))
            {
                Debug.LogWarning(
                    $"{name}: nothing to stand on within {snapSearchDistance} m of spawn " +
                    $"({_state.Position.X.ToMilli() / 1000f:0.00}, {_state.Position.Y.ToMilli() / 1000f:0.00}).",
                    this);
            }

            _previous = _state;
            _accumulator = 0f;
            _lockedTicks = 0;
            _lockedAt = -1;

            // Reset all visual smoothing state so the fighter snaps cleanly onto the gameplay lane.
            _depth = planeZ;
            _depthVelocity = 0f;
            _drawnYValid = false;
            _drawnYVelocity = 0f;
            _tilt = 0f;
            _tiltRoll = 0f;
            _tiltLean = 0f;

            _yaw = TargetYaw(_state.Facing, FacingLadder(in _state));
            _yawVelocity = 0f;
            GroundedY = _state.Position.Y.Raw / (float)Fix.RawOne;

            Render(1f);
            Teleported?.Invoke();
        }

        public bool ExternallyClocked
        {
            get => _externallyClocked;
            set
            {
                if (_externallyClocked == value) return;
                _externallyClocked = value;
                _pending = default;
                _accumulator = 0f;
                _lockedTicks = 0;
                _lockedAt = -1;
            }
        }

        public static float SecondsPerTick => TickSeconds;
        public void StepOnce(TickInput intent) => Tick(intent);
        public void RenderAt(float alpha) => Render(Mathf.Clamp01(alpha));
        public TickInput ReadLocalInput() => _input != null ? _input.Read() : default;

        public TickInput TakeLocalInput()
        {
            TickInput intent = _pending;
            _pending = _held;
            return intent;
        }

        void Update()
        {
            if (_input != null)
            {
                _held = _input.Read();
                _pending = TickInput.Merge(_pending, _held);
            }

            if (ExternallyClocked) return;

            _accumulator += Mathf.Min(Time.deltaTime, 0.1f);

            int ticks = 0;
            while (_accumulator >= TickSeconds && ticks < MaxTicksPerFrame)
            {
                _accumulator -= TickSeconds;
                ticks++;
                Tick(_pending);
                _pending = _held;
            }

            if (ticks == MaxTicksPerFrame) _accumulator = 0f;

            Render(Mathf.Clamp01(_accumulator / TickSeconds));
        }

        void Tick(TickInput intent)
        {
            InputFlags input = intent.Flags;
            _previous = _state;
            if (worldBaker != null && worldBaker.World != null) _world = worldBaker.World;

            if (_world == null || _world.Solids.Length == 0)
            {
                if (!_warnedEmptyWorld && worldBaker != null) _world = worldBaker.Bake();

                if (!_warnedEmptyWorld && (_world == null || _world.Solids.Length == 0))
                {
                    _warnedEmptyWorld = true;
                    Debug.LogError($"{name}: simulated world has no solid boxes.", this);
                }
            }

            if (matchState != null) matchState.BeginTick(this, _world);

            bool wasAirborne = _state.Mode == MoveMode.Airborne;
            float fallSpeed = -_state.Velocity.Y.Raw / (float)Fix.RawOne;

            if (matchState != null && !matchState.Match.InputAllowed)
            {
                input = InputFlags.None;

                if (matchState.Match.Frame == _lockedAt) _lockedTicks++;
                else { _lockedAt = matchState.Match.Frame; _lockedTicks = 0; }

                if (_lockedTicks == StallTicks)
                    Debug.LogError(
                        $"{name}: input locked for {StallTicks / PlayerMotor.TicksPerSecond} s " +
                        $"at tick {_lockedAt} ({matchState.Match.Phase}).", this);
            }
            else
            {
                _lockedTicks = 0;
            }

            InputFlags moveInput = input;
            ArmConfig armCfg = matchState != null ? matchState.Arm : ArmConfig.Default();
            if (matchState != null)
                moveInput = CombatMotor.Step(ref _state, input, matchState.Combat,
                                             in _config, in armCfg);

            PlayerController foe = matchState != null ? matchState.Opponent(this) : null;
            bool hasFoe = foe != null;
            FixVec2 foeShoulder = hasFoe
                ? ArmMotor.Shoulder(foe.State, in _config, in armCfg)
                : FixVec2.Zero;

            ArmMotor.Step(ref _state, intent.Aim, foeShoulder, hasFoe, in _config, in armCfg);
            PlayerMotor.Step(ref _state, moveInput, _world, in _config);

            if (_state.WasHit) Hurt?.Invoke(_state.DamageTaken);
            if (_state.WasParried) Parried?.Invoke();
            if (_state.JustDied)
            {
                Fix push = _state.Velocity.X;
                int away = push > Fix.FromMilli(400) ? 1
                         : push < -Fix.FromMilli(400) ? -1
                         : -_state.Facing;
                if (deathFall != null) deathFall.Begin(away);

                Died?.Invoke();
            }

            if (matchState != null)
            {
                matchState.AdvanceShared(this, _world);

                LootMotor.Step(ref _state, playerIndex, input, _world, matchState.ChestStates,
                               matchState.GroundItems, matchState.Config, matchState.Drops,
                               in _config);

                if (_state.OpenedChest >= 0) matchState.ReportOpened(playerIndex, _state.OpenedChest);
                if (_state.PickedUp != ItemId.None) PickedUp?.Invoke(_state.PickedUp);
                if (_state.Dropped != ItemId.None) Dropped?.Invoke(_state.Dropped);
            }

            if (_state.Mode == MoveMode.Grounded)
            {
                GroundedY = _state.Position.Y.Raw / (float)Fix.RawOne;
                if (wasAirborne) Landed?.Invoke(Mathf.Max(0f, fallSpeed));
            }

            if (_state.Noise != NoiseLevel.Silent)
                Noise?.Invoke(_state.Noise, FeetPosition);

            if (_state.Position.Y.Raw < ToFix(killY).Raw)
            {
                Debug.LogWarning($"{name}: fell past killY, returning to spawn point.", this);
                SpawnAt(_spawnPoint, _state.Facing, keepLoadout: true);
            }
        }

        void Render(float alpha)
        {
            _alpha = alpha;
            float dt = Time.deltaTime;

            Vector2 a = ToVector(_previous.Position);
            Vector2 b = ToVector(_state.Position);
            Vector2 p = Vector2.Lerp(a, b, alpha);

            transform.position = new Vector3(p.x, DrawnY(p.y, dt) + visualYOffset, Depth(alpha, dt));

            Transform v = visualRoot != null ? visualRoot : transform;

            float target = TargetYaw(_state.Facing, FacingLadder(in _state));
            if (turnSmoothTime <= 0.001f)
            {
                _yaw = target;
                _yawVelocity = 0f;
            }
            else if (dt > 0f)
            {
                _yaw = Mathf.SmoothDampAngle(_yaw, target, ref _yawVelocity, turnSmoothTime,
                                             Mathf.Infinity, dt);
            }
            v.localRotation = LadderTilt(dt) * Quaternion.Euler(0f, _yaw, 0f);

            if (deathFall != null && deathFall.Falling && v != transform)
            {
                deathFall.Step(dt, out Quaternion over, out Vector3 slide);

                float scaleY = Mathf.Abs(transform.localScale.y) < 0.0001f
                    ? 1f : transform.localScale.y;
                Vector3 pivot = new Vector3(0f, -visualYOffset / scaleY, 0f);
                Vector3 arm = _baseVisualPos - pivot;

                v.localPosition = pivot + over * arm + slide;
                v.localRotation = over * v.localRotation;
            }

            if (squashOnCrouch)
            {
                float squash = _state.Crouching ? tuning.crouchHeight / tuning.bodyHeight : 1f;
                v.localScale = new Vector3(_baseVisualScale.x,
                                           _baseVisualScale.y * squash,
                                           _baseVisualScale.z);
            }
        }

        Quaternion LadderTilt(float dt)
        {
            float want = matchLadderTilt && ladderTiltAmount > 0.001f &&
                         FacingLadder(in _state) ? 1f : 0f;

            if (turnSmoothTime <= 0.001f)
                _tilt = want;
            else if (dt > 0f)
                _tilt = Mathf.MoveTowards(_tilt, want, dt / turnSmoothTime);

            MeasureTilt();

            if (_tilt <= 0.001f ||
                (Mathf.Abs(_tiltRoll) < 0.001f && Mathf.Abs(_tiltLean) < 0.001f))
                return Quaternion.identity;

            float roll = _tiltRoll * ladderTiltAmount * _tilt;
            float lean = _tiltLean * ladderTiltAmount * _tilt;

            return Quaternion.AngleAxis(lean, Vector3.right) *
                   Quaternion.AngleAxis(-roll, Vector3.forward);
        }

        void MeasureTilt()
        {
            int i = _state.LadderIndex;
            if (_world == null || i < 0 || i >= _world.Ladders.Length ||
                i >= _world.LadderLean.Length)
                return;

            Aabb box = _world.Ladders[i];
            float height = (box.MaxY - box.MinY).Raw / (float)Fix.RawOne;
            if (height <= 0.01f) return;

            Span sideways = _world.LadderLean[i];
            float runX = (sideways.Max - sideways.Min).Raw / (float)Fix.RawOne;

            float runZ = 0f;
            if (i < _world.LadderLeanZ.Length)
            {
                Span back = _world.LadderLeanZ[i];
                runZ = (back.Max - back.Min).Raw / (float)Fix.RawOne;
            }

            _tiltRoll = Mathf.Atan2(runX, height) * Mathf.Rad2Deg;
            _tiltLean = Mathf.Atan2(runZ, height) * Mathf.Rad2Deg;
        }

        float DrawnY(float simY, float dt)
        {
            bool eased = _drawnYValid
                         && stepSmoothTime > 0.001f
                         && _state.Mode == MoveMode.Grounded
                         && Mathf.Abs(simY - _drawnY) <= stepSmoothMax;

            if (!eased)
            {
                _drawnY = simY;
                _drawnYVelocity = 0f;
                _drawnYValid = true;
                return _drawnY;
            }

            if (dt > 0f)
                _drawnY = Mathf.SmoothDamp(_drawnY, simY, ref _drawnYVelocity, stepSmoothTime,
                                           Mathf.Infinity, dt);
            return _drawnY;
        }

        float Depth(float alpha, float dt)
        {
            float a = _previous.Depth.ToMilli() / 1000f;
            float b = _state.Depth.ToMilli() / 1000f;
            float want = Mathf.Lerp(a, b, alpha);

            if (depthSmoothTime <= 0.001f || _state.LadderIndex >= 0)
            {
                _depth = want;
                _depthVelocity = 0f;
                return _depth;
            }

            if (dt > 0f)
                _depth = Mathf.SmoothDamp(_depth, want, ref _depthVelocity, depthSmoothTime,
                                          Mathf.Infinity, dt);
            return _depth;
        }

        public void Teleport(Vector2 feetPosition, int facing = 1)
        {
            _spawnPoint = feetPosition;
            SpawnAt(feetPosition, facing);
        }

        public void ApplyTuning()
        {
            _config = tuning.ToConfig();
            _config.HomeDepth = ToFix(planeZ);
        }

        public void OverwriteState(in PlayerSimState state) => _state = state;
        public void Respawn() => SpawnAt(_spawnPoint, spawnFacing);

        [ContextMenu("Explain this spawn")]
        public void ExplainSpawn()
        {
            SimWorld world = _world;
            MoveConfig config = _config;
            Vector2 feet;
            float depth;

            if (Application.isPlaying && world != null)
            {
                feet = new Vector2(_state.Position.X.ToMilli() / 1000f,
                                   _state.Position.Y.ToMilli() / 1000f);
                depth = _state.Depth.ToMilli() / 1000f;
            }
            else
            {
                if (worldBaker == null) worldBaker = SimWorldBaker.Instance;
                world = worldBaker != null ? (worldBaker.World ?? worldBaker.Bake()) : null;
                config = tuning.ToConfig();

                Vector3 p = SpawnFeet();
                feet = new Vector2(p.x, p.y);
                depth = depthFromScene ? p.z : planeZ;
            }

            Debug.Log(SpawnReport.Explain(name, world, in config, feet, depth,
                                          snapSearchDistance) +
                      (worldBaker != null ? "\n  BAKE\n    " + worldBaker.LastReport : ""),
                      this);
        }

        float ModelYawOffset => modelForward switch
        {
            ModelForward.PlusZ => 0f,
            ModelForward.MinusZ => 180f,
            ModelForward.PlusX => -90f,
            _ => 90f
        };

        static bool FacingLadder(in PlayerSimState s) =>
            s.Mode == MoveMode.Climbing || s.Mode == MoveMode.Mounting ||
            (s.Mode == MoveMode.Mantling && s.ScriptForward);

        float TargetYaw(int facing, bool climbing)
        {
            if (climbing && faceLadderWhenClimbing)
            {
                float side = facing >= 0 ? 1f : -1f;

                if (LadderDirection(out Vector3 rungs))
                {
                    float toRungs = Mathf.Atan2(rungs.x, rungs.z) * Mathf.Rad2Deg;
                    return ModelYawOffset + Mathf.LerpAngle(toRungs, toRungs + 90f * side,
                                                            ladderViewAngle / 90f);
                }

                return ModelYawOffset + ladderViewAngle * side;
            }

            if (faceChestWhenLooting && _state.OpeningChest >= 0 &&
                ChestDirection(_state.OpeningChest, out Vector3 towards))
            {
                float yaw = Mathf.Atan2(towards.x, towards.z) * Mathf.Rad2Deg;
                float side = facing >= 0 ? 1f : -1f;

                return ModelYawOffset + Mathf.LerpAngle(yaw, yaw + 90f * side,
                                                        chestViewAngle / 90f);
            }

            float walkYaw = facing >= 0 ? 90f : -90f;
            return ModelYawOffset + walkYaw;
        }

        bool LadderDirection(out Vector3 towards)
        {
            towards = Vector3.forward;

            int i = _state.LadderIndex;
            if (_world == null || i < 0 || i >= _world.Ladders.Length) return false;

            Fix y = _state.Position.Y;
            float x = _world.LadderCentreAt(i, y).ToMilli() / 1000f;
            float z = _world.LadderDepthAt(i, y, _state.Depth, Fix.Zero).ToMilli() / 1000f;

            towards = new Vector3(x - _state.Position.X.ToMilli() / 1000f, 0f,
                                  z - _state.Depth.ToMilli() / 1000f);

            return towards.sqrMagnitude > 0.0001f;
        }

        bool ChestDirection(int index, out Vector3 towards)
        {
            towards = Vector3.forward;

            Chest[] sources = worldBaker != null ? worldBaker.ChestSources : null;
            if (sources == null || index < 0 || index >= sources.Length) return false;
            if (sources[index] == null) return false;

            Vector3 at = sources[index].transform.position - transform.position;
            at.y = 0f;
            if (at.sqrMagnitude < 0.0001f) return false;

            towards = at.normalized;
            return true;
        }

        static Fix ToFix(float metres) => Fix.FromMilli(Mathf.RoundToInt(metres * 1000f));

        static Vector2 ToVector(FixVec2 v) =>
            new Vector2(v.X.Raw / (float)Fix.RawOne, v.Y.Raw / (float)Fix.RawOne);

        void PlaceVisualRoot()
        {
            if (visualRoot == null || visualRoot == transform) return;

            Vector3 scale = transform.localScale;
            if (Mathf.Abs(scale.y) < 0.0001f)
            {
                Debug.LogWarning($"{name}: Y scale is {scale.y:0.###}; leaving visualRoot untouched.", this);
                return;
            }

            float want = (modelSoleOffset - visualYOffset) / scale.y;
            Vector3 lp = visualRoot.localPosition;

            if (Mathf.Abs(lp.x) > 0.001f || Mathf.Abs(lp.z) > 0.001f)
                Debug.LogWarning(
                    $"{name}: model offset ({lp.x:0.00}, {lp.z:0.00}) flattened onto body.", this);

            visualRoot.localPosition = new Vector3(0f, want, 0f);
        }

        Vector3 SpawnFeet()
        {
            Vector3 p = spawnPoint != null ? spawnPoint.position : transform.position;
            if (spawnPoint == null) p.y -= visualYOffset;
            return p;
        }

        void OnDrawGizmosSelected()
        {
            if (!drawBody) return;

            float h = Application.isPlaying && _state.Crouching ? tuning.crouchHeight : tuning.bodyHeight;
            Vector3 feet = Application.isPlaying
                ? new Vector3(FeetPosition.x, FeetPosition.y, planeZ)
                : new Vector3(SpawnFeet().x, SpawnFeet().y, planeZ);

            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.9f);
            Gizmos.DrawWireCube(feet + new Vector3(0f, h * 0.5f, 0f),
                                new Vector3(tuning.bodyWidth, h, 0.05f));

            if (visualRoot != null && visualRoot != transform)
            {
                Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

                    Gizmos.color = new Color(0.8f, 0.8f, 0.8f, 0.6f);
                    float w = tuning.bodyWidth * 0.8f;
                    Gizmos.DrawLine(new Vector3(feet.x - w, b.min.y, planeZ),
                                    new Vector3(feet.x + w, b.min.y, planeZ));
                    Gizmos.DrawLine(new Vector3(feet.x - w, b.max.y, planeZ),
                                    new Vector3(feet.x + w, b.max.y, planeZ));
                }
            }

            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.5f);
            Gizmos.DrawLine(feet + new Vector3(-0.5f, tuning.JumpApex, 0f),
                            feet + new Vector3(0.5f, tuning.JumpApex, 0f));
        }
    }
}