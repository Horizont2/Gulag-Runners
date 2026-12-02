using System.Collections;
using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The trophies on the result screen: the count runs from where the match started to
    /// where it ended, the insignia changes as it crosses a rank, and a stamp says so. Lives
    /// on the result panel and plays every time the panel comes up.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrophyResult : MonoBehaviour
    {
        public UiArt art;
        [Tooltip("Found at runtime when empty.")]
        public PlayerProgress progress;

        public Image rank;
        public TMP_Text count;
        public TMP_Text change;
        public TMP_Text rankName;
        public RectTransform stamp;
        public TMP_Text stampText;

        [Range(0.1f, 3f)] public float countSeconds = 1.1f;
        [Range(0f, 2f)] public float delay = 0.45f;

        void OnEnable()
        {
            PlayerProgress p = progress != null ? progress : PlayerProgress.Instance;
            if (stamp != null) stamp.gameObject.SetActive(false);
            if (p == null) return;
            StopAllCoroutines();
            StartCoroutine(Play(p));
        }

        IEnumerator Play(PlayerProgress p)
        {
            int after = p.trophies;
            int delta = p.lastWasRanked ? p.lastTrophyChange : 0;
            int before = after - delta;
            Show(before);
            if (change != null)
            {
                change.text = !p.lastWasRanked ? "TRAINING" : delta > 0 ? "+" + delta : delta < 0 ? "−" + (-delta) : "±0";
                change.color = !p.lastWasRanked || delta == 0 ? Colour("muted", Color.grey)
                             : delta > 0 ? Colour("claimed", Color.green) : Colour("danger", Color.red);
            }
            for (float t = 0f; t < delay; t += Time.unscaledDeltaTime) yield return null;

            Rank from = Trophies.RankOf(before);
            for (float t = 0f; t < countSeconds && delta != 0; t += Time.unscaledDeltaTime)
            {
                float u = 1f - Mathf.Pow(1f - t / countSeconds, 3f);
                Show(Mathf.RoundToInt(Mathf.Lerp(before, after, u)));
                yield return null;
            }
            Show(after);

            Rank to = Trophies.RankOf(after);
            if (to != from && stamp != null)
            {
                if (stampText != null) stampText.text = to > from ? "RANK UP" : "RANK DOWN";
                stamp.gameObject.SetActive(true);
                for (float t = 0f; t < 0.22f; t += Time.unscaledDeltaTime)
                {
                    float u = t / 0.22f;
                    stamp.localScale = Vector3.one * Mathf.Lerp(1.8f, 1f, u * u);
                    yield return null;
                }
                stamp.localScale = Vector3.one;
            }
        }

        void Show(int trophies)
        {
            if (count != null) count.text = trophies.ToString("N0");
            if (rankName != null) rankName.text = Trophies.Name(trophies).ToUpperInvariant();
            if (rank != null && art != null)
            {
                Sprite s = art.Get(RewardArt.RankKey(Trophies.RankOf(trophies)));
                if (s != null) rank.sprite = s;
            }
        }

        Color Colour(string key, Color fallback) => art != null ? art.Colour(key, fallback) : fallback;
    }
}
