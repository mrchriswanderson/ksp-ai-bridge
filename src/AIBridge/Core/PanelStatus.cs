//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Core/PanelStatus.cs
// Version: 1.1.1
// Changed: 2026-12-02 10:56:02 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   What the AI and the ship are doing, for the AI panel. In the middle of the heading,
//   between the status and the buttons: the AI's tool running now, in words, by name and
//   for how long ("waiting on the ship · ksp_wait · 12 s"), or "Thinking…", "Listening
//   for you", "Done: waiting for you" (Chris, form Mac-1202-ef87 answers 2 and 3). Under
//   the heading, between thin lines, the ship: the autopilot's line, where the ship is
//   (body, situation, altitude, apoapsis and periapsis) and what it has left (stage, fuel,
//   delta-v), only while flying (answer 4: "look at the A, B and C"); one line of the ship
//   while the panel is minimized (Chris: "when minimized, is showing the status ... and
//   also one more line there for the updates"). In flight, a fourth line: the mission's AI
//   Freeze % from the flight recorder (cs17), on one line that never wraps, its breakdown
//   its tooltip (PanelLook.DrawTooltip), and "· AI Freeze 83%" at the end of the minimized
//   line.
//   FORK: cs07 -- CustomCodeDoc/change-sets/cs07-ai-status-colors.md
//   FORK: cs17 -- CustomCodeDoc/change-sets/cs17-flight-recorder-and-stats.md (the AI Freeze % line)
//-------------------------------------------------------------------------------------/
using System;
using System.Globalization;
using UnityEngine;

namespace AIBridge
{
    /// <summary>The AI's activity in the panel's heading, and the ship's status under it.</summary>
    public static class PanelStatus
    {
        // ------------------------------------------------------------------ the heading's middle: what the AI is doing

        /// <summary>What the AI is doing now, in words, and the color to say it in; null when there is nothing to say.</summary>
        public static string Activity(AiStatus.State state, out string color)
        {
            color = "#c8d0d8";
            if (state == AiStatus.State.Offline || state == AiStatus.State.Paused) return null;
            string doing = Api.Company.Doing(out string tool, out float since);
            if (doing != null) return Plain(doing) + (string.IsNullOrEmpty(tool) ? "" : " · " + Plain(tool)) + " · " + Seconds(since);
            if (Api.ChatApi.Listening) { color = "#9fe8b0"; return "Listening for you"; }
            if (Api.Company.AtWork) { color = "#9fe8b0"; return "Thinking…"; }
            if (state != AiStatus.State.NotConnected) { color = "#a0a0a0"; return Api.Company.HasWorked ? "Done: waiting for you" : "Waiting for you"; }
            return null;
        }

        /// <summary>
        /// The heading's middle: whatever room the status and the buttons leave, the activity centered in it, cut short
        /// with "…" when it does not fit. Drawn by hand at the repaint, so the row's layout never depends on the words.
        /// </summary>
        public static void DrawActivity(AiStatus.State state, GUIStyle label)
        {
            GUIStyle style = PanelLook.CenterLabel(label);
            Rect at = GUILayoutUtility.GetRect(GUIContent.none, style, GUILayout.ExpandWidth(true), GUILayout.MinWidth(0f));
            if (Event.current.type != EventType.Repaint) return;
            string words = Activity(state, out string color);
            if (words == null) return;
            string open = PanelLook.Tag(10) + "<color=" + color + ">", close = "</color></size>";
            GUI.Label(at, open + Fit(words, style, open, close, at.width - 6f) + close, style);
        }

        // ------------------------------------------------------------------ under the heading: the ship

        static float measuredAt = -10f;
        static string pilot, where, left;

