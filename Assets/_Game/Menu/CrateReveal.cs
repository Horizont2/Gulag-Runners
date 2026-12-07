using System.Collections;
using System.Collections.Generic;
using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// A crate opening: the crate shakes harder and harder, the screen flashes the colour of
    /// what is inside, and the card lands with its rarity glowing behind it. Several crates
    /// (the road's "claim all") play one after another. Built in the editor; this only plays.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrateReveal : MonoBehaviour
    {
        public UiArt art;
        public CosmeticCatalogue catalogue;

        [Header("Parts")]
        public CanvasGroup group;
        public RectTransform crate;
        public Image crateIcon;
        public Image flash;
        public RectTransform card;
        public Image glow;
        public Image icon;
        public Image overlay;
        public TMP_Text big;
        public TMP_Text itemName;
        public TMP_Text rarity;
        [Tooltip("Optional. One line under the rarity: what the item changes and who sees it.")]
        public TMP_Text about;
        public Image stripe;
        public RectTransform stamp;
        public TMP_Text stampText;
        public GameObject take;
        public TMP_Text takeLabel;
        public TMP_Text count;

        [Header("Timing")]
        [Range(0.2f, 2f)] public float shakeSeconds = 0.8f;

        readonly Queue<CrateDraw> _queue = new Queue<CrateDraw>();
        int _shown, _total;
        bool _playing, _skip;
        Coroutine _run;

        /// <summary>Plays these draws, one after another. Does nothing for an empty list.</summary>
        public void Show(IList<CrateDraw> draws)
        {
            if (draws == null || draws.Count == 0) return;
            foreach (CrateDraw d in draws) _queue.Enqueue(d);
            _total += draws.Count;
            gameObject.SetActive(true);
            if (!_playing) Next();
        }

        /// <summary>The button under the card: the next crate, or done.</summary>
        public void Take()
        {
            if (_playing) { _skip = true; return; }
            if (_queue.Count > 0) Next();
            else StartCoroutine(Close());
        }

        void Next()
        {
            CrateDraw d = _queue.Dequeue();
            _shown++;
            if (_run != null) StopCoroutine(_run);
            _run = StartCoroutine(Play(d));
        }

        IEnumerator Play(CrateDraw d)
        {
            _playing = true;
            _skip = false;
            Cosmetic item = catalogue != null ? catalogue.Find(d.item) : null;
            bool got = d.result == Sale.Bought && item != null;
            Color tone = RewardArt.RarityColour(got ? (int)item.tier : 0, art);

            if (count != null) count.text = _total > 1 ? $"{_shown} / {_total}" : "";
            if (crateIcon != null && art != null)
            {
                Sprite s = art.Get("icon." + d.crate);
                crateIcon.sprite = s != null ? s : art.Get("icon.chest");
            }
            crate.gameObject.SetActive(true);
            crate.localScale = Vector3.one;
            crate.localRotation = Quaternion.identity;
            card.gameObject.SetActive(false);
            take.SetActive(false);
            if (stamp != null) stamp.gameObject.SetActive(false);
            flash.color = new Color(1f, 1f, 1f, 0f);

            for (float t = 0f; t < 0.2f && group.alpha < 1f; t += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Clamp01(group.alpha + Time.unscaledDeltaTime / 0.2f);
                yield return null;
            }
            group.alpha = 1f;
            group.blocksRaycasts = true;

            // The shake builds: small and slow, then hard and fast, then it gives.
            for (float t = 0f; t < shakeSeconds && !_skip; t += Time.unscaledDeltaTime)
            {
                float u = t / shakeSeconds;
                float amp = Mathf.Lerp(2f, 14f, u * u);
                crate.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.Lerp(18f, 60f, u)) * amp);
                crate.localScale = Vector3.one * (1f + 0.08f * u);
                yield return null;
            }
            crate.gameObject.SetActive(false);

            // The flash is the colour of what is inside: you know before you read it.
            flash.color = new Color(Mathf.Lerp(1f, tone.r, 0.4f), Mathf.Lerp(1f, tone.g, 0.4f), Mathf.Lerp(1f, tone.b, 0.4f), 1f);

            ShowCard(d, item, got, tone);
            card.gameObject.SetActive(true);
            for (float t = 0f; t < 0.32f; t += Time.unscaledDeltaTime)
            {
                float u = t / 0.32f;
                float s = u < 0.7f ? Mathf.Lerp(0.3f, 1.1f, u / 0.7f) : Mathf.Lerp(1.1f, 1f, (u - 0.7f) / 0.3f);
                card.localScale = Vector3.one * s;
                Color f = flash.color;
                f.a = 1f - u;
                flash.color = f;
                yield return null;
            }
            card.localScale = Vector3.one;
            flash.color = new Color(1f, 1f, 1f, 0f);

            if (stamp != null && got)
            {
                stamp.gameObject.SetActive(true);
                for (float t = 0f; t < 0.16f; t += Time.unscaledDeltaTime)
                {
                    stamp.localScale = Vector3.one * Mathf.Lerp(2f, 1f, t / 0.16f);
                    yield return null;
                }
                stamp.localScale = Vector3.one;
            }

            if (takeLabel != null) takeLabel.text = Loc.T(_queue.Count > 0 ? "NEXT" : "TAKE IT");
            take.SetActive(true);
            _playing = false;
        }

        void ShowCard(CrateDraw d, Cosmetic item, bool got, Color tone)
        {
            glow.color = new Color(tone.r, tone.g, tone.b, 0.9f);
            stripe.color = tone;
            if (!got)
            {
                icon.sprite = art.Get("icon.coins");
                icon.color = Color.white;
                icon.enabled = true;
                overlay.enabled = false;
                big.gameObject.SetActive(false);
                itemName.text = Loc.T("YOU OWN IT ALL");
                rarity.text = Loc.T("THE GOLD COMES BACK");
                rarity.color = art.Colour("muted", Color.grey);
                if (about != null) about.text = "";
                return;
            }
            RewardLook look = RewardArt.Of(item, catalogue, art);
            icon.sprite = look.icon;
            icon.color = look.iconTint;
            icon.enabled = look.icon != null;
            overlay.sprite = look.overlay;
            overlay.enabled = look.overlay != null;
            big.text = look.bigText ?? "";
            big.color = look.bigTextColour;
            big.gameObject.SetActive(!string.IsNullOrEmpty(look.bigText));
            itemName.text = item.shown;
            rarity.text = Loc.T(item.tier.ToString().ToUpperInvariant()) + " · " + CosmeticText.Kind(item);
            rarity.color = tone;
            if (about != null) about.text = CosmeticText.About(item);
        }

        void Update()
        {
            // The glow behind the card breathes while it is up.
            if (card != null && card.gameObject.activeSelf && glow != null)
            {
                float s = 1f + 0.05f * Mathf.Sin(Time.unscaledTime * 3f);
                glow.rectTransform.localScale = new Vector3(s, s, 1f);
            }
        }

        IEnumerator Close()
        {
            group.blocksRaycasts = false;
            for (float t = 0f; t < 0.18f; t += Time.unscaledDeltaTime)
            {
                group.alpha = 1f - t / 0.18f;
                yield return null;
            }
            group.alpha = 0f;
            _shown = _total = 0;
            gameObject.SetActive(false);
        }
    }
}
