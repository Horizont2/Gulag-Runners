using UnityEngine;

namespace GulagRunners.Game
{
    /// <summary>
    /// Three-zone side-view camera with ground anchoring, look-ahead, border clamping,
    /// impact shake and lens punch.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(100)]
    public sealed class SideViewCamera : MonoBehaviour
    {
        [Header("Target")]
        public PlayerController player;
        public Transform target;
        public Transform secondTarget;
        public bool autoFindPlayer;

        [Header("Framing")]
        [Range(0.08f, 0.5f)] public float bodyScreenFraction = 0.18f;
        public float framingBodyHeight;
        public bool manualFraming;
        [Range(4f, 30f)] public float visibleWorldHeight = 10f;
        [Range(14f, 50f)] public float fieldOfView = 30f;
        [Range(0f, 30f)] public float pitchDegrees = 12f;
        public float planeZ;
        public bool depthFromPlayer = true;
        public bool scaleFramingToViewport = true;
        [Range(0f, 1.5f)] public float aimHeightBodies = 0.6f;

        [Header("Dead zone (fraction of the view)")]
        [Range(0f, 0.45f)] public float deadZoneX = 0.12f;
        [Range(0f, 0.45f)] public float deadZoneY = 0.18f;
        [Range(0.05f, 0.5f)] public float hardEdgeX = 0.38f;
        [Range(0.05f, 0.5f)] public float hardEdgeY = 0.40f;

        [Header("Follow")]
        public float horizontalSmoothTime = 0.18f;
        public float verticalSmoothTime = 0.22f;
        public float climbSmoothTime = 0.10f;

        [Header("Look-ahead")]
        public float lookAheadFraction = 0.20f;
        public float lookAheadSmoothTime = 0.45f;
        public float lookAheadMinSpeed = 0.4f;

        [Header("Vertical anchoring")]
        public bool anchorToGround = true;
        public float airRiseSlackFraction = 0.22f;
        public float airFallSlackFraction = 0.16f;
        public float fallFollowSpeed = 3f;
        public float fallSmoothTime = 0.07f;
        public float fallLookAheadFraction = 0.14f;

        [Header("Two-target framing")]
        public float framingPadding = 3f;
        [Range(0.3f, 1f)] public float minZoom = 0.6f;
        [Range(1f, 2f)] public float maxZoom = 1.1f;
        public float zoomSmoothTime = 0.3f;

        [Header("Borders")]
        public bool useBorders = true;
        public Vector2 bordersMin = new Vector2(-10.8f, 0f);
        public Vector2 bordersMax = new Vector2(10.8f, 10f);
        public bool centreWhenSmallerThanView = true;

        [Header("Shake")]
        [Range(0f, 1f)] public float landingTrauma = 0.25f;
        [Range(0f, 1f)] public float hitTrauma = 0.55f;
        [Range(0f, 1f)] public float landedTrauma = 0.22f;
        [Range(0f, 1f)] public float parryTrauma = 0.8f;
        public PlayerController opponent;
        public float shakeAmplitude = 0.25f;
        public float shakeRoll = 1.5f;
        public float shakeFrequency = 22f;
        public float traumaDecay = 1.8f;

        [Header("Impact punch")]
        [Range(0f, 0.2f)] public float hitPunch = 0.055f;
        [Range(0f, 0.2f)] public float landedPunch = 0.05f;
        [Range(0f, 0.2f)] public float parryPunch = 0.08f;
        [Range(1f, 20f)] public float punchDecay = 5f;

        [Header("Split screen (local testing only)")]
        public bool applyViewportRect;
        public Rect viewportRect = new Rect(0f, 0f, 1f, 1f);
        public float deviceAspect = 19.5f / 9f;

        [Header("Debug")]
        public bool drawZones = true;

        Camera _camera;
        Vector2 _focus;
        Vector2 _focusVelocity;
        float _anchorY;
        float _vSmooth;
        float _lookAhead;
        float _lookAheadVelocity;
        float _zoom = 1f;
        float _zoomVelocity;
        bool _fastFall;
        float _trauma;
        float _punch;
        float _shakeSeed;
        PlayerController _subscribed;
        PlayerController _hitting;

        public Camera Camera => _camera;
        public Vector2 Focus => _focus;

        public float EffectiveViewHeight
        {
            get
            {
                if (manualFraming)
                    return visibleWorldHeight *
                           (scaleFramingToViewport && applyViewportRect
                               ? Mathf.Clamp01(viewportRect.height) : 1f);

                return FramingBodyHeight / Mathf.Max(0.02f, bodyScreenFraction);
            }
        }