        /// <summary>
        /// The ship's lines, measured at most twice a second and only at the layout, so that the lines drawn are the lines
        /// laid out.
        /// </summary>
        static void Measure()
        {
            if (Event.current.type != EventType.Layout || Time.realtimeSinceStartup - measuredAt < 0.5f) return;
            measuredAt = Time.realtimeSinceStartup;
            pilot = where = left = null;
            try { pilot = Pilot.Autopilot.Describe(); } catch (Exception) { }
            if (!HighLogic.LoadedSceneIsFlight) return;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return;
            try { where = Where(v); left = Left(v); } catch (Exception) { }
        }

        /// <summary>Where the ship is: its body, its situation and height, and its apoapsis and periapsis while off the ground.</summary>
        static string Where(Vessel v)
        {
            string body = Api.Places.Name(v.mainBody), alt = Distance(v.altitude), at;
            switch (v.situation)
            {
                case Vessel.Situations.PRELAUNCH: at = "ready to launch"; break;
                case Vessel.Situations.LANDED: at = "landed"; break;
                case Vessel.Situations.SPLASHED: at = "splashed down"; break;
                case Vessel.Situations.FLYING: at = "flying at " + alt; break;
                case Vessel.Situations.SUB_ORBITAL: at = "sub-orbital at " + alt; break;
                case Vessel.Situations.ORBITING: at = "in orbit at " + alt; break;
                case Vessel.Situations.ESCAPING: at = "escaping at " + alt; break;
                case Vessel.Situations.DOCKED: at = "docked at " + alt; break;
                default: at = alt; break;
            }
            string line = body + ": " + at;
            if (!v.LandedOrSplashed && v.situation != Vessel.Situations.PRELAUNCH && v.orbit != null)
            {
                if (v.orbit.eccentricity < 1.0) line += " · apoapsis " + Distance(v.orbit.ApA);
                line += " · periapsis " + Distance(v.orbit.PeA);
            }
            return line;
        }

        /// <summary>What the ship has left: its stage, its propellant by mass, and its delta-v as the game counts it.</summary>
        static string Left(Vessel v)
        {
            double have = 0, full = 0;
            foreach (Part p in v.parts)
                foreach (PartResource r in p.Resources)
                    if (r.info != null && (r.resourceName == "LiquidFuel" || r.resourceName == "Oxidizer" || r.resourceName == "SolidFuel" || r.resourceName == "XenonGas"))
                    { have += r.amount * r.info.density; full += r.maxAmount * r.info.density; }
            string line = "stage " + v.currentStage;
            if (full > 0) line += " · fuel " + Math.Round(100.0 * have / full).ToString(CultureInfo.InvariantCulture) + "%";
            VesselDeltaV dv = v.VesselDeltaV;
            if (dv != null && dv.IsReady) line += " · delta-v " + Math.Round(dv.TotalDeltaVActual).ToString("N0", CultureInfo.InvariantCulture) + " m/s";
            return line;
        }

