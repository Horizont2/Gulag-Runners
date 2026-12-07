using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>
    /// The day's three contracts, as three sheets of paper pinned up: what each asks, how
    /// far it has got, what it pays, and a DONE stamp across the finished ones. Under them,
    /// the week's streak and when tomorrow's contracts arrive. MenuUI opens it as its
    /// dailies panel; everything is read straight off the save.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ContractsScreen : MonoBehaviour
    {
        [System.Serializable]
        public class Sheet
        {
            public TMP_Text title;
            public TMP_Text progress;
            public RectTransform fill;
            public TMP_Text reward;
            public GameObject stamp;
        }

        public UiArt art;
        public MenuUI menu;
        [Tooltip("Found at runtime when empty.")]
        public PlayerProgress progress;

        public Sheet[] sheets = new Sheet[0];
        public Image[] streak = new Image[0];
        public TMP_Text streakText;
        public TMP_Text clock;
        public TMP_Text earned;

        float _next;

        PlayerProgress P => progress != null ? progress : PlayerProgress.Instance;

        void OnEnable() => Refresh();

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f;
            int s = Commerce.SecondsToNewDeals();
            if (clock != null) clock.text = Loc.F("NEW CONTRACTS IN {0}", $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}");
        }

        public void Refresh()
        {
            PlayerProgress p = P;
            DailyTask[] tasks = Dailies.All;
            int done = 0;
            for (int i = 0; i < sheets.Length; i++)
            {
                Sheet sh = sheets[i];
                if (sh == null) continue;
                bool there = i < tasks.Length;
                if (sh.title != null) sh.title.transform.parent.gameObject.SetActive(there);
                if (!there) continue;
                DailyTask task = tasks[i];
                bool finished = p != null && Dailies.Done(task, p);
                if (finished) done++;
                sh.title.text = Dailies.Title(task);
                string said = Dailies.Progress(task, p);
                sh.progress.text = finished ? Loc.T("DONE") : said.ToUpperInvariant();
                if (sh.fill != null) sh.fill.anchorMax = new Vector2(finished ? 1f : Share(said), 1f);
                if (sh.reward != null) sh.reward.text = "+" + Purse.PerDaily;
                if (sh.stamp != null) sh.stamp.SetActive(finished);
            }

            int days = p != null ? p.daysInARow : 0;
            int into = days <= 0 ? 0 : (days - 1) % 7 + 1;
            for (int i = 0; i < streak.Length; i++)
                if (streak[i] != null) streak[i].sprite = art != null ? art.Get(i < into ? "dot.reached" : "dot.locked") : streak[i].sprite;
            if (streakText != null)
                streakText.text = into == 0 ? Loc.F("PLAY SEVEN DAYS IN A ROW FOR {0} GOLD", Purse.WeeklyStreak)
                                            : Loc.F("DAY {0} OF 7  ·  {1} GOLD ON THE SEVENTH", into, Purse.WeeklyStreak);
            if (earned != null) earned.text = $"{done * Purse.PerDaily} / {Dailies.Count * Purse.PerDaily}";
            _next = 0f;
        }

        /// <summary>"3 / 5" as three fifths; anything else as nothing yet.</summary>
        static float Share(string said)
        {
            if (string.IsNullOrEmpty(said)) return 0f;
            string[] parts = said.Split('/');
            if (parts.Length == 2 && int.TryParse(parts[0].Trim(), out int a) && int.TryParse(parts[1].Trim(), out int b) && b > 0)
                return Mathf.Clamp01(a / (float)b);
            return 0f;
        }

        public void Close()
        {
            if (menu != null) menu.Back();
            else gameObject.SetActive(false);
        }
    }
}
