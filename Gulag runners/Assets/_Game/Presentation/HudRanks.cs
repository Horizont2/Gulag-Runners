using GulagRunners.Meta;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The rank patch beside each health bar: this phone's player from the save, the other
    /// from the rating the pairing brought (shown as the rank those trophies would be). Sits
    /// on the HUD; the installer builds the two images and hands them over.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HudRanks : MonoBehaviour
    {
        public UiArt art;
        public HudView view;
        [Tooltip("The patch beside player one's bar (the left one).")]
        public Image left;
        [Tooltip("The patch beside player two's bar (the right one).")]
        public Image right;

        float _next;

        void Update()
        {
            if (Time.unscaledTime < _next || art == null) return;
            _next = Time.unscaledTime + 0.5f;

            int me = view != null ? view.localPlayer : 0;
            PlayerProgress p = PlayerProgress.Instance;
            Sprite mine = p != null ? art.Get(RewardArt.RankKey(p.Rank)) : null;

            double rating = MatchHandover.Current.OpponentRating;
            Sprite theirs = rating > 0 ? art.Get(RewardArt.RankKey(Trophies.RankOf(Trophies.Target(rating)))) : null;

            Show(me == 0 ? left : right, mine);
            Show(me == 0 ? right : left, theirs);
        }

        static void Show(Image img, Sprite s)
        {
            if (img == null) return;
            img.sprite = s;
            img.enabled = s != null;
        }
    }
}