        public float FramingBodyHeight =>
            framingBodyHeight > 0.01f ? framingBodyHeight
                : (player != null && player.tuning != null ? player.tuning.bodyHeight : 1.8f);

        public float AimHeight => FramingBodyHeight * aimHeightBodies;

        /// <summary>
        /// Rebinds this camera to a fighter, re-subscribes events, and snaps immediately.
        /// </summary>
        public void SetTarget(PlayerController newPlayer)
        {
            player = newPlayer;
            target = newPlayer != null ? newPlayer.transform : null;
            Subscribe();
            SnapToTarget();
        }

        public Rect FittedViewportRect() =>
            FittedViewportRect(new Vector2(Screen.width, Screen.height));

        public Rect FittedViewportRect(Vector2 screen)
        {
            Rect r = viewportRect;
            if (deviceAspect <= 0.01f) return r;

            float w = screen.x * r.width;
            float h = screen.y * r.height;
            if (w <= 1f || h <= 1f) return r;

            float have = w / h;
            if (have > deviceAspect)
            {
                float fit = r.width * (deviceAspect / have);
                r.x += (r.width - fit) * 0.5f;
                r.width = fit;
            }
            else
            {
                float fit = r.height * (have / deviceAspect);
                r.y += (r.height - fit) * 0.5f;
                r.height = fit;
            }
            return r;
        }

        void Awake()
        {
            _camera = GetComponent<Camera>();
            _shakeSeed = UnityEngine.Random.value * 100f;

            if (player != null) target = player.transform;

            if (target == null && autoFindPlayer)
            {
                PlayerController found = FindFirstObjectByType<PlayerController>();
                if (found != null)
                {
                    player = found;
                    target = found.transform;
                    Debug.LogWarning($"{name}: no target assigned, took the first player in the scene.", this);
                }
                else
                {
                    Debug.LogError($"{name}: no player to follow.", this);
                }
            }

            ApplyViewport();
            ApplyLens();
            SnapToTarget();
        }

        void OnEnable()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            Subscribe();
            SnapToTarget();
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        void Subscribe()
        {
            if (_subscribed == player) return;
            Unsubscribe();
            _subscribed = player;
            if (_subscribed == null) return;

            _subscribed.Landed += OnLanded;
            _subscribed.Teleported += SnapToTarget;
            _subscribed.Hurt += OnHurt;
            _subscribed.Parried += OnParried;

            _hitting = opponent != null ? opponent : OtherFighter();
            if (_hitting != null) _hitting.Hurt += OnOpponentHurt;
        }

        void Unsubscribe()
        {
            if (_subscribed != null)
            {
                _subscribed.Landed -= OnLanded;
                _subscribed.Teleported -= SnapToTarget;
                _subscribed.Hurt -= OnHurt;
                _subscribed.Parried -= OnParried;
                _subscribed = null;
            }

            if (_hitting != null)
            {
                _hitting.Hurt -= OnOpponentHurt;
                _hitting = null;
            }
        }

        PlayerController OtherFighter()
        {
            MatchState match = MatchState.Instance;
            if (match == null || match.fighters == null) return null;

            for (int i = 0; i < match.fighters.Count; i++)
            {
                PlayerController other = match.fighters[i];
                if (other != null && other != _subscribed) return other;
            }
            return null;
        }

        float Share(int damage)
        {
            int full = _subscribed != null ? _subscribed.MaxHealth : 100;
            return full > 0 ? Mathf.Clamp01(damage / (float)full) : 0f;
        }

        void OnHurt(int damage)
        {
            float big = Mathf.Sqrt(Share(damage));
            AddTrauma(hitTrauma * big);
            AddPunch(hitPunch * big);
        }

        void OnParried()
        {
            AddTrauma(parryTrauma);
            AddPunch(parryPunch);
        }

        void OnOpponentHurt(int damage)
        {
            float big = Mathf.Sqrt(Share(damage));
            AddTrauma(landedTrauma * big);
            AddPunch(landedPunch * big);
        }

        void OnLanded(float impactSpeed)
        {
            if (landingTrauma <= 0f || player == null) return;

            float hard = Mathf.Max(0.1f, player.tuning.hardLandSpeed);
            float t = Mathf.InverseLerp(hard * 0.6f, player.tuning.maxFallSpeed, impactSpeed);
            AddTrauma(landingTrauma * t);
        }

