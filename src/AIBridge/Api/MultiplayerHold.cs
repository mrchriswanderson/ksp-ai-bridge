//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerHold.cs
// Version: 1.1.0
// Changed: 2026-12-06 04:35:00 PM PST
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
    }
}
