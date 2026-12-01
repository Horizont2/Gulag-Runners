using UnityEngine;
using UnityEngine.Events;
using GulagRunners.Game;
using GulagRunners.Sim;

namespace GulagRunners.Net
{
    /// <summary>
    /// Deterministic lockstep match clock for two connected devices.
    /// Runs after LanLink (-55) and PlayerController (-50), and before LocalCamera (60)
    /// and SideViewCamera (100), so local side & camera wiring are correct from frame 0.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-45)]
    public sealed class NetMatch : MonoBehaviour
    {
        [Header("Wiring")]
        public LanLink link;
        public MatchState match;
        public SideViewCamera view;
        public HudView hud;
        public MatchResultView result;
        public MatchRecorder recorder;

        [Range(1, 16)] public int catchUpLimit = 6;

        [Header("When the other player stops answering")]
        [Range(0.5f, 15f)] public float waitForThem = 2.5f;
        [Range(1f, 30f)] public float firstContactSeconds = 12f;
        [Range(1f, 10f)] public float leaveAfterSeconds = 3.5f;
        public string menuScene = "Menu";

        [Header("Debug")]
        public int tick;
        public string state = "not connected";
        public int stalledFrames;
        public int delay;
        public int roundTripMs;

        int _saidDelay = -1, _saidTrip = -1, _saidSide = -1;

        float _accumulator;
        bool _primed;
        bool _holding;
        bool _frozenWaiting;
        int _takenFor = -1;
        int _sentTo = -1;
        float _silent;
        bool _aloneNow;
        bool _everHeard;
        bool _wasPaused;
        bool _neverArrived;
        float _waiting;
        float _leaveAt = -1f;
        float _lowerDelayAt;
        bool _pumpedThisFrame;

        TickInput _queued;
        PlayerController _controls;

        void Awake()
        {
            if (link == null) link = FindFirstObjectByType<LanLink>();
            if (match == null) match = FindFirstObjectByType<MatchState>();
            if (view == null) view = FindFirstObjectByType<SideViewCamera>();
            if (hud == null) hud = FindFirstObjectByType<HudView>();
            if (result == null) result = FindFirstObjectByType<MatchResultView>();
            if (recorder == null) recorder = FindFirstObjectByType<MatchRecorder>();

            Adopt();
            TellTheLinkWhichArena();

            // On an arranged online match, lock the right fighter/camera immediately on frame 0
            // and pause local stepping until the relay finishes linking.
            if (link != null && link.Arranged)
            {
                Application.runInBackground = true;
                FreezeWhileWaiting();
                BeMe(link.LocalPlayer);
                state = "waiting for the other player";
            }
        }

        void Adopt()
        {
            if (link == null) return;
            if (!OnlineMatch.TryTake(out INetTransport wire, out bool host,
                                     out uint seed, out int _)) return;

            link.Adopt(wire, host, seed);
        }

        void TellTheLinkWhichArena()
        {
            if (link == null || match == null || link.WorldFingerprint != 0u) return;

            SimWorldBaker baker = match.worldBaker != null
                ? match.worldBaker : SimWorldBaker.Instance;
            SimWorld world = baker != null ? baker.World : null;
            if (world == null || world.Solids.Length == 0) return;

            link.WorldFingerprint = world.Fingerprint();
        }

        void OnDisable() => ReleaseClock();

