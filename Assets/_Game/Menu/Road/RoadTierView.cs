using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GulagRunners.Game
{
    /// <summary>One column of the trophy road: its trophies, its dot on the line, two rewards.</summary>
    [DisallowMultipleComponent]
    public sealed class RoadTierView : MonoBehaviour
    {
        public int tier;
        public TMP_Text trophies;
        public Image dot;
        public RewardCardView free;
        public RewardCardView premium;

        [Tooltip("Shown on the tiers where a rank begins.")]
        public GameObject rankFlag;
        public Image rankEmblem;
        public TMP_Text rankName;
    }
}