        public void AddTrauma(float amount) => _trauma = Mathf.Clamp01(_trauma + amount);

        public void AddPunch(float fraction)
        {
            if (fraction <= 0f) return;
            _punch = Mathf.Min(0.25f, _punch + fraction);
        }

        void OnValidate()
        {
            if (bordersMax.x < bordersMin.x) bordersMax.x = bordersMin.x;
            if (bordersMax.y < bordersMin.y) bordersMax.y = bordersMin.y;
            if (maxZoom < minZoom) maxZoom = minZoom;
            if (hardEdgeX < deadZoneX) hardEdgeX = deadZoneX;
            if (hardEdgeY < deadZoneY) hardEdgeY = deadZoneY;
            if (_camera == null) _camera = GetComponent<Camera>();
            ApplyLens();
        }

        void ApplyLens()
        {
            if (_camera == null) return;
            _camera.orthographic = false;
            _camera.fieldOfView = fieldOfView;
        }

        void ApplyViewport()
        {
            if (!applyViewportRect || _camera == null) return;

            Rect want = FittedViewportRect();
            if (_camera.rect != want) _camera.rect = want;
        }

        float SafeAspect()
        {
            if (_camera == null) return 16f / 9f;
            float a = _camera.aspect;
            return float.IsFinite(a) && a > 0.05f && a < 20f ? a : 16f / 9f;
        }

        void LateUpdate()
        {
            if (target == null && player != null) target = player.transform;
            if (target == null) return;

            ApplyViewport();
            Subscribe();

            // Recover immediately if a window resize/minimize ever left a non-finite state.
            if (!float.IsFinite(_focus.x) || !float.IsFinite(_focus.y) || !float.IsFinite(_zoom))
            {
                SnapToTarget();
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt <= 0f)
            {
                Place(_focus, _zoom * Mathf.Max(0.1f, 1f - _punch), Vector3.zero);
                return;
            }

            Vector2 aim = AimPoint(dt, out float desiredZoom);

            _zoom = Mathf.Clamp(
                Mathf.SmoothDamp(_zoom, desiredZoom, ref _zoomVelocity, zoomSmoothTime,
                                 Mathf.Infinity, dt),
                minZoom, maxZoom);

            Vector2 half = ViewHalfExtents(_zoom);
            Vector2 dead = new Vector2(half.x * deadZoneX, half.y * deadZoneY);
            Vector2 hard = new Vector2(half.x * hardEdgeX, half.y * hardEdgeY);

            float wantX = SoftTarget(_focus.x, aim.x, dead.x);
            float wantY = SoftTarget(_focus.y, aim.y, dead.y);

            float wantSmooth = verticalSmoothTime;
            if (_fastFall) wantSmooth = fallSmoothTime;
            else if (player != null && (player.State.Mode == Sim.MoveMode.Climbing ||
                                        player.State.Mode == Sim.MoveMode.Mounting))
                wantSmooth = climbSmoothTime;

            if (_vSmooth <= 0f) _vSmooth = wantSmooth;
            float span = Mathf.Max(0.01f, Mathf.Abs(verticalSmoothTime - fallSmoothTime));
            _vSmooth = Mathf.MoveTowards(_vSmooth, wantSmooth, span / 0.16f * dt);

            _focus.x = Mathf.SmoothDamp(_focus.x, wantX, ref _focusVelocity.x,
                                        horizontalSmoothTime, Mathf.Infinity, dt);
            _focus.y = Mathf.SmoothDamp(_focus.y, wantY, ref _focusVelocity.y,
                                        _vSmooth, Mathf.Infinity, dt);

            _focus.x = Mathf.Clamp(_focus.x, aim.x - hard.x, aim.x + hard.x);
            _focus.y = Mathf.Clamp(_focus.y, aim.y - hard.y, aim.y + hard.y);

            _focus = ClampToBorders(_focus, _zoom);

            _trauma = Mathf.Max(0f, _trauma - traumaDecay * dt);
            _punch = Mathf.Max(0f, _punch - punchDecay * dt);

            Place(_focus, _zoom * Mathf.Max(0.1f, 1f - _punch), Shake());
        }

        static float SoftTarget(float focus, float aim, float dead)
        {
            float offset = aim - focus;
            if (Mathf.Abs(offset) <= dead) return focus;
            return aim - Mathf.Sign(offset) * dead;
        }