        void Update()
        {
            if (link == null || match == null) return;

            if (_neverArrived)
            {
                if (_leaveAt > 0f && Time.unscaledTime >= _leaveAt)
                {
                    _leaveAt = -1f;
                    Time.timeScale = 1f;
                    if (!string.IsNullOrEmpty(menuScene))
                        UnityEngine.SceneManagement.SceneManager.LoadScene(menuScene);
                }
                return;
            }

            TellTheLinkWhichArena();

            if (!_aloneNow && (link.Role == LinkRole.Off || !link.Connected))
            {
                if (_wasPaused && _holding) { Concede(); return; }

                // While waiting for an arranged match to link, keep fighters frozen on the right camera.
                if (link.Arranged && link.Role != LinkRole.Off && !_holding)
                {
                    FreezeWhileWaiting();
                    state = "waiting for the other player";
                    _waiting += Time.unscaledDeltaTime;
                    if (_waiting >= firstContactSeconds) NeverArrived(_waiting);
                    return;
                }

                ReleaseClock();
                state = link.Role == LinkRole.Off ? "not connected" : "waiting for the other player";

                if (link.Arranged && link.Role != LinkRole.Off)
                {
                    _waiting += Time.unscaledDeltaTime;
                    if (_waiting >= firstContactSeconds) NeverArrived(_waiting);
                }
                return;
            }

            _waiting = 0f;

            if (!_holding)
            {
                TakeClock();
                PrimeInitialTicks();
                Draw(0f);
                // Skip accumulating the scene-load/connection frame deltaTime into tick 0.
                return;
            }

            PrimeInitialTicks();

            // Clamp deltaTime so a single frame hitch never bursts ticks unexpectedly.
            _accumulator += Mathf.Min(Time.deltaTime, 0.1f);

            // A REAL catch-up is a backlog, not two ticks in one frame. At sixty ticks a
            // second two in a frame is ordinary frame jitter -- any frame over 17 ms -- and
            // snapping on it reset the camera's look-ahead and smoothing several times a
            // second, which is most of what read as a jerky, laggy match. Only a frame that
            // arrives a whole catch-up limit behind (a hitch, a return from the background)
            // is one the presentation should jump to rather than glide through.
            bool fellBehind = _accumulator >= PlayerController.SecondsPerTick * catchUpLimit;

            int ran = 0;
            _pumpedThisFrame = false;
            while (_accumulator >= PlayerController.SecondsPerTick && ran < catchUpLimit)
            {
                // Up at once, so the other side is never asked for an input before it can
                // have arrived; down one tick at a time and at most twice a second, because
                // each step down folds a tick of local input into its neighbour and a delay
                // that wobbles with every ping makes the controls feel inconsistent.
                int suggested = link.SuggestedDelay;
                if (suggested > delay || delay <= 0) delay = suggested;
                else if (suggested < delay && Time.unscaledTime >= _lowerDelayAt)
                {
                    delay--;
                    _lowerDelayAt = Time.unscaledTime + 0.5f;
                }
                int want = tick + delay;

                if (want > _sentTo)
                {
                    // Record every intermediate tick when SuggestedDelay climbs so no ticks go missing.
                    while (_sentTo < want - 1)
                    {
                        _sentTo++;
                        link.RecordLocal(_sentTo, Mine(_sentTo));
                    }
                    _sentTo = want;
                    link.SendLocal(want, Mine(want));
                }
                else if (_sentTo >= 0)
                {
                    link.SendLocal(_sentTo, Mine(_sentTo));
                }

                TickInput theirs;
                bool gotRemote = link.TryRemote(tick, out theirs);

                // Not here yet -- but it may have arrived since this frame's Pump. One more
                // look costs a fraction of a millisecond; not looking costs the whole frame.
                if (!gotRemote && !_pumpedThisFrame)
                {
                    _pumpedThisFrame = true;
                    link.PumpNow();
                    gotRemote = link.TryRemote(tick, out theirs);
                }

                if (gotRemote)
                {
                    _silent = 0f;
                    _everHeard = true;
                    if (_aloneNow) CameBack();
                }
                else if (_aloneNow)
                {
                    // Opponent is still absent; step with empty input without resetting _aloneNow.
                    theirs = default;
                }
                else
                {
                    stalledFrames++;
                    _silent += Time.unscaledDeltaTime;

                    float patience = _everHeard
                        ? waitForThem
                        : Mathf.Max(waitForThem, firstContactSeconds);

                    if (_silent >= patience)
                    {
                        if (!_everHeard) { NeverArrived(patience); return; }
                        GoOnWithout();
                        return;
                    }

                    state = $"tick {tick}: no answer for {_silent:0.0}s";
                    _accumulator = Mathf.Min(_accumulator, PlayerController.SecondsPerTick);
                    return;
                }

                _accumulator -= PlayerController.SecondsPerTick;
                ran++;

                if (ran == 2 && fellBehind && match != null) match.SnapToNow();

                if (link.TryRematch(tick, out uint again)) NewMatch(again);

                Step(link.Local(tick), theirs);
                tick++;
                link.Now = tick;

                if (link.checkEvery > 0 && tick % link.checkEvery == 0)
                    link.Checkpoint(tick, Hash());
            }

            if (ran == catchUpLimit)
                _accumulator = Mathf.Min(_accumulator, PlayerController.SecondsPerTick);

            roundTripMs = link.RoundTrip;

            string desync = link.Desync;
            if (desync != null)
            {
                state = desync;
            }
            else if (delay != _saidDelay || roundTripMs != _saidTrip
                     || link.LocalPlayer != _saidSide)
            {
                _saidDelay = delay;
                _saidTrip = roundTripMs;
                _saidSide = link.LocalPlayer;
                state = $"player {link.LocalPlayer + 1}, {delay} tick(s) of input budget "
                        + $"for {roundTripMs} ms";
            }

            Draw(_accumulator / PlayerController.SecondsPerTick);
        }

