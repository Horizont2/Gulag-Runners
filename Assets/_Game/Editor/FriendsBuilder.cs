using GulagRunners.Game;
using GulagRunners.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GulagRunners.GameEditor.UiPackInstaller;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// Builds the friends screen into the menu, and the strip over the menu that carries
    /// invites and the open room. Runs the online setup first, so the rooms, the two-on-two
    /// queue and the friends service are on the search screen for these to find.
    /// </summary>
    public static class FriendsBuilder
    {
        public const string RootName = "Friends UI";
        public const string BarName = "Friends Bar";
        const float LeftW = 760f, RightW = 1040f, PanelH = 880f, Gap = 40f, RowH = 104f;
        const int Rows = 24;

        static UiArt A;
        static Color C(string key) => A.Colour(key, Color.white);
        static Sprite S(string key) => A.Get(key);

        public static string Build(string scenePath, UiArt art)
        {
            A = art;
            Scene scene = OpenMenu(scenePath);
            OnlineSetup.Setup();

            GameObject rootGo = Overlay(scene, RootName, art, 60, out CanvasGroup group, out RectTransform sheet);
            FriendsScreen screen = rootGo.AddComponent<FriendsScreen>();
            screen.art = art;
            screen.group = group;
            screen.sheet = sheet;
            screen.hub = FindInScene<FriendsHub>(scene);
            screen.room = FindInScene<FriendRoom>(scene);

            TitleBar(sheet, art, "Friends", "Add runners by name, see who is on, and play them one on one or two on two.",
                     screen.Close);

            RectTransform body = Pin(Rect("Body", sheet), new Vector2(0.5f, 1f), new Vector2(0f, -140f),
                                     new Vector2(LeftW + Gap + RightW, PanelH));
            RectTransform left = At(Img("You panel", body, S("panel")).rectTransform, 0, 0, LeftW, PanelH);
            RectTransform right = At(Img("List panel", body, S("panel")).rectTransform, LeftW + Gap, 0, RightW, PanelH);

            You(left, screen);
            Rooms(left, screen);
            List(right, screen);

            rootGo.SetActive(false);
            FriendsBar bar = Bar(scene, art, screen);

            Save(scene);
            return $"built '{RootName}' and '{BarName}' in {scene.name}" +
                   (screen.hub == null ? " -- no FriendsHub, run Set up online matchmaking" : "") +
                   (bar == null ? " -- no bar" : "");
        }

        // ------------------------------------------------------------------ left: you, and rooms

        static void You(RectTransform panel, FriendsScreen screen)
        {
            Header(panel, "You", "glyph.user", 34, LeftW);
            screen.myTag = Txt("Tag", panel, "Runner#0000", A.display, 40, C("amber"), TextAlignmentOptions.Left, false);
            At(screen.myTag.rectTransform, 40, 110, LeftW - 260f, 56);
            Button copy = Btn("Copy", panel, A, "btn.secondary", "Copy", 24, C("text"));
            At((RectTransform)copy.transform, LeftW - 220f, 106, 180, 64);
            Wire(copy, screen.CopyTag);
            Hint(panel, "Friends add you by this name, number included.", 176);

            Header(panel, "Add a friend", "glyph.plus", 236, LeftW);
            screen.addField = Field("Name field", panel, "Name#1234", 40, 316, LeftW - 300f);
            Button add = Btn("Add", panel, A, "btn.primary", "Add", 28, C("amberInk"));
            At((RectTransform)add.transform, LeftW - 240f, 316, 200, 72);
            Wire(add, screen.AddTyped);
        }

        static void Rooms(RectTransform panel, FriendsScreen screen)
        {
            Header(panel, "Play together", "icon.swords", 430, LeftW);
            screen.codeField = Field("Code field", panel, "Room code", 40, 510, LeftW - 300f);
            Button join = Btn("Join", panel, A, "btn.secondary", "Join", 28, C("text"));
            At((RectTransform)join.transform, LeftW - 240f, 510, 200, 72);
            Wire(join, screen.JoinTyped);

            float half = (LeftW - 80f - 16f) * 0.5f;
            Button duel = Btn("Room 1v1", panel, A, "btn.primary", "Room  1 v 1", 26, C("amberInk"));
            At((RectTransform)duel.transform, 40, 604, half, 76);
            Wire(duel, screen.HostDuel);
            Button squad = Btn("Room 2v2", panel, A, "btn.blue", "Room  2 v 2", 26, C("text"));
            At((RectTransform)squad.transform, 40 + half + 16f, 604, half, 76);
            Wire(squad, screen.HostSquad);

            // The open room: its code to read out, who is in, and START for the host of a
            // two on two (a one on one starts by itself when the second player arrives).
            Image block = Img("Room", panel, S("card.selected"));
            RectTransform br = At(block.rectTransform, 40, 700, LeftW - 80f, 150);
            screen.roomBlock = block.gameObject;
            screen.roomCode = Txt("Code", br, "Room ABCD", A.display, 34, C("text"), TextAlignmentOptions.Left, false);
            At(screen.roomCode.rectTransform, 24, 16, LeftW - 140f, 44);
            screen.roomMembers = Txt("Members", br, "", A.body, 20, C("muted"), TextAlignmentOptions.Left, false);
            At(screen.roomMembers.rectTransform, 24, 64, LeftW - 140f, 28);
            Button start = Btn("Start", br, A, "btn.green", "Start", 24, C("amberInk"));
            At((RectTransform)start.transform, 24, 96, 200, 46);
            Wire(start, screen.StartRoom);
            screen.startButton = start.gameObject;
            Button leave = Btn("Leave", br, A, "btn.secondary", "Leave", 24, C("text"));
            At((RectTransform)leave.transform, LeftW - 80f - 224f, 96, 200, 46);
            Wire(leave, screen.LeaveRoom);
            block.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ right: the list

        static void List(RectTransform panel, FriendsScreen screen)
        {
            Header(panel, "Friends", "icon.person", 34, RightW);
            screen.count = Txt("Count", panel, "0", A.display, 32, C("muted"), TextAlignmentOptions.Right, false);
            At(screen.count.rectTransform, RightW - 200f, 32, 160, 48);
            screen.note = Txt("Note", panel, "", A.body, 20, C("amber"), TextAlignmentOptions.Left, false);
            At(screen.note.rectTransform, 40, 102, RightW - 80f, 28);

            RectTransform area = At(Rect("Scroll", panel), 24, 140, RightW - 48f, PanelH - 164f);
            ScrollRect scroll = area.gameObject.AddComponent<ScrollRect>();
            Image hit = area.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            RectTransform viewport = Fill(Rect("Viewport", area));
            viewport.gameObject.AddComponent<RectMask2D>();
            RectTransform content = Rect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            VerticalLayoutGroup v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 10f;
            v.padding = new RectOffset(0, 0, 0, 24);
            v.childControlWidth = true;
            v.childControlHeight = false;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            ContentSizeFitter fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.decelerationRate = 0.12f;
            scroll.scrollSensitivity = 30f;

            screen.rows = new FriendsScreen.Row[Rows];
            for (int i = 0; i < Rows; i++) screen.rows[i] = Row(content, screen, i);

            screen.offline = Txt("Offline", panel, "The friends list is offline.", A.display, 26, C("faint"),
                                 TextAlignmentOptions.Center, false);
            screen.offline.textWrappingMode = TextWrappingModes.Normal;
            At(screen.offline.rectTransform, 80, 320, RightW - 160f, 160);
        }

        static FriendsScreen.Row Row(RectTransform content, FriendsScreen screen, int index)
        {
            const float w = RightW - 48f;
            Image plate = Img($"Row {index + 1}", content, S("tile.free"));
            RectTransform pr = plate.rectTransform;
            pr.sizeDelta = new Vector2(w, RowH);
            LayoutElement le = plate.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = RowH;
            le.minHeight = RowH;

            FriendsScreen.Row row = new FriendsScreen.Row { root = plate.gameObject };
            row.dot = Img("Dot", pr, S("dot.white"), C("faint"));
            row.dot.type = Image.Type.Simple;
            At(row.dot.rectTransform, 22, 40, 24, 24);
            row.name = Txt("Name", pr, "Runner#0000", A.display, 28, C("text"), TextAlignmentOptions.Left, false);
            At(row.name.rectTransform, 60, 12, 420, 40);
            row.status = Txt("Status", pr, "Offline", A.body, 19, C("muted"), TextAlignmentOptions.Left, false);
            At(row.status.rectTransform, 60, 56, 420, 28);
            row.trophies = Txt("Trophies", pr, "", A.bold, 20, C("amber"), TextAlignmentOptions.Left, false);
            At(row.trophies.rectTransform, 480, 36, 170, 32);
            row.trophies.enableAutoSizing = true;
            row.trophies.fontSizeMin = 14;
            row.trophies.fontSizeMax = 20;

            float x = w - 20f - 72f;
            Button drop = IconBtn("Remove", pr, A, "btn.secondary", "glyph.x", C("text"), 28);
            At((RectTransform)drop.transform, x, 16, 72, 72);
            Wire(drop, screen.Drop, index);
            row.drop = drop.gameObject;

            Button squad = Btn("2v2", pr, A, "btn.blue", "2 v 2", 22, C("text"));
            At((RectTransform)squad.transform, x - 10f - 120f, 16, 120, 72);
            Wire(squad, screen.Squad, index);
            row.squad = squad.gameObject;

            Button duel = Btn("1v1", pr, A, "btn.primary", "1 v 1", 22, C("amberInk"));
            At((RectTransform)duel.transform, x - 20f - 240f, 16, 120, 72);
            Wire(duel, screen.Duel, index);
            row.duel = duel.gameObject;

            Button accept = Btn("Accept", pr, A, "btn.green", "Accept", 24, C("amberInk"), "glyph.check");
            At((RectTransform)accept.transform, x - 10f - 230f, 16, 230, 72);
            Wire(accept, screen.Accept, index);
            row.accept = accept.gameObject;
            accept.gameObject.SetActive(false);

            plate.gameObject.SetActive(false);
            return row;
        }

        // ------------------------------------------------------------------ the strip

        static FriendsBar Bar(Scene scene, UiArt art, FriendsScreen screen)
        {
            GameObject rootGo = Overlay(scene, BarName, art, 70, out CanvasGroup group, out RectTransform sheet, false);
            group.alpha = 1f;
            group.blocksRaycasts = true;
            group.interactable = true;
            FriendsBar bar = rootGo.AddComponent<FriendsBar>();
            bar.screen = screen;
            bar.hub = FindInScene<FriendsHub>(scene);
            bar.room = FindInScene<FriendRoom>(scene);
            bar.menu = FindInScene<MenuUI>(scene);

            Image banner = Img("Invite", sheet, S("panel"), null, true);
            RectTransform br = Pin(banner.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(980f, 120f));
            At(Pic("Icon", br, S("icon.person"), C("amber")).rectTransform, 28, 28, 64, 64);
            bar.bannerText = Txt("Text", br, "Runner invites you to 1 v 1", A.display, 28, C("text"),
                                 TextAlignmentOptions.Left, false);
            At(bar.bannerText.rectTransform, 112, 20, 560, 80);
            bar.bannerText.enableAutoSizing = true;
            bar.bannerText.fontSizeMin = 18;
            bar.bannerText.fontSizeMax = 28;
            Button join = Btn("Join", br, A, "btn.primary", "Join", 28, C("amberInk"), "glyph.play");
            At((RectTransform)join.transform, 980f - 28f - 72f - 12f - 180f, 24, 180, 72);
            Wire(join, bar.AcceptInvite);
            Button no = IconBtn("Decline", br, A, "btn.secondary", "glyph.x", C("text"), 28);
            At((RectTransform)no.transform, 980f - 28f - 72f, 24, 72, 72);
            Wire(no, bar.DeclineInvite);
            bar.banner = banner.gameObject;
            banner.gameObject.SetActive(false);

            Image pill = Img("Room", sheet, S("pill"), null, true);
            RectTransform pl = Pin(pill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(460f, 64f));
            At(Pic("Icon", pl, S("icon.swords"), C("amber")).rectTransform, 14, 10, 44, 44);
            bar.roomPillText = Txt("Text", pl, "Room ABCD", A.bold, 22, C("text"), TextAlignmentOptions.Left, false);
            At(bar.roomPillText.rectTransform, 70, 10, 370, 44);
            Wire(Press(pill.gameObject, pill), bar.OpenFriends);
            bar.roomPill = pill.gameObject;
            pill.gameObject.SetActive(false);
            return bar;
        }

        // ------------------------------------------------------------------ pieces

        static void Header(RectTransform panel, string text, string icon, float y, float width)
        {
            At(Pic("Icon", panel, S(icon), C("amber")).rectTransform, 40, y, 44, 44);
            At(Txt("Header", panel, text, A.display, 32, C("amber"), TextAlignmentOptions.Left).rectTransform,
               98, y - 2, 600, 48);
            At(Img("Rule", panel, null, new Color(1f, 1f, 1f, 0.07f)).rectTransform, 40, y + 56, width - 80f, 2);
        }

        static void Hint(RectTransform panel, string text, float y) =>
            At(Txt("Hint", panel, text, A.body, 17, C("muted"), TextAlignmentOptions.Left, false).rectTransform,
               40, y, LeftW - 80f, 26);

        static TMP_InputField Field(string name, RectTransform panel, string placeholder, float x, float y, float w)
        {
            Image box = Img(name, panel, S("seg.off"), null, true);
            At(box.rectTransform, x, y, w, 72);
            RectTransform area = Fill(Rect("Text Area", box.transform), 20, 8, 20, 10);
            area.gameObject.AddComponent<RectMask2D>();
            TextMeshProUGUI hint = Txt("Placeholder", area, placeholder, A.body, 24, C("faint"),
                                       TextAlignmentOptions.Left, false);
            Fill(hint.rectTransform);
            TextMeshProUGUI text = Txt("Text", area, "", A.bold, 26, C("text"), TextAlignmentOptions.Left, false);
            Fill(text.rectTransform);
            TMP_InputField field = box.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = hint;
            field.targetGraphic = box;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = 40;
            return field;
        }
    }
}
