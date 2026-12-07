using TMPro;
using UnityEngine;
using GulagRunners.Meta;

namespace GulagRunners.Game
{
    /// <summary>
    /// The strip over every menu screen that friends reach this player through: an invite to
    /// a room, with JOIN and a cross; the room this player is in while the friends screen is
    /// shut; and the moment the room is full or started, the hand-off to the search screen.
    /// </summary>
    public sealed class FriendsBar : MonoBehaviour
    {
        [Header("Wiring (found when empty)")]
        public FriendsHub hub;
        public FriendRoom room;
        public MenuUI menu;
        public FriendsScreen screen;

        [Header("Invite")]
        public GameObject banner;
        public TMP_Text bannerText;
        [Range(5f, 60f)] public float inviteSeconds = 20f;

        [Header("Room")]
        public GameObject roomPill;
        public TMP_Text roomPillText;

        RoomInvite _shown;
        bool _showing;
        float _until;
        bool _handed;

        void Awake()
        {
            if (hub == null) hub = FindFirstObjectByType<FriendsHub>(FindObjectsInactive.Include);
            if (room == null) room = FindFirstObjectByType<FriendRoom>(FindObjectsInactive.Include);
            if (menu == null) menu = FindFirstObjectByType<MenuUI>(FindObjectsInactive.Include);
            if (screen == null) screen = FindFirstObjectByType<FriendsScreen>(FindObjectsInactive.Include);
            if (banner != null) banner.SetActive(false);
            if (roomPill != null) roomPill.SetActive(false);
        }

        void Update()
        {
            if (room != null)
            {
                if (room.Ready && !room.Taken && !_handed && menu != null)
                {
                    _handed = true;
                    if (screen != null) screen.Close();
                    Hide();
                    menu.PlayWith(room);
                }
                if (!room.Ready) _handed = false;
            }

            if (!_showing && hub != null && hub.TryTakeInvite(out _shown))
            {
                _showing = true;
                _until = Time.unscaledTime + inviteSeconds;
                if (bannerText != null)
                    bannerText.text = Loc.F("{0} INVITES YOU TO {1}", _shown.FromName, _shown.Size == 4 ? "2 V 2" : "1 V 1");
                if (banner != null) banner.SetActive(true);
            }
            if (_showing && Time.unscaledTime > _until) Hide();

            bool pill = !_showing && room != null && room.Open && !room.Ready &&
                        (screen == null || !screen.isActiveAndEnabled);
            if (roomPill != null && roomPill.activeSelf != pill) roomPill.SetActive(pill);
            if (pill && roomPillText != null)
                roomPillText.text = Loc.F("ROOM {0}  ·  {1}/{2}", room.Code, room.Members.Count, room.Size);
        }

        public void AcceptInvite()
        {
            if (!_showing) return;
            Hide();
            if (room != null) room.Join(_shown.Code);
            if (screen != null) screen.Open();
        }

        public void DeclineInvite() => Hide();

        public void OpenFriends()
        {
            if (screen != null) screen.Open();
        }

        void Hide()
        {
            _showing = false;
            if (banner != null) banner.SetActive(false);
        }
    }
}
