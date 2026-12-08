//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerHold.cs
// Version: 1.2.3
// Changed: 2026-12-08 09:34:52 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   r2 A13, cs45 (the owner's choice Q1 "a": the incident hold is set from the
//   server's console only). The LMP fork's lmp-cs25 server keeps a hold ("/hold <reason>",
//   "/hold off") and gives it in every universe query reply (lmp-cs24). The bridge asks
//   every few seconds while connected and, while the hold is on, refuses the commands that
//   change the universe's state in a way an incident must stop: scene changes, launches,
//   recoveries, crew changes, warps, joining, and the dev cheats. Flying, docking, EVA
//   moves already under way, reading, planning and chat keep working, so a kerbal in
//   trouble can still be saved. A denial only (r2 plan R6).
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Api
{
    public static partial class Multiplayer
    {
        // FORK: r2 A13 -- the incident hold, from the server (lmp-cs25)

        const float HoldEveryS = 5f;
        static float holdNextAt;
        static int holdPending;
        static float holdAskedAt;
        static bool holdOn;
        static string holdReason, holdSince;
        static float holdSeenAt = -1f;
        // FORK: cs49 -- the time keeper's warp request (LMP lmp-cs26), read from the same reply
        static bool warpOn;
        static double warpToUt = double.NaN;
        static string warpKeeper, warpReason;
        static float warpStartedAt = -100f;
        // FORK: cs50 -- the server's warp gate (LMP lmp-cs27), read from the same reply
        static bool gateSeen;
        static string gateWhy, gateWarping;
        static List<object> gateWindows = new List<object>();

        /// <summary>Commands refused while the server's incident hold is on.</summary>
        static readonly HashSet<string> HeldCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "goto", "load_save", "new_save", "quickload", "quicksave", "revert", "quit",
            "launch", "recover", "crew_hire", "eva", "warp", "set_time", "switch_vessel",
            "vessel_terminate", "vessel_recover",
            "multiplayer_connect", "building_upgrade",
            "dev_destroy", "dev_explode", "dev_set_orbit", "dev_set_position", "dev_timescale",
        };

        /// <summary>Called every frame by the bridge: asks the server for its hold every few seconds while connected.</summary>
        public static void HoldTick()
        {
            if (!Loaded) return;
            float now = Time.realtimeSinceStartup;
            if (!Connected)
            {
                holdOn = false; holdPending = 0; holdSeenAt = -1f;
                return;
            }
            if (holdPending != 0)
            {
                if (UniverseTake(holdPending, out string json))
                {
                    holdPending = 0;
                    ReadHold(json);
                }
                else if (now - holdAskedAt > 30f) holdPending = 0;   // no reply: ask again
                return;
            }
            if (now < holdNextAt) return;
            holdNextAt = now + HoldEveryS;
            int id = UniverseRequest("hold", out string why);
            if (id != 0) { holdPending = id; holdAskedAt = now; }
        }

        static void ReadHold(string json)
        {
            try
            {
                if (!(Json.Parse(json) is Dictionary<string, object> root)) return;
                if (!root.TryGetValue("hold", out object h) || !(h is Dictionary<string, object> hold)) { holdOn = false; return; }
                bool on = hold.TryGetValue("on", out object o) && o is bool b && b;
                string reason = on && hold.TryGetValue("reason", out object r) ? r as string : null;
                string since = on && hold.TryGetValue("since", out object s) ? s as string : null;
                if (on != holdOn)
                {
                    string said = on ? "the server put every game on hold: " + reason : "the server lifted its hold";
                    BridgeHost.Instance?.Note(said);
                    BridgeHost.Log("hold: " + said + (on && since != null ? " (since " + since + ")" : ""));   // (T21: each game's log shows when it saw it)
                }
                holdOn = on; holdReason = reason; holdSince = since;
                holdSeenAt = Time.realtimeSinceStartup;
                ReadWarpGate(root);
                ReadWarpRequest(root);
            }
            catch (Exception ex) { BridgeHost.LogWarn("hold: " + ex.Message); }
        }

        // FORK: cs49 -- the time keeper. the owner: "Now that we have a KSP in the server, we can request a Warp there ... and
        // will need for other schedule tasks like launch windows." The server's console sets a target UT (/warp, lmp-cs26);
        // the game whose player is the keeper (the master by default) warps to it from the space centre or the tracking
        // station, never in a flight and never under the incident hold; the others are told and sync when ready. A target,
        // not a length: a restart or a second read never warps twice.
        static void ReadWarpRequest(Dictionary<string, object> root)
        {
            if (!root.TryGetValue("warp_request", out object w) || !(w is Dictionary<string, object> req)) { warpOn = false; return; }
            bool on = req.TryGetValue("on", out object o) && o is bool b && b;
            double to = on && req.TryGetValue("to_ut", out object t) && t is double d ? d : double.NaN;
            string keeper = req.TryGetValue("keeper", out object k) ? k as string : null;
            string reason = req.TryGetValue("reason", out object r) ? r as string : null;
            bool isNew = on && (!warpOn || Math.Abs(to - warpToUt) > 0.5);
            warpOn = on && !double.IsNaN(to); warpToUt = to; warpKeeper = keeper; warpReason = reason;
            bool keeperHere = keeper != null && keeper == MyName();
            if (isNew)
            {
                string said = "the server asked " + keeper + " to warp the universe to UT " + Math.Round(to) + (string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")")
                    + (keeperHere ? ": this game is the time keeper and warps there" : ": sync (multiplayer action=sync) when ready");
                BridgeHost.Instance?.Note(said);
                BridgeHost.Log("time keeper: " + said);
            }
            if (warpOn && keeperHere) KeeperWarp();
        }

        /// <summary>The keeper's warp: started when behind the target, at the space centre or the tracking station, not under the hold, not already warping.</summary>
        static void KeeperWarp()
        {
            try
            {
                double now = Planetarium.GetUniversalTime();
                if (now + 1 >= warpToUt) return;
                if (holdOn) return;
                // (cs50: not while the server's warp gate is shut, nor while another player warps; tried again after)
                if (gateWhy != null || (!string.IsNullOrEmpty(gateWarping) && gateWarping != MyName())) return;
                GameScenes scene = HighLogic.LoadedScene;
                if (scene != GameScenes.SPACECENTER && scene != GameScenes.TRACKSTATION) return;
                if (TimeWarp.CurrentRate > 1.01f) return;
                if (Time.realtimeSinceStartup - warpStartedAt < 15f) return;
                warpStartedAt = Time.realtimeSinceStartup;
                BridgeHost.Log("time keeper: warping from UT " + Math.Round(now) + " to " + Math.Round(warpToUt));
                var args = new Args(new Dictionary<string, object> { { "ut", warpToUt }, { "timeout_s", 5.0 } });
                BridgeHost.Instance?.RunBackground(NavApi.WarpCmd(new Call { Method = "warp", Args = args }), "time keeper warp");
            }
            catch (Exception ex) { BridgeHost.LogWarn("time keeper: " + ex.Message); }
        }

        /// <summary>The server's warp request for the status command, or null when there is none.</summary>
        public static JObj WarpRequestStatus()
        {
            if (holdSeenAt < 0 || !warpOn) return null;
            var o = new JObj().Add("to_ut", Math.Round(warpToUt, 1)).Add("keeper", warpKeeper).Add("this_game_keeps_time", warpKeeper != null && warpKeeper == MyName());
            if (!string.IsNullOrEmpty(warpReason)) o.Add("reason", warpReason);
            try { o.Add("behind_s", Math.Round(Math.Max(0, warpToUt - Planetarium.GetUniversalTime()))); } catch (Exception) { }
            return o;
        }

        /// <summary>The refusal for a command while the hold is on, or null.</summary>
        static string HoldRefusal(string command, Args a)
        {
            if (!holdOn) return null;
            // (a warp's stop, ksp_warp rate=0, always passes: under the hold the bridge must still be able to stop a warp
            // if the game's own stop failed; a test player's G2, 8801, 2026-12-06)
            if (WarpStop(command, a)) return null;
            // (LunaMultiplayer's Sync moves this game's clock: held too. It is the multiplayer command's action=sync,
            // which the name list cannot see; the master found it, T21, 2026-12-06)
            bool sync = command == "multiplayer" && a != null && string.Equals(a.Str("action"), "sync", StringComparison.OrdinalIgnoreCase);
            if (!sync && !HeldCommands.Contains(command)) return null;
            if (sync) command = "multiplayer sync";
            return "On hold by the server (incident hold, since " + (holdSince ?? "?") + "): " + (holdReason ?? "on hold")
                + ". " + command + " is refused until the server lifts the hold (only the server's console can: /hold off). "
                + "Flying, docking, reading, planning and chat still work, so a kerbal in trouble can still be helped.";
        }

        /// <summary>The hold for the status command, or null when this game has not heard from a server that keeps one.</summary>
        public static JObj HoldStatus()
        {
            if (holdSeenAt < 0) return null;
            var o = new JObj().Add("on", holdOn);
            if (holdOn) o.Add("reason", holdReason).Add("since", holdSince);
            o.Add("checked_s_ago", Math.Round(Time.realtimeSinceStartup - holdSeenAt));
            return o;
        }

        // FORK: cs50 -- the warp gate (lmp-cs27): no-warp windows, one warp at a time, the hold. the owner (2026-12-06):
        // "Nobody warps" during a window; "nothing should have worked if there was a window requested". LunaMultiplayer
        // refuses the warp in the game itself; the bridge refuses it first, with the reason, and opens windows for the AI.
        static void ReadWarpGate(Dictionary<string, object> root)
        {
            if (!root.TryGetValue("warp_gate", out object g) || !(g is Dictionary<string, object> gate)) { gateSeen = false; gateWhy = null; gateWarping = null; gateWindows = new List<object>(); return; }
            string why = gate.TryGetValue("closed_because", out object c) ? c as string : null;
            string warping = gate.TryGetValue("warping", out object w) ? w as string : null;
            var windows = gate.TryGetValue("windows", out object l) && l is List<object> list ? list : new List<object>();
            // (compared without the window's time left, which changes at every reading: 8801 G3, a note a minute)
            if (gateSeen && NoTimeLeft(why) != NoTimeLeft(gateWhy))
            {
                string said = why == null ? "the server's warp gate is open again: warps are allowed" : "no warps: " + why;
                BridgeHost.Instance?.Note(said);
                BridgeHost.Log("warp gate: " + said);
            }
            gateSeen = true; gateWhy = why; gateWarping = warping; gateWindows = windows;
        }

        static string NoTimeLeft(string why) => why == null ? null : System.Text.RegularExpressions.Regex.Replace(why, @"\s*\([^()]*\bleft\)", "");

        /// <summary>The refusal for a warp while the server's warp gate is shut, or null.</summary>
        /// <summary>The warp command asked only to stop a warp (rate 0): never refused.</summary>
        static bool WarpStop(string command, Args a) => command == "warp" && a != null && a.Has("rate") && a.Int("rate") <= 0;

        static string GateRefusal(string command, Args a = null)
        {
            if (!gateSeen || command != "warp" || WarpStop(command, a)) return null;
            if (gateWhy != null)
                return "No warp: " + gateWhy + ". Nobody warps while a no-warp window is open or the hold is on (LunaMultiplayer refuses it in the game too). "
                    + "This game's own window ends with ksp_multiplayer action=stay off=true; another player's ends when they end it or its time is up.";
            if (!string.IsNullOrEmpty(gateWarping) && gateWarping != MyName())
                return "No warp: " + gateWarping + " is warping, and only one player warps at a time. Wait for that warp to end; this game is moved forward to it when idle.";
            return null;
        }

        /// <summary>The warp gate for the status command, or null when the server keeps none.</summary>
        public static JObj WarpGateStatus()
        {
            if (!gateSeen) return null;
            var o = new JObj().Add("open", gateWhy == null && string.IsNullOrEmpty(gateWarping));
            if (gateWhy != null) o.Add("closed_because", gateWhy);
            if (!string.IsNullOrEmpty(gateWarping)) o.Add("warping", gateWarping);
            o.Add("windows", gateWindows);
            return o;
        }

        /// <summary>The multiplayer command's stay: opens or ends this player's no-warp window (LMP's /stay, sent in the chat).</summary>
        static JObj Stay(Args a)
        {
            if (!Connected) throw new ApiException("Not connected to a LunaMultiplayer server.");
            // FORK: R4-24 (r4) -- refused here for a spectator, as the server would (r3 test-10 step 4: "/stay 1 spectator test" went out and only the server refused it)
            if (Role() == "spectator")
                throw new ApiException("Refused: this game joined the server as a spectator, and a spectator never opens or ends a no-warp window (the server refuses it too). To take part, rejoin as a full player: ksp_multiplayer action=rejoin role=full.");
            string text;
            if (a.Bool("off")) text = "/stay off";
            else
            {
                string reason = (a.Str("reason", "") ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
                string minutes = (a.Str("minutes", "") ?? "").Trim().ToLowerInvariant();
                if (minutes.Length == 0) throw new ApiException("Give minutes (how long nobody may warp; any length, or \"open\" for until ended) and a reason (for example docking), or off=true to end this game's window.");
                if (minutes != "open" && (!double.TryParse(minutes, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double m) || m <= 0))
                    throw new ApiException("minutes is a number above 0, or \"open\".");
                text = "/stay " + minutes + (reason.Length > 0 ? " " + reason : "");
            }
            if (!gateSeen) throw new ApiException("This server keeps no warp gate (it needs the LMP fork's lmp-cs27 server with forced sync on): no window can be asked.");
            JObj sent = Say(new Args(new Dictionary<string, object> { { "text", text }, { "to", "all" } }));
            return new JObj().Add("asked", text).Add("sent", sent).Add("note", "The server answers in the chat (ksp_multiplayer action=chat) and tells every game; status shows the window as warp_gate within a few seconds. Nobody warps while it is open, this game included; other games are still moved forward to the newest time, this one is not.");
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - 1.0.x: cs45, the incident hold (held list, sync under the hold, a log line).
// 2026-12-06 - 1.1.0: cs49, the time keeper's warp request (lmp-cs26) and the keeper's warp.
// 2026-12-06 - 1.2.0: cs50, the warp gate (lmp-cs27): ReadWarpGate, GateRefusal for warp,
//                     WarpGateStatus, Stay; the keeper's warp waits while the gate is shut.
// 2026-12-06 - 1.2.1: the gate's note only when the reason changes, not its time left (8801 G3:
//                     one note a minute through a window).
// 2026-12-06 - 1.2.2: a warp's stop (ksp_warp rate=0) is never refused, under the hold or a
//                     shut gate (8801 G2: a test player's stop was refused under the hold).
// 2026-12-08 - 1.2.3: R4-24 (r3 test-10 step 4): stay refused here for a spectator, as the
//                     server refuses it, instead of sending "/stay" to be refused there.
//-------------------------------------------------------------------------------------/
