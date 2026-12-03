//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Core/AiStatus.cs
// Version: 1.2.3
// Changed: 2026-12-03 12:00:51 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Whether an AI is connected, told in one place for the panel's heading, the chat's
//   "Got it" line and the toolbar button's letters, each in the status's color: green
//   connected, grey idle, red not connected (the owner, 2026-12-02); orange paused by the
//   player, red offline, as upstream had them. An AI is known only by what its server
//   does (its commands, its asking after the player's words), never by a check made with
//   tools/rpc, so those do not make it look connected. An AI's MCP server also says it is
//   still there about once a minute (chat_here, change set cs08), so a quiet AI with its
//   session open stays grey, and red means no AI session is open. While the game is held
//   for the AI's thinking (AI Freeze, with Realtime AI off: change set cs15), the heading
//   says so after the status.
//   FORK: cs07 -- CustomCodeDoc/change-sets/cs07-ai-status-colors.md
//   FORK: cs08 -- CustomCodeDoc/change-sets/cs08-ai-still-here.md
//   FORK: cs15 -- CustomCodeDoc/change-sets/cs15-realtime-ai.md
//-------------------------------------------------------------------------------------/
using System;
using UnityEngine;

namespace AIBridge
{
    /// <summary>Whether an AI is connected, and the color that says so.</summary>
    public static class AiStatus
    {
        public enum State { Offline, Paused, Connected, Idle, NotConnected }

        /// <summary>
        /// Connected: one of the AI's commands is running, it is listening for the player, or its server was seen in the
        /// last 30 s (the chat's own "the AI will see this with its next command", Api.Company).
        /// </summary>
        public const float ConnectedFor = 30f;

        /// <summary>Idle: its server was seen in the last 5 minutes, but not in the last 30 s. After that, or never: not connected.</summary>
        public const float IdleFor = 300f;

        /// <summary>
        /// Idle too while an AI's MCP server has said in the last 150 s that it is still there (it says so about once a
        /// minute while its session is open: chat_here, cs08). An older server never says it, and the 5 minutes rule.
        /// </summary>
        public const float AttachedFor = 150f;

        static float attachedAt = -1000f;

        /// <summary>The command an AI's MCP server sends about once a minute; not counted among the panel's commands.</summary>
        public const string StillHere = "chat_here";

        public static void Register()
        {
            Rpc.Sync(StillHere, "For an AI's MCP server, about once a minute while its session is open: an AI is still here, though it may be quiet. Changes nothing in the game. params: {}", a =>
            {
                attachedAt = Time.realtimeSinceStartup;
                return new JObj().Add("ok", true);
            }).AlwaysAllowed = true;
        }

        /// <summary>An AI is here: at work, seen in the last 5 minutes, or its server has said it is still there.</summary>
        public static bool Present => Api.Company.Busy || Api.Company.SeenAgo < IdleFor || Time.realtimeSinceStartup - attachedAt < AttachedFor;

        /// <summary>The status now: the bridge offline, or paused by the player, before anything an AI did.</summary>
        public static State Of(bool offline, bool aiEnabled)
        {
            if (offline) return State.Offline;
            if (!aiEnabled) return State.Paused;
            if (Api.Company.Busy) return State.Connected;
            if (Api.Company.SeenAgo < ConnectedFor) return State.Connected;
            return Present ? State.Idle : State.NotConnected;
        }

        /// <summary>The status's color, as rich text takes it.</summary>
        public static string Hex(State state)
        {
            switch (state)
            {
                case State.Connected: return "#60ff80";
                case State.Idle: return "#a0a0a0";
                case State.Paused: return "#ffb040";
                default: return "#ff6060";
            }
        }

        /// <summary>The status in words.</summary>
        public static string Words(State state)
        {
            switch (state)
            {
                case State.Offline: return "Bridge offline";
                case State.Paused: return "AI paused by you";
                case State.Connected: return "AI Connected";
                case State.Idle: return "AI idle";
                default: return "No AI connected";
            }
        }

        /// <summary>The bridge's own lines in the middle that say no AI is there, shown in red (the owner's choice answer 4).</summary>
        public static bool Alarm(string line) => line != null && (line.StartsWith("Got it, but no AI", StringComparison.Ordinal)
            || line.StartsWith("Your message is still waiting", StringComparison.Ordinal));

        /// <summary>The status in words, in its color, for the panel's heading.</summary>
        public static string Tagged(State state) => "<color=" + Hex(state) + ">" + Words(state) + "</color>"
            + (Api.RealtimeAi.Holding ? " <color=#ffb040>- AI Freeze: " + Api.RealtimeAi.HoldWords + " while the AI thinks, " + Mathf.RoundToInt(Api.RealtimeAi.HeldFor) + " s</color>" : "");

        static Texture2D paintedIcon;
        static State painted;

        /// <summary>
        /// The toolbar button's letters in the status's color (the owner: "Red 'AI' letter when not connected", "Green when
        /// connected"). The picture is upstream's own (BridgeHost.LauncherIcon); only the color of its drawn pixels changes,
        /// and only when the status does.
        /// </summary>
        public static void Paint(Texture2D icon, State state)
        {
            if (icon == null || (icon == paintedIcon && state == painted)) return;
            Color ink;
            if (!ColorUtility.TryParseHtmlString(Hex(state), out ink)) return;
            Color32 inked = ink;
            Color32[] pixels = icon.GetPixels32();
            for (int n = 0; n < pixels.Length; n++)
                if (pixels[n].a > 0) pixels[n] = new Color32(inked.r, inked.g, inked.b, pixels[n].a);
            icon.SetPixels32(pixels);
            icon.Apply();
            paintedIcon = icon;
            painted = state;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs07 (the owner: "We can use color, for the
//                     status, and have Green for connected and Red for not connected and
//                     Grey for Idle"; "Why is it saying idle when the AI is not connected?";
//                     "have the Icon in the upper right match the color of the status").
// 2026-12-02 - 1.1.0: the owner's choice: "Bridge offline" (answer 5); the two "no AI"
//                     lines in red (Alarm, answer 4); an AI's server saying it is still there
//                     (chat_here, cs08, answer 2): Present, and grey while it does.
// 2026-12-02 - 1.2.0: The heading says when the game is paused while the AI thinks (cs15;
//                     the owner: "For thinking").
// 2026-12-02 - 1.2.1: Its words "AI Freeze: game paused while the AI thinks" (Realtime AI on
//                     now means real time; the owner: "no AI Freeze happens when green").
// 2026-12-02 - 1.2.2: "AI Connected", the C upper case (cs07; the owner: "Can you change the
//                     working from "AI connected" to "AI Connected" with uppercase "c"").
// 2026-12-03 - 1.2.3: The heading says "game slowed to 0.25x" for a slow hold (cs15's
//                     auto_pause), "game paused" otherwise.
//-------------------------------------------------------------------------------------/
