//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Core/TakeControls.cs
// Version: 1.1.0
// Changed: 2026-12-02 10:13:15 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The panel's Take controls asks first: "Take the controls from the AI?" with Yes and
//   No, on a row of its own under the buttons, and only Yes takes them. Drawn by the panel
//   itself, not as one of the game's dialogs, which the AI can press with its dialog
//   command (DialogApi). The question goes away by itself after 15 seconds, and when
//   nothing of the AI's flies the ship any more (its program done, say).
//   FORK: cs16 -- CustomCodeDoc/change-sets/cs16-take-controls-confirm.md
//-------------------------------------------------------------------------------------/
using UnityEngine;

namespace AIBridge
{
    /// <summary>The Yes / No question before the player takes the controls from the AI.</summary>
    public static class TakeControls
    {
        /// <summary>How long the question stays, in seconds, unanswered.</summary>
        public const float AskFor = 15f;

        /// <summary>How many times the question was asked, and answered Yes (counted by the flight recorder, cs17).</summary>
        public static int Asked, Taken;

        static bool asked;
        static float askedAt;
        // (whether the row is drawn: decided at each Layout event only, so a frame's Layout and Repaint draw the same controls)
        static bool showing;

        /// <summary>Take controls was pressed: ask.</summary>
        public static void Ask()
        {
            asked = true;
            askedAt = Time.realtimeSinceStartup;
            Asked++;
        }

        /// <summary>
        /// The question's row while it is asked, nothing otherwise. True once, when the player answers Yes: the caller then
        /// takes the controls as upstream's button did.
        /// </summary>
        public static bool Row(GUIStyle label)
        {
            if (Event.current.type == EventType.Layout)
            {
                showing = asked && Pilot.Autopilot.Engaged && Time.realtimeSinceStartup - askedAt < AskFor;
                if (!showing) asked = false;
            }
            if (!showing) return false;
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.Label(PanelLook.Tag(11) + "<color=#ffb040>Take the controls from the AI?</color></size>", PanelLook.OneLine(label), GUILayout.ExpandWidth(false));
            bool yes = GUILayout.Button(new GUIContent("Yes", "The AI's holds and programs let go: you fly the ship."), GUILayout.ExpandWidth(false));
            bool no = GUILayout.Button(new GUIContent("No", "The AI goes on flying."), GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (yes || no) asked = false;
            if (yes) Taken++;
            return yes;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs16 (the owner: "When someone pushes the Take
//                     Control, have a prompt of Yes / Not to confim they want to take
//                     control").
// 2026-12-02 - 1.1.0: Asked and Taken, counted, for the flight recorder (cs17).
//-------------------------------------------------------------------------------------/
