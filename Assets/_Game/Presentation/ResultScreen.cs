using System.Collections;
using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The end of a match, played as a sequence rather than shown as a page: the stamp slams
    /// down and the frame jolts, the score and the round marks fill in, the trophies run to
    /// their new number (and stamp RANK UP when they cross one), the gold arrives line by
    /// line, and only then the buttons. A tap skips straight to the end.
    ///
    /// Built in the editor by the HUD pack installer on the arena's result panel; started by
    /// MatchResultView.Shown, so the decision of when the match is over stays there.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResultScreen : MonoBehaviour
    {
        [Header("Wiring")]
        public UiArt art;
        public MatchState match;
        public MatchRecorder recorder;
        [Tooltip("Found at runtime when empty.")]
        public PlayerProgress progress;

        [Header("Frame")]
        public CanvasGroup group;
        public RectTransform shake;

        [Header("Headline")]
        public Image stamp;
        public TMP_Text score;
        public TMP_Text youName;
        public TMP_Text themName;
        public Image[] youPips = new Image[0];
        public Image[] themPips = new Image[0];

        [Header("Trophies")]
        public RectTransform trophyBlock;
        public Image rank;
        public TMP_Text rankName;
        public TMP_Text trophies;
        public TMP_Text delta;
        public RectTransform rankFill;
        public TMP_Text toNext;
        public Image rankStamp;

        [Header("Gold")]
        public RectTransform goldBlock;
        public RectTransform[] rows = new RectTransform[0];
        public TMP_Text[] rowLabel = new TMP_Text[0];
        public TMP_Text[] rowAmount = new TMP_Text[0];
        public TMP_Text total;
        public TMP_Text contracts;

        [Header("Way out")]
        public GameObject roadNudge;
        public TMP_Text roadText;
        public TrophyRoad road;
        public RectTransform buttons;

        [Header("Timing")]
        [Range(0.3f, 3f)] public float countSeconds = 1.1f;

        bool _skip;
        Coroutine _run;

        PlayerProgress P => progress != null ? progress : PlayerProgress.Instance;

        /// <summary>Wired to MatchResultView.Shown: the winner's index, or -1 for a draw.</summary>
        public void Play(int winner)
        {
            gameObject.SetActive(true);
            if (_run != null) StopCoroutine(_run);
            _run = StartCoroutine(Sequence(winner));
        }

        /// <summary>A tap anywhere: everything to its final state at once.</summary>
        public void Skip() => _skip = true;

        /// <summary>Wired to MatchResultView.Hidden.</summary>
        public void Hide()
        {
            if (_run != null) StopCoroutine(_run);
            _run = null;
            if (group != null) group.alpha = 0f;
        }

        // ------------------------------------------------------------------ the sequence

        IEnumerator Sequence(int winner)
        {
            _skip = false;
            int me = match != null ? match.LocalSide : 0;
            bool won = winner == me, draw = winner < 0 || winner > 1;
            PlayerProgress p = P;
            bool ranked = p != null && p.lastWasRanked;
            int after = p != null ? p.trophies : 0;
            int change = ranked ? p.lastTrophyChange : 0;
            int before = after - change;
            Reward pay = recorder != null ? recorder.LastReward : default;

            Prepare(winner, me, won, draw, ranked, before, change, pay);

            // 1. The room goes dark.
            yield return Over(0.18f, u => group.alpha = u);

            // 2. The stamp comes down, and the frame takes the blow.
            stamp.gameObject.SetActive(true);
            yield return Over(0.2f, u =>
            {
                float s = u < 0.75f ? Mathf.Lerp(2.6f, 0.92f, Ease(u / 0.75f)) : Mathf.Lerp(0.92f, 1f, (u - 0.75f) / 0.25f);
                stamp.rectTransform.localScale = new Vector3(s, s, 1f);
                stamp.color = new Color(1f, 1f, 1f, Mathf.Clamp01(u * 3f));
            });
            yield return Jolt(won ? 16f : 10f, 0.2f);

            // 3. Who and how: the names, the score, the round marks one by one.
            yield return Over(0.18f, u => Pop(score.rectTransform, u));
            int mine = match != null ? match.Wins(me) : 0, theirs = match != null ? match.Wins(1 - me) : 0;
            for (int i = 0; i < Mathf.Max(youPips.Length, themPips.Length); i++)
            {
                if (i < youPips.Length && i < mine) Mark(youPips[i], true);
                if (i < themPips.Length && i < theirs) Mark(themPips[i], false);
                if (!_skip) yield return Wait(0.09f);
            }

            // 4. The trophies run, and the rank changes on the way if it does.
            yield return Over(0.22f, u => Slide(trophyBlock, u, -80f));
            Rank from = Trophies.RankOf(before);
            yield return Over(countSeconds, u =>
            {
                int now = Mathf.RoundToInt(Mathf.Lerp(before, after, 1f - Mathf.Pow(1f - u, 3f)));
                ShowTrophies(now);
            });
            ShowTrophies(after);
            if (ranked)
            {
                yield return Over(0.16f, u => Pop(delta.rectTransform, u));
                Rank to = Trophies.RankOf(after);
                if (to != from && rankStamp != null)
                {
                    rankStamp.sprite = art.Get(to > from ? "stamp.rankup" : "stamp.rankdown");
                    rankStamp.gameObject.SetActive(true);
                    yield return Over(0.18f, u =>
                    {
                        float s = Mathf.Lerp(2.2f, 1f, Ease(u));
                        rankStamp.rectTransform.localScale = new Vector3(s, s, 1f);
                    });
                    yield return Jolt(8f, 0.14f);
                }
            }

            // 5. The gold, line by line, and the total running beside it.
            yield return Over(0.2f, u => Slide(goldBlock, u, 80f));
            int sum = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                if (!rows[i].gameObject.activeSelf) continue;
                int value = Amount(i, pay), start = sum;
                sum += value;
                RectTransform r = rows[i];
                TMP_Text a = rowAmount[i];
                yield return Over(0.26f, u =>
                {
                    Slide(r, u, 40f);
                    a.text = "+" + Mathf.RoundToInt(value * u);
                    total.text = (start + Mathf.RoundToInt(value * u)).ToString("N0");
                });
            }
            total.text = pay.Total.ToString("N0");

            // 6. Somewhere to go next.
            if (roadNudge != null && roadNudge.activeSelf)
                yield return Over(0.2f, u => Pop((RectTransform)roadNudge.transform, u));
            yield return Over(0.22f, u =>
            {
                buttons.anchoredPosition = new Vector2(buttons.anchoredPosition.x, Mathf.Lerp(-40f, 0f, Ease(u)) + _buttonsHome);
                CanvasGroup g = buttons.GetComponent<CanvasGroup>();
                if (g != null) g.alpha = u;
            });
            CanvasGroup bg = buttons.GetComponent<CanvasGroup>();
            if (bg != null) bg.blocksRaycasts = true;
            _run = null;
        }

        float _buttonsHome;

        void Prepare(int winner, int me, bool won, bool draw, bool ranked, int before, int change, Reward pay)
        {
            group.alpha = 0f;
            stamp.sprite = art.Get(draw ? "stamp.draw" : won ? "stamp.victory" : "stamp.defeat");
            stamp.gameObject.SetActive(false);

            string mine = P != null ? P.playerName : Loc.T("YOU");
            string theirs = MatchHandover.Current.OpponentName;
            youName.text = (mine ?? Loc.T("YOU")).ToUpperInvariant();
            themName.text = string.IsNullOrEmpty(theirs) ? "RUNNER" : theirs.ToUpperInvariant();
            score.text = $"{(match != null ? match.Wins(me) : 0)}  —  {(match != null ? match.Wins(1 - me) : 0)}";
            score.rectTransform.localScale = Vector3.zero;

            int need = match != null ? Mathf.Max(1, match.roundsToWin) : 2;
            for (int i = 0; i < youPips.Length; i++) { youPips[i].gameObject.SetActive(i < need); Unmark(youPips[i]); }
            for (int i = 0; i < themPips.Length; i++) { themPips[i].gameObject.SetActive(i < need); Unmark(themPips[i]); }

            Hidden(trophyBlock);
            ShowTrophies(before);
            delta.text = !ranked ? Loc.T(MatchHandover.Current.Friendly ? "FRIENDLY" : "TRAINING") : change > 0 ? "+" + change : change < 0 ? "−" + (-change) : "±0";
            delta.color = !ranked || change == 0 ? art.Colour("muted", Color.grey)
                        // Brass, not green: the arena keeps green for the poison and nothing else.
                        : change > 0 ? art.Colour("brass", Color.yellow) : art.Colour("danger", Color.red);
            delta.rectTransform.localScale = Vector3.zero;
            if (rankStamp != null) rankStamp.gameObject.SetActive(false);

            Hidden(goldBlock);
            string[] labels = { "MATCH PLAYED", "WIN", "FIRST MATCH TODAY", "CONTRACTS DONE", "WEEKLY STREAK" };
            for (int i = 0; i < rows.Length && i < labels.Length; i++)
            {
                int value = Amount(i, pay);
                rows[i].gameObject.SetActive(value > 0);
                rowLabel[i].text = Loc.T(labels[i]);
                rowAmount[i].text = "+0";
                Hidden(rows[i]);
            }
            total.text = "0";
            if (contracts != null && P != null) contracts.text = Loc.F("CONTRACTS {0}/{1}", P.dailiesDone, Purse.DailiesPerDay);

            int waiting = P != null && road != null ? P.RoadWaiting(road) : 0;
            if (roadNudge != null)
            {
                roadNudge.SetActive(waiting > 0);
                roadNudge.transform.localScale = Vector3.zero;
                if (roadText != null)
                    roadText.text = waiting == 1 ? Loc.T("A REWARD IS WAITING ON THE TROPHY ROAD")
                                                 : Loc.F("{0} REWARDS ARE WAITING ON THE TROPHY ROAD", waiting);
            }

            if (_buttonsHome == 0f) _buttonsHome = buttons.anchoredPosition.y;
            buttons.anchoredPosition = new Vector2(buttons.anchoredPosition.x, _buttonsHome - 40f);
            CanvasGroup g = buttons.GetComponent<CanvasGroup>();
            if (g != null) { g.alpha = 0f; g.blocksRaycasts = false; }
        }

        static int Amount(int row, Reward pay) => row switch
        {
            0 => pay.Played,
            1 => pay.Won,
            2 => pay.FirstToday,
            3 => pay.Dailies,
            _ => pay.WeeklyStreak,
        };

        void ShowTrophies(int value)
        {
            Rank r = Trophies.RankOf(value);
            trophies.text = value.ToString("N0");
            rankName.text = Trophies.Name(value).ToUpperInvariant();
            Sprite s = art.Get(RewardArt.RankKey(r));
            if (s != null) rank.sprite = s;
            if (rankFill != null) rankFill.anchorMax = new Vector2(Mathf.Clamp01((float)Trophies.Progress(value)), 1f);
            if (toNext != null)
                toNext.text = r == Rank.Champion ? Loc.T("THE TOP OF THE YARD")
                    : Loc.F("{0:N0} TO {1}", Trophies.ToNextRank(value),
                            Loc.T(((Rank)((int)r + 1)).ToString()).ToUpperInvariant());
        }

        void Mark(Image pip, bool mine)
        {
            pip.sprite = art.Get("dot.reached");
            pip.color = mine ? Color.white : art.Colour("danger", Color.red);
            StartCoroutine(Over(0.14f, u => Pop(pip.rectTransform, u)));
        }

        void Unmark(Image pip)
        {
            pip.sprite = art.Get("dot.locked");
            pip.color = Color.white;
            pip.rectTransform.localScale = Vector3.one;
        }

        // ------------------------------------------------------------------ motion

        static float Ease(float u) => 1f - Mathf.Pow(1f - Mathf.Clamp01(u), 3f);

        static void Pop(RectTransform rt, float u)
        {
            float s = u < 0.7f ? Mathf.Lerp(0.4f, 1.12f, u / 0.7f) : Mathf.Lerp(1.12f, 1f, (u - 0.7f) / 0.3f);
            rt.localScale = new Vector3(s, s, 1f);
        }

        static void Hidden(RectTransform rt)
        {
            CanvasGroup g = rt.GetComponent<CanvasGroup>();
            if (g != null) g.alpha = 0f;
        }

        static void Slide(RectTransform rt, float u, float from)
        {
            CanvasGroup g = rt.GetComponent<CanvasGroup>();
            if (g != null) g.alpha = u;
            // The block holds still and its one child ("Inner") slides, so a layout above
            // the block is never fought.
            Transform child = rt.childCount > 0 ? rt.GetChild(0) : null;
            if (child != null) child.localPosition = new Vector3(from * (1f - Ease(u)), child.localPosition.y, 0f);
        }

        IEnumerator Jolt(float amplitude, float seconds)
        {
            if (shake == null || _skip) yield break;
            Vector2 home = shake.anchoredPosition;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = amplitude * (1f - t / seconds);
                shake.anchoredPosition = home + new Vector2(Random.Range(-k, k), Random.Range(-k, k));
                yield return null;
            }
            shake.anchoredPosition = home;
        }

        IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds && !_skip; t += Time.unscaledDeltaTime) yield return null;
        }

        /// <summary>Runs `step` from 0 to 1 over the time given -- or straight to 1 once skipped.</summary>
        IEnumerator Over(float seconds, System.Action<float> step)
        {
            for (float t = 0f; t < seconds && !_skip; t += Time.unscaledDeltaTime)
            {
                step(t / seconds);
                yield return null;
            }
            step(1f);
        }
    }
}
