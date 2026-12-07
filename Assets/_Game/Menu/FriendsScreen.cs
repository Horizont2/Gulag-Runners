using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GulagRunners.Meta;

namespace GulagRunners.Game
{
    /// <summary>
    /// Friends: this player's name to share, a box to add somebody by theirs, the list with
    /// who is on and how many trophies they have, and rooms -- one on one or two on two --
    /// opened here and joined by code or by invite. A room that fills is handed to the
    /// search screen by <see cref="FriendsBar"/>, which watches whether this is open or not.
    /// </summary>
    public sealed class FriendsScreen : MonoBehaviour
    {
        [Serializable]
        public class Row
        {
            public GameObject root;
            public Image dot;
            public TMP_Text name;
            public TMP_Text status;
            public TMP_Text trophies;
            public GameObject duel;
            public GameObject squad;
            public GameObject accept;
            public GameObject drop;
        }

        public UiArt art;

        [Header("Frame")]
        public CanvasGroup group;
        public RectTransform sheet;

        [Header("Wiring (found when empty)")]
        public FriendsHub hub;
        public FriendRoom room;

        [Header("You")]
        public TMP_Text myTag;
        public TMP_InputField addField;

        [Header("Rooms")]
        public TMP_InputField codeField;
        public GameObject roomBlock;
        public TMP_Text roomCode;
        public TMP_Text roomMembers;
        public GameObject startButton;

        [Header("The list")]
        public TMP_Text count;
        public TMP_Text note;
        public TMP_Text offline;
        public Row[] rows = new Row[0];

        string _inviteTo;
        int _inviteSize;
        string _dropArmed;
        float _dropArmedUntil;
        string _said = "";
        Coroutine _fade;
        readonly List<string> _ids = new List<string>();

        void Awake()
        {
            if (hub == null) hub = FindFirstObjectByType<FriendsHub>(FindObjectsInactive.Include);
            if (room == null) room = FindFirstObjectByType<FriendRoom>(FindObjectsInactive.Include);
        }

        void OnEnable()
        {
            if (hub != null) hub.Changed += Refresh;
            if (room != null) room.Changed += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            if (hub != null) hub.Changed -= Refresh;
            if (room != null) room.Changed -= Refresh;
        }

        void Update()
        {
            // The invite goes once the room has a code to put in it.
            if (_inviteTo != null && room != null && room.Open && room.Code.Length > 0)
            {
                if (room.Size == _inviteSize && hub != null) hub.Invite(_inviteTo, room.Code, room.Size);
                _inviteTo = null;
            }
            if (_dropArmed != null && Time.unscaledTime > _dropArmedUntil) { _dropArmed = null; Refresh(); }
        }

        public void Open()
        {
            gameObject.SetActive(true);
            Refresh();
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(Fade(true));
        }

        public void Close()
        {
            if (!gameObject.activeInHierarchy) return;
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(Fade(false));
        }

        // ------------------------------------------------------------------ what the buttons call

        public void CopyTag()
        {
            if (hub == null || string.IsNullOrEmpty(hub.MyTag)) return;
            GUIUtility.systemCopyBuffer = hub.MyTag;
            Say(Loc.T("COPIED"));
        }

        public void AddTyped()
        {
            if (hub == null || addField == null) return;
            hub.Add(addField.text);
            addField.text = "";
        }

        public void JoinTyped()
        {
            if (room == null || codeField == null) return;
            room.Join(codeField.text);
            codeField.text = "";
        }

        public void HostDuel() { if (room != null) room.Host(2); }
        public void HostSquad() { if (room != null) room.Host(4); }
        public void StartRoom() { if (room != null) room.StartSquad(); }
        public void LeaveRoom() { if (room != null) room.Leave(); }

        public void Duel(int row) => InviteRow(row, 2);
        public void Squad(int row) => InviteRow(row, 4);

        public void Accept(int row)
        {
            string id = IdAt(row);
            if (id != null && hub != null) hub.Accept(id);
        }

        /// <summary>Declines, takes back, or -- on the second tap -- removes a friend.</summary>
        public void Drop(int row)
        {
            string id = IdAt(row);
            if (id == null || hub == null) return;
            if (hub.KindOf(id) == FriendKind.Friend && _dropArmed != id)
            {
                _dropArmed = id;
                _dropArmedUntil = Time.unscaledTime + 3f;
                Say(Loc.F("TAP AGAIN TO REMOVE {0}", hub.NameOf(id)));
                return;
            }
            _dropArmed = null;
            hub.Drop(id);
        }

