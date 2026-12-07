using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The arena's loading screen: its picture, its name, who you are about to meet, a tip
    /// and the real load. It takes over from the search once an opponent is found -- after
    /// the gate has started to rise, so the walk out of the cell is still seen -- and the
    /// screen fade hands it to the arena.
    ///
    /// It reads <see cref="MatchSearch"/> and <see cref="MenuDirector"/> and nothing reads
    /// it, so it can be deleted from the scene and the match still loads.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LoadingScreen : MonoBehaviour
    {
        public UiArt art;
        [Tooltip("Found in the scene when empty.")]
        public MatchSearch search;
        [Tooltip("Found in the scene when empty.")]
        public MenuDirector director;
        [Tooltip("Found at runtime when empty.")]
        public PlayerProgress progress;

        [Header("Parts")]
        public CanvasGroup group;
        public Image picture;
        public TMP_Text arenaName;
        public TMP_Text phase;
        public TMP_Text percent;
        public RectTransform barFill;
        public TMP_Text tip;
        public TMP_Text you;
        public TMP_Text youTrophies;
        public Image youRank;
        public TMP_Text them;
        public TMP_Text themTrophies;
        public RectTransform versus;

        [Header("Timing")]
        [Tooltip("Seconds after the opponent is found before this covers the gate.")]
        [Range(0f, 3f)] public float coverAfter = 0.8f;
        [Range(0.05f, 1f)] public float fadeSeconds = 0.3f;
        [Range(2f, 12f)] public float tipSeconds = 5f;

        float _since = -1f, _shown, _tipAt;
        int _tip;
        string _arena;

        void Awake()
        {
            if (search == null) search = FindFirstObjectByType<MatchSearch>(FindObjectsInactive.Include);
            if (director == null) director = FindFirstObjectByType<MenuDirector>(FindObjectsInactive.Include);
            Hide();
        }

        void Hide()
        {
            _since = -1f;
            _shown = 0f;
            _arena = null;
            if (group != null)
            {
                group.alpha = 0f;
                group.blocksRaycasts = false;
            }
        }

        void Update()
        {
            bool going = search != null && (search.phase == SearchPhase.Found || search.phase == SearchPhase.Loading
                                            || search.phase == SearchPhase.Waiting || search.phase == SearchPhase.Starting);
            if (!going)
            {
                if (_since >= 0f) Hide();
                return;
            }

            if (_since < 0f)
            {
                _since = 0f;
                Fill();
            }
            _since += Time.unscaledDeltaTime;

            if (_since >= coverAfter && fadeSeconds > 0f)
                _shown = Mathf.MoveTowards(_shown, 1f, Time.unscaledDeltaTime / fadeSeconds);
            if (group != null)
            {
                group.alpha = _shown;
                group.blocksRaycasts = _shown > 0.5f;
            }

            // The arena is known once the seed is: show it as soon as the director has it.
            if (director != null && _arena != director.SceneToLoad) ShowArena();

            float load = director != null ? director.LoadProgress : 0f;
            if (barFill != null) barFill.anchorMax = new Vector2(Mathf.Clamp01(load), 1f);
            if (percent != null) percent.text = Mathf.RoundToInt(load * 100f) + "%";
            if (phase != null)
                phase.text = search.phase switch
                {
                    SearchPhase.Found => Loc.T("OPPONENT FOUND"),
                    SearchPhase.Waiting => Loc.F("WAITING FOR {0}", Them()),
                    SearchPhase.Starting => Loc.T("THE GATE IS OPEN"),
                    _ => Loc.T("LOADING THE ARENA"),
                };

            if (versus != null)
            {
                // A slow breath on the VS stamp, so a long wait is not a frozen frame.
                float s = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 2.4f);
                versus.localScale = new Vector3(s, s, 1f);
            }

            if (tip != null && search.tips != null && search.tips.Length > 0 && Time.unscaledTime >= _tipAt)
            {
                _tip = (_tip + 1) % search.tips.Length;
                tip.text = Loc.T(search.tips[_tip]);
                _tipAt = Time.unscaledTime + tipSeconds;
            }
        }

        string Them()
        {
            string n = search != null ? search.Opponent.OpponentName : null;
            return string.IsNullOrEmpty(n) ? Loc.T("THE OTHER RUNNER") : n.ToUpperInvariant();
        }

        void Fill()
        {
            PlayerProgress p = progress != null ? progress : PlayerProgress.Instance;
            if (you != null) you.text = p != null ? p.playerName : "RUNNER";
            if (youTrophies != null) youTrophies.text = p != null ? p.trophies.ToString("N0") : "0";
            if (youRank != null && art != null && p != null) youRank.sprite = art.Get(RewardArt.RankKey(p.Rank));

            MatchFound f = search != null ? search.Opponent : default;
            if (them != null) them.text = string.IsNullOrEmpty(f.OpponentName) ? "RUNNER" : f.OpponentName;
            // The opponent's trophies are not sent, only their rating: say what it is near.
            if (themTrophies != null)
                themTrophies.text = f.OpponentRating > 0 ? "~" + Trophies.Target(f.OpponentRating).ToString("N0") : "";

            _tip = search != null && search.tips != null && search.tips.Length > 0
                ? Random.Range(0, search.tips.Length) : 0;
            _tipAt = 0f;
        }

        void ShowArena()
        {
            _arena = director.SceneToLoad;
            if (arenaName != null) arenaName.text = Loc.T(director.SceneShown ?? "").ToUpperInvariant();
            if (picture != null && art != null)
            {
                Sprite s = art.Get("loading." + _arena);
                if (s == null) s = art.Get("bg.hall");
                picture.sprite = s;
                AspectRatioFitter fit = picture.GetComponent<AspectRatioFitter>();
                if (fit != null && s != null) fit.aspectRatio = s.rect.width / s.rect.height;
            }
        }
    }
}
