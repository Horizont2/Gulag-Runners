using System.Collections;
using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The trophy road screen. Built whole in the editor by the UI pack installer -- all fifty
    /// tiers, both rows -- so nothing here creates anything: it reads the save and the road and
    /// sets what is already there.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrophyRoadScreen : MonoBehaviour
    {
        [Header("Data")]
        public TrophyRoad road;
        public CosmeticCatalogue catalogue;
        public UiArt art;
        [Tooltip("Plays the road's crates as they are opened. Optional.")]
        public CrateReveal reveal;
        [Tooltip("Found at runtime when empty.")]
        public PlayerProgress progress;

        [Header("Frame")]
        public CanvasGroup group;
        public RectTransform sheet;

        [Header("Rank")]
        public Image rankEmblem;
        public TMP_Text rankName;
        public TMP_Text trophies;
        public Image rankFill;
        public TMP_Text rankProgress;
        public TMP_Text nextRank;
        public NameplateView nameplate;

        [Header("Premium")]
        public GameObject premiumOffer;
        public GameObject premiumOwned;
        public TMP_Text premiumPrice;

        [Header("Road")]
        public ScrollRect scroll;
        public RectTransform content;
        public RoadTierView[] tiers = new RoadTierView[0];
        public RectTransform progressFill;
        public RectTransform youMarker;
        public TMP_Text youText;
        public float lineStartX;
        public float firstColumnX;
        public float columnStep = 224f;

        [Header("Footer")]
        public GameObject claimAll;
        public TMP_Text claimAllLabel;
        public TMP_Text toast;
        public TMP_Text gold;
        public TMP_Text crystals;

        Coroutine _fade, _toast;

        PlayerProgress P => progress != null ? progress : progress = PlayerProgress.Instance;

        public void Open()
        {
            gameObject.SetActive(true);
            Refresh();
            ScrollToReached();
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(Fade(true));
        }

        public void Close()
        {
            if (!gameObject.activeInHierarchy) return;
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(Fade(false));
        }

        void OnEnable() => Refresh();

        public void Refresh()
        {
            PlayerProgress p = P;
            if (p == null || road == null) return;
            int best = p.bestTrophies, now = p.trophies;
            Rank rank = Trophies.RankOf(now);

            if (rankEmblem != null) rankEmblem.sprite = art != null ? art.Get(RewardArt.RankKey(rank)) : null;
            if (rankName != null) rankName.text = Trophies.Name(now).ToUpperInvariant();
            if (trophies != null) trophies.text = now.ToString("N0");
            if (rankFill != null) rankFill.fillAmount = (float)Trophies.Progress(now);
            if (rankProgress != null)
                rankProgress.text = rank == Rank.Champion
                    ? Loc.T("CHAMPION")
                    : $"{now:N0} / {Trophies.Floors[(int)rank + 1]:N0}";
            if (nextRank != null)
                nextRank.text = rank == Rank.Champion
                    ? Loc.T("THE TOP OF THE YARD")
                    : Loc.F("NEXT: {0}", Loc.T(((Rank)((int)rank + 1)).ToString()).ToUpperInvariant());
            if (nameplate != null) nameplate.Show(p, catalogue, art);
            if (gold != null) gold.text = p.gold.ToString("N0");
            if (crystals != null) crystals.text = p.crystals.ToString("N0");

            if (premiumOffer != null) premiumOffer.SetActive(!p.hasRoadPremium);
            if (premiumOwned != null) premiumOwned.SetActive(p.hasRoadPremium);
            if (premiumPrice != null) premiumPrice.text = road.premiumCrystals.ToString("N0");

            for (int i = 0; i < tiers.Length; i++)
            {
                RoadTierView v = tiers[i];
                RoadTier t = road.At(i);
                if (v == null || t == null) continue;
                bool reached = best >= t.trophies;
                bool next = !reached && (i == 0 || best >= road.At(i - 1).trophies);
                v.trophies.text = t.trophies.ToString("N0");
                v.dot.sprite = art.Get(reached ? "dot.reached" : next ? "dot.next" : "dot.locked");
                Draw(v.free, i, Lane.Free, t, best, p);
                Draw(v.premium, i, Lane.Premium, t, best, p);

                int floor = System.Array.IndexOf(Trophies.Floors, t.trophies);
                if (v.rankFlag != null) v.rankFlag.SetActive(floor > 0);
                if (floor > 0)
                {
                    if (v.rankEmblem != null) v.rankEmblem.sprite = art.Get(RewardArt.RankKey((Rank)floor));
                    if (v.rankName != null) v.rankName.text = Loc.T(((Rank)floor).ToString()).ToUpperInvariant();
                }
            }

            PlaceLine(best);

            int waiting = p.RoadWaiting(road);
            if (claimAll != null) claimAll.SetActive(waiting > 1);
            if (claimAllLabel != null) claimAllLabel.text = Loc.F("CLAIM ALL ({0})", waiting);
        }

        void Draw(RewardCardView card, int i, Lane lane, RoadTier t, int best, PlayerProgress p)
        {
            if (card == null) return;
            ulong mask = lane == Lane.Premium ? p.roadPremium : p.roadFree;
            RewardCardView.State s =
                Road.IsClaimed(mask, i) ? RewardCardView.State.Claimed :
                best < t.trophies ? RewardCardView.State.NotReached :
                lane == Lane.Premium && !p.hasRoadPremium ? RewardCardView.State.NeedsPremium :
                RewardCardView.State.Claimable;
            card.Show(RewardArt.Look(TrophyRoad.Of(t, lane), catalogue, art), s, art);
        }

        float XFor(int best)
        {
            int n = road != null ? road.Count : 0;
            if (n == 0) return lineStartX;
            RoadTier first = road.At(0);
            if (best <= first.trophies)
                return Mathf.Lerp(lineStartX, firstColumnX, first.trophies > 0 ? best / (float)first.trophies : 1f);
            for (int i = 1; i < n; i++)
            {
                RoadTier a = road.At(i - 1), b = road.At(i);
                if (best <= b.trophies)
                    return firstColumnX + columnStep * (i - 1 + (best - a.trophies) / (float)Mathf.Max(1, b.trophies - a.trophies));
            }
            return firstColumnX + columnStep * (n - 1);
        }

        void PlaceLine(int best)
        {
            float x = XFor(best);
            if (progressFill != null)
                progressFill.sizeDelta = new Vector2(Mathf.Max(0f, x - lineStartX), progressFill.sizeDelta.y);
            if (youMarker != null)
                youMarker.anchoredPosition = new Vector2(x, youMarker.anchoredPosition.y);
            if (youText != null && P != null) youText.text = Loc.F("BEST {0:N0}", P.bestTrophies);
        }

        void ScrollToReached()
        {
            if (scroll == null || content == null || P == null) return;
            Canvas.ForceUpdateCanvases();
            float view = ((RectTransform)scroll.viewport).rect.width;
            float span = content.rect.width - view;
            if (span <= 0f) return;
            float x = XFor(P.bestTrophies) - view * 0.4f;
            scroll.horizontalNormalizedPosition = Mathf.Clamp01(x / span);
        }

        // ------------------------------------------------------------------ actions

        public void Press(RewardCardView card)
        {
            PlayerProgress p = P;
            if (p == null || card == null) return;
            switch (card.Current)
            {
                case RewardCardView.State.Claimable:
                    RoadReward r = TrophyRoad.Of(road.At(card.tier), card.lane);
                    if (p.ClaimRoad(road, catalogue, card.tier, card.lane) == Claim.Claimed)
                    {
                        Say(r != null && r.kind == RewardKind.Gold ? Loc.F("+{0:N0} GOLD", r.amount)
                            : r != null && r.kind == RewardKind.Crystals ? Loc.F("+{0:N0} CRYSTALS", r.amount)
                            : r != null && r.kind == RewardKind.Crate ? Loc.F("OPENING {0}", RewardArt.Look(r, catalogue, art).name)
                            : Loc.F("NEW: {0}", RewardArt.Look(r, catalogue, art).name));
                        StartCoroutine(Pop(card.transform));
                        if (reveal != null) reveal.Show(p.lastDraws);
                    }
                    break;
                case RewardCardView.State.NeedsPremium:
                    Say(Loc.T("UNLOCK THE PREMIUM ROAD FIRST"));
                    break;
                case RewardCardView.State.NotReached:
                    Say(Loc.F("REACH {0:N0} TROPHIES", road.At(card.tier).trophies));
                    break;
            }
            Refresh();
        }

        public void ClaimAll()
        {
            PlayerProgress p = P;
            if (p == null) return;
            int n = p.ClaimAllRoad(road, catalogue);
            if (n > 0) Say(Loc.F("{0} REWARDS CLAIMED", n));
            if (reveal != null) reveal.Show(p.lastDraws);
            Refresh();
        }

        public void Unlock()
        {
            PlayerProgress p = P;
            if (p == null) return;
            switch (p.UnlockRoadPremium(road))
            {
                case Claim.Unlocked: Say(Loc.T("PREMIUM ROAD UNLOCKED")); break;
                case Claim.NotEnoughCrystals: Say(Loc.F("NEEDS {0:N0} CRYSTALS", road.premiumCrystals)); break;
            }
            Refresh();
        }

        // ------------------------------------------------------------------ motion

        void Say(string what)
        {
            if (toast == null) return;
            if (_toast != null) StopCoroutine(_toast);
            _toast = StartCoroutine(Toast(what));
        }

        IEnumerator Toast(string what)
        {
            toast.text = what;
            toast.gameObject.SetActive(true);
            RectTransform rt = toast.rectTransform;
            Vector2 home = rt.anchoredPosition;
            for (float t = 0f; t < 1.8f; t += Time.unscaledDeltaTime)
            {
                float a = t < 0.15f ? t / 0.15f : t > 1.4f ? 1f - (t - 1.4f) / 0.4f : 1f;
                toast.alpha = a;
                rt.anchoredPosition = home + new Vector2(0f, 14f * Mathf.Min(1f, t / 0.25f));
                yield return null;
            }
            rt.anchoredPosition = home;
            toast.gameObject.SetActive(false);
        }

        static IEnumerator Pop(Transform t)
        {
            for (float k = 0f; k < 0.28f; k += Time.unscaledDeltaTime)
            {
                float u = k / 0.28f;
                t.localScale = Vector3.one * (1f + 0.14f * Mathf.Sin(u * Mathf.PI) * (1f - u * 0.4f));
                yield return null;
            }
            t.localScale = Vector3.one;
        }

        IEnumerator Fade(bool open)
        {
            if (group == null) { if (!open) gameObject.SetActive(false); yield break; }
            group.blocksRaycasts = open;
            float from = group.alpha, to = open ? 1f : 0f;
            for (float t = 0f; t < 0.22f; t += Time.unscaledDeltaTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / 0.22f);
                group.alpha = Mathf.Lerp(from, to, u);
                if (sheet != null) sheet.localScale = Vector3.one * Mathf.Lerp(open ? 0.96f : 1f, open ? 1f : 0.96f, u);
                yield return null;
            }
            group.alpha = to;
            if (sheet != null) sheet.localScale = Vector3.one;
            if (!open) gameObject.SetActive(false);
        }
    }
}