        /// <summary>
        /// The ship under the heading. Open: between thin lines, the autopilot's line (what the bridge is holding or
        /// running for the AI, upstream's line, now named) and, while flying, where the ship is and what it has left.
        /// Minimized: one line, where the ship is and what it has left, cut short to fit. In flight, the mission's AI Freeze %
        /// (the flight recorder, cs17): a line of its own when open, at the end of the one line when minimized.
        /// </summary>
        public static void DrawShip(GUIStyle label, bool minimized)
        {
            Measure();
            string open = PanelLook.Tag(10) + "<color=#c8d0d8>", close = "</color></size>";
            // FORK: cs17 -- CustomCodeDoc/change-sets/cs17-flight-recorder-and-stats.md (the AI Freeze % line)
            string freeze = Api.FlightRecorder.PanelLine(out string tip, out string brief);
            if (minimized)
            {
                if (where == null) return;
                GUIStyle one = PanelLook.OneLine(label);
                string line = where + (left != null ? " · " + left : "");
                Rect at = GUILayoutUtility.GetRect(new GUIContent(open + "Ag" + close), one, GUILayout.ExpandWidth(true), GUILayout.MinWidth(0f));
                if (Event.current.type == EventType.Repaint)
                {
                    // (the AI Freeze figure kept whole at the end: only the ship's words are cut short)
                    string end = brief != null ? " · " + brief : "";
                    float endWidth = brief != null ? one.CalcSize(new GUIContent(open + end + close)).x : 0f;
                    GUI.Label(at, open + Fit(line, one, open, close, at.width - 4f - endWidth) + end + close, one);
                }
                return;
            }
            if (pilot == null && where == null && freeze == null) { PanelLook.Divider(); return; }
            PanelLook.Divider();
            if (pilot != null) GUILayout.Label(PanelLook.Tag(10) + "<color=#80c8ff>Autopilot: " + Plain(pilot) + "</color></size>", label);
            if (where != null) GUILayout.Label(open + where + close, label);
            if (left != null) GUILayout.Label(open + left + close, label);
            if (freeze != null)
            {
                // (one line, cut short at its end, never wrapping, and its breakdown a tooltip: the panel keeps its height.
                // A breakdown drawn as lines under it while the pointer was over it made the panel grow and shrink.)
                GUIStyle one = PanelLook.OneLine(label);
                Rect at = GUILayoutUtility.GetRect(new GUIContent(open + "Ag" + close), one, GUILayout.ExpandWidth(true), GUILayout.MinWidth(0f));
                if (Event.current.type == EventType.Repaint)
                {
                    string rest = brief != null && freeze.StartsWith(brief, StringComparison.Ordinal) ? freeze.Substring(brief.Length) : "";
                    float figureWidth = one.CalcSize(new GUIContent(open + brief + close)).x;
                    GUI.Label(at, new GUIContent(open + brief + Fit(rest, one, open, close, at.width - 4f - figureWidth) + close, tip), one);
                }
            }
            PanelLook.Divider();
        }

        // ------------------------------------------------------------------ words

        /// <summary>A distance as the panel says it: metres below 10 km, then kilometres.</summary>
        static string Distance(double metres)
        {
            double size = Math.Abs(metres);
            if (size < 10000) return Math.Round(metres).ToString("N0", CultureInfo.InvariantCulture) + " m";
            if (size < 1e7) return (metres / 1000.0).ToString("N1", CultureInfo.InvariantCulture) + " km";
            return Math.Round(metres / 1000.0).ToString("N0", CultureInfo.InvariantCulture) + " km";
        }

        static string Seconds(float s) => s < 60f ? Mathf.FloorToInt(s) + " s" : Mathf.FloorToInt(s / 60f) + " min " + (Mathf.FloorToInt(s) % 60).ToString("00") + " s";

        /// <summary>Words from elsewhere, made safe for rich text.</summary>
        static string Plain(string words) => (words ?? "").Replace("<", "‹").Replace(">", "›");

        /// <summary>The words as they fit in the width, in that size, cut short with "…" when they do not.</summary>
        static string Fit(string words, GUIStyle style, string open, string close, float width)
        {
            if (style.CalcSize(new GUIContent(open + words + close)).x <= width) return words;
            int low = 0, high = words.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (style.CalcSize(new GUIContent(open + words.Substring(0, mid) + "…" + close)).x <= width) low = mid;
                else high = mid - 1;
            }
            return words.Substring(0, low).TrimEnd(' ', '·') + "…";
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs07 (Chris, form Mac-1202-ef87: the AI's
//                     activity in the heading, "c" both words and tool; the ship's status
//                     area, "A, B and C"; one ship line while minimized).
// 2026-12-02 - 1.1.0: The AI Freeze % line in flight, its breakdown while the mouse is over
//                     it, and the figure at the end of the minimized line (cs17; Chris: "What
//                     will the UI look like for the AI Freeze %?").
// 2026-12-02 - 1.1.1: The AI Freeze line on one line, its breakdown a tooltip: the lines drawn
//                     under it while the pointer was over it made the panel grow (Chris: "the AI
//                     Bridge panel is expanding by it's self while I move around").
//-------------------------------------------------------------------------------------/
