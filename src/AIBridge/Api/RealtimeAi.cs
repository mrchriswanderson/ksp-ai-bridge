//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/RealtimeAi.cs
// Version: 1.8.2
// Changed: 2026-12-06 07:07:31 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Realtime AI, and AI Freeze: the game paused while the AI thinks unless Realtime AI is on,
//   and every such gap logged. The AI is slow beside a rocket: between one of its commands
//   ending and the next beginning, the flight runs on. The MCP server already tells the
//   game when each of the AI's tools begins and ends (chat_work, Company). With Realtime AI
//   off (AI Freeze; a new game's default), once the last one has ended and none has begun for
//   1.5 seconds, the game's own pause
//   (FlightDriver.SetPause, as its Esc key) holds the flight, and it goes on the moment the
//   AI's next tool begins. Only while one of the AI's holds or programs flies the ship (R4-178, r4: or the craft coasts
//   toward the air or the ground within 60 s)
//   (Autopilot.Engaged): not while a flight plan runs (it flies unattended, and its steps
//   time out on the real clock), nor in time warp (the AI has asked for time to pass), nor
//   on the pad before lift-off (the AI plans there), nor when the player has taken the
//   controls or paused the AI, nor with no AI there. At most
//   a minute (the AI may have finished and be talking to the player, which the game cannot
//   see); the player can go on at any time with the game's own Esc menu. With Realtime AI on
//   (the panel's toggle "Realtime AI", beside "AI Update 20s", green when on) the game runs on
//   in real time and never pauses for the AI (no AI Freeze while green; until then the switch
//   meant the pause).
//   Logged, on or off: each gap of the AI's thinking in flight while something of
//   its flies the ship, longer than 1.5 s: paused (and how it went on, after how long) or
//   ran on (and why not paused, and how far the ship went meanwhile); in the panel's middle,
//   in the game's realtime_ai.log (local time, the game's time, the ship) and in the
//   realtime_ai command's reply (the last 30). The panel's heading says when the game is held.
//   The switch and the log are each game's own, in its save's folder (SaveData:
//   KSP/saves/<save>/AIBridge/): Realtime AI off (AI Freeze) in a new game, on where switched
//   on for that game. Each line is also given to Recorded (the flight recorder, cs17).
//   The AI's own pause and slow motion (time_control, the MCP server's ksp_time; outside
//   ksp_raw, and an error that tells the AI while Realtime AI is on): in flight, the game's
//   own pause until the AI goes on (or Esc), and slow motion at 0.1 to 1 (Time.timeScale).
//   Refused while Realtime AI is on, here and in upstream's pause and dev_timescale
//   (RefuseWhileOn), so no way in passes it; going on and normal speed always allowed. The
//   game puts its speed back to the warp's rate when a pause ends (FlightDriver.SetPause
//   calls TimeWarp.SetRate), so slow motion is put back each frame; it ends with a time
//   warp, Realtime AI switched on, or the flight's end.
//   And the AI's say over AI Freeze for the flight (auto_pause, the MCP server's
//   ksp_auto_pause, until the flight ends): whether it happens, the game's speed while the AI
//   thinks (0, paused, as before; or slow motion, 0.1 to 1), and the response time, after the
//   AI's last command, before that rate begins (0.5 to 15 s, 1.5 by default); and the cap, the
//   longest hold (10 to 300 s, the game's 60 by default), for its flight. The rules themselves
//   (the pad, warp, a coast, a flight plan) are not the AI's to change: they stay. Back to the
//   defaults when the flight ends (a scene load: leaving flight, a revert, a quickload).
//   With Realtime AI on, the AI cannot turn it on: the player's switch wins.
//   And cs18's warp guard (sec. 3.4): AI Freeze never holds a warp, so a burn in warp ran
//   on while the AI thought (Flight 14-1's overshoot). Once a gap, after the response time:
//   a warp with an engine burning while one of the AI's holds flies the ship, and nothing set
//   to end the burn (no flight plan, whose until and abort_if do; no program, which ends its
//   own burn). Realtime AI off: the warp dropped to 1x, and AI Freeze then holds as for any
//   other hold (if the AI has not turned it off for the flight). Realtime AI on: the warp
//   left alone (never slower than real time). Either way the AI is told with details, as a
//   flight event, and may warp again.
//   And cs27: connected to a LunaMultiplayer server, the game is never held while the AI
//   thinks, as with Realtime AI on (LunaMultiplayer refuses the game's pause and its clock sync
//   undoes slow motion); the AI's slow motion ends; the AI's own pause, slow motion and
//   auto_pause are refused before they get here (Multiplayer.Refusal). Multiplayer.Tick runs
//   from Tick.
//   FORK: cs15
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Realtime AI: on, the flight runs on in real time; off (AI Freeze), it is paused while the AI thinks between its commands. Each such gap logged.</summary>
    public static class RealtimeAi
    {
        /// <summary>The player's switch (the panel's "Realtime AI"), each game its own: on, the game never pauses for the AI; off (a new game's default), AI Freeze.</summary>
        public static bool On = false;
        /// <summary>Each line logged (the flight recorder's events, cs17).</summary>
        public static event Action<string> Recorded;
        /// <summary>The longest hold, in real seconds, from the AI's last command ending.</summary>
        public static float CapS = 60f;
        public const float ShortestCap = 10f, LongestCap = 300f;
        const float Grace = 1.5f;              // (between two commands the AI's server takes a moment; not counted as thinking)
        public const float ShortestWait = 0.5f, LongestWait = 15f;

        // (the AI's own say over AI Freeze, for this flight: auto_pause)
        static bool autoOn = true;
        static float autoRate = 0f, autoWait = Grace;
        static float holdSpeed;                // (the hold under way: 0 paused, or the slow motion's speed)
        static float autoCap = -1f;            // (the AI's cap for its flight, or -1: the game's, CapS)

        /// <summary>The longest hold: the AI's for this flight, or the game's (the player's, realtime_ai cap_s).</summary>
        static float Cap => autoCap > 0f ? autoCap : CapS;

        /// <summary>The wait after the AI's last command before AI Freeze begins: the AI's for this flight, or 1.5 s.</summary>
        static float Wait => autoWait;

        /// <summary>The switch's tooltip.</summary>
        public const string Tip = "Realtime AI on: the game runs on in real time while the AI thinks. Off (AI Freeze): while the AI thinks between its commands and one of its holds or programs flies the ship (or the craft coasts toward the air or the ground within 60 s), the game pauses, and goes on when the AI acts, after a minute at most, or with Esc (not during a flight plan or time warp, nor after Take controls). Each such wait is logged. Kept for this game; off in a new game.";

        static BridgeHost host;
        static bool wasBusy, holding, spent, tracking;
        static bool warpTold;                  // (cs18: the warp guard has acted in this gap)
        static bool multiplayerTickWarned;     // (cs35 review: a throw in Multiplayer.Tick warned once)
        static string loadedFor = "";          // (the save whose switch is loaded: each game has its own)
        static float idleSince = -1f, heldAt;
        static string gapShip;                 // the ship as the gap began: name, situation, altitude
        static double gapUT;
        static readonly List<object> recent = new List<object>();

        // (each game's own, in its save's folder; the log, with no game loaded, in the bridge's own folder)
        static string SettingsPath => SaveData.Dir != null ? SaveData.Dir + "realtime_ai.txt" : null;
        static string LogPath => (SaveData.Dir ?? BridgeHost.DataDir) + "realtime_ai.log";
        static float Now => Time.realtimeSinceStartup;

        /// <summary>Whether the game is held now, and for how long.</summary>
        public static bool Holding => holding;
        /// <summary>What the hold does, for the panel's heading: "game paused" or "game slowed to 0.25x".</summary>
        public static string HoldWords => holdSpeed > 0f ? "game slowed to " + Speed(holdSpeed) : "game paused";
        /// <summary>Whether the game is paused by the AI's own command (time_control): frozen for the AI too, in the stats.</summary>
        public static bool AiPaused => aiPaused && FlightDriver.Pause;
        /// <summary>The AI's slow motion: the game's speed, below 1, or 1 for none.</summary>
        public static float Slow => slow;
        public const float SlowestSpeed = 0.1f;

        static bool aiPaused;
        static float slow = 1f;

        /// <summary>What the AI is told when it asks to pause or slow the game with Realtime AI on.</summary>
        public const string NotWithRealtime = "Not supported while Realtime AI is on: the game runs in real time while you think, so you cannot pause it or slow it down. Speeding time up (ksp_warp) is allowed. The player can switch Realtime AI off in the AI Bridge panel (AI Freeze): the game then pauses by itself while you think, and you may pause it or slow it down.";
        public static float HeldFor => holding ? Now - heldAt : 0f;

        public static void Register(BridgeHost h)
        {
            host = h;
            Load();
            Rpc.Sync("realtime_ai", "Realtime AI, each game its own: on, the game runs on in real time while the AI thinks; off (AI Freeze, a new game's default), the game pauses once the AI's last command has ended and no other has begun for 1.5 s, while one of its holds or programs flies the ship (not during a flight plan or time warp, nor on the pad before lift-off, nor after the player takes the controls), until its next command begins, for at most cap_s. And the last 30 such waits in flight, paused or run on. params: {on, cap_s: " + ShortestCap + " to " + LongestCap + "}; with none, it only says how it is set and what was logged", a =>
            {
                if (a.Has("on") || a.Has("cap_s")) Set(a.Bool("on", On), (float)a.Num("cap_s", CapS), "by the realtime_ai command");
                Load();
                return new JObj().Add("on", On).Add("means", On ? "real time: the game never pauses for the AI" : "AI Freeze: the game pauses while the AI thinks").Add("cap_s", Math.Round(CapS)).Add("game", SaveData.Save).Add("state", holding ? "paused for the AI" : "running")
                    .Add("held_s", Math.Round(HeldFor, 1)).Add("log_file", SaveData.Shown(LogPath)).Add("recent", new List<object>(recent));
            }).AlwaysAllowed = true;
            Rpc.Sync("auto_pause", "AI Freeze as the AI wants it, for this flight: params {on: bool (whether the game is held while the AI thinks), rate: 0 (paused) or " + SlowestSpeed + " to 1 (slow motion while it thinks), response_s: " + ShortestWait + " to " + LongestWait + " (the response time: after the AI's last command, before the rate begins; 1.5 by default), cap_s: " + ShortestCap + " to " + LongestCap + " (the longest hold; the game's by default)}; with none, only how it is. Back to the defaults when the flight ends. With Realtime AI on it cannot be turned on.", AutoPause);
            Rpc.Sync("time_control", "The AI's own pause and slow motion, in flight: params {pause: bool, speed: " + SlowestSpeed + " to 1 (below 1 slow motion, 1 normal)}; with none, only how it is. Refused while Realtime AI is on (going on and speed 1 always allowed); speeding up is time warp's.", TimeControl);
        }

        /// <summary>
        /// With Realtime AI on, a pause or slow motion asked for by the AI is refused, logged and the AI told why (time_control, and
        /// upstream's pause and dev_timescale, so ksp_raw does not get round it).
        /// </summary>
        public static void RefuseWhileOn(string what)
        {
            Load();
            if (!On) return;
            Record("refused: " + what + " (Realtime AI on)", null);
            throw new ApiException(NotWithRealtime);
        }

        static object TimeControl(Args a)
        {
            Load();
            bool inFlight = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready;
            if (a.Has("pause") || a.Has("speed"))
            {
                if (!inFlight) throw new ApiException("Pausing and slow motion are for flight only (the game is in " + HighLogic.LoadedScene + ").");
                double speed = a.Has("speed") ? a.Num("speed", 1) : double.NaN;
                if (!double.IsNaN(speed) && (speed > 1.0001 || speed < SlowestSpeed - 0.0001))
                    throw new ApiException("speed is " + SlowestSpeed + " to 1 (below 1 slow motion, 1 normal). To speed time up use ksp_warp.");
                bool pause = a.Has("pause") && a.Bool("pause", false);
                if (pause) RefuseWhileOn("pause");
                if (!double.IsNaN(speed) && speed < 0.9999) RefuseWhileOn("slow motion " + Speed((float)speed));
                if (!double.IsNaN(speed)) SetSlow((float)speed, "the AI asked");
                if (pause && !FlightDriver.Pause)
                {
                    FlightDriver.SetPause(true, true);
                    aiPaused = true;
                    Record("AI paused the game: it goes on when the AI asks, or with Esc", Ship());
                    ScreenMessages.PostScreenMessage("<color=#ffb040>The AI paused the game</color> (Esc to go on)", 4f, ScreenMessageStyle.UPPER_CENTER);
                }
                else if (a.Has("pause") && !pause && FlightDriver.Pause)
                {
                    aiPaused = false;
                    FlightDriver.SetPause(false, true);
                    Record("AI went on with the game", null);
                }
            }
            bool paused = inFlight && FlightDriver.Pause;
            var o = new JObj().Add("paused", paused)
                .Add("paused_by", !paused ? "nobody" : holding ? "AI Freeze (while you thought)" : aiPaused ? "you (ksp_time)" : "the player or the game")
                .Add("speed", Math.Round(slow, 2)).Add("realtime_ai", On);
            if (Multiplayer.Connected) o.Add("note", "Multiplayer (LunaMultiplayer): pausing and slow motion are refused; time warp (ksp_warp) as the server allows.");
            else if (On) o.Add("note", "Realtime AI is on: pausing and slow motion are refused; time warp (ksp_warp) is allowed.");
            else if (paused && aiPaused) o.Add("note", "Paused until you call ksp_time pause=false (or the player presses Esc); commands that wait for game time do not progress meanwhile.");
            else if (slow < 1f) o.Add("note", "Slow motion until speed=1, a time warp, or the flight's end; it comes back after a pause.");
            return o;
        }

        static object AutoPause(Args a)
        {
            Load();
            if (a.Has("on") || a.Has("rate") || a.Has("response_s") || a.Has("cap_s"))
            {
                if (HighLogic.LoadedScene != GameScenes.FLIGHT) throw new ApiException("auto_pause is for a flight, and lasts until it ends: set it in flight (the game is in " + HighLogic.LoadedScene + ").");
                bool on = a.Bool("on", autoOn);
                double rate = a.Num("rate", autoRate), wait = a.Num("response_s", autoWait);
                if (!(rate == 0 || (rate >= SlowestSpeed - 0.0001 && rate <= 1.0001)))
                    throw new ApiException("rate is 0 (paused while you think) or " + SlowestSpeed + " to 1 (slow motion while you think).");
                if (wait < ShortestWait - 0.0001 || wait > LongestWait + 0.0001)
                    throw new ApiException("response_s is " + ShortestWait + " to " + LongestWait + " seconds after your last command.");
                double cap = a.Num("cap_s", autoCap > 0f ? autoCap : -1);
                if (a.Has("cap_s") && (cap < ShortestCap - 0.0001 || cap > LongestCap + 0.0001))
                    throw new ApiException("cap_s is " + ShortestCap + " to " + LongestCap + " seconds: the longest the game is held while you think.");
                // (only turning it off holds nothing; anything else would pause or slow the game, which Realtime AI on refuses)
                if (on && rate < 0.9999) RefuseWhileOn("auto pause");
                SetAuto(on, (float)rate, (float)wait, (float)cap, "the AI asked");
            }
            bool active = autoOn && autoRate < 1f;
            var o = new JObj().Add("on", active && !On && !Multiplayer.Connected).Add("rate", Math.Round(autoRate, 2)).Add("response_s", Math.Round(autoWait, 1)).Add("cap_s", Math.Round(Cap)).Add("cap_is", autoCap > 0f ? "yours, for this flight" : "the game's")
                .Add("realtime_ai", On).Add("lasts", "until this flight ends (then on, rate 0, response_s 1.5, the game's cap_s)")
                .Add("means", Multiplayer.Connected ? "Multiplayer (LunaMultiplayer): the game is never held while you think, whatever is set here."
                    : On ? "Realtime AI is on: the game is never held while you think, whatever is set here."
                    : !active ? "Off for this flight: the game runs on in real time while you think."
                    : "When your last command ends and no new one starts within " + Math.Round(autoWait, 1).ToString(CultureInfo.InvariantCulture) + " s, while one of your holds or programs flies the ship or the craft coasts toward the air or the ground within 60 s (not during a flight plan or time warp, on the pad, or after the player takes the controls), the game is "
                      + (autoRate > 0f ? "slowed to " + Speed(autoRate) : "paused") + " until your next command begins, at most " + Math.Round(Cap) + " s.");
            return o;
        }

        /// <summary>The AI's say over AI Freeze for this flight; logged when it changes.</summary>
        static void SetAuto(bool on, float rate, float wait, float cap, string why)
        {
            if (cap > 0f) cap = Mathf.Clamp(cap, ShortestCap, LongestCap); else cap = -1f;
            bool changed = on != autoOn || Math.Abs(rate - autoRate) > 0.001f || Math.Abs(wait - autoWait) > 0.01f || Math.Abs(cap - autoCap) > 0.01f;
            autoOn = on;
            autoRate = rate >= 0.9999f ? 1f : rate;
            autoWait = Mathf.Clamp(wait, ShortestWait, LongestWait);
            autoCap = cap;
            if (!changed) return;
            if (holding && (!autoOn || autoRate >= 1f || Math.Abs(holdSpeed - autoRate) > 0.001f)) Release("auto pause changed");
            Record("AI's auto pause " + (autoOn && autoRate < 1f ? "on: " + (autoRate > 0f ? "slowed to " + Speed(autoRate) : "paused") + " " + Math.Round(autoWait, 1).ToString(CultureInfo.InvariantCulture) + " s after its last command (its response time), at most " + Mathf.RoundToInt(Cap) + " s" : "off") + ", for this flight: " + why, null);
        }

        static string Speed(float s) => s.ToString("0.##", CultureInfo.InvariantCulture) + "x";

        /// <summary>The AI's slow motion set (1: none), logged when it changes.</summary>
        static void SetSlow(float speed, string why)
        {
            float was = slow;
            slow = Mathf.Clamp(speed, SlowestSpeed, 1f);
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && !FlightDriver.Pause && (TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0)) Time.timeScale = slow;
            if (Math.Abs(was - slow) > 0.001f)
            {
                Record(slow < 1f ? "AI slow motion " + Speed(slow) + ": " + why : "AI slow motion ended: " + why, null);
                if (slow < 1f) ScreenMessages.PostScreenMessage("<color=#ffb040>Slow motion " + Speed(slow) + "</color> (the AI's)", 3f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        /// <summary>
        /// Each frame: the AI's slow motion kept (the game's speed goes back to the warp's rate when a pause ends) or ended (a time
        /// warp, Realtime AI on, the flight over); the AI's pause forgotten once the player has gone on.
        /// </summary>
        static void KeepSlow()
        {
            if (aiPaused && !FlightDriver.Pause) aiPaused = false;
            bool flightOver = HighLogic.LoadedScene != GameScenes.FLIGHT || SceneWatch.Loading;
            // (the AI's auto pause is for its flight: the defaults again once it ends)
            if (flightOver && (!autoOn || autoRate > 0f || Math.Abs(autoWait - Grace) > 0.01f || autoCap > 0f)) SetAuto(true, 0f, Grace, -1f, "the flight ended");
            if (slow < 1f)
            {
                string end = On ? "Realtime AI on" : Multiplayer.Connected ? "multiplayer (LunaMultiplayer)" : flightOver ? "the flight ended"
                    : TimeWarp.fetch != null && TimeWarp.CurrentRateIndex != 0 ? "time warp began" : null;
                if (end != null) SetSlow(1f, end);
            }
            // (the game's speed: a slow hold's, or the AI's slow motion; the game puts it back to 1 when a pause ends)
            float target = holding && holdSpeed > 0f ? holdSpeed : slow;
            if (target < 1f && !flightOver && !FlightDriver.Pause && (TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0)
                && Time.timeScale > 0f && Math.Abs(Time.timeScale - target) > 0.001f) Time.timeScale = target;
        }

        /// <summary>Switched on or off, and the longest hold; kept. by: who switched it, for the log ("in the panel", "by the realtime_ai command").</summary>
        public static void Set(bool on, float capS, string by = null)
        {
            bool was = On;
            On = on;
            CapS = Mathf.Clamp(capS, ShortestCap, LongestCap);
            if (On && holding) Release("Realtime AI switched on");
            // (real time from now: the AI's own slow motion and pause end too)
            if (On && slow < 1f) SetSlow(1f, "Realtime AI switched on");
            if (On && aiPaused && FlightDriver.Pause && HighLogic.LoadedScene == GameScenes.FLIGHT)
            {
                aiPaused = false;
                try { FlightDriver.SetPause(false, true); } catch (Exception ex) { BridgeHost.LogWarn("realtime ai: " + ex.Message); }
                Record("AI's pause ended: Realtime AI switched on", null);
            }
            string who = string.IsNullOrEmpty(by) ? "" : " " + by;
            if (was != On) Record((On ? "switched on" + who + ": the game runs on in real time while the AI thinks" : "switched off" + who + ": the game pauses while the AI thinks (AI Freeze)")
                + (SaveData.Save != null ? ", for the game '" + SaveData.Save + "'" : " (no game loaded: not kept)"), null);
            string path = SettingsPath;
            if (path == null) return;
            try { File.WriteAllText(path, (On ? "on" : "off") + "|" + Math.Round(CapS).ToString(CultureInfo.InvariantCulture)); }
            catch (Exception ex) { BridgeHost.LogWarn("realtime ai: " + ex.Message); }
        }

        /// <summary>The loaded game's switch, read again whenever another game is loaded: off where none was kept.</summary>
        static void Load()
        {
            string save = SaveData.Save ?? "";
            if (save == loadedFor) return;
            loadedFor = save;
            if (holding) Release("another game loaded");
            On = false;
            CapS = 60f;
            try
            {
                string path = SettingsPath;
                if (path == null || !File.Exists(path)) return;
                string[] kept = File.ReadAllText(path).Trim().Split('|');
                On = kept[0].Trim() == "on";
                if (kept.Length > 1 && float.TryParse(kept[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float c)) CapS = Mathf.Clamp(c, ShortestCap, LongestCap);
            }
            catch (Exception ex) { BridgeHost.LogWarn("realtime ai: " + ex.Message); }
        }

        // ------------------------------------------------------------------ the AI's commands begin and end

        /// <summary>One of the AI's tools has begun (Company, from chat_work): a held game goes on at once; a gap run on is logged.</summary>
        public static void Wake(string tool)
        {
            string by = "the AI acted" + (string.IsNullOrEmpty(tool) ? "" : " (" + tool + ")");
            if (holding) Release(by);
            else EndRunOn(by);
            wasBusy = true; spent = false; idleSince = -1f; tracking = false; warpTold = false;
        }

        /// <summary>Every frame (BridgeHost, after Company): hold the game while the AI thinks; let it go when it acts or has been long.</summary>
        public static void Tick()
        {
            if (host == null) return;
            // (F68: at the game's first start, before the main menu, there is no game yet and nothing here to do; this ran
            // every frame of loading and threw a null reference each time, 8,210 lines in a tester's Player.log)
            if (HighLogic.LoadedScene == GameScenes.LOADING) return;
            // (cs35 review: a throw in the multiplayer watch must not stop the transfer below or the rest of this frame)
            try { Multiplayer.Tick(); }
            catch (Exception ex) { if (!multiplayerTickWarned) { multiplayerTickWarned = true; BridgeHost.LogWarn("multiplayer tick: " + ex); } }
            try { ResourceApi.Tick(); }   // (cs34: a running resource transfer, ResourceApi.cs)
            catch (Exception) { }
            Load();
            // (connected to a LunaMultiplayer server: the switch itself on, and kept for that game, so that it is on by
            // itself and there is no pausing)
            if (Multiplayer.Connected && !On) Set(true, CapS, "by itself: connected to a LunaMultiplayer server, where the game is never held");
            KeepSlow();
            float now = Now;
            if (Company.Busy)
            {
                if (holding) Release("the AI acted");
                else EndRunOn("the AI acted");
                wasBusy = true; spent = false; idleSince = -1f; tracking = false; warpTold = false;
                return;
            }
            if (wasBusy)
            {
                wasBusy = false; idleSince = now; spent = false;
                // (not while the game is paused: by the AI's own command, say)
                tracking = Flying() && !FlightDriver.Pause;
                if (tracking) Snapshot();
            }
            if (holding)
            {
                // (the player went on with the game's own menu: not held again until the AI's next command has come and gone)
                if (holdSpeed == 0f && !FlightDriver.Pause) { holding = false; spent = true; Record("AI Freeze: going on after " + Secs(now - heldAt) + ": you went on (Esc)", null); tracking = false; return; }
                if (!Allowed()) Release(WhyNot() ?? "the flight changed");
                else if (now - idleSince >= Cap) Release("the AI has been quiet for " + Mathf.RoundToInt(Cap) + " s (its turn may be over)");
                return;
            }
            if (idleSince < 0f) return;
            // (cs18: the warp guard, once a gap, after the response time; before AI Freeze, which never holds a warp)
            if (!warpTold && now - idleSince >= Wait) WarpGuard(now - idleSince);
            // (a gap run on that has lasted the cap: logged once, and no longer followed)
            if (tracking && now - idleSince >= Cap) { EndRunOn("the AI quiet for " + Mathf.RoundToInt(Cap) + " s (its turn may be over)"); tracking = false; return; }
            if (spent || now - idleSince < Wait || now - idleSince >= Cap) return;
            if (FlightDriver.Pause || !Allowed()) return;
            Hold();
        }

        // ------------------------------------------------------------------ when

        /// <summary>In flight, an AI there and in charge, something of its flying the ship (a hold, a program or a flight plan): a gap worth logging.</summary>
        static bool Flying() =>
            host.AiEnabled && HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready && FlightGlobals.ActiveVessel != null
            && !SceneWatch.Loading && AiStatus.Present && (Autopilot.Engaged || SequenceApi.Running || CoastMeets() != null)
            // (never on the pad, before lift-off: the AI plans there, and nothing flies yet; no pause there, so the planning
            // on the pad is not recorded as AI Freeze)
            && FlightGlobals.ActiveVessel.situation != Vessel.Situations.PRELAUNCH;

        // FORK: R4-178 (r4) -- a coast with nothing of the AI's flying, whose path meets the air or the ground within CoastS game
        // seconds, is held too. A warp stopped 30 s before Kerbin's air; the AI thought 70 s, the game ran on
        // (only a hold or a program was held), and the capsule burnt with its decoupler before the AI's stage command came.
        const double CoastS = 60;
        static string coastText;
        static float coastAt = -10f;

        /// <summary>What the coast meets within 60 s ("Kerbin's air in 24 s"), or null; worked out at most twice a second.</summary>
        static string CoastMeets()
        {
            float real = Time.realtimeSinceStartup;
            if (real - coastAt < 0.5f) return coastText;
            coastAt = real;
            coastText = null;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH || v.orbit == null) return null;
            CelestialBody b = v.mainBody;
            double now = Planetarium.GetUniversalTime();
            try
            {
                if (b.atmosphere && v.altitude > b.atmosphereDepth)
                {
                    double entry = NavApi.AtmosphereEntryUT(v.orbit, now, now + CoastS);
                    if (!double.IsNaN(entry)) return coastText = Places.Name(b) + "'s air in " + Math.Round(Math.Max(0, entry - now)) + " s";
                }
                double impact = WarpWatch.ImpactUT(v.orbit, now, now + CoastS, out double _, out double _, out double _);
                if (!double.IsNaN(impact)) return coastText = "the ground in " + Math.Round(Math.Max(0, impact - now)) + " s";
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>Why a gap was not held, or null when it may be.</summary>
        static string WhyNot()
        {
            if (On) return "Realtime AI on";
            if (Multiplayer.Connected) return "multiplayer (LunaMultiplayer): the game cannot be held";
            if (!autoOn || autoRate >= 1f) return "the AI turned its auto pause off for this flight";
            if (!Flying()) return "nothing of the AI's flies the ship";
            if (SequenceApi.Running) return "a flight plan flies the ship";
            if (!Autopilot.Engaged && CoastMeets() == null) return "nothing of the AI's flies the ship";   // FORK: R4-178 (r4) -- or a coast that meets the air or the ground
            if (TimeWarp.fetch == null || TimeWarp.CurrentRateIndex != 0) return "time warp";
            return null;
        }

        static bool Allowed() => WhyNot() == null;

        // ------------------------------------------------------------------ hold and go on

        static void Hold()
        {
            try
            {
                // (slow motion while it thinks, never faster than the AI's own slow motion)
                holdSpeed = autoRate > 0f && autoRate < 1f ? Math.Min(autoRate, slow) : 0f;
                if (holdSpeed > 0f) Time.timeScale = holdSpeed;
                else FlightDriver.SetPause(true, true);
                holding = true; heldAt = Now;
                string what = holdSpeed > 0f ? "slowed to " + Speed(holdSpeed) : "paused";
                Record("AI Freeze: " + what + " while the AI thinks", Ship());
                ScreenMessages.PostScreenMessage("<color=#ffb040>AI Freeze: " + what + " while the AI thinks</color> (it goes on when the AI acts, at most " + Mathf.RoundToInt(Cap) + " s"
                    + (holdSpeed > 0f ? "" : "; Esc to go on now") + "; Realtime AI on: never)", 4f, ScreenMessageStyle.UPPER_CENTER);
            }
            catch (Exception ex) { holding = false; spent = true; BridgeHost.LogWarn("realtime ai: " + ex.Message); }
        }

        static void Release(string why)
        {
            bool mine = holding;
            holding = false;
            spent = true;
            tracking = false;
            if (!mine) return;
            float held = Now - heldAt;
            float wasSpeed = holdSpeed;
            holdSpeed = 0f;
            try
            {
                if (wasSpeed > 0f)
                {
                    // (a slow hold: the game's speed back to the AI's own slow motion, or normal, unless a warp has it)
                    if (HighLogic.LoadedScene == GameScenes.FLIGHT && !FlightDriver.Pause && (TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0)) Time.timeScale = slow;
                }
                else if (FlightDriver.Pause && HighLogic.LoadedScene == GameScenes.FLIGHT) FlightDriver.SetPause(false, true);
            }
            catch (Exception ex) { BridgeHost.LogWarn("realtime ai: " + ex.Message); }
            Record("AI Freeze: going on after " + Secs(held) + ": " + why, null);
        }

        /// <summary>A gap followed and not held has ended: logged with why it was not held and how far the ship went.</summary>
        static void EndRunOn(string by)
        {
            if (!tracking || idleSince < 0f) return;
            tracking = false;
            float gap = Now - idleSince;
            if (gap < Wait) return;
            string why = WhyNot() ?? (spent ? "held once already" : "not yet held");
            string moved = null;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v != null && HighLogic.LoadedScene == GameScenes.FLIGHT)
                moved = gapShip + " -> " + Math.Round(v.altitude).ToString("N0", CultureInfo.InvariantCulture) + " m, " + Secs((float)(Planetarium.GetUniversalTime() - gapUT)) + " of game time";
            Record("ran on " + Secs(gap) + " while the AI thought (" + why + "); " + by, moved);
        }

        // ------------------------------------------------------------------ cs18: the warp guard

        /// <summary>
        /// A warp with an engine burning, one of the AI's holds flying the ship, nothing set to end the burn, the AI thinking past its
        /// response time: with Realtime AI off the warp dropped to 1x (AI Freeze then holds, as for any other hold); with it on, left
        /// alone. The AI told either way, with details, as a flight event; it may warp again.
        /// </summary>
        static void WarpGuard(float gap)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (!host.AiEnabled || !AiStatus.Present || HighLogic.LoadedScene != GameScenes.FLIGHT || !FlightGlobals.ready || v == null || SceneWatch.Loading) return;
            if (FlightDriver.Pause || TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0 || v.situation == Vessel.Situations.PRELAUNCH) return;
            // (a flight plan's until and abort_if end its burns, and a program ends its own: only a hold's burn is unguarded)
            if (!Autopilot.Engaged || Autopilot.I.Program != null || SequenceApi.Running || !FlightFixes.Burning(v)) return;
            warpTold = true;
            string warp = Math.Round(TimeWarp.CurrentRate, 1).ToString(CultureInfo.InvariantCulture) + "x " + (TimeWarp.WarpMode == TimeWarp.Modes.LOW ? "physics" : "on-rails") + " warp";
            string burn = "the engine burning at throttle " + Math.Round(FlightFixes.Throttle(v) * 100) + "%";
            var state = new List<string>();
            if (v.orbit != null) state.Add("periapsis " + Math.Round(v.orbit.PeA).ToString("N0", CultureInfo.InvariantCulture) + " m");
            if (v.orbit != null && v.orbit.eccentricity < 1.0) state.Add("apoapsis " + Math.Round(v.orbit.ApA).ToString("N0", CultureInfo.InvariantCulture) + " m");
            double dv = FlightFixes.DvLeft(v);
            if (!double.IsNaN(dv)) state.Add("dv_left " + Math.Round(dv) + " m/s");
            string what;
            if (On)
                what = "warp guard: a " + warp + " runs with " + burn + " and nothing set to end the burn, " + Secs(gap) + " into the AI's thinking; "
                     + "Realtime AI is on, so the warp runs on. End the burn or the warp, or fly the burn as a flight plan with until or abort_if";
            else
            {
                try { TimeWarp.fetch.CancelAutoWarp(); TimeWarp.SetRate(0, true, false); }
                catch (Exception ex) { BridgeHost.LogWarn("warp guard: " + ex.Message); }
                what = "warp guard: a " + warp + " ran with " + burn + " and nothing set to end the burn, " + Secs(gap) + " into the AI's thinking: dropped to 1x"
                     + (WhyNot() == null && !spent ? ", and AI Freeze holds the game until the AI acts" : "")
                     + ". To burn in warp, fly the burn as a flight plan with until or abort_if, then warp again (ksp_warp)";
            }
            if (state.Count > 0) what += " (" + string.Join(", ", state.ToArray()) + ")";
            Autopilot.I.Log.Add(what);
            Record(what, Ship());
        }

        // ------------------------------------------------------------------ the log

        static void Snapshot()
        {
            gapShip = Ship();
            gapUT = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0;
        }

        static string Ship()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return null;
            return v.GetDisplayName() + ", " + v.situation.ToString().ToLowerInvariant() + ", " + Math.Round(v.altitude).ToString("N0", CultureInfo.InvariantCulture)
                + " m, MET " + KSPUtil.PrintTimeCompact(Math.Max(0, v.missionTime), false);
        }

        static string Secs(float s) => s.ToString("0.0", CultureInfo.InvariantCulture) + " s";

        /// <summary>One state change: the panel's middle, the log file, the command's recent list.</summary>
        static void Record(string what, string ship)
        {
            string local = DateTime.Now.ToString("yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture);
            double ut = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : double.NaN;
            var entry = new JObj().Add("time", local).Add("ut", double.IsNaN(ut) ? (object)null : Math.Round(ut, 1)).Add("what", what);
            if (ship != null) entry.Add("ship", ship);
            recent.Add(entry);
            while (recent.Count > 30) recent.RemoveAt(0);
            host?.Note(what.StartsWith("AI ", StringComparison.Ordinal) ? what : "Realtime AI: " + what);
            try { Recorded?.Invoke(what); } catch (Exception ex) { BridgeHost.LogWarn("realtime ai: " + ex.Message); }
            // FORK: R4-178 (r4) retest J2 -- in the flight events too (ksp_events), quiet, so the AI can read its own holds there
            // (the recorder takes these from Recorded above and skips them in the flight log)
            try { if (HighLogic.LoadedScene == GameScenes.FLIGHT) Autopilot.I?.Log.Add(what.StartsWith("AI ", StringComparison.Ordinal) ? what : "Realtime AI: " + what, true); } catch (Exception) { }
            try
            {
                // (past a megabyte the log becomes realtime_ai.log.old, replacing the one before, and a new one begins)
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 1000000) { File.Copy(LogPath, LogPath + ".old", true); File.Delete(LogPath); }
                File.AppendAllText(LogPath, local + " | UT " + (double.IsNaN(ut) ? "-" : Math.Round(ut, 1).ToString(CultureInfo.InvariantCulture)) + " | " + what
                    + (ship != null ? " | " + ship : "") + Environment.NewLine);
            }
            catch (Exception ex) { BridgeHost.LogWarn("realtime ai log: " + ex.Message); }
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs15 (the game paused while the AI thinks;
//                     its switch off unless switched on, beside "Update every 20 seconds";
//                     the waits and pauses logged; the switch called Realtime AI).
// 2026-12-02 - 1.1.0: The switch and the log each game's own, in its save's folder
//                     (SaveData), off in a new game, on where turned on for that game;
//                     realtime_ai says which game. The switch's sense turned round: on, real
//                     time, no pause (no AI Freeze while green); off, AI Freeze. Each line
//                     given to Recorded (cs17).
// 2026-12-02 - 1.1.1: The log says who switched it: "in the panel" or "by the realtime_ai
//                     command" (in Flight 14 it was found off, switched off at 10:42:20 PM by
//                     one or the other, and the log could not say which).
// 2026-12-02 - 1.2.0: Never on the pad: no freeze, nothing watched or logged before lift-off
//                     (the AI plans on the pad, and that time is not recorded as AI Freeze).
// 2026-12-02 - 1.3.0: The AI's own pause and slow motion, refused while Realtime AI is on
//                     (outside ksp_raw, with an error that tells the AI it cannot pause or slow
//                     down): time_control (ksp_time), RefuseWhileOn (also in upstream's
//                     pause and dev_timescale), slow motion kept through a pause (KeepSlow),
//                     both ended when Realtime AI is switched on; AiPaused for the stats.
// 2026-12-03 - 1.4.0: auto_pause, the AI's say over AI Freeze for its flight (the rate and
//                     whether it pauses, until the flight ends): on or off, paused or slowed to
//                     0.1 to 1 while it thinks (a slow hold: Time.timeScale), the response time
//                     0.5 to 15 s; the defaults again when the flight ends; HoldWords for the
//                     panel.
// 2026-12-03 - 1.4.1: auto_pause's cap_s, the longest hold, the AI's for its flight; the rules
//                     themselves stay.
// 2026-12-03 - 1.5.0: cs18's warp guard: WarpGuard, once a gap after the response time; Realtime
//                     AI off, the warp to 1x then AI Freeze; on, the warp left alone; the AI told
//                     with details either way.
// 2026-12-03 - 1.6.0: cs27 (a check for LunaMultiplayer that stops what it does not support):
//                     connected to a LunaMultiplayer server, AI Freeze never holds (WhyNot), the
//                     AI's slow motion ends, and time_control and auto_pause say so;
//                     Multiplayer.Tick each frame.
// 2026-12-03 - 1.7.0: cs27 (after the first two-player flight: Realtime AI on by itself, so there
//                     is no pausing): connected to a LunaMultiplayer server, the switch itself is
//                     put on (and kept for that game),
//                     so the panel and the AI see what the game does; switching it off there is
//                     refused (Multiplayer.Refusal, the panel).
// 2026-12-05 - 1.8.0: cs34: a running resource transfer moved on each frame (ResourceApi.Tick).
// 2026-12-05 - 1.8.1: cs35 review: Multiplayer.Tick in its own try, warned once, so a throw there
//                     cannot stop the resource transfer or the rest of the frame.
// 2026-12-06 - 1.8.2: F68: nothing done during the game's first loading (before the main
//                     menu), where Tick threw a null reference every frame (a tester's log
//                     of 06:56).
//-------------------------------------------------------------------------------------/