        Vector2 AimPoint(float dt, out float desiredZoom)
        {
            desiredZoom = 1f;
            Vector2 a = target.position;

            if (secondTarget != null)
            {
                Vector2 b = secondTarget.position;
                float neededHeight = Mathf.Abs(a.y - b.y) + framingPadding;
                float neededWidth = Mathf.Abs(a.x - b.x) + framingPadding;
                float aspect = SafeAspect();
                desiredZoom = Mathf.Clamp(Mathf.Max(neededHeight, neededWidth / aspect)
                                          / Mathf.Max(0.01f, EffectiveViewHeight), minZoom, maxZoom);
                _lookAhead = 0f;
                return new Vector2((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f + AimHeight);
            }

            if (dt > 0f)
            {
                float speed = 0f, direction = 0f;
                if (player != null)
                {
                    speed = Mathf.Abs(player.State.Velocity.X.Raw / (float)Sim.Fix.RawOne);
                    direction = speed >= lookAheadMinSpeed
                        ? Mathf.Sign(player.State.Velocity.X.Raw)
                        : 0f;
                }

                _lookAhead = Mathf.SmoothDamp(_lookAhead,
                                              direction * lookAheadFraction * EffectiveViewHeight,
                                              ref _lookAheadVelocity,
                                              lookAheadSmoothTime, Mathf.Infinity, dt);
            }

            float y = AnchoredY(a.y, dt);
            return new Vector2(a.x + _lookAhead, y + AimHeight);
        }

        float AnchoredY(float targetY, float dt)
        {
            if (player == null || !anchorToGround) return targetY;

            float feetToOrigin = player.visualYOffset;

            switch (player.State.Mode)
            {
                case Sim.MoveMode.Grounded:
                    _fastFall = false;
                    _anchorY = player.GroundedY + feetToOrigin;
                    return _anchorY;

                case Sim.MoveMode.Climbing:
                case Sim.MoveMode.Mounting:
                    _fastFall = false;
                    _anchorY = targetY;
                    return _anchorY;

                default:
                {
                    if (dt <= 0f) return _anchorY;

                    float vy = player.State.Velocity.Y.Raw / (float)Sim.Fix.RawOne;
                    float rise = airRiseSlackFraction * EffectiveViewHeight;
                    float fall = airFallSlackFraction * EffectiveViewHeight;

                    if (vy < -fallFollowSpeed && targetY < _anchorY - fall)
                    {
                        float range = Mathf.Max(0.1f, player.tuning.maxFallSpeed - fallFollowSpeed);
                        float lead = Mathf.Clamp01((-vy - fallFollowSpeed) / range) *
                                     fallLookAheadFraction * EffectiveViewHeight;
                        _fastFall = true;
                        return Anchor(targetY - lead, vy, dt);
                    }

                    _fastFall = false;
                    if (targetY > _anchorY + rise) return Anchor(targetY - rise, vy, dt);
                    if (targetY < _anchorY - fall) return Anchor(targetY + fall, vy, dt);
                    return _anchorY;
                }
            }
        }

        float Anchor(float want, float vy, float dt)
        {
            float speed = Mathf.Abs(vy);
            if (speed < 0.01f) return _anchorY;
            _anchorY = Mathf.MoveTowards(_anchorY, want, speed * dt);
            return _anchorY;
        }

        public Vector2 ViewHalfExtents(float zoom)
        {
            float height = EffectiveViewHeight * zoom;
            float aspect = SafeAspect();
            return new Vector2(height * aspect * 0.5f, height * 0.5f);
        }

        Vector2 ClampToBorders(Vector2 focus, float zoom)
        {
            if (!useBorders) return focus;

            Vector2 half = ViewHalfExtents(zoom);
            float minX = bordersMin.x + half.x, maxX = bordersMax.x - half.x;
            float minY = bordersMin.y + half.y, maxY = bordersMax.y - half.y;

            focus.x = minX > maxX
                ? (centreWhenSmallerThanView ? (bordersMin.x + bordersMax.x) * 0.5f : focus.x)
                : Mathf.Clamp(focus.x, minX, maxX);
            focus.y = minY > maxY
                ? (centreWhenSmallerThanView ? (bordersMin.y + bordersMax.y) * 0.5f : focus.y)
                : Mathf.Clamp(focus.y, minY, maxY);

            return focus;
        }

        Vector3 Shake()
        {
            if (_trauma <= 0f) return Vector3.zero;

            float power = _trauma * _trauma;
            float t = Time.time * shakeFrequency + _shakeSeed;
            return new Vector3((Mathf.PerlinNoise(t, 0f) * 2f - 1f) * shakeAmplitude * power,
                               (Mathf.PerlinNoise(0f, t) * 2f - 1f) * shakeAmplitude * power,
                               (Mathf.PerlinNoise(t, t) * 2f - 1f) * shakeRoll * power);
        }

        void Place(Vector2 focus, float zoom, Vector3 shake)
        {
            if (depthFromPlayer && player != null) planeZ = player.planeZ;

            float halfFov = Mathf.Deg2Rad * fieldOfView * 0.5f;
            float pitch = Mathf.Deg2Rad * pitchDegrees;
            float tan = Mathf.Max(0.01f, Mathf.Tan(halfFov));
            float distance = EffectiveViewHeight * zoom * 0.5f * Mathf.Cos(pitch) / tan;

            Quaternion rotation = Quaternion.Euler(pitchDegrees, 0f, shake.z);
            Vector3 focusPoint = new Vector3(focus.x + shake.x, focus.y + shake.y, planeZ);

            transform.SetPositionAndRotation(focusPoint - rotation * Vector3.forward * distance,
                                             rotation);
            if (_camera != null) _camera.fieldOfView = fieldOfView;
        }

        /// <summary>Jumps straight to the target without easing or stale velocity.</summary>
        public void SnapToTarget()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            if (target == null && player != null) target = player.transform;
            if (target == null) return;

            Subscribe();

            _lookAhead = 0f;
            _lookAheadVelocity = 0f;
            _focusVelocity = Vector2.zero;
            _zoomVelocity = 0f;
            _vSmooth = verticalSmoothTime;
            _trauma = 0f;
            _punch = 0f;
            _fastFall = false;

            _anchorY = (player != null && anchorToGround && player.State.Mode == Sim.MoveMode.Grounded)
                ? player.GroundedY + player.visualYOffset
                : target.position.y;

            Vector2 aim = AimPoint(0f, out float z);
            _zoom = Mathf.Clamp(z, minZoom, maxZoom);
            _focus = ClampToBorders(aim, _zoom);
            Place(_focus, _zoom, Vector3.zero);
        }

