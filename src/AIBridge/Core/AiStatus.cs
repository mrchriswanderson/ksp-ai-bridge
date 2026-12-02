//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Core/AiStatus.cs
// Version: 1.0.0
// Changed: 2026-12-02 01:14:00 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Whether an AI is connected, told in one place for the panel's heading, the chat's
//   "Got it" line and the toolbar button's letters, each in the status's color: green
//   connected, grey idle, red not connected (the owner, 2026-12-02); orange paused by the
//   player, red offline, as upstream had them. An AI is known only by what its server
//   does (its commands, its asking after the player's words), never by a check made with
//   tools/rpc, so those do not make it look connected.
//   FORK: cs07 -- CustomCodeDoc/change-sets/cs07-ai-status-colors.md
//-------------------------------------------------------------------------------------/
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

        /// <summary>The status now: the bridge offline, or paused by the player, before anything an AI did.</summary>
        public static State Of(bool offline, bool aiEnabled)
        {
            if (offline) return State.Offline;
            if (!aiEnabled) return State.Paused;
            if (Api.Company.Busy) return State.Connected;
            float ago = Api.Company.SeenAgo;
            return ago < ConnectedFor ? State.Connected : ago < IdleFor ? State.Idle : State.NotConnected;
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
                case State.Offline: return "OFFLINE";
                case State.Paused: return "AI paused by you";
                case State.Connected: return "AI connected";
                case State.Idle: return "AI idle";
                default: return "No AI connected";
            }
        }

        /// <summary>The status in words, in its color, for the panel's heading.</summary>
        public static string Tagged(State state) => "<color=" + Hex(state) + ">" + Words(state) + "</color>";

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
//-------------------------------------------------------------------------------------/