        void PrimeInitialTicks()
        {
            if (_primed) return;
            for (int t = 0; t < link.inputDelay; t++)
                link.RecordLocal(t, default);
            if (link.inputDelay > 0)
                link.SendLocal(link.inputDelay - 1, default);
            _sentTo = link.inputDelay - 1;
            _primed = true;
        }

        TickInput Mine(int forTick)
        {
            if (_takenFor == forTick) return _queued;
            _takenFor = forTick;
            _queued = _controls != null ? _controls.TakeLocalInput() : default;
            return _queued;
        }

        void Step(TickInput mine, TickInput theirs)
        {
            PlayerController a = At(0), b = At(1);
            TickInput first = link.LocalPlayer == 0 ? mine : theirs;
            TickInput second = link.LocalPlayer == 0 ? theirs : mine;

            if (a != null) a.StepOnce(first);
            if (b != null) b.StepOnce(second);
        }

        void Draw(float alpha)
        {
            for (int i = 0; i < match.fighters.Count; i++)
                if (match.fighters[i] != null) match.fighters[i].RenderAt(alpha);
        }

        PlayerController At(int index) =>
            match != null && index >= 0 && index < match.fighters.Count
                ? match.fighters[index] : null;

        void FreezeWhileWaiting()
        {
            if (_frozenWaiting || _holding || match == null) return;
            _frozenWaiting = true;

            _controls = Human();

            for (int i = 0; i < match.fighters.Count; i++)
            {
                PlayerController f = match.fighters[i];
                if (f == null) continue;
                f.ExternallyClocked = true;

                FighterBrain brain = f.GetComponentInChildren<FighterBrain>(true);
                if (brain != null) brain.takeOver = false;
            }
        }

        void TakeClock()
        {
            if (_holding) return;

            Application.runInBackground = true;

            if (!_frozenWaiting) FreezeWhileWaiting();
            _frozenWaiting = false;
            _holding = true;

            BeMe(link.LocalPlayer);
            match.StartFresh(link.MatchSeed);
            SnapCameras();

            tick = 0;
            _accumulator = 0f;
            _takenFor = -1;
            _sentTo = -1;
            _primed = false;
        }

        public void AskRematch()
        {
            if (link == null || !link.Connected) return;
            link.Now = tick;
            link.AskRematch();
            state = $"tick {tick}: asked for a rematch";
        }

        void NewMatch(uint dealtFrom)
        {
            Time.timeScale = 1f;

            match.StartFresh(dealtFrom);
            SnapCameras();
            if (recorder != null) recorder.Rearm();
            if (result != null) result.Dismiss();
        }

        void NeverArrived(float waited)
        {
            if (_neverArrived) return;
            _neverArrived = true;
            ReleaseClock();
            state = "the other player never arrived";

            if (link != null)
            {
                link.Refuse($"the other player never arrived -- nothing came through the "
                            + $"relay in {waited:0.0}s. Nothing has been scored.");
                link.Stop();
            }

            Debug.LogWarning($"{name}: no input from fighter "
                             + ((link != null ? link.RemotePlayer : 1) + 1)
                             + $" in {waited:0.0}s and none ever arrived, so this was never "
                             + "a match. Going back to the menu with nothing scored.", this);
            _leaveAt = Time.unscaledTime + leaveAfterSeconds;
        }

