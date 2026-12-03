using GulagRunners.Meta;
using TMPro;
using UnityEngine;

namespace GulagRunners.Game
{
    /// <summary>
    /// The way onto the trophy road from the menu, with a count of rewards waiting. Lives on
    /// the menu's league block; the installer puts it there and wires its button.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoadEntry : MonoBehaviour
    {
        public TrophyRoadScreen screen;
        public GameObject waitingDot;
        public TMP_Text waitingCount;

        float _next;

        public void Open()
        {
            if (screen != null) screen.Open();
        }

        void OnEnable() => Refresh();

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            Refresh();
        }

        void Refresh()
        {
            PlayerProgress p = PlayerProgress.Instance;
            int n = p != null && screen != null ? p.RoadWaiting(screen.road) : 0;
            if (waitingDot != null) waitingDot.SetActive(n > 0);
            if (waitingCount != null) waitingCount.text = n > 9 ? "9+" : n.ToString();
        }
    }
}
