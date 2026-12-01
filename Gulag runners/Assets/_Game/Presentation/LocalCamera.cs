using UnityEngine;

namespace GulagRunners.Game
{
    /// <summary>
    /// Enforces one full-screen camera for the local player on every frame.
    /// Runs at order 60 (before SideViewCamera at 100) so split-screen flags and
    /// viewport rects are cleared before SideViewCamera frames and places itself.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(60)]
    public sealed class LocalCamera : MonoBehaviour
    {
        [Tooltip("Empty finds the one in the scene.")]
        public MatchState matchState;

        [Tooltip("The rigs this chooses between. Empty finds every SideViewCamera in the scene.")]
        public SideViewCamera[] cameras;

        [Tooltip("Keep the arena's authored split-screen rects in the editor only.")]
        public bool splitInTheEditor;

        [Header("Debug")]
        public string showing = "";
        public bool logChanges = true;

        string _said = "";
        SideViewCamera _activeRig;

        void Awake()
        {
            if (matchState == null) matchState = FindFirstObjectByType<MatchState>();
            if (cameras == null || cameras.Length == 0)
                cameras = FindObjectsByType<SideViewCamera>(FindObjectsInactive.Include,
                                                            FindObjectsSortMode.None);
        }

        void Start()
        {
            ApplySelection();
        }

        void LateUpdate()
        {
            ApplySelection();
        }

        void ApplySelection()
        {
            if (cameras == null || cameras.Length == 0) return;

            if (cameras.Length == 1)
            {
                EnsureFullScreen(cameras[0]);
                return;
            }

            if (splitInTheEditor && Application.isEditor)
            {
                foreach (SideViewCamera rig in cameras)
                {
                    Camera cam = CameraOf(rig);
                    if (cam != null && !cam.enabled) cam.enabled = true;
                }
                _activeRig = null;
                Report("both, split as the scene authored it (editor only)");
                return;
            }

            int local = matchState != null ? matchState.LocalFighter : 0;
            SideViewCamera chosen = null;

            foreach (SideViewCamera rig in cameras)
            {
                Camera cam = CameraOf(rig);
                if (cam == null) continue;

                bool mine = IndexOf(rig) == local && chosen == null;
                if (cam.enabled != mine) cam.enabled = mine;
                if (!mine) continue;

                chosen = rig;
                EnsureFullScreen(rig);
            }

            if (chosen != null)
            {
                if (_activeRig != chosen)
                {
                    _activeRig = chosen;
                    chosen.SnapToTarget();
                }

                Report($"fighter {local} only, full screen"
                       + (matchState != null && matchState.LocalWasWired
                              ? " (a wire said which side we are)"
                              : " (no wire; the fighter no brain is driving)"));
                return;
            }

            // Fallback: never leave a black screen if no camera matches local index.
            foreach (SideViewCamera rig in cameras)
            {
                Camera cam = CameraOf(rig);
                if (cam == null) continue;
                if (!cam.enabled) cam.enabled = true;
                EnsureFullScreen(rig);

                if (_activeRig != rig)
                {
                    _activeRig = rig;
                    rig.SnapToTarget();
                }
                break;
            }

            if (showing.StartsWith("no rig")) return;
            Report($"no rig follows fighter {local}; the first one has the screen");
            Debug.LogWarning(
                $"{name}: no SideViewCamera's Player matches fighter index {local}, so "
                + "the first rig has been given the whole screen.", this);
        }

        static void EnsureFullScreen(SideViewCamera rig)
        {
            Camera cam = CameraOf(rig);
            if (cam == null) return;

            bool rectChanged = false;
            if (rig.applyViewportRect)
            {
                rig.applyViewportRect = false;
                rectChanged = true;
            }
            if (cam.rect != Full)
            {
                cam.rect = Full;
                rectChanged = true;
            }
            if (rectChanged) rig.SnapToTarget();
        }

        void Report(string what)
        {
            showing = what;
            if (!logChanges || what == _said) return;
            _said = what;
            Debug.Log($"{name}: {what}.", this);
        }

        static readonly Rect Full = new Rect(0f, 0f, 1f, 1f);

        static Camera CameraOf(SideViewCamera rig) =>
            rig != null ? rig.GetComponent<Camera>() : null;

        /// <summary>
        /// Resolves which fighter index this camera follows, preferring MatchState.fighters
        /// order and falling back to PlayerController.playerIndex.
        /// </summary>
        int IndexOf(SideViewCamera rig)
        {
            if (rig == null || rig.player == null) return -1;

            if (matchState != null && matchState.fighters != null)
            {
                int idx = matchState.fighters.IndexOf(rig.player);
                if (idx >= 0) return idx;
            }

            return rig.player.playerIndex;
        }
    }
}