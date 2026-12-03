//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Core/PanelLook.cs
// Version: 1.8.2
// Changed: 2026-12-02 10:56:02 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The AI panel's look, chosen by the player: its font (one of this computer's own, or
//   the game's) and how much bigger all of its text is, and its size (a corner to drag;
//   with a height set, the conversation scrolls in it and all of it is kept). The "Aa"
//   button in the panel opens the picker; the command panel_look does the same from
//   outside. Kept in PluginData/panel_look.txt, as the panel keeps its other settings.
//   With the game's font, no size step and the panel's own size, the panel is drawn
//   exactly as upstream draws it. The picker also chooses what the middle shows (the
//   flight's and the career's news among the conversation, or not) and the buttons' look
//   (the game's, or flat).
//   FORK: cs05 -- CustomCodeDoc/change-sets/cs05-panel-font-and-chat-box.md
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace AIBridge
{
    /// <summary>The panel's font, the size of all its text, and the panel's own size.</summary>
    public static class PanelLook
    {
        /// <summary>The name that stands for the game's own font.</summary>
        public const string GameFont = "game";

        // Offered first, in this order, where this computer has them. Unity sees only the Mac's main font folder
        // (/System/Library/Fonts), not its Supplemental one (Arial, Verdana, Georgia ...): the Mac's own families come
        // first, then those of Windows and Linux. Any other installed font can be named through panel_look.
        static readonly string[] Offered = { "Helvetica", "Helvetica Neue", "Avenir Next", "Avenir", "Lucida Grande", "Geneva",
            "Optima", "Palatino", "Times", "Menlo", "Monaco", "Courier", "Arial", "Verdana", "Tahoma", "Trebuchet MS", "Segoe UI",
            "Calibri", "Georgia", "Consolas", "Courier New", "DejaVu Sans", "Liberation Sans", "Noto Sans" };
        const int Smallest = -2, Largest = 16;
        /// <summary>The panel's width as upstream draws it.</summary>
        public const float UpstreamWidth = 268f;
        const float Narrowest = 220f, Widest = 900f, Lowest = 200f;

        static bool loaded;
        static string fontName = GameFont;
        static int bigger;
        static Font font;                                   // null: the game's own
        static float width = UpstreamWidth, height;         // height 0: as tall as its content, as upstream draws it
        static float pendingWidth = -1f, pendingHeight = -1f;
        static List<string> choices;
        static string[] installed;
        static GUISkin skinFrom, skinMade;
        static string skinMadeFor;
        static GUIStyle sayBox;
        static string sayBoxMadeFor;
        static Vector2 scroll;
        static int linesSeen = -1;
        enum Corner { None, TopLeft, TopRight, BottomLeft, BottomRight }
        static Corner held;
        static Vector2 resizeFrom;
        static Rect resizeStart;
        static readonly int ResizeHint = "AIBridge resize".GetHashCode();
        static GUIStyle rowLabel, valueLabel, oneLine, toggleWords;
        static string rowMadeFor;
        static Vector2 boxScroll;
        static int boxLength;

        /// <summary>Whether the picker shows in the panel (the "Aa" button).</summary>
        public static bool PickerOpen;

        static string FilePath => BridgeHost.DataDir + "panel_look.txt";

        public static void Register()
        {
            Rpc.Sync("panel_look", "The AI panel's font, how much bigger all its text is, and its size. params: {font: a name from fonts or installed (game: the game's own), bigger: " + Smallest + " to " + Largest + " (0: as it was), width: " + Narrowest + " to " + Widest + " (" + UpstreamWidth + ": as it was), height: 0 (as tall as its content) or " + Lowest + " and up, middle: everything, no_game_news (the conversation and what the AI did) or conversation, buttons: game or flat}; with none, it only says what they are", a =>
            {
                Load();
                if (a.Has("font")) SetFont(a.Str("font"), true);
                if (a.Has("bigger")) bigger = Mathf.Clamp((int)Math.Round(a.Num("bigger", 0)), Smallest, Largest);
                if (a.Has("width")) pendingWidth = (float)a.Num("width", UpstreamWidth);
                if (a.Has("height")) pendingHeight = (float)a.Num("height", 0);
                if (a.Has("middle")) middleShows = MiddleFrom(a.Str("middle")) ?? throw new ApiException("middle is one of: " + string.Join(", ", MiddleKeys) + ".");
                if (a.Has("buttons"))
                {
                    string look = (a.Str("buttons") ?? "").Trim().ToLowerInvariant();
                    if (look != "game" && look != "flat") throw new ApiException("buttons is game or flat.");
                    flat = look == "flat";
                }
#if DEV
                if (a.Has("draft")) SetDraft(a.Str("draft") ?? "");
                if (a.Has("focus")) focusBox = a.Bool("focus") ? 1 : -1;
#endif
                bool changed = a.Has("font") || a.Has("bigger") || a.Has("width") || a.Has("height") || a.Has("middle") || a.Has("buttons");
                if (changed) { Commit(); Save(); }
                JObj reply = new JObj().Add("font", fontName).Add("bigger", bigger).Add("width", Math.Round(Width)).Add("height", Math.Round(Height))
                    .Add("middle", MiddleKeys[(int)middleShows]).Add("buttons", flat ? "flat" : "game")
                    .Add("fonts", new List<object>(Choices().ToArray())).Add("installed", new List<object>(Installed()));
#if DEV
                reply.Add("dev_toggle", devToggle);
#endif
                return reply;
            }).AlwaysAllowed = true;
        }

        // ------------------------------------------------------------------ the size of the text

        /// <summary>A text size of the panel's, made bigger as the player chose (sizes 8 to 40).</summary>
        public static int Size(int size) { Load(); return Mathf.Clamp(size + bigger, 8, 40); }

        /// <summary>The rich-text tag that opens a size of the panel's, made bigger as the player chose.</summary>
        public static string Tag(int size) => "<size=" + Size(size) + ">";

        static int Scaled(int size) => bigger == 0 ? size : Mathf.Clamp((size > 0 ? size : 12) + bigger, 8, 40);

        /// <summary>
        /// The game's skin in the chosen font and size, for the panel alone (Unity gives every OnGUI its own skin): the
        /// title, the buttons, the toggles and the boxes follow it. The game's own skin when nothing is chosen. Also the
        /// moment a new panel size takes effect: only as a frame begins, so the laying out and the drawing agree. And the
        /// moment the flight's and the career's news is taken in, folded up or not, so each line keeps its place in time.
        /// </summary>
        public static GUISkin Skin(GUISkin from)
        {
            Load();
            if (Event.current != null && Event.current.type == EventType.Layout) Commit();
            TakeNews();
            if (from == null || (font == null && bigger == 0 && !flat)) return from;
            string madeFor = fontName + "|" + bigger + "|" + flat;
            if (skinMade == null || skinFrom != from || skinMadeFor != madeFor)
            {
                if (skinMade != null) UnityEngine.Object.Destroy(skinMade);
                skinMade = UnityEngine.Object.Instantiate(from);
                skinMade.hideFlags = HideFlags.HideAndDontSave;
                foreach (GUIStyle style in new[] { skinMade.label, skinMade.button, skinMade.toggle, skinMade.textField, skinMade.textArea, skinMade.window, skinMade.box })
                {
                    if (style == null) continue;
                    if (font != null) style.font = font;
                    style.fontSize = Scaled(style.fontSize);
                }
                if (flat && skinMade.button != null) Flatten(skinMade.button);
                skinFrom = from;
                skinMadeFor = madeFor;
            }
            return skinMade;
        }

        // ------------------------------------------------------------------ flat buttons

        static bool flat;
        static Texture2D flatUp, flatOver, flatDown;

        /// <summary>
        /// The panel's buttons flat (the owner's choice answer 8): one plain color each, lighter under the mouse, darker
        /// while pressed, no rim; the game's own button keeps its size, its padding and its margins.
        /// </summary>
        static void Flatten(GUIStyle button)
        {
            if (flatUp == null) flatUp = Filled(new Color(0.25f, 0.28f, 0.31f, 0.95f));
            if (flatOver == null) flatOver = Filled(new Color(0.34f, 0.38f, 0.42f, 1f));
            if (flatDown == null) flatDown = Filled(new Color(0.17f, 0.19f, 0.22f, 1f));
            button.normal.background = button.focused.background = flatUp;
            button.hover.background = button.onHover.background = flatOver;
            button.active.background = button.onActive.background = button.onNormal.background = button.onFocused.background = flatDown;
            button.border = new RectOffset(0, 0, 0, 0);
            Color words = new Color(0.88f, 0.90f, 0.92f);
            button.normal.textColor = button.focused.textColor = button.onNormal.textColor = words;
            button.hover.textColor = button.active.textColor = button.onHover.textColor = button.onActive.textColor = Color.white;
        }

        static Texture2D Filled(Color color)
        {
            var made = new Texture2D(1, 1, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            made.SetPixel(0, 0, color);
            made.Apply();
            return made;
        }

        /// <summary>Gives the panel's own label style the chosen font and size, from the game's label (not from a copy made earlier).</summary>
        public static void ApplyLook(GUIStyle style)
        {
            Load();
            if (style == null) return;
            GUIStyle game = (skinFrom != null ? skinFrom : HighLogic.Skin)?.label;
            style.font = font ?? game?.font;
            style.fontSize = Scaled(game != null ? game.fontSize : 0);
        }

        /// <summary>The style of the box the player types into: the text area's, wrapping, in the chosen font and size.</summary>
        public static GUIStyle SayBox(GUIStyle textArea)
        {
            Load();
            string madeFor = fontName + "|" + bigger + "|" + textArea.GetHashCode();
            if (sayBox == null || sayBoxMadeFor != madeFor)
            {
                sayBox = new GUIStyle(textArea) { wordWrap = true, richText = false, fontSize = Size(12) };
                if (font != null) sayBox.font = font;
                sayBoxMadeFor = madeFor;
            }
            return sayBox;
        }

        // ------------------------------------------------------------------ the panel's size

        /// <summary>The panel's width: upstream's 268 unless the player has dragged it wider or narrower.</summary>
        public static float Width { get { Load(); return Mathf.Clamp(width, Narrowest, Mathf.Max(Narrowest, Mathf.Min(Widest, Screen.width))); } }

        /// <summary>The panel's height when the player has set one; 0 when it is as tall as its content.</summary>
        public static float Height { get { Load(); return height <= 0f ? 0f : Mathf.Clamp(height, Lowest, Mathf.Max(Lowest, Screen.height - 40f)); } }

        /// <summary>Whether the player has set a height: then the conversation scrolls, and all of it is kept.</summary>
        public static bool Sized => Height > 0f;

        /// <summary>The size options for the panel's window (no height while it is folded up).</summary>
        public static GUILayoutOption[] WindowSize(bool collapsed) =>
            Sized && !collapsed ? new[] { GUILayout.Width(Width), GUILayout.Height(Height) } : new[] { GUILayout.Width(Width) };

        /// <summary>How many of the conversation's lines are shown: upstream's 5, or all the chat keeps when the panel has a height.</summary>
        public static int ConversationLines => Sized ? 60 : 5;

        /// <summary>How long a line may be before it is cut: upstream's 260, or the whole line when the panel has a height.</summary>
        public static int LineLength => Sized ? 4000 : 260;

        /// <summary>With a height set, the conversation goes in a scroll area that fills the panel, at its end when a line comes (MiddleMark).</summary>
        public static void BeginConversation(int mark)
        {
            if (!Sized) return;
            if (mark != linesSeen) { linesSeen = mark; scroll.y = float.MaxValue; }
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
        }

        /// <summary>Closes the middle's scroll area; while it is empty, shows the bridge's last word instead ("waiting for an AI to connect").</summary>
        public static void EndConversation(int lines, string whileEmpty, GUIStyle label)
        {
            if (lines == 0) GUILayout.Label(Tag(11) + "<color=#a8a8a8>" + (whileEmpty ?? "") + "</color></size>", label);
            if (Sized) GUILayout.EndScrollView();
        }

        // ------------------------------------------------------------------ the middle: the conversation and the notes, in time order

        /// <summary>What a note in the middle tells of: what the AI did (upstream's notes), the flight, or the career.</summary>
        public enum NoteKind { Ai, Flight, Career }

        /// <summary>What the middle shows: everything; the conversation and what the AI did; the conversation only.</summary>
        public enum MiddleShows { Everything, NoGameNews, Conversation }

        static readonly string[] MiddleWords = { "everything", "no game news", "conversation only" };
        static readonly string[] MiddleKeys = { "everything", "no_game_news", "conversation" };
        static readonly string[] MiddleTips = {
            "The conversation, what the AI did, and the flight's and the career's news.",
            "The conversation and what the AI did; no flight or career news.",
            "Only what you and the AI say." };

        /// <summary>One line of the middle: a line of the conversation, or a note (what the AI did, the flight's or the career's news).</summary>
        public sealed class Entry
        {
            public float At;
            public int Order;
            public Api.ChatApi.Line Line;
            public string Note;
            public NoteKind Kind;
        }

        sealed class Noted
        {
            public float At;
            public int Seq;
            public string Stamp, Text;
            public NoteKind Kind;
        }

        const int NotesKept = 150;
        static readonly List<Noted> notes = new List<Noted>();
        static int noteSeq, newsSeen, middleMark;
        static MiddleShows middleShows;

        /// <summary>Keeps one of the bridge's panel notes (what the AI did), with when it came, for the middle.</summary>
        public static void Note(string stamp, string text) => Keep(stamp, text, NoteKind.Ai);

        static void Keep(string stamp, string text, NoteKind kind)
        {
            notes.Add(new Noted { At = Time.realtimeSinceStartup, Seq = ++noteSeq, Stamp = stamp, Text = text, Kind = kind });
            if (notes.Count > NotesKept) notes.RemoveRange(0, notes.Count - NotesKept);
        }

        /// <summary>
        /// The flight's and the career's news, from the flight log where ksp_events and ksp_wait read it (staging, parts lost,
        /// parachutes, landing, a new sphere of influence; contracts, world firsts, research): taken in as each frame begins
        /// (Skin), only at the layout, so the lines drawn are the lines laid out.
        /// </summary>
        static void TakeNews()
        {
            if (Event.current == null || Event.current.type != EventType.Layout) return;
            Pilot.FlightLog log = Pilot.Autopilot.I?.Log;
            if (log == null) return;
            if (log.LastId < newsSeen) newsSeen = 0;
            if (log.LastId == newsSeen) return;
            string stamp = DateTime.Now.ToString("HH:mm:ss");
            foreach (object one in log.Since(newsSeen, NotesKept))
            {
                if (!(one is JObj item) || !(item["event"] is string text) || text.Length == 0) continue;
                Keep(stamp, Readable(text), IsCareer(text) ? NoteKind.Career : NoteKind.Flight);
            }
            newsSeen = log.LastId;
        }

        static bool IsCareer(string text) => text.StartsWith("contract ", StringComparison.Ordinal) || text.StartsWith("world first", StringComparison.Ordinal)
            || text.StartsWith("world reached", StringComparison.Ordinal) || text.StartsWith("researched", StringComparison.Ordinal)
            || text.StartsWith("hired: ", StringComparison.Ordinal) || text.StartsWith("promoted: ", StringComparison.Ordinal)
            || text.StartsWith("dismissed: ", StringComparison.Ordinal) || text.StartsWith("back on the roster: ", StringComparison.Ordinal)
            || text.StartsWith("upgraded: ", StringComparison.Ordinal) || text.StartsWith("building collapsed", StringComparison.Ordinal)
            || text.StartsWith("strategy activated: ", StringComparison.Ordinal) || text.StartsWith("strategy ended: ", StringComparison.Ordinal);

        /// <summary>The flight log's words as the panel says them: its situations ("SUB_ORBITAL") in plain lower case.</summary>
        static string Readable(string text)
        {
            const string situation = "situation changed: ";
            if (!text.StartsWith(situation, StringComparison.Ordinal)) return text;
            return situation + text.Substring(situation.Length).ToLowerInvariant().Replace('_', '-');
        }

        static bool Shows(NoteKind kind) => middleShows == MiddleShows.Everything || (middleShows == MiddleShows.NoGameNews && kind == NoteKind.Ai);

        /// <summary>
        /// Grows whenever a line the middle shows is new (the conversation's newest line, the newest note shown): the middle's
        /// scroll goes to its end then. (A count would stop growing once the lists are full.)
        /// </summary>
        public static int MiddleMark => middleMark;

        /// <summary>The color a note is shown in: what the AI did grey, the flight's news lavender, the career's gold.</summary>
        public static string NoteColor(NoteKind kind) => kind == NoteKind.Flight ? "#c0b4ff" : kind == NoteKind.Career ? "#e8c060" : "#a8a8a8";

        /// <summary>
        /// The middle's lines: the conversation's (upstream's last 5, or all 60 with a height set) and the notes the player has
        /// chosen to see (upstream's last 3, or the last 60), in the order they came; a note with its time.
        /// </summary>
        public static List<Entry> Middle(IList<Api.ChatApi.Line> said)
        {
            Load();
            var list = new List<Entry>();
            int order = 0, newest = 0;
            for (int i = Math.Max(0, said.Count - ConversationLines); i < said.Count; i++)
                list.Add(new Entry { At = said[i].At, Order = order++, Line = said[i] });
            int from = notes.Count;
            if (middleShows != MiddleShows.Conversation)
                for (int take = Sized ? 60 : 3; from > 0 && take > 0; ) { from--; if (Shows(notes[from].Kind)) take--; }
            for (int i = from; i < notes.Count; i++)
            {
                if (!Shows(notes[i].Kind)) continue;
                list.Add(new Entry { At = notes[i].At, Order = order++, Note = notes[i].Stamp + "  " + notes[i].Text, Kind = notes[i].Kind });
                newest = notes[i].Seq;
            }
            middleMark = (said.Count > 0 ? said[said.Count - 1].Id : 0) + newest;
            list.Sort((x, y) => x.At != y.At ? x.At.CompareTo(y.At) : x.Order.CompareTo(y.Order));
            return list;
        }

        /// <summary>
        /// The box the player types into: as wide as the panel and wrapping, from two lines high up to about six, then it
        /// scrolls (with its scroll bar or the wheel). While the player types or moves the cursor by its keys, the box
        /// scrolls only as far as it must to keep the cursor in view, so a line further up can be scrolled to and edited
        /// (the owner: "when editing in the chat window and you scroll up it then scrolls down to the last line but does not
        /// move the cursor and it should not"); when the text grows with the box not being typed in, its end is shown. The
        /// control's name is given here, inside the scroll area, so that it names the box and not the scroll bar.
        /// </summary>
        public static string TypingBox(string text, string controlName, GUIStyle textArea, GUIStyle hint)
        {
            GUIStyle style = SayBox(textArea);
            float line = style.lineHeight > 0f ? style.lineHeight : Size(12) * 1.25f;
            float lowest = line * 2.2f + style.padding.vertical, highest = line * 6f + style.padding.vertical;
            text = text ?? "";
            bool typing = GUI.GetNameOfFocusedControl() == controlName;
            if (!typing && text.Length > boxLength) boxScroll.y = float.MaxValue;
            boxLength = text.Length;
            // Both heights are measured here, at the panel's width, and given: inside a scroll area Unity lays a text box out as
            // if it had no width limit (one line, however long the text), and a scroll area takes the most height it is
            // allowed. So the box is as tall as its text needs (two lines at least), the area as tall as the box up to six
            // lines, and past that the area scrolls the box, with its scroll bar; the conversation has the rest.
            // (No frame of the area's own: the box has one.)
            float wide = Width - GUI.skin.window.padding.horizontal - 10f;
            float need = style.CalcHeight(new GUIContent(text.Length == 0 ? " " : text), wide);
            if (need > highest) need = style.CalcHeight(new GUIContent(text), wide - GUI.skin.verticalScrollbar.fixedWidth - 4f);
            float boxHeight = Mathf.Max(lowest, need);
            float tall = Mathf.Min(boxHeight, highest) + 4f;
            boxScroll = GUILayout.BeginScrollView(boxScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none,
                GUILayout.Height(tall), GUILayout.ExpandHeight(false));
            GUI.SetNextControlName(controlName);
#if DEV
            if (focusBox != 0 && Event.current.type == EventType.Layout) { if (focusBox > 0) GUI.FocusControl(controlName); else GUIUtility.keyboardControl = 0; focusBox = 0; }
#endif
            string before = text;
            bool key = Event.current.type == EventType.KeyDown;
            text = GUILayout.TextArea(text, 600, style, GUILayout.ExpandWidth(true), GUILayout.Height(boxHeight));
            if (typing && (key || text != before)) FollowCursor(style, text, line, tall - 4f);
            boxLength = text.Length;
            // (the hint, inside the box while it is empty and not being typed in; its words, the owner: "change the text in the chat window from "say
            // something to the AI (Enter send.." to "Send Message to AI (Shift+Enter for a new line)"")
            if (text.Length == 0 && GUI.GetNameOfFocusedControl() != controlName && Event.current.type == EventType.Repaint)
            {
                Rect box = GUILayoutUtility.GetLastRect();
                GUI.Label(new Rect(box.x + 5f, box.y + 3f, box.width - 10f, box.height), Tag(11)
                    + "<color=#808080>Send Message to AI (Shift+Enter for a new line)</color></size>", hint);
            }
            GUILayout.EndScrollView();
            return text;
        }

        /// <summary>
        /// Scrolls the box only as far as it must for the cursor's line to be in view: up when the cursor is above what is
        /// shown, down when it is below, not at all when it is in view. Called inside the box's scroll area, just after the
        /// box, while it is being typed in.
        /// </summary>
        static void FollowCursor(GUIStyle style, string text, float line, float shown)
        {
            var editor = GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) as TextEditor;
            if (editor == null) return;
            Rect box = GUILayoutUtility.GetLastRect();
            float top = style.GetCursorPixelPosition(new Rect(0f, 0f, box.width, box.height), new GUIContent(text), editor.cursorIndex).y;
            if (top < boxScroll.y) boxScroll.y = Mathf.Max(0f, top - style.padding.top);
            else if (top + line > boxScroll.y + shown) boxScroll.y = top + line + style.padding.bottom - shown;
        }

#if DEV
        // ------------------------------------------------------------------ development build only: to try the box from outside
        static int focusBox;

        /// <summary>Puts text in the box the player types into, as if typed (panel_look draft: ..., focus: true), to see how the box lays it out.</summary>
        static void SetDraft(string text)
        {
            FieldInfo field = typeof(BridgeHost).GetField("draft", BindingFlags.Instance | BindingFlags.NonPublic);
            if (BridgeHost.Instance == null || field == null) throw new ApiException("The panel is not there to type into.");
            field.SetValue(BridgeHost.Instance, text);
        }
#endif

        // ------------------------------------------------------------------ rows that sit level

        static float ButtonHeight() => Mathf.Max(18f, GUI.skin.button.CalcHeight(new GUIContent("Ag"), 100f));

        /// <summary>Label styles for a row with buttons in it: as tall as a button and centred on it, so the words sit level with the buttons.</summary>
        static void MakeRowStyles(GUIStyle label)
        {
            string madeFor = fontName + "|" + bigger + "|" + label.GetHashCode() + "|" + GUI.skin.GetHashCode();
            if (rowLabel != null && rowMadeFor == madeFor) return;
            float h = ButtonHeight();
            rowLabel = new GUIStyle(label) { wordWrap = false, alignment = TextAnchor.MiddleLeft, fixedHeight = h };
            valueLabel = new GUIStyle(rowLabel) { alignment = TextAnchor.MiddleCenter };
            oneLine = new GUIStyle(label) { wordWrap = false };
            toggleWords = new GUIStyle(label) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            rowMadeFor = madeFor;
        }

        /// <summary>The style of a label in a row with buttons: level with them.</summary>
        public static GUIStyle RowLabel(GUIStyle label) { Load(); MakeRowStyles(label); return rowLabel; }

        /// <summary>The style of a label in a row with buttons, its words centered (the heading's middle).</summary>
        public static GUIStyle CenterLabel(GUIStyle label) { Load(); MakeRowStyles(label); return valueLabel; }

        /// <summary>
        /// A thin line across the panel with a little space either side, between its sections (the owner's choice
        /// answer 9).
        /// </summary>
        public static void Divider()
        {
            GUILayout.Space(3f);
            Rect line = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                Color was = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.18f);
                GUI.DrawTexture(line, Texture2D.whiteTexture);
                GUI.color = was;
            }
            GUILayout.Space(3f);
        }

        /// <summary>The style of a short label that is not to wrap, as wide as its words (the footer's).</summary>
        public static GUIStyle OneLine(GUIStyle label) { Load(); MakeRowStyles(label); return oneLine; }

        /// <summary>The width of a toggle, wide enough that its mark does not run into the words beside it.</summary>
        public static float ToggleWidth => Mathf.Max(28f, Size(22) + 8f);

        /// <summary>
        /// A toggle and its words on one row, the toggle's mark level with the words (the owner: "center the text 'never
        /// silent..' on the button", "It does not seem lined up"). The game's toggle draws its mark (a dot about 15 across)
        /// centered about half its height down its box, the box its natural height; the words' letters, from the tops of
        /// the capitals to the tails below the line, have their middle about 0.59 of a line down (both measured in the
        /// game, 2026-12-02). So the words are centered in the row and the box is placed to put the mark's middle on
        /// theirs (on their first line, when they wrap in a narrow panel). Laid out by hand, as wide as the panel, so that
        /// both heights are known before drawing.
        /// </summary>
        public static bool ToggleRow(bool on, string words, GUIStyle label)
        {
            Load(); MakeRowStyles(label);
            GUIStyle toggle = GUI.skin.toggle;
            const float gap = 4f, lettersMiddle = 0.59f;
            float natural = toggle.fixedHeight > 0f ? toggle.fixedHeight : toggle.CalcSize(new GUIContent("")).y;
            float markMiddle = natural / 2f - 1f;                                                   // down the toggle's box
            float wide = Mathf.Max(40f, Width - GUI.skin.window.padding.horizontal - ToggleWidth - gap);
            GUIContent content = new GUIContent(words);
            float tall = toggleWords.CalcHeight(content, wide);
            float line = toggleWords.CalcHeight(content, 100000f) - toggleWords.padding.vertical;   // one line of them
            float row = Mathf.Max(natural, tall);
            Rect at = GUILayoutUtility.GetRect(1f, row, GUILayout.ExpandWidth(true));
            float wordsTop = at.y + (row - tall) / 2f;
            float markTop = wordsTop + toggleWords.padding.top + line * lettersMiddle - markMiddle;
            bool now = GUI.Toggle(new Rect(at.x, markTop, ToggleWidth, natural), on, "", toggle);
            GUI.Label(new Rect(at.x + ToggleWidth + gap, wordsTop, Mathf.Max(wide, at.width - ToggleWidth - gap), tall), content, toggleWords);
#if DEV
            devToggle = "natural " + natural + ", fixed " + toggle.fixedHeight + ", overflow " + toggle.overflow + ", words " + tall + " (a line " + line
                + ", padding " + toggleWords.padding + "), row " + row + ", box at " + (markTop - at.y) + ", words at " + (wordsTop - at.y);
#endif
            return now;
        }