        public void SetBorders(Vector2 min, Vector2 max)
        {
            bordersMin = Vector2.Min(min, max);
            bordersMax = Vector2.Max(min, max);
        }

        [ContextMenu("Fit borders to arena")]
        public void FitBordersToArena()
        {
            SimCollider[] boxes = FindObjectsByType<SimCollider>(FindObjectsSortMode.None);
            if (boxes.Length == 0) return;

            Rect first = boxes[0].ToRect();
            float minX = first.xMin, minY = first.yMin, maxX = first.xMax, maxY = first.yMax;
            foreach (SimCollider c in boxes)
            {
                Rect r = c.ToRect();
                minX = Mathf.Min(minX, r.xMin); minY = Mathf.Min(minY, r.yMin);
                maxX = Mathf.Max(maxX, r.xMax); maxY = Mathf.Max(maxY, r.yMax);
            }
            SetBorders(new Vector2(minX, minY), new Vector2(maxX, maxY + 3f));
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.9f);
            Gizmos.DrawWireCube(new Vector3((bordersMin.x + bordersMax.x) * 0.5f,
                                            (bordersMin.y + bordersMax.y) * 0.5f, planeZ),
                                new Vector3(bordersMax.x - bordersMin.x,
                                            bordersMax.y - bordersMin.y, 0.05f));

            if (!drawZones) return;

            Vector2 half = ViewHalfExtents(Application.isPlaying ? _zoom : 1f);
            Vector2 focus = Application.isPlaying ? _focus
                          : (target != null ? (Vector2)target.position : Vector2.zero);
            Vector3 c = new Vector3(focus.x, focus.y, planeZ);

            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireCube(c, new Vector3(half.x * 2f, half.y * 2f, 0.05f));

            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
            Gizmos.DrawWireCube(c, new Vector3(half.x * hardEdgeX * 2f, half.y * hardEdgeY * 2f, 0.05f));

            Gizmos.color = new Color(0.4f, 1f, 0.4f, 0.8f);
            Gizmos.DrawWireCube(c, new Vector3(half.x * deadZoneX * 2f, half.y * deadZoneY * 2f, 0.05f));
        }
    }
}