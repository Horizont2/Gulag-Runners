using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The search for an opponent, drawn. MatchSearch decides everything and says it through
    /// its events; this shows it: the phase, the detail line, the bar (the net widening while
    /// searching, the real load after), a clock, a ring of nuts lighting in turn while
    /// nothing is found, the tips, and the way out while there still is one.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SearchScreen : MonoBehaviour
    {
        public UiArt art;
        public MatchSearch search;

        [Header("Parts")]
        public CanvasGroup group;
        public TMP_Text phase;
        public TMP_Text detail;
        public TMP_Text tip;
        public TMP_Text clock;
        public RectTransform barFill;
        public Image[] ring = new Image[0];
        public GameObject cancel;

        float _want, _bar, _shown;

        void Awake()
        {
            if (group != null)
            {
                group.alpha = 0f;
                group.blocksRaycasts = false;
            }
        }

        // ------------------------------------------------------------------ MatchSearch's events

        public void Shown(bool on) => _want = on ? 1f : 0f;
        public void Phase(string s) { if (phase != null) phase.text = s; }
        public void Detail(string s) { if (detail != null) detail.text = s; }
        public void Tip(string s) { if (tip != null) tip.text = s; }
        public void Bar(float f) => _bar = Mathf.Clamp01(f);

        public void Cancel()
        {
            if (search != null) search.Cancel();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _shown = Mathf.MoveTowards(_shown, _want, dt / 0.25f);
            if (group != null)
            {
                group.alpha = _shown;
                group.blocksRaycasts = _shown > 0.5f;
            }
            if (_shown <= 0f) return;

            if (barFill != null)
            {
                float now = Mathf.MoveTowards(barFill.anchorMax.x, _bar, dt * 1.5f);
                barFill.anchorMax = new Vector2(now, 1f);
            }

            float t = search != null ? search.elapsed : 0f;
            if (clock != null) clock.text = $"{(int)t / 60}:{(int)t % 60:00}";

            bool looking = search == null || search.phase == SearchPhase.Searching;
            if (cancel != null)
                cancel.SetActive(search != null && (search.phase == SearchPhase.Searching || search.phase == SearchPhase.Found));

            // The ring: one nut lit and walking round while nobody is found; all lit once someone is.
            for (int i = 0; i < ring.Length; i++)
            {
                if (ring[i] == null) continue;
                float k = looking ? Mathf.Repeat(Time.unscaledTime * 1.6f - i / (float)ring.Length, 1f) : 1f;
                bool lit = !looking || k > 0.85f;
                ring[i].sprite = art != null ? art.Get(lit ? "dot.reached" : "dot.locked") : ring[i].sprite;
                float s = lit && looking ? 1.15f : 1f;
                ring[i].rectTransform.localScale = new Vector3(s, s, 1f);
            }
        }
    }
}
