using System.Collections.Generic;
using UnityEngine;

namespace GulagRunners.Game
{
    /// <summary>
    /// Puts the player's control settings on the touch controls: their size, how see-through
    /// they are, and which side each cluster sits on. Lives on the HUD; finds the sticks and
    /// the buttons under it once, remembers where the builder put them, and from then on only
    /// ever moves them relative to that -- so turning left-handed off puts them back exactly.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ControlLayout : MonoBehaviour
    {
        [Tooltip("The touch controls. Found under this object when empty.")]
        public List<RectTransform> controls = new List<RectTransform>();

        struct Home
        {
            public Vector2 min, max, pivot, pos;
            public Vector3 scale;
        }

        readonly List<Home> _home = new List<Home>();
        readonly List<CanvasGroup> _groups = new List<CanvasGroup>();

        void Awake()
        {
            if (controls.Count == 0) Find();
            foreach (RectTransform rt in controls)
            {
                _home.Add(new Home
                {
                    min = rt.anchorMin, max = rt.anchorMax, pivot = rt.pivot,
                    pos = rt.anchoredPosition, scale = rt.localScale,
                });
                CanvasGroup g = rt.GetComponent<CanvasGroup>();
                _groups.Add(g);
            }
        }

        void OnEnable()
        {
            GameSettings.EnsureLoaded();
            GameSettings.Changed += Apply;
            Apply();
        }

        void OnDisable() => GameSettings.Changed -= Apply;

        void Find()
        {
            foreach (VirtualJoystick j in GetComponentsInChildren<VirtualJoystick>(true))
                controls.Add((RectTransform)j.transform);
            HudView hud = GetComponentInChildren<HudView>(true);
            if (hud == null) hud = GetComponentInParent<HudView>();
            if (hud != null)
                foreach (UnityEngine.UI.Graphic g in new UnityEngine.UI.Graphic[] { hud.aim.ring, hud.action.ring, hud.jump.ring })
                    if (g != null && !controls.Contains(g.rectTransform)) controls.Add(g.rectTransform);
        }

        public void Apply()
        {
            for (int i = 0; i < controls.Count && i < _home.Count; i++)
            {
                RectTransform rt = controls[i];
                if (rt == null) continue;
                Home h = _home[i];
                bool flip = GameSettings.LeftHanded;
                rt.anchorMin = flip ? new Vector2(1f - h.max.x, h.min.y) : h.min;
                rt.anchorMax = flip ? new Vector2(1f - h.min.x, h.max.y) : h.max;
                rt.pivot = flip ? new Vector2(1f - h.pivot.x, h.pivot.y) : h.pivot;
                rt.anchoredPosition = flip ? new Vector2(-h.pos.x, h.pos.y) : h.pos;
                rt.localScale = h.scale * GameSettings.ControlScale;

                // Through a CanvasGroup the installer put on the control, never through the
                // graphics: HudView animates their colours every frame for press feedback.
                CanvasGroup g = _groups[i];
                if (g != null) g.alpha = GameSettings.ControlOpacity;
            }
        }
    }
}