#if DEV
        static string devToggle = "not drawn";
#endif

        /// <summary>
        /// Two toggles side by side on one row, each drawn as ToggleRow draws its one in half the width; returns the first,
        /// the second in now2 (cs15: "AI Update 20s" and "Realtime AI", the owner: "Can we put the option
        /// turned off next to the Update every 20 seconds").
        /// </summary>
        public static bool TogglePair(bool on, string words, bool on2, string words2, string tip2, GUIStyle label, out bool now2)
        {
            Load(); MakeRowStyles(label);
            GUIStyle toggle = GUI.skin.toggle;
            const float gap = 4f, between = 10f;
            float natural = toggle.fixedHeight > 0f ? toggle.fixedHeight : toggle.CalcSize(new GUIContent("")).y;
            float half = Mathf.Max(60f, (Width - GUI.skin.window.padding.horizontal - between) / 2f);
            float wide = Mathf.Max(30f, half - ToggleWidth - gap);
            GUIContent first = new GUIContent(words), second = new GUIContent(words2, tip2);
            float tall1 = toggleWords.CalcHeight(first, wide), tall2 = toggleWords.CalcHeight(second, wide);
            float line = toggleWords.CalcHeight(first, 100000f) - toggleWords.padding.vertical;   // one line of them
            float row = Mathf.Max(natural, Mathf.Max(tall1, tall2));
            Rect at = GUILayoutUtility.GetRect(1f, row, GUILayout.ExpandWidth(true));
            float each = (at.width - between) / 2f;
            bool now = ToggleIn(new Rect(at.x, at.y, each, row), on, first, tall1, line, natural, gap, toggle);
            now2 = ToggleIn(new Rect(at.x + each + between, at.y, each, row), on2, second, tall2, line, natural, gap, toggle);
            return now;
        }

        /// <summary>
        /// The tooltip of whatever the pointer is over, drawn over the panel last of all, so it never moves anything (the
        /// game's skin draws none by itself: until 2026-12-02 no tooltip in the panel was ever seen). Below the pointer, or
        /// above it when there is no room below; inside the panel, whose window clips what it draws.
        /// </summary>
        public static void DrawTooltip(float panelHeight)
        {
            if (Event.current.type != EventType.Repaint) return;
            string tip = GUI.tooltip;
            if (string.IsNullOrEmpty(tip) || panelHeight <= 0f) return;
            if (tipStyle == null || tipStyle.fontSize != Size(11))
                tipStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false, fontSize = Size(11), alignment = TextAnchor.UpperLeft, padding = new RectOffset(6, 6, 4, 4) };
            tipStyle.normal.textColor = new Color(0.92f, 0.94f, 0.96f);
            var content = new GUIContent(tip);
            float w = Mathf.Min(Width - 16f, 360f);
            float h = tipStyle.CalcHeight(content, w);
            Vector2 at = Event.current.mousePosition;
            float x = Mathf.Clamp(at.x + 12f, 4f, Mathf.Max(4f, Width - w - 4f));
            float y = at.y + 20f;
            if (y + h > panelHeight - 4f) y = Mathf.Max(2f, at.y - h - 6f);
            var box = new Rect(x, y, w, h);
            Color was = GUI.color;
            GUI.color = new Color(0.08f, 0.09f, 0.11f, 0.96f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(0.45f, 0.5f, 0.55f, 1f);
            GUI.DrawTexture(new Rect(x, y, w, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x, y + h - 1f, w, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x, y, 1f, h), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x + w - 1f, y, 1f, h), Texture2D.whiteTexture);
            GUI.color = was;
            GUI.Label(box, content, tipStyle);
        }

        static GUIStyle tipStyle;

        /// <summary>One toggle and its words in the space given, the mark level with the words' first line (as ToggleRow).</summary>
        static bool ToggleIn(Rect at, bool on, GUIContent content, float tall, float line, float natural, float gap, GUIStyle toggle)
        {
            const float lettersMiddle = 0.59f;
            float markMiddle = natural / 2f - 1f;
            float wordsTop = at.y + (at.height - tall) / 2f;
            float markTop = wordsTop + toggleWords.padding.top + line * lettersMiddle - markMiddle;
            bool now = GUI.Toggle(new Rect(at.x, markTop, ToggleWidth, natural), on, new GUIContent("", content.tooltip), toggle);
            GUI.Label(new Rect(at.x + ToggleWidth + gap, wordsTop, Mathf.Max(20f, at.width - ToggleWidth - gap), tall), content, toggleWords);
            return now;
        }

        /// <summary>
        /// The four corners that resize the panel, each marked with a small grey angle, and the dragging of them: the right
        /// and bottom ones move those edges; the left and top ones move theirs, the panel's other edges staying where they
        /// are. Called before the panel's own carrying, which would otherwise take the click; the pointer is followed through
        /// the screen's own position, as the panel's carrying is, so it keeps up when the pointer leaves the panel.
        /// </summary>
        public static void ResizeCorner(ref Rect window, float panelHeight, bool collapsed)
        {
            if (collapsed || panelHeight <= 0f) { held = Corner.None; return; }
            float w = Width, h = panelHeight, side = 16f;
            Event e = Event.current;
            int id = GUIUtility.GetControlID(ResizeHint, FocusType.Passive);
            if (e.type == EventType.Repaint)
            {
                DrawCorner(new Rect(0f, 0f, side, side), true, true, held == Corner.TopLeft);
                DrawCorner(new Rect(w - side, 0f, side, side), false, true, held == Corner.TopRight);
                DrawCorner(new Rect(0f, h - side, side, side), true, false, held == Corner.BottomLeft);
                DrawCorner(new Rect(w - side, h - side, side, side), false, false, held == Corner.BottomRight);
            }
            if (e.GetTypeForControl(id) == EventType.MouseDown && e.button == 0)
            {
                Vector2 at = e.mousePosition;
                bool left = at.x <= side, right = at.x >= w - side, top = at.y <= side, bottom = at.y >= h - side;
                Corner c = top && left ? Corner.TopLeft : top && right ? Corner.TopRight : bottom && left ? Corner.BottomLeft
                    : bottom && right ? Corner.BottomRight : Corner.None;
                if (c != Corner.None)
                {
                    held = c;
                    resizeFrom = Input.mousePosition;
                    resizeStart = new Rect(window.x, window.y, w, Sized ? Height : h);
                    GUIUtility.hotControl = id;
                    e.Use();
                }
            }
            if (held == Corner.None) return;
            if (!Input.GetMouseButton(0))
            {
                held = Corner.None;
                if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                Save();
                return;
            }
            Vector2 now = Input.mousePosition;
            float dx = now.x - resizeFrom.x, dy = resizeFrom.y - now.y;        // (the screen's y counts upwards)
            bool fromLeft = held == Corner.TopLeft || held == Corner.BottomLeft, fromTop = held == Corner.TopLeft || held == Corner.TopRight;
            float newWidth = Mathf.Clamp(resizeStart.width + (fromLeft ? -dx : dx), Narrowest, Widest);
            float newHeight = Mathf.Max(Lowest, resizeStart.height + (fromTop ? -dy : dy));
            pendingWidth = newWidth;
            pendingHeight = newHeight;
            if (fromLeft) window.x = resizeStart.x + resizeStart.width - newWidth;
            if (fromTop) window.y = resizeStart.y + resizeStart.height - newHeight;
            if (e.GetTypeForControl(id) == EventType.MouseDrag || e.GetTypeForControl(id) == EventType.MouseUp) e.Use();
        }

        static void DrawCorner(Rect corner, bool left, bool top, bool lit)
        {
            Color was = GUI.color;
            GUI.color = new Color(0.75f, 0.75f, 0.75f, lit ? 1f : 0.45f);
            float x = left ? corner.x + 3f : corner.xMax - 13f, y = top ? corner.y + 3f : corner.yMax - 5f;
            GUI.DrawTexture(new Rect(x, y, 10f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(left ? corner.x + 3f : corner.xMax - 5f, top ? corner.y + 3f : corner.yMax - 13f, 2f, 10f), Texture2D.whiteTexture);
            GUI.color = was;
        }

        /// <summary>Takes a new size in, within bounds.</summary>
        static void Commit()
        {
            if (pendingWidth >= 0f) { width = Mathf.Clamp(pendingWidth, Narrowest, Widest); pendingWidth = -1f; }
            if (pendingHeight >= 0f) { height = pendingHeight <= 0f ? 0f : Mathf.Max(Lowest, pendingHeight); pendingHeight = -1f; }
        }

        // ------------------------------------------------------------------ the picker

        /// <summary>
        /// The picker: the font, back or on through the choices; the size of all the text; the panel's size back to upstream's.
        /// Each value sits between its two buttons, the values one width, so the buttons line up in columns down the rows.
        /// </summary>
        public static void DrawPicker(GUIStyle label)
        {
            Load();
            MakeRowStyles(label);
            float h = ButtonHeight(), key = Size(11) * 6.5f, small = Mathf.Max(24f, h * 1.25f), value = Size(11) * 10f;
            GUILayout.BeginHorizontal();
            GUILayout.Label(Tag(11) + "Font</size>", rowLabel, GUILayout.Width(key));
            if (GUILayout.Button(new GUIContent("<", "The font before this one."), GUILayout.Width(small), GUILayout.Height(h))) Step(-1);
            GUILayout.Label(Tag(11) + (fontName == GameFont ? "the game's" : fontName) + "</size>", valueLabel, GUILayout.Width(value));
            if (GUILayout.Button(new GUIContent(">", "The next font."), GUILayout.Width(small), GUILayout.Height(h))) Step(+1);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(Tag(11) + "Text size</size>", rowLabel, GUILayout.Width(key));
            if (GUILayout.Button(new GUIContent("-", "Smaller."), GUILayout.Width(small), GUILayout.Height(h)) && bigger > Smallest) { bigger--; Save(); }
            GUILayout.Label(Tag(11) + (bigger == 0 ? "as it was" : (bigger > 0 ? "+" : "") + bigger) + "</size>", valueLabel, GUILayout.Width(value));
            if (GUILayout.Button(new GUIContent("+", "Bigger."), GUILayout.Width(small), GUILayout.Height(h)) && bigger < Largest) { bigger++; Save(); }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(Tag(11) + "Middle</size>", rowLabel, GUILayout.Width(key));
            int shows = (int)middleShows, kinds = MiddleWords.Length;
            if (GUILayout.Button(new GUIContent("<", "Show more in the middle."), GUILayout.Width(small), GUILayout.Height(h))) { middleShows = (MiddleShows)((shows + kinds - 1) % kinds); Save(); }
            GUILayout.Label(new GUIContent(Tag(11) + MiddleWords[shows] + "</size>", MiddleTips[shows]), valueLabel, GUILayout.Width(value));
            if (GUILayout.Button(new GUIContent(">", "Show less in the middle."), GUILayout.Width(small), GUILayout.Height(h))) { middleShows = (MiddleShows)((shows + 1) % kinds); Save(); }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(Tag(11) + "Buttons</size>", rowLabel, GUILayout.Width(key));
            if (GUILayout.Button(new GUIContent("<", "The game's buttons, or flat ones."), GUILayout.Width(small), GUILayout.Height(h))) { flat = !flat; Save(); }
            GUILayout.Label(Tag(11) + (flat ? "flat" : "the game's") + "</size>", valueLabel, GUILayout.Width(value));
            if (GUILayout.Button(new GUIContent(">", "The game's buttons, or flat ones."), GUILayout.Width(small), GUILayout.Height(h))) { flat = !flat; Save(); }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(Tag(11) + "Panel</size>", rowLabel, GUILayout.Width(key));
            GUILayout.Space(small + GUI.skin.button.margin.horizontal / 2f);
            GUILayout.Label(Tag(11) + Math.Round(Width) + " x " + (Sized ? Math.Round(Height).ToString(CultureInfo.InvariantCulture) : "auto") + "</size>", valueLabel, GUILayout.Width(value));
            if (GUILayout.Button(new GUIContent("Reset", "Back to the panel's own size; drag any corner to change it."), GUILayout.ExpandWidth(false), GUILayout.Height(h)))
            {
                pendingWidth = UpstreamWidth;
                pendingHeight = 0f;
                Commit();
                Save();
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }

        static void Step(int by)
        {
            List<string> list = Choices();
            int at = Math.Max(0, list.FindIndex(n => string.Equals(n, fontName, StringComparison.OrdinalIgnoreCase)));
            SetFont(list[(at + by + list.Count) % list.Count], false);
            Save();
        }

        // ------------------------------------------------------------------ fonts

        /// <summary>The game's own font, then the offered fonts this computer has, then a chosen font not among them.</summary>
        static List<string> Choices()
        {
            if (choices == null)
            {
                choices = new List<string> { GameFont };
                foreach (string want in Offered)
                    foreach (string have in Installed())
                        if (string.Equals(want, have, StringComparison.OrdinalIgnoreCase)) { choices.Add(have); break; }
            }
            if (!choices.Exists(n => string.Equals(n, fontName, StringComparison.OrdinalIgnoreCase))) choices.Add(fontName);
            return choices;
        }

        static string[] Installed()
        {
            if (installed == null)
            {
                try { installed = Font.GetOSInstalledFontNames() ?? new string[0]; }
                catch (Exception ex) { installed = new string[0]; BridgeHost.LogWarn("panel fonts: " + ex.Message); }
            }
            return installed;
        }

        /// <summary>Takes a font by name (any case); an unknown name is refused when asked for, or falls back to the game's when read back.</summary>
        static void SetFont(string name, bool refuseUnknown)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || string.Equals(name, GameFont, StringComparison.OrdinalIgnoreCase)) { fontName = GameFont; font = null; return; }
            string have = Array.Find(Installed(), n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            if (have == null)
            {
                if (refuseUnknown) throw new ApiException("This computer has no font '" + name + "' that the game can see. panel_look lists them (installed).");
                fontName = GameFont; font = null; return;
            }
            Font made = null;
            try { made = Font.CreateDynamicFontFromOSFont(have, 13); }
            catch (Exception ex) { BridgeHost.LogWarn("panel font " + have + ": " + ex.Message); }
            if (made == null)
            {
                if (refuseUnknown) throw new ApiException("The font '" + have + "' could not be loaded.");
                fontName = GameFont; font = null; return;
            }
            fontName = have;
            font = made;
        }

        // ------------------------------------------------------------------ kept between games

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                string[] kept = File.ReadAllText(FilePath).Trim().Split('|');
                if (kept.Length > 1 && int.TryParse(kept[1], out int n)) bigger = Mathf.Clamp(n, Smallest, Largest);
                if (kept.Length > 2 && float.TryParse(kept[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float w)) width = Mathf.Clamp(w, Narrowest, Widest);
                if (kept.Length > 3 && float.TryParse(kept[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float h)) height = h <= 0f ? 0f : Mathf.Max(Lowest, h);
                if (kept.Length > 4) middleShows = MiddleFrom(kept[4]) ?? MiddleShows.Everything;
                if (kept.Length > 5) flat = kept[5].Trim() == "flat";
                SetFont(kept[0], false);
            }
            catch (Exception ex) { BridgeHost.LogWarn("panel look: " + ex.Message); }
        }

        static void Save()
        {
            Commit();
            try
            {
                File.WriteAllText(FilePath, fontName + "|" + bigger + "|" + Math.Round(width).ToString(CultureInfo.InvariantCulture)
                    + "|" + Math.Round(height).ToString(CultureInfo.InvariantCulture) + "|" + MiddleKeys[(int)middleShows] + "|" + (flat ? "flat" : "game"));
            }
            catch (Exception ex) { BridgeHost.LogWarn("panel look: " + ex.Message); }
        }

        /// <summary>A choice of the middle by its key or its words (any case); null for neither.</summary>
        static MiddleShows? MiddleFrom(string name)
        {
            name = (name ?? "").Trim();
            for (int n = 0; n < MiddleKeys.Length; n++)
                if (string.Equals(name, MiddleKeys[n], StringComparison.OrdinalIgnoreCase) || string.Equals(name, MiddleWords[n], StringComparison.OrdinalIgnoreCase))
                    return (MiddleShows)n;
            return null;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs05 (the owner: "Can we add a pick font option
//                     and add that as CS05 for the AI Menu").
// 2026-12-02 - 1.1.0: The size for the whole panel (the game's skin copied in the chosen font
//                     and size: title, buttons, toggles, boxes); the Mac's own font families
//                     offered first, and panel_look lists every font the game can see; the
//                     panel resizable from its bottom right corner, the conversation then
//                     scrolling with all of it kept; Reset in the picker (the owner: "the font is
//                     for the whole window. Also can we create a resizable window?", form
//                     a review answers 2 to 4).
// 2026-12-02 - 1.2.0: Any corner resizes the panel; labels sit level with the buttons in their
//                     rows (the heading, the picker); the picker roomier; the box scrolls past
//                     about six lines; a placeholder in an empty conversation; a toggle wide
//                     enough for its mark
//                     (the owner: "We need the fonts and buttons to look better", "make the resize
//                     happen from any corner", "move the build number to the right side").
// 2026-12-02 - 1.2.1: The box given the height its text needs, measured at the panel's width:
//                     inside a scroll area Unity laid it out as one line however long the text,
//                     so it stayed two lines high, clipped its text, and left a gap under it
//                     (the owner: "the typing area does not work to scroll correctly"). In the
//                     development build, panel_look takes draft and focus, to try the box.
// 2026-12-02 - 1.3.0: The middle shows what the AI did among the conversation, in time order,
//                     and "waiting for an AI to connect" while empty (the owner: "Move the message
//                     'Waiting for an AI to Connect' to the Middle message").
// 2026-12-02 - 1.4.0: Text up to +16 (sizes to 40); in the picker each value between its two
//                     buttons, one width for all, the buttons in columns (the owner: "The font only
//                     goes to +8 can it go bigger?", "have the buttons ... more around the
//                     selection but keep in alignment").
// 2026-12-02 - 1.5.0: ToggleRow, the toggle's words level with its mark; OneLine, for the
//                     footer's port (left) and count of commands (right) (the owner: "center the
//                     text 'never silent..' on the button and also mv the command to the
//                     right side and keep port to the left. Also Upper case Port and
//                     Command").
// 2026-12-02 - 1.5.1: The toggle's mark placed level with the words' letters, as measured in
//                     the game (the owner: "It does not seem lined up"); a development build's
//                     panel_look reports how the row was measured (dev_toggle).
// 2026-12-02 - 1.5.2: The box follows the cursor while being typed in, not the end of the
//                     text: a line further up can be scrolled to and edited (the owner: "when
//                     editing in the chat window and you scroll up it then scrolls down to the
//                     last line but does not move the cursor and it should not").
// 2026-12-02 - 1.6.0: Divider, thin lines between the panel's sections (the owner, form
//                     a review answer 9); CenterLabel, for the heading's middle (cs07).
// 2026-12-02 - 1.7.0: The flight's and the career's news in the middle, from the flight log,
//                     lavender and gold among the AI's grey notes; the picker's "Middle"
//                     (everything, no game news, conversation only) and "Buttons" (the game's,
//                     or flat), kept with the rest and taken by panel_look (the owner, form
//                     a review answers 6 and 8); the middle's scroll goes to its end on
//                     each new line it shows, also once its lists are full (MiddleMark).
// 2026-12-02 - 1.7.1: Career news also: the roster's (cs09: hired, promoted, dismissed, back
//                     on the roster), the buildings' (cs10: upgraded, collapsed) and the AI's
//                     strategy changes (cs10: activated, ended).
// 2026-12-02 - 1.8.0: TogglePair, two toggles side by side on one row: "Update every 20
//                     seconds" and "Realtime AI" (cs15, Api.RealtimeAi; the owner: "For
//                     thinking", then "Can we put the option turned off next to the Update
//                     every 20 seconds").
// 2026-12-02 - 1.8.1: The chat box's hint "Send Message to AI (Shift+Enter for a new line)"
//                     (the owner: "change the text in the chat window from "say something to the
//                     AI (Enter send.." to "Send Message to AI (Shift+Enter for a new line)"").
// 2026-12-02 - 1.8.2: DrawTooltip, the panel's tooltips drawn over it at last (the game's skin
//                     draws none); the AI Freeze line's breakdown is one, so the panel no longer
//                     grows under the pointer (the owner: "the AI Bridge panel is expanding by it's
//                     self while I move around").
//-------------------------------------------------------------------------------------/