        void GoOnWithout()
        {
            if (_aloneNow) return;
            _aloneNow = true;
            _silent = 0f;

            state = "the other player stopped answering; playing on without them";
            Debug.Log($"{name}: no input from fighter "
                      + ((link != null ? link.RemotePlayer : 1) + 1)
                      + $" for {waitForThem:0.0}s, so the match goes on without them. "
                      + "Nothing has taken their fighter and the link is still open, so "
                      + "they resume if they come back.", this);
        }

        void CameBack()
        {
            _aloneNow = false;
            state = "the other player is back";
            if (match != null) match.SnapToNow();
            Debug.Log($"{name}: fighter "
                      + ((link != null ? link.RemotePlayer : 1) + 1)
                      + " is answering again; the match carries on from where it is.",
                      this);
        }

        void Concede()
        {
            _wasPaused = false;
            ReleaseClock();
            state = "left the match while it was running";

            if (match != null && link != null) match.Concede(link.LocalPlayer);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && _holding) _wasPaused = true;
        }

        PlayerController Human()
        {
            for (int i = 0; i < match.fighters.Count; i++)
            {
                PlayerController f = match.fighters[i];
                if (f == null) continue;
                FighterBrain brain = f.GetComponentInChildren<FighterBrain>(true);
                if (brain == null || !brain.TakingOver) return f;
            }
            return At(0);
        }

        void BeMe(int player)
        {
            PlayerController mine = At(player);

            if (mine != null)
            {
                foreach (SideViewCamera cam in FindObjectsByType<SideViewCamera>(
                             FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (cam.player != mine) continue;
                    view = cam;
                    break;
                }
            }

            if (view != null && mine != null)
                view.SetTarget(mine);

            if (match != null) match.SetLocalFighter(player);

            if (hud != null) hud.localPlayer = player;
            if (result != null)
            {
                result.localPlayer = player;
                result.someoneElseRestarts = true;
            }
            if (recorder == null) return;

            recorder.localPlayer = player;
            recorder.practiceCountsOnTheLadder = false;
            recorder.Rearm();
        }

        static void SnapCameras()
        {
            foreach (SideViewCamera cam in FindObjectsByType<SideViewCamera>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                cam.SnapToTarget();
        }

        void ReleaseClock()
        {
            if (!_holding && !_frozenWaiting) return;
            _holding = false;
            _frozenWaiting = false;
            _primed = false;
            tick = 0;
            _takenFor = -1;
            _sentTo = -1;
            _silent = 0f;
            _everHeard = false;
            _aloneNow = false;
            _wasPaused = false;
            _controls = null;
            if (result != null) result.someoneElseRestarts = false;
            if (match == null) return;
            for (int i = 0; i < match.fighters.Count; i++)
            {
                PlayerController f = match.fighters[i];
                if (f == null) continue;
                f.ExternallyClocked = false;

                FighterBrain brain = f.GetComponentInChildren<FighterBrain>(true);
                if (brain != null) { brain.enabled = true; brain.takeOver = false; }
            }
        }

        uint Hash()
        {
            uint h = 2166136261u;
            for (int i = 0; i < match.fighters.Count; i++)
            {
                PlayerController f = match.fighters[i];
                if (f == null) continue;
                PlayerSimState s = f.State;
                Fold(ref h, s.Position.X.Raw);
                Fold(ref h, s.Position.Y.Raw);
                Fold(ref h, s.Depth.Raw);
                Fold(ref h, s.Velocity.X.Raw);
                Fold(ref h, s.Velocity.Y.Raw);
                Fold(ref h, s.Arm.X.Raw);
                Fold(ref h, s.Arm.Y.Raw);
                Fold(ref h, s.Health);
                Fold(ref h, (int)s.Mode);
                Fold(ref h, s.Facing);
                Fold(ref h, (int)s.Inventory.Weapon);
            }
            return h;
        }

        static void Fold(ref uint h, int value)
        {
            unchecked
            {
                h = (h ^ (uint)(value & 0xFFFF)) * 16777619u;
                h = (h ^ (uint)((value >> 16) & 0xFFFF)) * 16777619u;
            }
        }
    }
}