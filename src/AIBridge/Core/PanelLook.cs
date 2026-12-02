//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Core/PanelLook.cs
// Version: 1.0.0
// Changed: 2026-12-02 10:30:00 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The AI panel's look, chosen by the player: its font (one of this computer's own, or
//   the game's) and how much bigger its conversation and chat box are. The "Aa" button in
//   the panel opens the picker; the command panel_look does the same from outside.
//   Kept in PluginData/panel_look.txt, as the panel keeps its other settings.
//   FORK: cs05 -- CustomCodeDoc/change-sets/cs05-panel-font-and-chat-box.md
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AIBridge
{
    /// <summary>The panel's font and the size of its conversation and chat box.</summary>
    public static class PanelLook
    {
        /// <summary>The name that stands for the game's own font.</summary>
        public const string GameFont = "game";

        // Offered first, in this order, where this computer has them; any other installed font can be named too.
        static readonly string[] Offered = { "Arial", "Helvetica", "Verdana", "Tahoma", "Trebuchet MS", "Segoe UI", "Calibri",
            "Georgia", "Menlo", "Consolas", "Courier New", "DejaVu Sans", "Liberation Sans", "Noto Sans" };
        const int Smallest = -2, Largest = 8;

        static bool loaded;
        static string fontName = GameFont;
        static int bigger;
        static Font font;                                   // null: the game's own
        static List<string> choices;
        static string[] installed;
        static readonly Dictionary<GUIStyle, Font> original = new Dictionary<GUIStyle, Font>();
        static GUIStyle sayBox;
        static string sayBoxMadeFor;

        /// <summary>Whether the picker shows in the panel (the "Aa" button).</summary>
        public static bool PickerOpen;

        static string FilePath => BridgeHost.DataDir + "panel_look.txt";

        public static void Register()
        {
            Rpc.Sync("panel_look", "The AI panel's font and how much bigger its conversation and chat box are. params: {font: a name from fonts (game: the game's own), bigger: " + Smallest + " to " + Largest + " (0: as it was)}; with neither, it only says what they are", a =>
            {
                Load();
                if (a.Has("font")) SetFont(a.Str("font"), true);
                if (a.Has("bigger")) bigger = Mathf.Clamp((int)Math.Round(a.Num("bigger", 0)), Smallest, Largest);
                if (a.Has("font") || a.Has("bigger")) Save();
                return new JObj().Add("font", fontName).Add("bigger", bigger).Add("fonts", new List<object>(Choices().ToArray()));
            }).AlwaysAllowed = true;
        }

        /// <summary>A text size of the panel's, made bigger as the player chose (sizes 8 to 32).</summary>
        public static int Size(int size) { Load(); return Mathf.Clamp(size + bigger, 8, 32); }

        /// <summary>The rich-text tag that opens a size of the panel's, made bigger as the player chose.</summary>
        public static string Tag(int size) => "<size=" + Size(size) + ">";

        /// <summary>Gives a style the chosen font (or back its own, for the game's).</summary>
        public static void ApplyFont(GUIStyle style)
        {
            Load();
            if (style == null) return;
            if (!original.ContainsKey(style)) original[style] = style.font;
            style.font = font ?? original[style];
        }

        /// <summary>The style of the box the player types into: the text area's, wrapping, in the chosen font and size.</summary>
        public static GUIStyle SayBox(GUIStyle textArea)
        {
            Load();
            string madeFor = fontName + "|" + bigger;
            if (sayBox == null || sayBoxMadeFor != madeFor)
            {
                sayBox = new GUIStyle(textArea) { wordWrap = true, richText = false, fontSize = Size(12) };
                if (font != null) sayBox.font = font;
                sayBoxMadeFor = madeFor;
            }
            return sayBox;
        }

        /// <summary>The picker: the font, one step back or on through the choices, and the size, smaller or bigger.</summary>
        public static void DrawPicker(GUIStyle label)
        {
            Load();
            GUILayout.BeginHorizontal();
            GUILayout.Label("<size=11>Font</size>", label, GUILayout.Width(62));
            if (GUILayout.Button(new GUIContent("<", "The font before this one."), GUILayout.Width(24))) Step(-1);
            GUILayout.Label("<size=11>" + (fontName == GameFont ? "the game's" : fontName) + "</size>", label);
            if (GUILayout.Button(new GUIContent(">", "The next font."), GUILayout.Width(24))) Step(+1);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("<size=11>Text size</size>", label, GUILayout.Width(62));
            if (GUILayout.Button(new GUIContent("-", "Smaller."), GUILayout.Width(24)) && bigger > Smallest) { bigger--; Save(); }
            GUILayout.Label("<size=11>" + (bigger == 0 ? "as it was" : (bigger > 0 ? "+" : "") + bigger) + "</size>", label);
            if (GUILayout.Button(new GUIContent("+", "Bigger."), GUILayout.Width(24)) && bigger < Largest) { bigger++; Save(); }
            GUILayout.EndHorizontal();
        }

        static void Step(int by)
        {
            List<string> list = Choices();
            int at = Math.Max(0, list.FindIndex(n => string.Equals(n, fontName, StringComparison.OrdinalIgnoreCase)));
            SetFont(list[(at + by + list.Count) % list.Count], false);
            Save();
        }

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
                if (refuseUnknown) throw new ApiException("This computer has no font '" + name + "'. panel_look lists the ones offered; any installed font can be named.");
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

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                string[] kept = File.ReadAllText(FilePath).Trim().Split('|');
                if (kept.Length > 1 && int.TryParse(kept[1], out int n)) bigger = Mathf.Clamp(n, Smallest, Largest);
                SetFont(kept[0], false);
            }
            catch (Exception ex) { BridgeHost.LogWarn("panel look: " + ex.Message); }
        }

        static void Save()
        {
            try { File.WriteAllText(FilePath, fontName + "|" + bigger); }
            catch (Exception ex) { BridgeHost.LogWarn("panel look: " + ex.Message); }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs05 (the owner: "Can we add a pick font option
//                     and add that as CS05 for the AI Menu").
//-------------------------------------------------------------------------------------/
