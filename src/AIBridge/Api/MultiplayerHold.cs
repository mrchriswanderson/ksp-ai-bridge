//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerHold.cs
// Version: 1.4.0
// Changed: 2026-12-12 04:41:00 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   r2 A13, cs45 (the incident hold is set from the server's console only). The LMP fork's
//   lmp-cs25 server keeps a hold ("/hold <reason>", "/hold off") and gives it in every
//   universe query reply (lmp-cs24). The bridge asks
//   every few seconds while connected and, while the hold is on, refuses the commands that
//   change the universe's state in a way an incident must stop: scene changes, launches,
//   recoveries, crew changes, warps, joining, and the dev cheats. Flying, docking, EVA
//   moves already under way, reading, planning and chat keep working, so a kerbal in
//   trouble can still be saved. A denial only (r2 plan R6).
//   1.3.0 (R4-13, r4): the warp gate from LunaMultiplayer's own copy, every 0.25 s and when
//   asked, so its opening is seen as LMP sees it; a wait can end on it (warp_gate_open).
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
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
        // FORK: R4-13 (r4) -- the gate from LunaMultiplayer's own copy (LmpClient.Systems.Warp.WarpGate, lmp-cs27): kept from
        //   the server's pushes, a window ended there by this game's clock. Read every 0.25 s and when asked: the query every
        //   5 s said "open" about 3.7 s after LMP logged "Warp gate open". The query's gate stays for an LMP without it.
        const float GateEveryS = 0.25f;
        static float gateReadAt = -100f;
        static bool gateLocal, lmpGateLooked, lmpGateWarned;
        static Type lmpGate;
        static List<object> serverWindows = new List<object>();
        // FORK: cs70 (r4) -- the warp turn and its queue (LMP lmp-cs41), from LMP's own copy: who holds the turn, its seconds left,
        // the queue in order and this game's place (0: not queued); the hold kept apart for this game's own refusal (R4-126)
        static string gateTurnOwner;
        // FORK: cs70 (r4) phase 3 -- the flight holds (lmp-cs41 phase 3: owner, reason) and the turn's clock standing still
        static List<KeyValuePair<string, string>> gateHolds = new List<KeyValuePair<string, string>>();
        static bool gateTurnPaused;
        // FORK: cs70 (r4) phase 2 -- the shared alarms (lmp-cs41 phase 2: UT, owner, name), earliest first
        static List<object> gateAlarms = new List<object>();
        static bool gateHasAlarms;
        // FORK: cs70 (r4) R12 -- the pause of the warp under way (lmp-cs41 (33)): its words, who, whose warp, seconds left (null/-1: none)
        static string gatePause, gatePauseBy, gatePauseWarper;
        static double gatePauseLeft = -1;

        /// <summary>The pause of the warp under way in words, or null (for WarpWatch: a program's warp goes on after it).</summary>
        public static string PausedNow() { if (!Connected) return null; ReadLocalGate(false); return gateLocal ? gatePause : null; }
        /// <summary>FORK: cs70 (r4) test-14 R1 fix -- why THIS game may not start a warp now (a pause, a hold, another's window, turn or warp), or null.</summary>
        public static string WhyNoWarpHere(bool fresh = false) { if (!Connected) return null; ReadLocalGate(fresh); return WhyNotMe(); }

        /// <summary>FORK: R4-239 (r4) -- why this game may not warp now when it is another player's doing that ends by itself (its flight
        /// hold, its warp turn, its warp), or null: not the incident hold, a pause (PausedNow's) or a no-warp window.</summary>
        public static string OthersHoldNow(bool fresh = false)
        {
            if (!Connected) return null;
            ReadLocalGate(fresh);
            string why = WhyNotMe();
            if (why == null) return null;
            return why.StartsWith("held by ", StringComparison.Ordinal) || why.Contains(" has the warp turn (") || why.EndsWith(" is warping", StringComparison.Ordinal) ? why : null;
        }
        static double gateTurnLeft = double.NaN;
        static string[] gateQueue = new string[0];
        static int gateQueuePlace;
        static bool gateHoldOn, gateKeepsTurns;
        static string gateHoldReason;
        static bool busyHooked;
        static float turnAskedAt = -100f;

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
                gateLocal = false;
                alarmOutbox.Clear(); progAlarm = null; progAlarmUT = double.NaN;   // FORK: cs70 (r4) phase 2 -- (the server drops a passed alarm after 10 min)
                return;
            }
            ReadLocalGate(false);   // FORK: R4-13 (r4) -- LMP's own copy of the gate, every 0.25 s
            ProgramAlarmTick();     // FORK: cs70 (r4) phase 2 (review H2) -- a program's burn alarm, and the alarm lines waiting to go
            SafetyTick();           // FORK: cs70 (r4) phase 2 (design R13) -- the time keeper's safety alarms (MultiplayerSafety.cs)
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

        // FORK: cs49 -- the time keeper: with a KSP at the server, a warp can be requested there, as scheduled tasks such
        // as launch windows need. The server's console sets a target UT (/warp, lmp-cs26);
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
            // if the game's own stop failed; test G2, 8801, 2026-12-06)
            if (WarpStop(command, a)) return null;
            // (LunaMultiplayer's Sync moves this game's clock: held too. It is the multiplayer command's action=sync,
            // which the name list cannot see; found in test T21, 2026-12-06)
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

        // FORK: cs50 -- the warp gate (lmp-cs27): no-warp windows, one warp at a time, the hold (2026-12-06): nobody
        // warps during a window, and nothing that warps works while a window is requested. LunaMultiplayer
        // refuses the warp in the game itself; the bridge refuses it first, with the reason, and opens windows for the AI.
        static void ReadWarpGate(Dictionary<string, object> root)
        {
            if (!root.TryGetValue("warp_gate", out object g) || !(g is Dictionary<string, object> gate))
            {
                serverWindows = new List<object>();
                if (!ReadLocalGate(true)) { gateSeen = false; gateWhy = null; gateWarping = null; gateWindows = new List<object>(); }
                return;
            }
            string why = gate.TryGetValue("closed_because", out object c) ? c as string : null;
            string warping = gate.TryGetValue("warping", out object w) ? w as string : null;
            var windows = gate.TryGetValue("windows", out object l) && l is List<object> list ? list : new List<object>();
            serverWindows = windows;
            if (ReadLocalGate(true)) return;   // FORK: R4-13 (r4) -- LMP's own copy is newer than this reply: it is the one used
            SetGate(why, warping, windows);
        }

        // FORK: R4-13 (r4) -- from ReadWarpGate (the query's gate) and ReadLocalGate (LMP's own copy)
        static void SetGate(string why, string warping, List<object> windows)
        {
            // (compared without the window's time left, which changes at every reading: 8801 G3, a note a minute)
            if (gateSeen && NoTimeLeft(why) != NoTimeLeft(gateWhy))
            {
                string said = why == null ? "the server's warp gate is open again: warps are allowed" : "no warps: " + why;
                BridgeHost.Instance?.Note(said);
                BridgeHost.Log("warp gate: " + said);
            }
            gateSeen = true; gateWhy = why; gateWarping = warping; gateWindows = windows;
        }

        /// <summary>
        /// The gate from LMP's own copy (WarpGate's public members, which LMP keeps for other mods), at most every GateEveryS
        /// unless now; true while that copy is the one used: this LMP keeps it and the server has told it (ToldAt). Put in the
        /// server's own words (lmp-cs27's WarpGateSystem.WhyNoWarp and the query's windows), so a reason reads the same
        /// whichever way it came; a window's "since" is the query's, where it has the window.
        /// </summary>
        static bool ReadLocalGate(bool now)
        {
            float t = Time.realtimeSinceStartup;
            if (!now && t - gateReadAt < GateEveryS) return gateLocal;
            gateReadAt = t;
            gateLocal = false;
            if (!Connected) return false;
            try
            {
                if (!lmpGateLooked) { lmpGateLooked = true; Look(); lmpGate = lmp?.GetType("LmpClient.Systems.Warp.WarpGate"); }
                if (lmpGate == null) return false;
                if (!(StaticValue(lmpGate, "ToldAt") is DateTime told) || told == DateTime.MinValue) return false;
                bool hold = StaticValue(lmpGate, "HoldOn") is bool h && h;
                string holdReason = StaticValue(lmpGate, "HoldReason") as string;
                string warping = StaticValue(lmpGate, "WarpingPlayer") as string;
                var windows = new List<object>();
                string first = null;
                if (StaticValue(lmpGate, "Windows") is Array shown)
                    foreach (object w in shown)
                    {
                        if (w == null) continue;
                        string owner = GateMember(w, "Owner") as string, reason = GateMember(w, "Reason") as string;
                        DateTime until = GateMember(w, "Until") is DateTime u ? u : DateTime.MaxValue;
                        bool open = until == DateTime.MaxValue;
                        var o = new JObj().Add("owner", owner).Add("reason", reason ?? "");
                        string since = ServerSince(owner);
                        if (since != null) o.Add("since", since);
                        o.Add("until", open ? "open" : until.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC");
                        windows.Add(o);
                        if (first == null)
                            first = "no-warp window by " + owner + (string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")")
                                + (open ? ", open until ended" : ", until " + until.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " UTC (" + Left(until) + " left)");
                    }
                // FORK: cs70 (r4) R12 -- a pause of the warp under way (lmp-cs41 (33)): for everyone, the warper too
                string pauseBy = StaticValue(lmpGate, "PauseBy") as string;
                double pauseLeft = StaticValue(lmpGate, "PauseSecondsLeft") is double pl ? pl : -1;
                gatePause = string.IsNullOrEmpty(pauseBy) || pauseLeft <= 0 ? null
                    : "the warp is paused by " + pauseBy + (StaticValue(lmpGate, "PauseReason") is string pr && pr.Length > 0 ? " (" + pr + ")" : "")
                      + ", " + Math.Ceiling(pauseLeft) + " s left at most";
                gatePauseBy = gatePause == null ? null : pauseBy;
                gatePauseWarper = gatePause == null ? null : StaticValue(lmpGate, "PauseWarper") as string;
                gatePauseLeft = gatePause == null ? -1 : pauseLeft;
                string why = hold ? "the incident hold is on" + (string.IsNullOrEmpty(holdReason) ? "" : " (" + holdReason + ")")
                    : gatePause != null ? gatePause
                    : first == null ? null : first + (windows.Count > 1 ? " (and " + (windows.Count - 1) + " more)" : "");
                // FORK: cs70 (r4) phase 3 test fix (test-14 H4) -- a flight hold closes the gate for the server as a whole too (open read
                // true while another game's flight held every other warp)
                if (why == null && StaticValue(lmpGate, "Holds") is Array flying && flying.Length > 0 && flying.GetValue(0) is object first0)
                    why = "held by " + (GateMember(first0, "Owner") as string) + "'s flight (" + (GateMember(first0, "Reason") as string) + ")" + (flying.Length > 1 ? " and " + (flying.Length - 1) + " more" : "");
                // FORK: cs70 (r4) -- the turn and the queue (an LMP before lmp-cs41 has none: left empty)
                gateHoldOn = hold; gateHoldReason = holdReason;
                gateKeepsTurns = StaticValue(lmpGate, "ServerKeepsTurns") is bool keeps && keeps;
                gateTurnOwner = StaticValue(lmpGate, "TurnOwner") as string;
                gateTurnLeft = StaticValue(lmpGate, "TurnSecondsLeft") is double left ? left : double.NaN;
                gateQueue = StaticValue(lmpGate, "Queue") as string[] ?? new string[0];
                gateQueuePlace = StaticValue(lmpGate, "QueuePlace") is int place ? place : 0;
                // FORK: cs70 (r4) phase 3 -- the flight holds and the paused turn (an LMP before phase 3 sends none)
                gateTurnPaused = StaticValue(lmpGate, "TurnPaused") is bool paused && paused;
                var holds = new List<KeyValuePair<string, string>>();
                if (StaticValue(lmpGate, "Holds") is Array held)
                    foreach (object fh in held)
                        if (fh != null) holds.Add(new KeyValuePair<string, string>(GateMember(fh, "Owner") as string ?? "", GateMember(fh, "Reason") as string ?? ""));
                if (HoldsText(holds) != HoldsText(gateHolds)) BridgeHost.Log("multiplayer: flight holds now: " + (holds.Count == 0 ? "none" : HoldsText(holds)));
                gateHolds = holds;
                var alarms = new List<object>();
                object alarmSet = StaticValue(lmpGate, "Alarms");
                gateHasAlarms = alarmSet is Array;   // FORK: cs70 (r4) phase 2 -- an LMP before lmp-cs41 phase 2a keeps none
                if (alarmSet is Array set)
                    foreach (object al in set)
                        if (al != null && GateMember(al, "Ut") is double aut)
                            alarms.Add(new JObj().Add("ut", Math.Round(aut)).Add("owner", GateMember(al, "Owner") as string ?? "").Add("name", GateMember(al, "Name") as string ?? ""));
                gateAlarms = alarms;
                if (!busyHooked) HookBusy();
                SetGate(why, warping, windows);
                gateLocal = true;
            }
            catch (Exception ex)
            {
                if (!lmpGateWarned) { lmpGateWarned = true; BridgeHost.LogWarn("warp gate (LunaMultiplayer's own): " + ex.Message); }
            }
            return gateLocal;
        }

        static object GateMember(object o, string name)
        {
            Type t = o.GetType();
            FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (f != null) return f.GetValue(o);
            PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            return p != null ? p.GetValue(o, null) : null;
        }

        /// <summary>When the query's reply says a player's window began, or null.</summary>
        static string ServerSince(string owner)
        {
            foreach (object w in serverWindows)
                if (w is Dictionary<string, object> d && d.TryGetValue("owner", out object o) && o as string == owner && d.TryGetValue("since", out object s)) return s as string;
            return null;
        }

        /// <summary>Time left to a window's end, as the server words it.</summary>
        static string Left(DateTime until)
        {
            double s = (until - DateTime.UtcNow).TotalSeconds;
            if (s < 120) return Math.Max(0, s).ToString("0", CultureInfo.InvariantCulture) + " s";
            if (s < 7200) return (s / 60).ToString("0", CultureInfo.InvariantCulture) + " min";
            if (s < 172800) return (s / 3600).ToString("0.#", CultureInfo.InvariantCulture) + " h";
            return (s / 86400).ToString("0.#", CultureInfo.InvariantCulture) + " days";
        }

        // FORK: R4-13 (r4) -- a wait's (and a flight plan step's) warp_gate_open
        /// <summary>For warp_gate_open: what lets this game start a warp now, or null while the gate is shut for it.</summary>
        public static string GateOpen()
        {
            if (!Connected) return "not connected to a LunaMultiplayer server: no warp gate";
            ReadLocalGate(false);
            if (!gateSeen) return "this server keeps no warp gate";
            if (WhyNotMe() != null) return null;   // FORK: cs70 (r4) -- this game's own window and turn do not shut it (R4-126, lmp-cs41)
            return OwnTurn() ? "this game has the warp turn (" + TurnLeftText() + " left)" : "the warp gate is open: this game may warp";
        }

        // ------------------------------------------------------------------ FORK: cs70 (r4) -- the warp turn (LMP lmp-cs41)

        static bool OwnTurn() => !string.IsNullOrEmpty(gateTurnOwner) && gateTurnOwner == MyName();

        static string TurnLeftText() => double.IsNaN(gateTurnLeft) || gateTurnLeft < 0 ? "?" : gateTurnLeft < 120 ? Math.Round(gateTurnLeft) + " s" : Math.Round(gateTurnLeft / 60.0) + " min";

        static string WindowOwner(object w) => w is JObj j ? j["owner"] as string : w is Dictionary<string, object> d && d.TryGetValue("owner", out object o) ? o as string : null;

        static string WindowReason(object w) => w is JObj j ? j["reason"] as string : w is Dictionary<string, object> d && d.TryGetValue("reason", out object o) ? o as string : null;

        /// <summary>
        /// Why THIS game may not start a warp now, or null: the hold, another player's no-warp window (a window's owner may warp inside
        /// it, R4-126), another player's warp turn, another player warping. The gate's closed_because is for everyone.
        /// </summary>
        static string WhyNotMe()
        {
            string me = MyName();
            if (gateLocal)
            {
                if (gateHoldOn) return "the incident hold is on" + (string.IsNullOrEmpty(gateHoldReason) ? "" : " (" + gateHoldReason + ")");
                if (gatePause != null) return gatePause;   // FORK: cs70 (r4) R12 -- the warper's own warp too
                foreach (object w in gateWindows)
                {
                    string owner = WindowOwner(w);
                    if (owner == null || (owner == me && gateKeepsTurns)) continue;   // (an LMP before lmp-cs41 shuts its owner out too)
                    string reason = WindowReason(w);
                    return "no-warp window by " + owner + (string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")");
                }
                // FORK: cs70 (r4) phase 3 -- another player's flight hold (this game's own never holds it back: review H1)
                foreach (KeyValuePair<string, string> h in gateHolds)
                    if (h.Key != me) return "held by " + h.Key + "'s flight (" + h.Value + "): nobody else warps until it ends";
                // FORK: cs70 (r4) phase 3 test fix -- a spent turn (time up, nobody queued, no hold) gives way: the server hands it over
                bool spent = gateKeepsTurns && !double.IsNaN(gateTurnLeft) && gateTurnLeft <= 0 && gateQueue.Length == 0 && gateHolds.Count == 0;
                // FORK: R4-234 (r4) -- this game's own flight hold lets it warp past another's turn (LMP lmp-cs41 (36)): the hold keeps
                // the turn's owner from warping and stands its clock still, so a landing's coast could not warp and nobody else could
                bool ownHold = gateHolds.Exists(h => h.Key == me);
                if (!string.IsNullOrEmpty(gateTurnOwner) && gateTurnOwner != me && !spent && !ownHold)
                    return gateTurnOwner + " has the warp turn (" + TurnLeftText() + " left)" + (gateQueuePlace > 0 ? "; this game is queued " + Ordinal(gateQueuePlace) + " of " + gateQueue.Length : "");
            }
            else if (gateWhy != null) return gateWhy;
            if (!string.IsNullOrEmpty(gateWarping) && gateWarping != me) return gateWarping + " is warping";
            return null;
        }

        // FORK: cs70 (r4) phase 2 test fix (test-14 A3) -- a warp by time knows the shared alarms: LMP stops every warp 60 s before one and
        // refuses any inside those 60 s, but ksp_warp said "still warping" while the game ran at 1x through the window
        /// <summary>Cuts a warp's end to 60 s before the next shared alarm after now (the reason, or null), and refuses one inside those
        /// 60 s naming the alarm.</summary>
        public static string AlarmStop(double now, ref double target)
        {
            if (!Connected) return null;
            ReadLocalGate(false);
            foreach (JObj j in AlarmsAhead(now))   // FORK: cs70 (r4) test-14 X1 fix -- the earliest first
            {
                double ut = (double)j["ut"];
                string who = j["owner"] + "'s alarm '" + j["name"] + "' at UT " + Math.Round(ut);
                if (ut - AlarmLeadS <= now + 0.5)
                    throw new ApiException("No warp: " + who + " is " + Math.Round(ut - now) + " s away. Every warp stops " + AlarmLeadS + " s before a shared alarm, so none starts inside those "
                        + AlarmLeadS + " s; time runs on at normal speed to it (ksp_wait until {\"ut\": " + Math.Round(ut + 1) + "} waits it out). Its owner may remove it (/alarm off " + j["name"] + " in the chat).");
                if (ut - AlarmLeadS < target)
                {
                    target = ut - AlarmLeadS;
                    return "cut to UT " + Math.Round(target) + ", " + AlarmLeadS + " s before " + who + ": every warp stops there; warp on once it has passed (status warp_gate.alarms)";
                }
                return null;
            }
            return null;
        }

        const double AlarmLeadS = 60;

        /// <summary>FORK: cs70 (r4) test-14 X1 fix -- the shared alarms after now, earliest first (the gate's list is in the order they were
        /// set: a check that stopped at the first one ahead could miss an earlier alarm set later).</summary>
        static List<JObj> AlarmsAhead(double now)
        {
            var list = new List<JObj>();
            foreach (object al in gateAlarms)
                if (al is JObj j && j["ut"] is double ut && ut > now) list.Add(j);
            list.Sort((a, b) => ((double)a["ut"]).CompareTo((double)b["ut"]));
            return list;
        }

        // FORK: cs70 (r4) phase 2 -- the bridge's own warp-to (a program's, WarpWatch.WarpTo) ends at the next shared alarm instead of LMP
        // pulling the rate down under KSP's warp-to; never refused (a program goes on at 1x)
        /// <summary>The UT of the first shared alarm a warp from now to target would pass (NaN: none in the way), with target cut to 60 s
        /// before it (at or before now when the alarm is inside those 60 s) and the alarm in words.</summary>
        public static double AlarmCut(double now, ref double target, out string who)
        {
            who = null;
            if (!Connected) return double.NaN;
            ReadLocalGate(false);
            foreach (JObj j in AlarmsAhead(now))   // FORK: cs70 (r4) test-14 X1 fix -- the earliest first
            {
                double ut = (double)j["ut"];
                // FORK: cs70 (r4) test-14 X1 fix -- a target already cut to this alarm is not cut again (within 0.5 s: in a test the watch
                // cut the same warp again every second, each time starting KSP's warp-to anew)
                if (ut - AlarmLeadS >= target - 0.5) return double.NaN;
                who = j["owner"] + "'s alarm '" + j["name"] + "' at UT " + Math.Round(ut);
                target = ut - AlarmLeadS;
                return ut;
            }
            return double.NaN;
        }

        // ------------------------------------------------------------------ FORK: cs70 (r4) phase 2 -- the shared alarms by hand (action=alarm)

        static int alarmAskedChatId;
        static float alarmAskedAt = -100f;

        /// <summary>The multiplayer command's alarm: lists the shared alarms, or sets (ut or in_s, name) or removes (off, name) one of this
        /// game's with LMP's /alarm in the chat (lmp-cs41 phase 2a).</summary>
        static JObj AlarmCmd(Args a)
        {
            if (!Connected) throw new ApiException("Not connected to a LunaMultiplayer server.");
            ReadLocalGate(true);
            double now = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : double.NaN;
            bool set = a.Has("ut") || a.Has("in_s"), off = a.Bool("off");
            if (!set && !off) return AlarmList(now);
            if (set && off) throw new ApiException("Either ut or in_s with name (sets an alarm), or off=true with name (removes one), not both.");
            if (Role() == "spectator") throw new ApiException("Refused: a spectator sets and removes no alarms (the server refuses it too); action=alarm alone lists them.");
            if (!gateHasAlarms) throw new ApiException("This game's LunaMultiplayer keeps no shared alarms: they need the LMP fork's lmp-cs41 phase 2 in the game and on the server.");
            string name = (a.Str("name", "") ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            string text;
            double ut = double.NaN;
            if (off)
            {
                if (name.Length == 0) throw new ApiException("Give name: the alarm to remove, as action=alarm lists it, or \"all\" for all of this game's.");
                bool all = name.Equals("all", StringComparison.OrdinalIgnoreCase), mine = false, other = false;
                string me = MyName();
                foreach (object al in gateAlarms)
                    if (al is JObj j && (all || string.Equals(j["name"] as string, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        if ((j["owner"] as string) == me) mine = true;
                        else if (!all) other = true;
                    }
                if (!mine)
                    throw new ApiException(other ? "The alarm '" + name + "' is another player's: only its owner (or the server's console) removes it."
                        : all ? "This game has no alarms set." : "This game has no alarm '" + name + "' (action=alarm lists them all).");
                text = "/alarm off " + name;
            }
            else
            {
                if (name.Length == 0) throw new ApiException("Give name: what the alarm is for (a burn, a docking, an arrival), for the other players.");
                bool digits = true;
                foreach (char c in name) if (!char.IsDigit(c)) { digits = false; break; }
                if (digits || name.Equals("all", StringComparison.OrdinalIgnoreCase)) throw new ApiException("name may not be a number or \"all\" (those name alarms to remove).");
                if (name.Length > 80) name = name.Substring(0, 80);
                if (double.IsNaN(now)) throw new ApiException("No game time yet: load the game first.");
                ut = a.Has("ut") ? a.Num("ut") : now + a.Num("in_s");
                if (double.IsNaN(ut) || double.IsInfinity(ut)) throw new ApiException("ut (game time) or in_s (seconds from this game's time) is a number.");
                if (ut <= now + AlarmLeadS)
                    throw new ApiException("UT " + Math.Round(ut) + " is " + Math.Round(ut - now) + " s from this game's time: an alarm must be more than " + AlarmLeadS
                        + " s ahead, since every warp stops " + AlarmLeadS + " s before it (the server also wants it that far ahead of the newest time of any game).");
                text = "/alarm " + ut.ToString("0.#", CultureInfo.InvariantCulture) + " " + name;
            }
            alarmAskedChatId = chatNextId;
            alarmAskedAt = Time.realtimeSinceStartup;
            JObj sent = Say(new Args(new Dictionary<string, object> { { "text", text }, { "to", "all" } }));
            var o = new JObj().Add("asked", text).Add("sent", sent).Add("name", name);
            if (off) o.Add("off", true);
            else o.Add("ut", Math.Round(ut, 1)).Add("in_s", Math.Round(ut - now));
            return o.Add("note", "The server answers this game in the chat and tells every game; action=alarm alone (and status warp_gate.alarms) shows the alarms within a second or two.");
        }

        static JObj AlarmList(double now)
        {
            string me = MyName();
            var list = new List<object>();
            foreach (object al in gateAlarms)
                if (al is JObj j && j["ut"] is double ut)
                    list.Add(new JObj().Add("ut", ut).Add("owner", j["owner"]).Add("name", j["name"]).Add("mine", (j["owner"] as string) == me)
                        .AddIf(!double.IsNaN(now), "in_s", double.IsNaN(now) ? 0 : Math.Round(ut - now)));
            var o = new JObj().Add("alarms", list).Add("count", list.Count);
            o.Add("note", gateHasAlarms
                ? "Every warp, this game's too, stops " + AlarmLeadS + " s of game time before each alarm, and none starts inside those " + AlarmLeadS + " s. ksp_execute_node and a de-orbit burn set one at their burn (\"<craft> burn\") and remove it when the burn starts or the program ends."
                : "This game's LunaMultiplayer keeps no shared alarms (they need the LMP fork's lmp-cs41 phase 2 in the game and on the server).");
            // (the server's answers to this game's last set or remove, within a minute of it)
            if (Time.realtimeSinceStartup - alarmAskedAt < 60f)
            {
                WatchChat(false);
                var said = new List<object>();
                foreach (ChatLine l in chatLines)
                    if (l.Id >= alarmAskedChatId && !l.Mine) said.Add(l.From + ": " + l.Text);
                if (said.Count > 0) o.Add("server_said", said);
            }
            return o;
        }

        // ------------------------------------------------------------------ FORK: cs70 (r4) phase 2 (review H2) -- a program's burn alarm

        // A program's burn (ksp_execute_node, a plan's burn, ksp_land's de-orbit burn) gets a shared alarm, so every other game's warp, the
        // keeper's skip included, stops 60 s before it and nobody is far ahead when it burns (the +14,052 s forced sync on a follower in Mun
        // orbit, 2026-12-12). Set once the program knows the burn's time, moved when that moves by 20 s or more, removed when the burn
        // starts (an engine pushing holds every other warp from then: phase 3) or the program ends. One chat line every 2 s at most: the
        // lines wait in alarmOutbox.
        static string progAlarm;                   // the name set on the server (null: none)
        static double progAlarmUT = double.NaN;
        static float progAlarmNext;
        static readonly List<string> alarmOutbox = new List<string>();
        const double ProgAlarmAheadS = 150;        // (a burn closer than this gets none: the server refuses one within 60 s of the newest time)

        static void ProgramAlarmTick()
        {
            float real = Time.realtimeSinceStartup;
            if (alarmOutbox.Count > 0 && real - lastSay >= SayEveryS)
            {
                string line = alarmOutbox[0];
                alarmOutbox.RemoveAt(0);
                try { Say(new Args(new Dictionary<string, object> { { "text", line }, { "to", "all" } })); }
                catch (Exception ex) { BridgeHost.LogWarn("program alarm: " + ex.Message); }
            }
            if (real < progAlarmNext) return;
            progAlarmNext = real + 1f;
            double now = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : double.NaN;
            AlarmSoon(now);   // FORK: cs70 (r4) phase 2 (design sec. 4, Events)
            double want = double.NaN;
            string name = null;
            try
            {
                Pilot.Program p = Pilot.Autopilot.I?.Program;
                Vessel v = FlightGlobals.ActiveVessel;
                if (p != null && !p.Done && v != null && gateHasAlarms && Role() != "spectator")
                {
                    want = p.BurnAlarmUT;
                    string craft = (v.vesselName ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
                    if (craft.Length == 0) craft = "craft";
                    if (craft.Length > 60) craft = craft.Substring(0, 60);
                    name = craft + " burn";
                }
            }
            catch { want = double.NaN; }
            if (progAlarm != null && (double.IsNaN(want) || !string.Equals(name, progAlarm, StringComparison.OrdinalIgnoreCase)))
            {
                ProgramAlarmOff(progAlarm);
                progAlarm = null;
                progAlarmUT = double.NaN;
            }
            if (double.IsNaN(want) || double.IsNaN(now) || want - now < ProgAlarmAheadS) return;
            if (progAlarm != null && Math.Abs(want - progAlarmUT) < 20) return;
            alarmOutbox.RemoveAll(l => l.EndsWith(" " + name, StringComparison.OrdinalIgnoreCase));   // (a line still waiting for it is replaced)
            alarmOutbox.Add("/alarm " + want.ToString("0", CultureInfo.InvariantCulture) + " " + name);
            BridgeHost.Log("multiplayer: program alarm '" + name + "' at UT " + Math.Round(want) + (progAlarm != null ? " (moved from UT " + Math.Round(progAlarmUT) + ")" : ""));
            progAlarm = name;
            progAlarmUT = want;
        }

        // FORK: cs70 (r4) phase 2 (design sec. 4, Events) -- a shared alarm within 5 minutes of game time, once each, in the flight log (ksp_events,
        // the next reply's events) and the panel, so an AI hears of it without asking (this game's own burn alarm excepted)
        static readonly HashSet<string> alarmSoonTold = new HashSet<string>();

        static void AlarmSoon(double now)
        {
            if (double.IsNaN(now) || gateAlarms.Count == 0) return;
            string me = MyName();
            foreach (object al in gateAlarms)
            {
                if (!(al is JObj j) || !(j["ut"] is double ut) || ut <= now || ut - now > 300) continue;
                string name = j["name"] as string ?? "", owner = j["owner"] as string ?? "";
                if (owner == me && string.Equals(name, progAlarm, StringComparison.OrdinalIgnoreCase)) continue;
                if (!alarmSoonTold.Add(owner + "|" + name + "|" + Math.Round(ut))) continue;
                string line = "shared alarm in " + Math.Round(ut - now) + " s: '" + name + "' by " + owner + " at UT " + Math.Round(ut) + " (every warp stops " + AlarmLeadS + " s before it)";
                Pilot.Autopilot.I?.Log.Add(line);
                BridgeHost.Instance?.Note("multiplayer: " + line, false);
            }
            if (alarmSoonTold.Count > 200) alarmSoonTold.Clear();
        }

        static void ProgramAlarmOff(string name)
        {
            int waiting = alarmOutbox.RemoveAll(l => l.EndsWith(" " + name, StringComparison.OrdinalIgnoreCase));
            bool listed = false;
            string me = MyName();
            foreach (object al in gateAlarms)
                if (al is JObj j && (j["owner"] as string) == me && string.Equals(j["name"] as string, name, StringComparison.OrdinalIgnoreCase)) listed = true;
            // (a set that never left needs no remove; one sent but not yet in the gate copy gets it)
            if (listed || waiting == 0) alarmOutbox.Add("/alarm off " + name);
            BridgeHost.Log("multiplayer: program alarm '" + name + "' off" + (listed || waiting == 0 ? "" : " (its set had not gone yet)"));
        }

        static string HoldsText(List<KeyValuePair<string, string>> holds)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, string> h in holds) parts.Add(h.Key + " (" + h.Value + ")");
            return string.Join(", ", parts.ToArray());
        }

        static string Ordinal(int n) => n + (n % 100 >= 11 && n % 100 <= 13 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th");

        /// <summary>Asks the server for a warp turn (LMP's /warp turn in the chat), at most every 30 s, unless queued or holding it.</summary>
        static bool AskTurn()
        {
            if (OwnTurn() || gateQueuePlace > 0 || Role() == "spectator") return false;
            if (Time.realtimeSinceStartup - turnAskedAt < 30f) return false;
            turnAskedAt = Time.realtimeSinceStartup;
            try { Say(new Args(new Dictionary<string, object> { { "text", "/warp turn" }, { "to", "all" } })); return true; }
            catch (Exception ex) { BridgeHost.LogWarn("warp turn: " + ex.Message); return false; }
        }

        /// <summary>
        /// LMP's WarpGate.WarpTurnBusy (lmp-cs41): the server does not end this game's warp turn for 3 minutes without a warp while it
        /// says busy: an autopilot program, a flight plan or a wait runs (they warp again later on their own).
        /// </summary>
        /// <summary>FORK: cs70 (r4) phase 3 (test-14 H3) -- "landing under way on X" while the landing program (ksp_land, a plan's land step,
        /// a hop's landing) runs on the craft flown over a world without air, from its de-orbit burn to touchdown and its settling: the
        /// de-orbit coast passes ~2.5 km above the ground, an orbit the path rule does not hold. Null otherwise (a craft parked in orbit).</summary>
        static string LandingHold()
        {
            Pilot.Program p = Pilot.Autopilot.I?.Program;
            Vessel v = FlightGlobals.ActiveVessel;
            if (!(p is Pilot.LandProgram) || p.Done || v == null || v.mainBody == null || v.mainBody.atmosphere) return null;
            return "landing under way on " + AIBridge.Api.Places.Name(v.mainBody);
        }

        static void HookBusy()
        {
            busyHooked = true;
            try
            {
                FieldInfo f = lmpGate?.GetField("WarpTurnBusy", BindingFlags.Public | BindingFlags.Static);
                if (f != null && f.FieldType == typeof(Func<string>)) f.SetValue(null, (Func<string>)BusyNow);
                // FORK: cs70 (r4) phase 3 -- a landing under way over a world without air holds every other game's warp (lmp-cs41 (31))
                FieldInfo extra = lmpGate?.GetField("FlightHoldExtra", BindingFlags.Public | BindingFlags.Static);
                if (extra != null && extra.FieldType == typeof(Func<string>)) extra.SetValue(null, (Func<string>)LandingHold);
            }
            catch (Exception ex) { BridgeHost.LogWarn("warp turn busy: " + ex.Message); }
        }

        static string BusyNow()
        {
            try
            {
                if (Pilot.Autopilot.Engaged) return "an autopilot program runs" + (Pilot.Autopilot.I.Program != null ? " (" + Pilot.Autopilot.I.Program.Name + ")" : "");
                if (SequenceApi.Running) return "a flight plan runs";
                if (!double.IsNaN(WaitingUntilUT)) return "a wait runs";
            }
            catch { }
            return null;
        }

        static JObj WarpTurn(Args a, bool done)
        {
            if (!Connected) throw new ApiException("Not connected to a LunaMultiplayer server.");
            if (Role() == "spectator") throw new ApiException("Refused: a spectator follows the newest time and takes no warp turn (the server refuses it too).");
            ReadLocalGate(true);
            if (!gateSeen || !gateLocal || !gateKeepsTurns)
                throw new ApiException("This server or this game's LunaMultiplayer keeps no warp turns (they need the LMP fork's lmp-cs41 on both).");
            string text = done ? "/warp done" : "/warp turn";
            JObj sent = Say(new Args(new Dictionary<string, object> { { "text", text }, { "to", "all" } }));
            if (!done) turnAskedAt = Time.realtimeSinceStartup;
            return new JObj().Add("asked", text).Add("sent", sent).Add("note", done
                ? "Ends this game's warp turn (the next in the queue gets it), or takes this game out of the queue."
                : "The server gives the turn at once when nobody holds it (5 minutes of real time: warp, stop and warp again as often as needed; it ends after 3 minutes without a warp, but not while a program, flight plan or wait runs here), or queues this game and says its place. status's warp_gate shows the turn and the queue within a second; ksp_wait until {\"warp_gate_open\": true} waits for this game's turn.");
        }

        // FORK: cs70 (r4) R12 -- action=pause_warp / resume_warp: LMP's /warp pause [reason] and /warp go (lmp-cs41 (33))
        static JObj PauseWarp(Args a, bool go)
        {
            if (!Connected) throw new ApiException("Not connected to a LunaMultiplayer server.");
            if (Role() == "spectator") throw new ApiException("Refused: a spectator pauses no warp (the server refuses it too).");
            ReadLocalGate(true);
            if (!gateSeen || !gateLocal || !gateKeepsTurns) throw new ApiException("This server or this game's LunaMultiplayer keeps no warp turns, so no pause (it needs the LMP fork's lmp-cs41 on both).");
            string text;
            if (go)
            {
                if (gatePause == null) throw new ApiException("No warp is paused (status warp_gate shows a pause as \"paused\").");
                text = "/warp go";
            }
            else
            {
                if (gatePause != null) throw new ApiException("The warp is paused already: " + gatePause + ".");
                if (string.IsNullOrEmpty(gateWarping)) throw new ApiException("No warp is under way: nothing to pause. To keep warps from starting, ask a no-warp window (action=stay).");
                string reason = (a.Str("reason", "") ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
                text = "/warp pause" + (reason.Length > 0 ? " " + reason : "");
            }
            JObj sent = Say(new Args(new Dictionary<string, object> { { "text", text }, { "to", "all" } }));
            return new JObj().Add("asked", text).Add("sent", sent).Add("note", go
                ? "Ends this game's pause (the server console and the time keeper may end anyone's): the warper may warp on, and a program's warp goes on by itself."
                : "The server stops the warp under way for everyone, the warper too, keeps the warper's turn and tells every game; it ends at action=resume_warp from this game (or the console, or the time keeper), or by itself within 5 minutes. One pause per player per minute. status warp_gate.paused shows it within a second.");
        }

        static string NoTimeLeft(string why) => why == null ? null : System.Text.RegularExpressions.Regex.Replace(why, @"\s*\([^()]*\bleft\)", "");

        /// <summary>The refusal for a warp while the server's warp gate is shut, or null.</summary>
        /// <summary>The warp command asked only to stop a warp (rate 0): never refused.</summary>
        static bool WarpStop(string command, Args a) => command == "warp" && a != null && a.Has("rate") && a.Int("rate") <= 0;

        static string GateRefusal(string command, Args a = null)
        {
            if (command != "warp" || WarpStop(command, a)) return null;
            ReadLocalGate(true);   // FORK: R4-13 (r4) -- LMP's own copy, as it is now
            if (!gateSeen) return null;
            // FORK: cs70 (r4) -- for this game: its own window does not stop its warps (R4-126), another's warp turn does (lmp-cs41)
            string why = WhyNotMe();
            if (why == null) return null;
            if (gateLocal && !string.IsNullOrEmpty(gateTurnOwner) && gateTurnOwner != MyName() && !gateHoldOn && why.StartsWith(gateTurnOwner + " has the warp turn", StringComparison.Ordinal))
            {
                bool asked = AskTurn();
                return "No warp: " + why + ". One player warps at a time, in turns of 5 minutes" + (asked ? "; a turn was asked for this game now (the server answers with its place in the queue)" : "")
                    + ". Wait for this game's turn with ksp_wait until {\"warp_gate_open\": true}; meanwhile this game is moved forward to the newest time when idle. ksp_multiplayer action=done leaves the queue.";
            }
            if (why.StartsWith("the incident hold", StringComparison.Ordinal) || why.StartsWith("no-warp window", StringComparison.Ordinal))
                return "No warp: " + why + ". Nobody warps while the hold is on or another player's no-warp window is open (LunaMultiplayer refuses it in the game too)" + (gateKeepsTurns ? "; a window's owner may warp inside its own window." : ".")
                    + (gateKeepsTurns ? "" : " This game's own window ends with ksp_multiplayer action=stay off=true;") + " Another player's window ends when they end it or its time is up.";
            // FORK: cs70 (r4) R12 -- a pause: its own words
            if (why.StartsWith("the warp is paused by ", StringComparison.Ordinal))
                return "No warp: " + why + ". Nobody warps during a pause, the warper neither; it ends when its player says /warp go (ksp_multiplayer action=resume_warp) or within 5 minutes. ksp_wait until {\"warp_gate_open\": true} waits for it; a program's own warp goes on by itself after it.";
            // FORK: cs70 (r4) phase 3 test fix (test-14 H4) -- a flight hold is no warp running: its own words
            if (why.StartsWith("held by ", StringComparison.Ordinal))
                return "No warp: " + why + ". Wait for that flight's hold to end (the chat says \"hold ended\"; ksp_wait until {\"warp_gate_open\": true} waits for it); this game's own flights never hold its own warps.";
            return "No warp: " + why + ", and only one player warps at a time. Wait for that warp to end; this game is moved forward to it when idle.";
        }

        /// <summary>The warp gate for the status command, or null when the server keeps none.</summary>
        public static JObj WarpGateStatus()
        {
            ReadLocalGate(true);   // FORK: R4-13 (r4) -- LMP's own copy, as it is now
            if (!gateSeen) return null;
            var o = new JObj().Add("open", gateWhy == null && string.IsNullOrEmpty(gateWarping));
            if (gateWhy != null) o.Add("closed_because", gateWhy);
            if (!string.IsNullOrEmpty(gateWarping)) o.Add("warping", gateWarping);
            o.Add("windows", gateWindows);
            // FORK: cs70 (r4) -- this game's own view (R4-126, lmp-cs41): whether it may warp, the turn and the queue
            string mine = WhyNotMe();
            o.Add("this_game_may_warp", mine == null);
            if (mine != null) o.Add("this_game_not_because", mine);
            // FORK: cs70 (r4) test fix (test-14 F1) -- open read true while this game was queued behind an idle turn owner
            if (mine != null && gateWhy == null && string.IsNullOrEmpty(gateWarping))
                o.Add("open_note", "open is for the server as a whole (no hold, no window, nobody warping); this game may not warp now: this_game_may_warp is the answer for this game");
            if (!string.IsNullOrEmpty(gateTurnOwner)) o.Add("turn", new JObj().Add("owner", gateTurnOwner).Add("left", TurnLeftText())
                .AddIf(!double.IsNaN(gateTurnLeft), "left_s", double.IsNaN(gateTurnLeft) ? 0 : Math.Round(Math.Max(0, gateTurnLeft))).Add("mine", OwnTurn())   // FORK: cs70 (r4) -- seconds: a paused clock can be seen standing still (test-14)
                .AddIf(gateTurnPaused, "paused", "its clock stands still while a flight hold stands"));
            // FORK: cs70 (r4) phase 3 -- the flight holds: a craft in the air, coming down or under power holds every other game's warp
            if (gateAlarms.Count > 0)
            {
                // (every warp stops 60 s of game time before each: lmp-cs41 phase 2)
                double now = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : double.NaN;
                var shown = new List<object>();
                foreach (object al in gateAlarms)
                    if (al is JObj j && j["ut"] is double aut) shown.Add(new JObj().Add("ut", aut).Add("owner", j["owner"]).Add("name", j["name"])
                        .AddIf(!double.IsNaN(now), "in_s", double.IsNaN(now) ? 0 : Math.Round(aut - now)));
                o.Add("alarms", shown).Add("alarms_note", "every warp, this game's too, stops 60 s of game time before each alarm; ksp_multiplayer action=alarm sets or removes one");
            }
            if (gateHolds.Count > 0)
            {
                var list = new List<object>();
                foreach (KeyValuePair<string, string> h in gateHolds) list.Add(new JObj().Add("player", h.Key).Add("reason", h.Value).Add("mine", h.Key == MyName()));
                o.Add("flight_holds", list);
            }
            if (gateQueue.Length > 0) o.Add("queue", new List<object>(gateQueue)).Add("queue_place", gateQueuePlace);
            if (gatePause != null)   // FORK: cs70 (r4) R12
                o.Add("paused", new JObj().Add("by", gatePauseBy).Add("warper", gatePauseWarper ?? "").Add("left_s", Math.Round(Math.Max(0, gatePauseLeft)))
                    .Add("note", "nobody warps, the warper neither, until its player says /warp go (ksp_multiplayer action=resume_warp), or for 5 minutes at most; the warper keeps its turn"));
            JObj watch = SafetyStatus();   // FORK: cs70 (r4) phase 2 (design R13)
            if (watch != null) o.Add("safety_alarms", watch);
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
//                     shut gate (8801 G2: a tester's stop was refused under the hold).
// 2026-12-08 - 1.2.3: R4-24 (r3 test-10 step 4): stay refused here for a spectator, as the
//                     server refuses it, instead of sending "/stay" to be refused there.
// 2026-12-08 - 1.3.0: R4-13 (r4): the warp gate read from LunaMultiplayer's own copy
//                     (LmpClient.Systems.Warp.WarpGate) every 0.25 s and at each status call and
//                     warp, in the server's words; the universe query's gate only where that copy
//                     is missing or not yet told (it lagged LMP's "Warp gate open" by about 3.7 s).
//                     GateOpen for the wait condition warp_gate_open.
// 2026-12-12 - 1.4.0: cs70 (r4), the warp turn (LMP lmp-cs41, phase 1): the turn, its seconds
//                     left and the queue read from LunaMultiplayer's own copy; this game's own view
//                     (WhyNotMe: a window's owner may warp inside it, R4-126; another's turn stops
//                     it); a warp refused for another's turn asks for one (/warp turn, every 30 s
//                     at most); warp_gate_open waits for this game's turn; status adds turn, queue,
//                     this_game_may_warp; ksp_multiplayer action=turn and done; LMP's
//                     WarpGate.WarpTurnBusy says when a program, flight plan or wait runs here.
// 2026-12-13 - 1.5.0: cs70 (r4) phase 2, the shared alarms (lmp-cs41 phase 2a): ksp_multiplayer
//                     action=alarm lists, sets (ut or in_s, name) and removes (off, name) them
//                     with LMP's /alarm, and gives the server's answer (server_said); AlarmCut
//                     for WarpWatch.WarpTo; a program's burn alarm (review H2: "<craft> burn",
//                     set, moved, removed; lines through an outbox, one per 2 s); an alarm
//                     within 5 minutes told once in the flight log and the panel.
//-------------------------------------------------------------------------------------/