        void InviteRow(int row, int size)
        {
            string id = IdAt(row);
            if (id == null || room == null) return;
            if (room.Open && room.Size == size && room.Code.Length > 0)
            {
                if (hub != null) hub.Invite(id, room.Code, size);
                return;
            }
            _inviteTo = id;
            _inviteSize = size;
            room.Host(size);
        }

        string IdAt(int row) => row >= 0 && row < _ids.Count ? _ids[row] : null;

        void Say(string said)
        {
            _said = said ?? "";
            if (note != null) note.text = _said;
        }

        // ------------------------------------------------------------------ drawing

        public void Refresh()
        {
            if (art == null) return;
            bool live = hub != null && hub.Ready;

            if (myTag != null)
                myTag.text = hub != null && hub.MyTag.Length > 0 ? hub.MyTag : Loc.T("SIGNING IN…");

            if (offline != null)
            {
                offline.gameObject.SetActive(!live);
                offline.text = hub != null && hub.Installed
                    ? Loc.T("CONNECTING TO FRIENDS…")
                    : Loc.T("THE FRIENDS LIST IS OFFLINE. ROOMS STILL WORK: SHARE THE CODE.");
            }

            string said = room != null && (room.Open || room.Busy) ? room.Said
                        : hub != null && hub.Said.Length > 0 ? hub.Said : _said;
            if (note != null) note.text = said;

            Rooms();
            List(live);
        }

        void Rooms()
        {
            bool open = room != null && room.Open;
            if (roomBlock != null) roomBlock.SetActive(open);
            if (!open) return;

            if (roomCode != null)
                roomCode.text = Loc.F("ROOM {0}  ·  {1}", room.Code, room.Size == 4 ? "2 V 2" : "1 V 1");
            if (roomMembers != null)
                roomMembers.text = $"{string.Join("  ·  ", room.Members)}   {room.Members.Count}/{room.Size}";
            if (startButton != null) startButton.SetActive(room.IsHost && room.Size == 4 && !room.Ready);
        }

        void List(bool live)
        {
            _ids.Clear();
            IReadOnlyList<FriendInfo> list = live ? hub.List : null;
            int friends = 0;
            if (list != null) foreach (FriendInfo f in list) if (f.Kind == FriendKind.Friend) friends++;
            if (count != null) count.text = live ? friends.ToString() : "";

            Color on = art.Colour("claimed", Color.green);
            Color off = art.Colour("faint", Color.grey);
            for (int i = 0; i < rows.Length; i++)
            {
                Row row = rows[i];
                bool shown = list != null && i < list.Count;
                if (row.root != null) row.root.SetActive(shown);
                if (!shown) continue;

                FriendInfo f = list[i];
                _ids.Add(f.Id);
                bool friend = f.Kind == FriendKind.Friend;
                if (row.dot != null) row.dot.color = f.Online ? on : off;
                if (row.name != null) row.name.text = f.Name;
                if (row.status != null)
                {
                    row.status.text = f.Status;
                    row.status.color = f.Online ? on : art.Colour("muted", Color.grey);
                }
                if (row.trophies != null) row.trophies.text = friend && f.Trophies > 0
                    ? $"{f.Trophies:N0}  ·  {Trophies.Name(f.Trophies).ToUpperInvariant()}" : "";
                if (row.duel != null) row.duel.SetActive(friend && f.Online);
                if (row.squad != null) row.squad.SetActive(friend && f.Online);
                if (row.accept != null) row.accept.SetActive(f.Kind == FriendKind.Incoming);
                if (row.drop != null) row.drop.SetActive(true);
            }
        }

        IEnumerator Fade(bool open)
        {
            if (group == null) { if (!open) gameObject.SetActive(false); yield break; }
            group.blocksRaycasts = open;
            float from = group.alpha, to = open ? 1f : 0f;
            for (float t = 0f; t < 0.2f; t += Time.unscaledDeltaTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / 0.2f);
                group.alpha = Mathf.Lerp(from, to, u);
                if (sheet != null) sheet.localScale = Vector3.one * Mathf.Lerp(open ? 0.97f : 1f, open ? 1f : 0.97f, u);
                yield return null;
            }
            group.alpha = to;
            if (sheet != null) sheet.localScale = Vector3.one;
            if (!open) gameObject.SetActive(false);
        }
    }
}
