//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/FlightRecorder.cs
// Version: 1.11.0
// Changed: 2026-12-13 10:26:09 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The flight recorder: every mission recorded all through its flight, whether or not the
//   AI is waiting on it, and its AI Freeze % (flight time over real time: 100 minutes of
//   flight in 120 minutes is AI Freeze 83%), tracked by mission, with a documented dump API to
//   take the data out. A mission is the active craft's root part's missionID (the game gives every
//   part of a launch the same one, and an EVA kerbal its craft's); a revert to launch keeps
//   it, so the flight after one is the launch's next try ("12-2"). Each frame in flight after
//   lift-off adds
//   its real time (a second at most) to the mission, and as flight time the same times the
//   game's speed up to 1: time warp counts in full, a pause not at all, slowing down in part;
//   and files it under the game's clock, who flies and the AI's state; in time warp, the game
//   time it covered too (AI Warp: any warp). A row of about 65 data
//   points each real second while the game runs (one as a pause begins and one as it ends),
//   a row at each event, every event (the autopilot's flight log, funds, science, reputation,
//   contracts, Realtime AI, Take controls, Pause AI, warps, quickloads, reverts, recovery,
//   each parachute's state change) and
//   the game's errors and warnings. Kept in the save's own folder (SaveData):
//   KSP/saves/<save>/AIBridge/flights.json (every mission's summary) and flights/<launch id>
//   <ship>/samples.csv, events.jsonl, game-log.txt, summary.json, appended as the flight goes.
//   A component on the bridge's object, so a hot-swap's teardown unhooks it. Read and exported
//   by FlightDataApi (flight_data). The panel's line (PanelStatus) asks PanelLine.
//   cs67 (r4): a mission whose craft Simulation mode placed, or whose clock it set, is marked
//   "simulated" (MarkSimulated, from SimulationApi), for good, in flights.json and flight_data.
//   cs68 (r4): a mission launched offline with allow_gap, its craft having parts that do not touch
//   what they are attached to, is marked "launched_with_gaps" (how many; MarkGaps, from
//   EditorApi's launch), for good, in flights.json and flight_data.
//   FORK: cs17
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using AIBridge.Pilot;
using Contracts;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>The flight recorder: each mission's samples, events, game log lines, its states' times and its AI Freeze %.</summary>
    public sealed class FlightRecorder : MonoBehaviour
    {
        // ------------------------------------------------------------------ a mission

        public static readonly string[] ClockStates = { "normal", "rails", "physics", "slowed", "paused_ai", "paused" };
        // (1.6.0, N42: "none", nothing flying it -- a coast, a fall under a parachute, the gap between two AI programs; "player"
        // only while the player's own controls move. At the end, so a flights.json from before reads 0 there)
        public static readonly string[] ByStates = { "ai", "plan", "player", "ai_paused", "none" };
        public static readonly string[] AiStates = { "working", "thinking", "idle", "away" };

        /// <summary>One mission: what is kept of it in flights.json.</summary>
        public sealed class Mission
        {
            public uint MissionId, LaunchId;
            public string Ship = "", Folder = "", BeganLocal = "", EndedLocal = "", Outcome = "flying";
            public double BeganUT = double.NaN, LiftoffUT = double.NaN, EndedUT = double.NaN;
            /// <summary>Which try of its launch: a revert to launch puts the craft back as it was at launch, its ids with it, and the
            /// flight after it is the launch's next try (Flight 14: the flight after a revert was added to the reverted one).</summary>
            public int Try = 1;
            // FORK: cs17 1.4.0 -- N13: under LunaMultiplayer each game counts its launches from 1 and craft from other games keep
            // theirs, so two missions can share a launch ID; the second is "1.2", the third "1.3" (by mission ID)
            /// <summary>Which mission of this launch ID: 1, or 2, 3 ... for another craft with the same launch ID (LMP).</summary>
            public int Dup = 1;
            /// <summary>The key of the try this one followed by a revert ("12", "12-2"), or empty.</summary>
            public string RevertedFrom = "";
            /// <summary>Its name in flight_data: the launch ID, and "-2", "-3" for a later try ("12", "12-2").</summary>
            public string Key => LaunchId.ToString(CultureInfo.InvariantCulture) + (Dup > 1 ? "." + Dup.ToString(CultureInfo.InvariantCulture) : "")
                + (Try > 1 ? "-" + Try.ToString(CultureInfo.InvariantCulture) : "");
            public double RealS, FlightS, PadRealS, GameS;
            /// <summary>AI Warp: the game time covered in time warp (any warp, faster than 1x), and the highest rate. Its real time is
            /// Clock[1] + Clock[2] (the time the AI spends faster than 1x: any warp counts as AI Warp).</summary>
            public double WarpGameS, WarpMaxRate;
            public double WarpRealS => Clock[1] + Clock[2];
            public double[] Clock = new double[6], By = new double[5], Ai = new double[4];
            public int Holds, RunOns, TakeAsked, TakeYes, PauseAi, Quickloads, Warps, Rows, Events, LogLines, GameErrors;
            public double HoldLongestS, MaxAltM, MaxSpeedMs, MaxG, MaxQKpa;
            public double MaxCrewG;  // FORK: R4-310 (r4) -- the highest plain-kerbal g budget of the crew (CrewGee)
            public JObj Start, End;
            public List<string> Crew = new List<string>();
            // FORK: cs67 (r4) -- placed or re-timed by Simulation mode (SimulationApi): a simulated flight, and how many such actions
            public bool Simulated;
            public int SimActions;
            // FORK: cs68 (r4) -- launched with allow_gap (offline): how many parts did not touch what they were attached to
            public int Gaps;

            /// <summary>
            /// AI Freeze %: flight time over real time, from lift-off (the pad's time apart, PadRealS: the AI needs no pause while it
            /// plans on the pad), the player's own pauses (the Esc menu) left out of both (only the AI's freezes count), one decimal;
            /// 100 before any time.
            /// </summary>
            public double Pct => Freeze(RealS, FlightS, Clock[5]);
        }

        /// <summary>AI Freeze %: flight time over the real time less the player's own pauses.</summary>
        public static double Freeze(double realS, double flightS, double playerPausedS)
        {
            double counted = realS - playerPausedS;
            return counted > 0.5 ? Math.Round(100.0 * Math.Min(flightS, counted) / counted, 1) : 100.0;
        }

        // ------------------------------------------------------------------ state

        public static FlightRecorder Instance { get; private set; }
        /// <summary>A sample row each so many real seconds while the game runs (1 to 60), each game its own.</summary>
        public static float EveryS = 1f;

        static BridgeHost host;
        static readonly List<Mission> missions = new List<Mission>();   // this game's, oldest first
        static string loadedSave;                                       // the game whose missions are loaded (null: none)
        static Mission cur;                                             // the mission recorded now, or the latest
        static bool inFlight;
        static float curEndedAt = -1000f;                               // (real time its flight ended: funds after a recovery still go to it)

        readonly StringBuilder rowsBuf = new StringBuilder(), eventsBuf = new StringBuilder(), logBuf = new StringBuilder();
        readonly List<string> frameEvents = new List<string>();
        readonly object logGate = new object();
        readonly Queue<string[]> logQueue = new Queue<string[]>();
        float nextRowAt, flushAt, summaryAt;
        bool summaryDirty;   // FORK: R4-18 (r4) -- summary.json rewritten only when something was recorded (it was rewritten every 30 s after the flight)
        double lastUT = double.NaN;
        int lastLogId, lastTaken, lastAsked, lastRate, errors;
        bool lastPaused, lastHolding, lastAiEnabled = true, leavingScene, reverting, lostCheck;
        float holdStart;
        string lastPlan, lastLogLine;
        int logRepeats;
        uint lostMission;
        double lastFunds = double.NaN, lastScience = double.NaN, lastRep = double.NaN;
        static readonly string Home = Environment.GetEnvironmentVariable("HOME") ?? "";

        public static void Register(BridgeHost h)
        {
            host = h;
            if (h.GetComponent<FlightRecorder>() == null) h.gameObject.AddComponent<FlightRecorder>();
            FlightDataApi.Register(h);
        }

        void Awake()
        {
            Instance = this;
            lastLogId = Autopilot.I.Log.LastId;
            lastAsked = TakeControls.Asked; lastTaken = TakeControls.Taken;
            Application.logMessageReceivedThreaded += OnLog;
            GameEvents.onGameSceneLoadRequested.Add(OnSceneRequested);
            GameEvents.onFlightReady.Add(OnFlightReady);
            GameEvents.onGameStatePostLoad.Add(OnStateLoaded);
            GameEvents.OnRevertToLaunchFlightState.Add(OnRevert);
            GameEvents.OnRevertToPrelaunchFlightState.Add(OnRevert);
            GameEvents.onVesselRecovered.Add(OnRecovered);
            GameEvents.onVesselWillDestroy.Add(OnWillDestroy);
            GameEvents.OnFundsChanged.Add(OnFunds);
            GameEvents.OnScienceChanged.Add(OnScience);
            GameEvents.OnReputationChanged.Add(OnReputation);
            GameEvents.Contract.onAccepted.Add(OnContractAccepted);
            GameEvents.Contract.onCompleted.Add(OnContractCompleted);
            GameEvents.Contract.onFailed.Add(OnContractFailed);
            GameEvents.Contract.onCancelled.Add(OnContractCancelled);
            GameEvents.Contract.onParameterChange.Add(OnParameter);
            RealtimeAi.Recorded += OnRealtime;
        }

        void OnDestroy()
        {
            try { Flush(true); } catch { }
            Application.logMessageReceivedThreaded -= OnLog;
            GameEvents.onGameSceneLoadRequested.Remove(OnSceneRequested);
            GameEvents.onFlightReady.Remove(OnFlightReady);
            GameEvents.onGameStatePostLoad.Remove(OnStateLoaded);
            GameEvents.OnRevertToLaunchFlightState.Remove(OnRevert);
            GameEvents.OnRevertToPrelaunchFlightState.Remove(OnRevert);
            GameEvents.onVesselRecovered.Remove(OnRecovered);
            GameEvents.onVesselWillDestroy.Remove(OnWillDestroy);
            GameEvents.OnFundsChanged.Remove(OnFunds);
            GameEvents.OnScienceChanged.Remove(OnScience);
            GameEvents.OnReputationChanged.Remove(OnReputation);
            GameEvents.Contract.onAccepted.Remove(OnContractAccepted);
            GameEvents.Contract.onCompleted.Remove(OnContractCompleted);
            GameEvents.Contract.onFailed.Remove(OnContractFailed);
            GameEvents.Contract.onCancelled.Remove(OnContractCancelled);
            GameEvents.Contract.onParameterChange.Remove(OnParameter);
            RealtimeAi.Recorded -= OnRealtime;
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            try { Tick(); }
            catch (Exception ex) { if (errors++ < 5) BridgeHost.LogWarn("flight recorder: " + ex); }
        }

        // ------------------------------------------------------------------ peaks since a mark

        /// <summary>FORK: R4-216 (r4) -- the highest g and dynamic pressure since a mark (ksp_flight_data mark=true), read every physics
        /// frame of the craft flown while it is off rails. The mission's max g is one figure for the whole flight, and a reading is one
        /// moment (5.38 g read during a launch escape burn, the peak unknown); a mark set before an abort or a burn gives its peak.
        /// The first half second after the craft comes off rails (a load, the end of a warp, a switch) is left out: the game's g
        /// jumps there for a frame or two.</summary>
        public sealed class PeakMark
        {
            public double Ut, PeakG, PeakGUt = double.NaN, PeakQ, PeakQUt = double.NaN;
            public string Ship;
            public int Frames, PackedFrames, Settling;
            public readonly List<string> Ships = new List<string>();

            // FORK: R4-310 (r4) -- each kerbal's highest plain-kerbal g budget since the mark (CrewGee), on any loaded craft
            public sealed class CrewPeak { public string Name, Trait, Craft; public uint CraftId; public int Level; public double Peak, PeakUt = double.NaN, PeakG, GamePeak; public bool GameOut; }
            public readonly Dictionary<string, CrewPeak> CrewPeaks = new Dictionary<string, CrewPeak>();

            internal void Crew(ProtoCrewMember pcm, CrewGee.Kerbal k, double g, double ut)
            {
                if (!CrewPeaks.TryGetValue(pcm.name, out CrewPeak c)) CrewPeaks[pcm.name] = c = new CrewPeak { Name = pcm.name, PeakUt = ut };
                c.Trait = pcm.trait; c.Level = pcm.experienceLevel; c.Craft = k.Craft; c.CraftId = k.CraftId;
                if (k.Budget > c.Peak) { c.Peak = k.Budget; c.PeakUt = ut; c.PeakG = g; }
                if (pcm.gExperienced > c.GamePeak) c.GamePeak = pcm.gExperienced;
                if (pcm.outDueToG) c.GameOut = true;
            }
        }

        static PeakMark mark;
        public static PeakMark Mark => mark;
        const int SettleFrames = 25;

        /// <summary>Start a new mark on the craft flown now; the old one is handed back (null if there was none).</summary>
        public static PeakMark SetMark(Vessel v)
        {
            PeakMark old = mark;
            mark = new PeakMark { Ut = Planetarium.GetUniversalTime(), Ship = v != null ? v.vesselName : null, Settling = SettleFrames };
            if (v != null) mark.Ships.Add(v.vesselName);
            if (Instance != null && inFlight) Instance.Event("mark", "mark set: peak g and q counted from here (ksp_flight_data mark=true)", null);
            return old;
        }

        void FixedUpdate()
        {
            PeakMark m = mark;
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || !FlightGlobals.ready || SceneWatch.Loading) return;
            double crewG = CrewGee.Frame(m);  // FORK: R4-310 (r4)
            if (cur != null && inFlight && crewG > cur.MaxCrewG) cur.MaxCrewG = crewG;
            if (m == null) return;
            try
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (v == null) return;
                if (v.packed) { m.PackedFrames++; m.Settling = SettleFrames; return; }
                if (m.Settling > 0) { m.Settling--; return; }
                if (!m.Ships.Contains(v.vesselName)) m.Ships.Add(v.vesselName);
                double ut = Planetarium.GetUniversalTime();
                m.Frames++;
                if (v.geeForce > m.PeakG) { m.PeakG = v.geeForce; m.PeakGUt = ut; }
                if (v.dynamicPressurekPa > m.PeakQ) { m.PeakQ = v.dynamicPressurekPa; m.PeakQUt = ut; }
            }
            catch (Exception ex) { if (errors++ < 5) BridgeHost.LogWarn("flight recorder (mark): " + ex); }
        }

        // ------------------------------------------------------------------ each frame

        void Tick()
        {
            string save = SaveData.Save;
            if (save != loadedSave) { Flush(true); LoadGame(save); CrewGee.Clear(); }  // FORK: R4-310 (r4) -- Clear
            if (save == null) return;
            DrainLog();
            if (lostCheck) CheckLost();
            Vessel v = FlightGlobals.ActiveVessel;
            // (nothing recorded between a revert and the flight it brings being ready: the old ship may still be there a frame or two)
            bool flying = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ready && v != null && v.rootPart != null && !SceneWatch.Loading && !reverting;
            if (!flying)
            {
                // FORK: R4-19 (r4) -- the flight log's lines from outside the flight scene (LunaMultiplayer's clock jumps at a join or
                // rejoin, at the Space Center) belong to no mission: they were replayed into the next mission's first events
                if (HighLogic.LoadedScene != GameScenes.FLIGHT) lastLogId = Autopilot.I.Log.LastId;
                // (the flight left for another scene: told once; a quickload's loading frames are only skipped)
                if (inFlight && HighLogic.LoadedScene != GameScenes.FLIGHT && !SceneWatch.Loading) LeftFlight();
                if (Time.realtimeSinceStartup >= flushAt) Flush(false);
                return;
            }
            uint id = v.rootPart.missionID;
            // (a reverted mission's craft again, the scene never left: a revert to launch stays in flight, its ids kept)
            if (cur == null || cur.MissionId != id || !inFlight || cur.Outcome == "reverted") Enter(v);
            inFlight = true;
            Account(v);
            Edges(v);
            float now = Time.realtimeSinceStartup;
            bool paused = Paused;
            if (paused != lastPaused) { frameEvents.Add(paused ? "pause" : "unpause"); lastPaused = paused; }
            if (frameEvents.Count > 0) { WriteRow(v, string.Join("+", frameEvents.ToArray())); frameEvents.Clear(); nextRowAt = now + EveryS; }
            else if (!paused && now >= nextRowAt) { WriteRow(v, ""); nextRowAt = now + EveryS; }
            if (now >= flushAt) Flush(false);
        }

        static bool Paused => FlightDriver.Pause || Time.timeScale <= 0f;

        int ClockState()
        {
            // (frozen for the AI: AI Freeze's hold, or the AI's own pause, ksp_time)
            if (Paused) return RealtimeAi.Holding || RealtimeAi.AiPaused ? 4 : 5;
            if (TimeWarp.fetch != null && TimeWarp.CurrentRateIndex > 0) return TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? 1 : 2;
            if (Time.timeScale < 0.999f) return 3;
            return 0;
        }

        int ByState()
        {
            if (host != null && !host.AiEnabled) return 3;
            if (SequenceApi.Running) return 1;
            if (Autopilot.Engaged) return 0;
            return PlayerFlying() ? 2 : 4;
        }

        float playerInputAt = -100f;

        /// <summary>FORK: cs17 1.6.0 (N42) -- the player's own controls (keys or a stick: pitch, yaw, roll, throttle) moved in
        /// the last 2 s. The AI's ksp_control sets the craft's controls directly, never these, so it is not counted.</summary>
        bool PlayerFlying()
        {
            try
            {
                if (GameSettings.PITCH_DOWN.GetKey() || GameSettings.PITCH_UP.GetKey() || GameSettings.YAW_LEFT.GetKey() || GameSettings.YAW_RIGHT.GetKey()
                    || GameSettings.ROLL_LEFT.GetKey() || GameSettings.ROLL_RIGHT.GetKey() || GameSettings.THROTTLE_UP.GetKey() || GameSettings.THROTTLE_DOWN.GetKey()
                    || GameSettings.THROTTLE_FULL.GetKey() || GameSettings.THROTTLE_CUTOFF.GetKey()
                    || Math.Abs(GameSettings.AXIS_PITCH.GetAxis()) > 0.05f || Math.Abs(GameSettings.AXIS_YAW.GetAxis()) > 0.05f
                    || Math.Abs(GameSettings.AXIS_ROLL.GetAxis()) > 0.05f)
                    playerInputAt = Time.realtimeSinceStartup;
            }
            catch (Exception) { }
            return Time.realtimeSinceStartup - playerInputAt < 2f;
        }

        static int AiState()
        {
            if (!AiStatus.Present) return 3;
            if (Company.Busy) return 0;
            if (Autopilot.Engaged || SequenceApi.Running) return 1;
            return 2;
        }

        void Account(Vessel v)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f);
            if (dt <= 0f) return;
            double speed = Mathf.Clamp01(Time.timeScale);
            double ut = Planetarium.GetUniversalTime();
            // (on the pad, before lift-off, only the pad's time: the clocks and AI Freeze % count from lift-off)
            if (v.situation == Vessel.Situations.PRELAUNCH) { cur.PadRealS += dt; lastUT = ut; return; }
            if (double.IsNaN(cur.LiftoffUT)) cur.LiftoffUT = ut;
            int clock = ClockState();
            double gained = !double.IsNaN(lastUT) && ut > lastUT ? ut - lastUT : 0;
            cur.RealS += dt;
            cur.FlightS += dt * speed;
            cur.Clock[clock] += dt;
            cur.By[ByState()] += dt;
            cur.Ai[AiState()] += dt;
            cur.GameS += gained;
            // (AI Warp: any time warp, on rails or physics)
            if (clock == 1 || clock == 2) { cur.WarpGameS += gained; cur.WarpMaxRate = Math.Max(cur.WarpMaxRate, TimeWarp.CurrentRate); }
            lastUT = ut;
            if (!v.LandedOrSplashed || v.altitude > cur.MaxAltM) cur.MaxAltM = Math.Max(cur.MaxAltM, v.altitude);
            cur.MaxSpeedMs = Math.Max(cur.MaxSpeedMs, v.srfSpeed);
            if (!v.packed) cur.MaxG = Math.Max(cur.MaxG, v.geeForce);
            cur.MaxQKpa = Math.Max(cur.MaxQKpa, v.dynamicPressurekPa);
        }

        float warpBeganAt;
        double warpBeganUT;

        /// <summary>The warp rate at that index in the game's mode now (its rails or physics rates).</summary>
        static double TargetRate(int index)
        {
            float[] rates = TimeWarp.fetch == null ? null : TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? TimeWarp.fetch.warpRates : TimeWarp.fetch.physicsWarpRates;
            return rates != null && index >= 0 && index < rates.Length ? rates[index] : TimeWarp.CurrentRate;
        }

        // FORK: cs17 1.5.0 -- N34 (r3 Test 3 C5e: an 8 g opening at 173 m/s after a fins-up flip showed only in the samples
        //   afterwards): each parachute's state change is an event, with the speed, heights and g of that moment.
        readonly Dictionary<uint, string> chuteStates = new Dictionary<uint, string>();
        Guid chuteVessel;
        // FORK: R4-190 (r4) -- since when each parachute is fully open (game time), and those whose drag area has been told
        readonly Dictionary<uint, double> chuteOpenSince = new Dictionary<uint, double>();
        readonly HashSet<uint> chuteAreaTold = new HashSet<uint>();

        /// <summary>Each parachute of the active craft whose state changed since the last frame: a "parachute" event. A craft
        /// switched to has its parachutes' states taken without events.</summary>
        void Chutes(Vessel v)
        {
            bool seed = v.id != chuteVessel;
            if (seed) { chuteStates.Clear(); chuteVessel = v.id; chuteOpenSince.Clear(); chuteAreaTold.Clear(); }
            double ut = Planetarium.GetUniversalTime();
            for (int i = 0; i < v.parts.Count; i++)
            {
                Part p = v.parts[i];
                for (int j = 0; j < p.Modules.Count; j++)
                {
                    if (!(p.Modules[j] is ModuleParachute chute)) continue;
                    string st = ChuteState(chute.deploymentState);
                    // FORK: R4-190 (r4) -- fully open 8 s (past its opening animation) and in the air: the drag area the game gives it now
                    // against the entry model's, once per parachute (a check of the model: a test came down at 3.5 m/s against 2.7 modelled)
                    if (chute.deploymentState == ModuleParachute.deploymentStates.DEPLOYED && !v.LandedOrSplashed)
                    {
                        if (!chuteOpenSince.ContainsKey(p.persistentId)) chuteOpenSince[p.persistentId] = ut;
                        else if (ut - chuteOpenSince[p.persistentId] >= 8.0 && chuteAreaTold.Add(p.persistentId) && p.DragCubes != null)
                        {
                            double flown = p.DragCubes.AreaDrag, modelled = Pilot.EntryModel.ModelledOpenArea(p, (float)v.mach);
                            Autopilot.I?.Log?.Add("parachute " + p.partInfo.title + ": open, drag area " + Num(flown, 2) + " as the game flies it, "
                                + (double.IsNaN(modelled) ? "not modelled" : Num(modelled, 2) + " in the entry model (x" + Num(modelled / Math.Max(1e-6, flown), 2) + ")")
                                + " at Mach " + Num(v.mach, 3) + ", " + Num(v.srfSpeed, 1) + " m/s");
                        }
                    }
                    if (chuteStates.TryGetValue(p.persistentId, out string was) && was == st) continue;
                    chuteStates[p.persistentId] = st;
                    if (seed || was == null) continue;
                    // (1.5.1: into the flight log, where ksp_events and ksp_wait read it; the recorder takes it from there as a
                    // "parachute" event, as the other flight-log lines)
                    Autopilot.I?.Log?.Add("parachute " + p.partInfo.title + ": " + was + " -> " + st + " at " + Num(v.srfSpeed, 0) + " m/s, alt "
                        + Num(v.altitude, 0) + " m, height " + Num(v.radarAltitude, 0) + " m, " + Num(v.geeForce, 1) + " g" + KerbalNote(v));
                }
            }
        }

        // FORK: R4-259 (r4) -- a kerbal's parachute: the kerbal's state and the nearest craft with each change, and a line when a
        // kerbal in the air starts or stops tumbling (a bail-out's canopy was cut with the pod 3.6 m away and a tumble no line showed)
        static KerbalEVA EvaOf(Vessel v) => v != null && v.isEVA && v.rootPart != null ? v.rootPart.FindModuleImplementing<KerbalEVA>() : null;

        static string KerbalNote(Vessel v)
        {
            KerbalEVA eva = EvaOf(v);
            if (eva == null || eva.fsm == null || !eva.fsm.Started) return "";
            double d = EvaApi.NearestCraft(v, out Vessel o);
            return " (kerbal: " + eva.fsm.currentStateName + (o != null && d < 200 ? ", " + Num(d, 1) + " m from " + o.GetDisplayName() : "") + ")";
        }

        Guid tumbleVessel;
        bool tumbling;

        void Tumble(Vessel v)
        {
            KerbalEVA eva = EvaOf(v);
            if (eva == null || eva.fsm == null || !eva.fsm.Started) { tumbleVessel = Guid.Empty; return; }
            bool now = eva.isRagdoll || eva.fsm.CurrentState == eva.st_ragdoll;
            if (v.id != tumbleVessel) { tumbleVessel = v.id; tumbling = now; return; }
            if (now == tumbling) return;
            tumbling = now;
            if (v.LandedOrSplashed && now) return;
            double d = EvaApi.NearestCraft(v, out Vessel o);
            Autopilot.I?.Log?.Add(v.GetDisplayName() + (now ? ": tumbling (" + eva.fsm.currentStateName + ")" : ": no longer tumbling (" + eva.fsm.currentStateName + ")")
                + " at " + Num(v.srfSpeed, 0) + " m/s, height " + Num(v.radarAltitude, 0) + " m" + (o != null && d < 200 ? ", " + Num(d, 1) + " m from " + o.GetDisplayName() : ""));
        }

        static string ChuteState(ModuleParachute.deploymentStates s)
        {
            switch (s.ToString())
            {
                case "SEMIDEPLOYED": return "semi-deployed";
                default: return s.ToString().ToLowerInvariant();
            }
        }

        /// <summary>The changes polled each frame: Realtime AI's holds, Take controls, Pause AI, warps, flight plans, the flight log.</summary>
        void Edges(Vessel v)
        {
            float now = Time.realtimeSinceStartup;
            bool holding = RealtimeAi.Holding;
            if (holding && !lastHolding) { cur.Holds++; holdStart = now; }
            if (!holding && lastHolding) cur.HoldLongestS = Math.Max(cur.HoldLongestS, now - holdStart);
            lastHolding = holding;
            if (TakeControls.Asked != lastAsked) { lastAsked = TakeControls.Asked; cur.TakeAsked++; Event("take_controls", "Take controls pressed: asked Yes / No", null); }
            if (TakeControls.Taken != lastTaken) { lastTaken = TakeControls.Taken; cur.TakeYes++; Event("take_controls", "Take controls: Yes, the player took the controls", null); }
            bool enabled = host == null || host.AiEnabled;
            if (enabled != lastAiEnabled) { lastAiEnabled = enabled; if (!enabled) cur.PauseAi++; Event("pause_ai", enabled ? "player resumed AI control" : "player paused AI control", null); }
            int rate = TimeWarp.fetch != null ? TimeWarp.CurrentRateIndex : 0;
            // (the rate asked for, not the game's rate of the moment, which climbs to it: "1x on rails" until 1.1.0)
            if (rate > 0 && lastRate == 0)
            {
                cur.Warps++; warpBeganAt = now; warpBeganUT = Planetarium.GetUniversalTime();
                Event("warp", "time warp began: " + Num(TargetRate(rate), 1) + "x " + (TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? "on rails" : "physics"), null);
            }
            else if (rate == 0 && lastRate > 0)
            {
                double real = now - warpBeganAt, game = Planetarium.GetUniversalTime() - warpBeganUT;
                Event("warp", "time warp ended: " + Span(real) + " real, " + Span(game) + " of game time" + (real > 0.5 ? " (" + Num(game / real, 1) + "x on average)" : ""), null);
            }
            lastRate = rate;
            Chutes(v);
            Tumble(v);
            string plan = SequenceApi.Summary();
            if (plan != lastPlan) { if (plan != null && SequenceApi.Running) Event("plan_step", plan, null); lastPlan = plan; }
            int last = Autopilot.I.Log.LastId;
            if (last > lastLogId)
            {
                // (F40: each line with the game time and mission time it happened at; before, all with the time they were read,
                // so lines from before the flight was ready, such as LunaMultiplayer's clock jumps at the join, carried its start)
                Autopilot.I.Log.ForEachSince(lastLogId, (ut, met, text) =>
                {
                    // FORK: R4-19 (r4) -- a clock jump logged while the save loads (game time ~0: LunaMultiplayer setting the server's time) is no event of the flight
                    if (ut < 1 && text.StartsWith("the game's clock jumped", StringComparison.Ordinal)) return;
                    // FORK: R4-178 (r4) retest J2 -- AI Freeze lines come in through RealtimeAi.Recorded (kind realtime_ai): not twice
                    if (text.StartsWith("AI Freeze:", StringComparison.Ordinal) || text.StartsWith("Realtime AI:", StringComparison.Ordinal)) return;
                    Event(KindOf(text), text, null, ut, met);
                });
                lastLogId = last;
            }
        }

        static string KindOf(string text)
        {
            if (text.StartsWith("stage ", StringComparison.Ordinal)) return "staging";
            if (text.StartsWith("parachute ", StringComparison.Ordinal)) return "parachute";
            if (text.StartsWith("part destroyed", StringComparison.Ordinal) || text.StartsWith("crash", StringComparison.Ordinal) || text.StartsWith("structural failure", StringComparison.Ordinal) || text.StartsWith("crew member killed", StringComparison.Ordinal)) return "part_lost";
            if (text.StartsWith("situation changed", StringComparison.Ordinal) || text == "lift-off") return "situation";
            if (text.StartsWith("entered the sphere", StringComparison.Ordinal)) return "soi";
            if (text.StartsWith("flight plan", StringComparison.Ordinal)) return "plan_step";
            if (text.StartsWith("program", StringComparison.Ordinal) || text.StartsWith("autopilot", StringComparison.Ordinal)) return "autopilot";
            if (text.StartsWith("now controlling", StringComparison.Ordinal) || text.StartsWith("active vessel", StringComparison.Ordinal)) return "switch";
            if (text.StartsWith("docked", StringComparison.Ordinal)) return "docking";
            if (text.StartsWith("simulation:", StringComparison.Ordinal)) return "simulation";  // FORK: cs67 (r4)
            if (text.StartsWith("crew g:", StringComparison.Ordinal)) return "crew_g";  // FORK: R4-310 (r4)
            return "flight_log";
        }

        // ------------------------------------------------------------------ missions begin and end

        void Enter(Vessel v)
        {
            Part root = v.rootPart;
            Mission m = Find(root.missionID);
            if (m == null || m.Outcome == "reverted")
            {
                // (a reverted mission's craft again: a revert to launch keeps the game's ids, so this is the launch's next try)
                Mission before = m;
                m = new Mission
                {
                    MissionId = root.missionID, LaunchId = root.launchID, Ship = v.GetDisplayName(),
                    BeganLocal = Local(), BeganUT = Planetarium.GetUniversalTime(), Start = Snapshot(v)
                };
                if (before != null) { m.Try = before.Try + 1; m.Dup = before.Dup; m.RevertedFrom = before.Key; pendingRevertedFrom = ""; }
                else if (pendingRevertedFrom.Length > 0) { m.RevertedFrom = pendingRevertedFrom; pendingRevertedFrom = ""; }
                if (before == null) m.Dup = NextDup(m.LaunchId, m.MissionId);
                m.Folder = (m.LaunchId > 0 ? m.LaunchId.ToString("D4", CultureInfo.InvariantCulture) : m.MissionId.ToString(CultureInfo.InvariantCulture))
                    + (m.Dup > 1 ? "." + m.Dup.ToString(CultureInfo.InvariantCulture) : "") + (m.Try > 1 ? "-" + m.Try.ToString(CultureInfo.InvariantCulture) : "") + " " + Safe(m.Ship);
                foreach (ProtoCrewMember c in v.GetVesselCrew()) m.Crew.Add(c.name);
                missions.Add(m);
            }
            if (cur != null && cur != m) Flush(true);
            bool resumed = cur == m && !inFlight;
            cur = m;
            // FORK: cs67 (r4) -- a simulation action taken before the mission was entered
            if (simPending.Remove(m.MissionId)) { m.Simulated = true; m.SimActions++; }
            // FORK: cs68 (r4) -- launched with gaps before the mission was entered
            if (gapsPending.TryGetValue(m.MissionId, out int gaps)) { m.Gaps = Math.Max(m.Gaps, gaps); gapsPending.Remove(m.MissionId); }
            // (back to a mission that had ended, by a quickload: flying again)
            if (cur.Outcome != "flying") { cur.Outcome = "flying"; cur.EndedLocal = ""; cur.EndedUT = double.NaN; }
            lastUT = Planetarium.GetUniversalTime();
            lastRate = TimeWarp.fetch != null ? TimeWarp.CurrentRateIndex : 0;
            lastPaused = Paused;
            lastHolding = RealtimeAi.Holding;
            lastAiEnabled = host == null || host.AiEnabled;
            Event("mission", (m.Rows == 0 ? "mission began: " : resumed ? "back to the mission: " : "flying the mission: ") + m.Ship + " (launch " + m.LaunchId
                + (m.Try > 1 ? ", try " + m.Try + ", after the revert of " + m.RevertedFrom : "") + ")", null);
            nextRowAt = 0f;
            summaryAt = 0f;
        }

        static string pendingRevertedFrom = "";

        // FORK: cs67 (r4) -- the missions placed or re-timed by Simulation mode before the recorder had entered them
        static readonly HashSet<uint> simPending = new HashSet<uint>();

        /// <summary>FORK: cs67 (r4) -- the craft's mission marked simulated (Simulation mode placed it or set the clock): kept for good.</summary>
        public static void MarkSimulated(Vessel v)
        {
            // FORK: cs67 (r4) R2 -- a craft not loaded (placed by name, spawned, copied): its mission from its stored root part
            if (v == null) return;
            uint id = MissionOf(v);
            if (id != 0) MarkSimulated(id);
        }

        /// <summary>FORK: cs67 (r4) R2 -- a mission marked simulated by its id (a craft just spawned or copied, before anything flies it).</summary>
        public static void MarkSimulated(uint id)
        {
            Mission m = Find(id);
            if (m == null) { simPending.Add(id); return; }
            m.Simulated = true;
            m.SimActions++;
        }

        // FORK: cs68 (r4) -- the missions launched with gaps before the recorder had entered them
        static readonly Dictionary<uint, int> gapsPending = new Dictionary<uint, int>();

        /// <summary>FORK: cs68 (r4) -- the craft's mission marked launched with gaps (allow_gap, offline; how many parts): kept for good.</summary>
        public static void MarkGaps(Vessel v, int gaps)
        {
            if (v == null || v.rootPart == null || gaps <= 0) return;
            uint id = v.rootPart.missionID;
            Mission m = Find(id);
            if (m == null) { gapsPending[id] = gaps; return; }
            m.Gaps = Math.Max(m.Gaps, gaps);
        }

        void LeftFlight()
        {
            inFlight = false;
            if (cur == null) return;
            if (cur.Outcome == "flying") Event("mission", "left the flight (" + HighLogic.LoadedScene + ")", null);
            curEndedAt = Time.realtimeSinceStartup;
            host?.Note((cur.Outcome == "flying" ? "Left the flight: " : "Flight over: ") + cur.Ship + " · AI Freeze " + Pct(cur) + "% (" + Span(cur.FlightS) + " of flight in " + Span(cur.RealS - cur.Clock[5])
                + "; frozen for the AI " + Span(cur.Clock[4]) + ")");
            Flush(true);
        }

        void End(Mission m, string outcome, string text, Vessel v)
        {
            if (m == null || m.Outcome == outcome) return;
            m.Outcome = outcome;
            m.EndedLocal = Local();
            m.EndedUT = Planetarium.GetUniversalTime();
            m.End = v != null ? Snapshot(v) : Money(new JObj());
            Event(outcome == "recovered" ? "recovered" : outcome == "reverted" ? "revert" : "mission", text, m);
            Flush(true);
        }

        void OnSceneRequested(GameScenes to) { leavingScene = true; }
        void OnFlightReady()
        {
            // (a revert, a quickload or a new flight loads the game's funds, science and reputation back without a change event)
            Baselines();
            // (a saved game loaded in flight and no revert with it: a quickload. FlightDriver.RevertToLaunch fires
            // onGameStatePostLoad before OnRevertToLaunchFlightState, so the load alone cannot tell them apart.)
            if (loadedIn != null && !reverting)
            {
                loadedIn.Quickloads++;
                Event("quickload", "a saved game loaded (quickload): the mission goes on, its real time kept", loadedIn);
            }
            loadedIn = null;
            leavingScene = false;
            reverting = false;
        }

        Mission loadedIn;

        void OnStateLoaded(ConfigNode node)
        {
            if (inFlight && cur != null && !reverting) loadedIn = cur;
        }

        void OnRevert(FlightState state) => Revert();
        void OnRevert(EditorFacility facility) => Revert();

        void Revert()
        {
            reverting = true;
            loadedIn = null;
            if (cur == null || !inFlight) return;
            pendingRevertedFrom = cur.Key;
            End(cur, "reverted", "reverted: " + cur.Ship + " (launch " + cur.LaunchId + ")", FlightGlobals.ActiveVessel);
        }

        void OnRecovered(ProtoVessel pv, bool quick)
        {
            if (pv == null || pv.protoPartSnapshots == null || pv.protoPartSnapshots.Count == 0) return;
            int i = Mathf.Clamp(pv.rootIndex, 0, pv.protoPartSnapshots.Count - 1);
            Mission m = Find(pv.protoPartSnapshots[i].missionID);
            if (m == null) return;
            End(m, "recovered", "recovered: " + pv.GetDisplayName(), pv.vesselRef != null && pv.vesselRef.loaded ? pv.vesselRef : null);
        }

        void OnWillDestroy(Vessel v)
        {
            if (leavingScene || cur == null || !inFlight || v == null || HighLogic.LoadedScene != GameScenes.FLIGHT || SceneWatch.Loading) return;
            if (MissionOf(v) != cur.MissionId) return;
            lostCheck = true;           // (looked at next frame: whether any craft of the mission is left)
            lostMission = cur.MissionId;
        }

        void CheckLost()
        {
            lostCheck = false;
            if (leavingScene || FlightGlobals.Vessels == null) return;
            foreach (Vessel v in FlightGlobals.Vessels)
                if (v != null && v.vesselType != VesselType.Debris && v.state != Vessel.State.DEAD && MissionOf(v) == lostMission) return;
            End(Find(lostMission), "lost", "lost: no craft of the mission left", null);
        }

        static uint MissionOf(Vessel v)
        {
            if (v.rootPart != null) return v.rootPart.missionID;
            ProtoVessel pv = v.protoVessel;
            if (pv != null && pv.protoPartSnapshots != null && pv.protoPartSnapshots.Count > 0)
                return pv.protoPartSnapshots[Mathf.Clamp(pv.rootIndex, 0, pv.protoPartSnapshots.Count - 1)].missionID;
            return 0;
        }

        // ------------------------------------------------------------------ the game's money, science, contracts

        Mission MoneyMission => cur != null && (inFlight || Time.realtimeSinceStartup - curEndedAt < 120f) ? cur : null;

        /// <summary>
        /// The game's funds, science and reputation as they stand: what the next change is measured against. A revert or a
        /// quickload loads them back without a change event, so after one the old values stood (Flight 14-2: "funds -6,544" for
        /// a recovery that gained 3,056, measured against the reverted try's funds).
        /// </summary>
        void Baselines()
        {
            lastFunds = Funding.Instance != null ? Funding.Instance.Funds : double.NaN;
            lastScience = ResearchAndDevelopment.Instance != null ? ResearchAndDevelopment.Instance.Science : double.NaN;
            lastRep = Reputation.Instance != null ? Reputation.CurrentRep : double.NaN;
        }

        // FORK: R4-18 (r4) -- Under LunaMultiplayer a change with no reason
        // (TransactionReasons.None) is the server setting the total: another game's change, or this game's own sent back. In
        // flight it is marked so; after the mission has ended it is left out (one test game's record logged another game's
        // rollout, -1,400, two minutes after its own recovery; a third game's records ended with an echoed -2.4/+2.4 science).
        static bool FromServer(TransactionReasons why) => why == TransactionReasons.None && Multiplayer.Connected;

        static string Why(TransactionReasons why) => FromServer(why) ? "from the server: another game's change or this game's sent back" : why.ToString();

        Mission MoneyMissionFor(TransactionReasons why)
        {
            Mission m = MoneyMission;
            if (m != null && FromServer(why) && (!inFlight || m.Outcome != "flying")) return null;
            return m;
        }

        void OnFunds(double funds, TransactionReasons why)
        {
            double was = lastFunds; lastFunds = funds;
            Mission m = MoneyMissionFor(why);
            if (m == null || double.IsNaN(was) || Math.Abs(funds - was) < 0.5) return;
            Event("funds", "funds " + Signed(funds - was, 0) + " (" + Why(why) + ") = " + Num(funds, 0), m);
        }

        void OnScience(float science, TransactionReasons why)
        {
            double was = lastScience; lastScience = science;
            Mission m = MoneyMissionFor(why);
            if (m == null || double.IsNaN(was) || Math.Abs(science - was) < 0.05) return;
            Event("science", "science " + Signed(science - was, 1) + " (" + Why(why) + ") = " + Num(science, 1), m);
        }

        void OnReputation(float rep, TransactionReasons why)
        {
            double was = lastRep; lastRep = rep;
            Mission m = MoneyMissionFor(why);
            if (m == null || double.IsNaN(was) || Math.Abs(rep - was) < 0.05) return;
            Event("reputation", "reputation " + Signed(rep - was, 1) + " (" + Why(why) + ") = " + Num(rep, 1), m);
        }

        void OnContractAccepted(Contract c) => ContractEvent("accepted", c);
        void OnContractCompleted(Contract c) => ContractEvent("completed", c);
        void OnContractFailed(Contract c) => ContractEvent("failed", c);
        void OnContractCancelled(Contract c) => ContractEvent("cancelled", c);

        void ContractEvent(string what, Contract c)
        {
            Mission m = MoneyMission;
            if (m != null && c != null) Event("contract", "contract " + what + ": " + c.Title, m);
        }

        void OnParameter(Contract c, ContractParameter p)
        {
            Mission m = MoneyMission;
            if (m == null || c == null || p == null || p.State != ParameterState.Complete) return;
            Event("contract", "contract objective done: " + p.Title + " (" + c.Title + ")", m);
        }

        void OnRealtime(string what)
        {
            if (cur == null || !inFlight) return;
            if (what.StartsWith("ran on", StringComparison.Ordinal)) cur.RunOns++;
            Event("realtime_ai", what.StartsWith("AI Freeze", StringComparison.Ordinal) ? what : "Realtime AI: " + what, null);
        }

        // ------------------------------------------------------------------ the game's log lines

        void OnLog(string text, string stack, LogType kind)
        {
            // (any thread: queued, written on the main thread; the game's loading noise (plain lines) left out)
            bool ours = text != null && text.IndexOf("AIBridge", StringComparison.Ordinal) >= 0;
            if (kind == LogType.Log && !ours) return;
            string first = text ?? "";
            if (kind == LogType.Exception && !string.IsNullOrEmpty(stack)) { int nl = stack.IndexOf('\n'); first += " at " + (nl > 0 ? stack.Substring(0, nl) : stack).Trim(); }
            lock (logGate) { if (logQueue.Count < 2000) logQueue.Enqueue(new[] { kind.ToString(), first }); }
        }

        void DrainLog()
        {
            while (true)
            {
                string[] one;
                lock (logGate) { if (logQueue.Count == 0) return; one = logQueue.Dequeue(); }
                if (cur == null || !inFlight) continue;
                string line = HomeOut(one[1]).Replace('\n', ' ').Replace('\r', ' ');
                if (line.Length > 600) line = line.Substring(0, 600) + "…";
                string key = one[0] + "|" + line;
                if (key == lastLogLine) { logRepeats++; continue; }
                if (logRepeats > 0) { AppendLog("Log", "(the line before repeated " + logRepeats + " more times)"); logRepeats = 0; }
                lastLogLine = key;
                if (cur.LogLines >= 5000) continue;
                AppendLog(one[0], line);
                if ((one[0] == "Error" || one[0] == "Exception") && cur.GameErrors < 200) { cur.GameErrors++; Event("game_error", one[0] + ": " + line, null); }
            }
        }

        void AppendLog(string kind, string line)
        {
            cur.LogLines++;
            logBuf.Append(Local()).Append(" | UT ").Append(Num(Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0, 1)).Append(" | ").Append(kind).Append(" | ").Append(line).Append('\n');
        }

        static string HomeOut(string s) => Home.Length > 1 ? s.Replace(Home, "~") : s;

        // ------------------------------------------------------------------ events and rows

        /// <summary>An event of the mission (the current one when m is null): a line in events.jsonl, and a row this frame.</summary>
        void Event(string kind, string text, Mission m, double atUT = double.NaN, double atMET = double.NaN)
        {
            Mission to = m ?? cur;
            if (to == null) return;
            Vessel v = FlightGlobals.ActiveVessel;
            double ut = !double.IsNaN(atUT) ? atUT : Planetarium.fetch != null ? Planetarium.GetUniversalTime() : double.NaN;
            object met = !double.IsNaN(atMET) ? (object)Math.Round(atMET, 1) : v != null && inFlight ? (object)Math.Round(v.missionTime, 1) : null;
            var e = new JObj().Add("local", Local()).Add("real_s", Math.Round(to.RealS, 1)).Add("ut_s", double.IsNaN(ut) ? (object)null : Math.Round(ut, 1))
                .Add("met_s", met).Add("kind", kind).Add("text", HomeOut(text ?? ""));
            if (to != cur) { AppendTo(to, "events.jsonl", Json.Write(e) + "\n"); to.Events++; return; }
            eventsBuf.Append(Json.Write(e)).Append('\n');
            to.Events++;
            summaryDirty = true;
            if (inFlight && !frameEvents.Contains(kind)) frameEvents.Add(kind);
        }

        public static readonly string[] Columns =
        {
            "local_time", "real_s", "ut_s", "met_s", "clock", "warp_rate", "time_scale", "ai_freeze_pct",
            "ai_state", "ai_tool", "flying_by", "ai_program", "ai_phase", "plan_step", "realtime_ai",
            "body", "situation", "biome", "lat_deg", "lon_deg", "alt_m", "height_m",
            "ap_m", "pe_m", "inc_deg", "ecc", "period_s", "t_ap_s", "t_pe_s",
            "speed_surface_ms", "speed_orbit_ms", "speed_vertical_ms", "g", "mach", "q_kpa", "heat_pct",
            "pitch_deg", "heading_deg", "roll_deg", "sas_mode",
            "stage", "throttle", "thrust_kn", "twr", "dv_ms", "dv_vac_ms", "mass_t",
            "lf", "lf_max", "ox", "ox_max", "mono", "mono_max", "solid", "solid_max", "xenon", "xenon_max", "ec", "ec_max", "ablator", "ablator_max",
            "crew", "control", "signal_pct", "event",
            // (new columns go after "event", at the end: a samples.csv begun by an older build keeps its columns in place, and
            // UpdateHeader names the new ones in its header; its older rows read as empty in them)
            "aoa_deg", "sideslip_deg", "hold_deg", "rho_kgm3",
            // FORK: R4-129 (r4) -- the part heat_pct is read from, its two shares, and whether the game has it out of the airstream
            "hottest_part", "hottest_skin_pct", "hottest_inside_pct", "hottest_shielded",
            // FORK: R4-129 v2 (r4) -- the hottest part's skin share in the air flow (a heat shield's wake) and its convective heating
            "hottest_exposed_pct", "hottest_convection_kw",
            // FORK: R4-246 (r4) -- how far behind the centre of mass the air pushes: by the game's forces, and by ksp_build's estimate for the same airflow
            "air_margin_game_m", "air_margin_estimate_m",
            // FORK: R4-252 v2 (r4) -- the whole angle between the nose and the airflow, the one nose_off_airflow_above reads (aoa_deg and
            // sideslip_deg are its two parts)
            "nose_off_airflow_deg",
            // FORK: R4-356 (r4) -- the whole orbit, finely enough to rebuild where the craft is at any time (inc_deg and ecc above are
            // rounded, and the node and periapsis angles were missing: a turn of the orbit round the planet's axis showed in no column),
            // and the next patch the game predicts (an encounter's periapsis, read on every row, shows when that reading moved)
            "lan_deg", "argpe_deg", "inc_fine_deg", "ecc_fine", "sma_m", "mean_anomaly_deg",
            "next_patch", "next_body", "next_pe_m", "next_in_s",
            // FORK: R4-360 (r4) -- under any attitude hold (a program's too): how far the nose is from where the hold points it, and where
            // that is (hold_deg above is the set angle of two holds only; a landing's braking showed no pointing in any column)
            "point_err_deg", "point_to_pitch_deg", "point_to_heading_deg"
        };

        static Mission aeroTold;   // FORK: R4-246 (r4) -- the mission whose aero_check event is written (one per mission)
        static Mission aeroLogged; // FORK: R4-246 (r4) -- the mission whose parts' shares went to KSP.log (one per mission)
        static Mission wingsLogged; // FORK: R4-246 (r4) -- the mission whose wing check went to KSP.log (one per mission)
        static Mission wingsLoggedFast; // FORK: R4-246 (r4) -- the mission whose wing check from Mach 0.85 went to KSP.log
        static Mission aeroLoggedFast; // FORK: R4-246 (r4) -- the mission whose aero check from Mach 0.85 went to KSP.log

        static readonly string[] ResourceNames = { "LiquidFuel", "Oxidizer", "MonoPropellant", "SolidFuel", "XenonGas", "ElectricCharge", "Ablator" };

        void WriteRow(Vessel v, string evt)
        {
            var c = new List<string>(Columns.Length);
            double ut = Planetarium.GetUniversalTime();
            c.Add(Local()); c.Add(Num(cur.RealS, 1)); c.Add(Num(ut, 1)); c.Add(Num(v.missionTime, 1));
            c.Add(ClockStates[ClockState()]); c.Add(Num(TimeWarp.fetch != null ? TimeWarp.CurrentRate : 1, 1)); c.Add(Num(Time.timeScale, 2)); c.Add(Num(cur.Pct, 1));
            Company.Doing(out string tool, out float _);
            c.Add(AiStates[AiState()]); c.Add(tool ?? ""); c.Add(ByStates[ByState()]);
            Pilot.Program prog = Autopilot.I.Program;
            c.Add(prog != null ? prog.Name : Autopilot.I.Mode != AttitudeMode.Off ? "hold " + Autopilot.I.Mode : "");
            c.Add(prog != null ? prog.Phase : ""); c.Add(SequenceApi.Running ? SequenceApi.Summary() : ""); c.Add(RealtimeAi.On ? "1" : "0");
            c.Add(Places.Name(v.mainBody)); c.Add(v.situation.ToString().ToLowerInvariant());
            string biome = "";
            try { biome = ScienceUtil.GetExperimentBiome(v.mainBody, v.latitude, v.longitude) ?? ""; } catch { }
            c.Add(biome); c.Add(Num(v.latitude, 5)); c.Add(Num(v.longitude, 5)); c.Add(Num(v.altitude, 1));
            c.Add(v.radarAltitude < 20000 ? Num(v.radarAltitude, 1) : "");
            Orbit o = v.orbit;
            bool orbit = !v.LandedOrSplashed && o != null, closed = orbit && o.eccentricity < 1.0;
            c.Add(closed ? Num(o.ApA, 0) : ""); c.Add(orbit ? Num(o.PeA, 0) : ""); c.Add(orbit ? Num(o.inclination, 3) : ""); c.Add(orbit ? Num(o.eccentricity, 5) : "");
            c.Add(closed ? Num(o.period, 1) : ""); c.Add(closed ? Num(o.timeToAp, 1) : ""); c.Add(orbit ? Num(o.timeToPe, 1) : "");
            c.Add(Num(v.srfSpeed, 2)); c.Add(Num(v.obt_speed, 2)); c.Add(Num(v.verticalSpeed, 2)); c.Add(Num(v.geeForce, 3)); c.Add(Num(v.mach, 3)); c.Add(Num(v.dynamicPressurekPa, 3)); c.Add(Num(Heat(v), 1));
            Guidance.Attitude(v, out double pitch, out double heading, out double roll);
            c.Add(Num(pitch, 1)); c.Add(Num(heading, 1)); c.Add(Num(roll, 1));
            c.Add(v.ActionGroups != null && v.ActionGroups[KSPActionGroup.SAS] && v.Autopilot != null ? v.Autopilot.Mode.ToString().ToLowerInvariant() : "off");
            Guidance.EngineStats(v, out double _, out double thrust, out double _, out int _, out int _);
            double mass = v.GetTotalMass(), r = v.mainBody.Radius + v.altitude, gHere = v.mainBody.gravParameter / (r * r);
            c.Add(v.currentStage.ToString(CultureInfo.InvariantCulture)); c.Add(Num(FlightFixes.Throttle(v), 2)); c.Add(Num(thrust, 1));
            c.Add(mass > 0 && gHere > 0 ? Num(thrust / (mass * gHere), 2) : "");
            if (FlightFixes.DeltaV(v, out double dv, out double dvVac)) { c.Add(Num(dv, 0)); c.Add(Num(dvVac, 0)); } else { c.Add(""); c.Add(""); }
            c.Add(Num(mass, 3));
            foreach (string name in ResourceNames)
            {
                PartResourceDefinition def = PartResourceLibrary.Instance != null ? PartResourceLibrary.Instance.GetDefinition(name) : null;
                double amount = 0, most = 0;
                if (def != null) v.GetConnectedResourceTotals(def.id, out amount, out most);
                c.Add(most > 0 ? Num(amount, 2) : ""); c.Add(most > 0 ? Num(most, 2) : "");
            }
            c.Add(v.GetCrewCount().ToString(CultureInfo.InvariantCulture));
            Vessel.ControlLevel level = v.CurrentControlLevel;
            c.Add(level == Vessel.ControlLevel.FULL ? "full" : level == Vessel.ControlLevel.NONE ? "none" : "partial");
            bool commNet = HighLogic.CurrentGame != null && HighLogic.CurrentGame.Parameters.Difficulty.EnableCommNet;
            c.Add(commNet && v.connection != null ? Num(v.connection.SignalStrength * 100.0, 0) : "");
            c.Add(evt);
            AirAngles(v, out string aoa, out string slip, out string offAir);
            c.Add(aoa); c.Add(slip);
            // (the angle the attitude hold is set to: the angle of attack for angle_of_attack, the pitch for pitch_heading)
            AttitudeMode hold = Autopilot.I.Mode;
            c.Add(hold == AttitudeMode.AngleOfAttack ? Num(Autopilot.I.Aoa, 1) : hold == AttitudeMode.PitchHeading ? Num(Autopilot.I.Pitch, 1) : "");
            // (4 significant figures: about 3e-5 kg/m3 at 68 km, where a fixed number of places would read 0)
            c.Add(v.atmDensity > 0 ? v.atmDensity.ToString("G4", CultureInfo.InvariantCulture) : "0");
            StructureApi.Hottest(v, out Part hottest);
            if (hottest != null)
            {
                StructureApi.Shares(hottest, out double skin, out double inside);
                c.Add(hottest.partInfo != null ? hottest.partInfo.title : hottest.name); c.Add(Num(skin * 100.0, 1)); c.Add(Num(inside * 100.0, 1)); c.Add(hottest.ShieldedFromAirstream ? "1" : "0");
                c.Add(Num(hottest.skinExposedAreaFrac * 100.0, 1)); c.Add(Num(hottest.thermalConvectionFlux, 1));
            }
            else { c.Add(""); c.Add(""); c.Add(""); c.Add(""); c.Add(""); c.Add(""); }
            // FORK: R4-246 (r4) -- the air's push point by the game and by the build estimate; the first time in a mission the game has
            // the craft unstable where the estimate says stable, an event names the parts the two reckon most differently
            double mg = double.NaN, me = double.NaN;
            try { AirApi.Margins(v, false, out mg, out me, out string _); } catch (Exception) { }
            c.Add(double.IsNaN(mg) ? "" : Num(mg, 2)); c.Add(double.IsNaN(me) ? "" : Num(me, 2));
            c.Add(offAir);   // FORK: R4-252 v2 (r4)
            OrbitColumns(c, orbit ? o : null);   // FORK: R4-356 (r4)
            PointColumns(c, v);   // FORK: R4-360 (r4)
            // FORK: R4-246 (r4) -- the first time in a mission the two differ by over 0.3 m in pressing air, every part's share goes to
            // KSP.log (aeroplanes read 0.6 m apart with no event: elevons' trim, or the wings' own figures)
            // FORK: R4-246 (r4) -- also when only the estimate as it was before 2026-12-14 differs (body lift not square to the airflow, no
            // drag factor on the air's density times the speed, no drag for parts without drag cubes), to show what that change did
            double old = double.NaN;
            // FORK: R4-246 (r4) -- once more from Mach 0.85 (the first comes at the pitch-over, the craft turning; near the speed of
            // sound is where a rocket turns over)
            bool fastAero = v.mach >= 0.85 && aeroLoggedFast != cur;
            if ((aeroLogged != cur || fastAero) && !double.IsNaN(mg) && v.dynamicPressurekPa >= 5.0)
                try { AirApi.Margins(v, 0, out double _, out old, out string _, true); } catch (Exception) { }
            if ((aeroLogged != cur || fastAero) && (Math.Abs(me - mg) > 0.3 || Math.Abs(old - mg) > 0.3) && v.dynamicPressurekPa >= 5.0)
            {
                aeroLogged = cur;
                if (v.mach >= 0.85) aeroLoggedFast = cur;
                string all = null;
                try { AirApi.Margins(v, 60, out double g2, out double e2, out all, false, 8); } catch (Exception) { }
                // FORK: R4-246 (r4) -- and the estimate at each part's own airflow (the craft's turning in it, as the game has it)
                double own = double.NaN;
                try { AirApi.Margins(v, 0, out double _, out own, out string _, false, 0, true); } catch (Exception) { }
                BridgeHost.Log("aero check (" + v.vesselName + ", Mach " + Num(v.mach, 2) + ", " + Num(v.dynamicPressurekPa, 1) + " kPa, density x speed " + Num(v.atmDensity * v.srfSpeed, 1) + "): push behind the centre of mass, game " + Num(mg, 2) + " m, estimate " + Num(me, 2) + " m (the old way " + Num(old, 2) + " m, at each part's own airflow " + Num(own, 2) + " m); parts, most different first: " + (all ?? "?"));
            }
            // FORK: R4-246 (r4) -- once per mission, in pressing air with the nose off the airflow, up to 8 wings' and fins' lift, the
            // game's beside the estimate's at the real pressure (the estimate had given them 1/1000 of it)
            // FORK: R4-246 (r4) -- and once more from Mach 0.85 (a finned rocket's estimate and game margin parted by 1.6-1.7 m at
            // Mach 0.85-1.56; with control surfaces the line now gives each flap's angle and pieces)
            bool fastWings = v.mach >= 0.85 && wingsLoggedFast != cur;
            if ((wingsLogged != cur || fastWings) && !double.IsNaN(mg) && v.dynamicPressurekPa >= 5.0)
            {
                wingsLogged = cur;
                if (v.mach >= 0.85) wingsLoggedFast = cur;
                string wings = null;
                try { wings = AeroEstimate.WingCheck(v, 8); } catch (Exception ex) { wings = ex.GetType().Name; }
                BridgeHost.Log("wing check (" + v.vesselName + ", Mach " + Num(v.mach, 2) + ", " + Num(v.dynamicPressurekPa, 1) + " kPa, push behind the centre of mass game " + Num(mg, 2) + " m, estimate " + Num(me, 2) + " m): " + wings);
            }
            if (aeroTold != cur && mg < -0.05 && me - mg > 0.2 && v.dynamicPressurekPa >= 5.0)
            {
                aeroTold = cur;
                string differs = null;
                try { AirApi.Margins(v, true, out mg, out me, out differs); } catch (Exception) { }
                Event("aero_check", "the air pushes " + Num(-mg, 2) + " m AHEAD of the centre of mass at Mach " + Num(v.mach, 2) + ", " + Num(v.dynamicPressurekPa, 1)
                    + " kPa (the game's forces: the craft is unstable here); ksp_build's estimate for the same airflow has it " + Num(Math.Abs(me), 2) + " m " + (me >= 0 ? "behind" : "ahead")
                    + "; parts reckoned most differently: " + (differs ?? "?"), null);
            }
            var line = new StringBuilder();
            for (int i = 0; i < c.Count; i++) { if (i > 0) line.Append(','); line.Append(Csv(HomeOut(c[i] ?? ""))); }
            rowsBuf.Append(line).Append('\n');
            cur.Rows++;
            summaryDirty = true;
        }

        /// <summary>
        /// The angle of attack and the sideslip (degrees, to 0.1), against the air with the wind taken off, as the attitude
        /// hold measures them (<see cref="Aero.AngleOfAttack"/>, which ksp_attitude's aoa steers by): the angle of attack
        /// positive with the nose above the airflow, the sideslip positive with the airflow coming from the right of the
        /// nose (ksp_air's signs). Both empty below 12 m/s through the air, where the hold reads 0.
        /// </summary>
        static void AirAngles(Vessel v, out string aoa, out string slip, out string offAir)
        {
            aoa = ""; slip = ""; offAir = "";   // FORK: R4-252 v2 (r4) -- and the whole angle
            Transform t = v.ReferenceTransform;
            if (t == null) return;
            Vector3d air = Aero.AirVelocity(v);
            if (air.magnitude < 12) return;
            double along = Vector3d.Dot(air, t.up);
            aoa = Num(Aero.AngleOfAttack(v), 1);
            slip = Num(Math.Atan2(Vector3d.Dot(air, t.right), along) * Aero.Rad2Deg, 1);
            offAir = Num(Vector3d.Angle(air, (Vector3d)t.up), 1);
        }

        static double Heat(Vessel v)
        {
            double most = 0;
            foreach (Part p in v.parts)
            {
                if (p.maxTemp > 0) most = Math.Max(most, p.temperature / p.maxTemp);
                if (p.skinMaxTemp > 0) most = Math.Max(most, p.skinTemperature / p.skinMaxTemp);
            }
            return most * 100.0;
        }

        static JObj Snapshot(Vessel v)
        {
            var o = new JObj().Add("body", Places.Name(v.mainBody)).Add("situation", v.situation.ToString().ToLowerInvariant()).Add("alt_m", Math.Round(v.altitude));
            if (!v.LandedOrSplashed && v.orbit != null) o.Add("ap_m", Math.Round(v.orbit.ApA)).Add("pe_m", Math.Round(v.orbit.PeA)).Add("inc_deg", Math.Round(v.orbit.inclination, 2));
            return Money(o);
        }

        static JObj Money(JObj o)
        {
            if (Funding.Instance != null) o.Add("funds", Math.Round(Funding.Instance.Funds));
            if (ResearchAndDevelopment.Instance != null) o.Add("science", Math.Round(ResearchAndDevelopment.Instance.Science, 1));
            if (Reputation.Instance != null) o.Add("reputation", Math.Round(Reputation.CurrentRep, 1));
            return o;
        }

        // ------------------------------------------------------------------ files

        // (the folder of the game whose missions are loaded, kept from LoadGame: at a save switch the last flush of the game
        // left runs after the game names the new save, and with SaveData.Dir it wrote the old game's open mission and its
        // list into the new save's folder; the test bench's f4, 2026-12-03)
        static string gameDir;
        static string GameDir => gameDir;
        public static string FolderOf(Mission m) => GameDir != null ? GameDir + "flights/" + m.Folder + "/" : null;

        static readonly HashSet<string> headerChecked = new HashSet<string>();

        /// <summary>
        /// A samples.csv begun by an older build, whose header ends sooner than <see cref="Columns"/> (a mission flown on
        /// through a new build), gets the full header, once a game session; its rows stay as they are. Any other header is left.
        /// </summary>
        static void UpdateHeader(string path)
        {
            if (!headerChecked.Add(path)) return;
            string want = string.Join(",", Columns), first;
            using (var r = new StreamReader(path)) first = r.ReadLine() ?? "";
            if (first == want || first.Length == 0 || !want.StartsWith(first + ",", StringComparison.Ordinal)) return;
            string all = File.ReadAllText(path);
            File.WriteAllText(path, want + all.Substring(first.Length));
        }

        /// <summary>The buffers into the current mission's files; with all, the summaries too (else every 30 s).</summary>
        public void Flush(bool all)
        {
            flushAt = Time.realtimeSinceStartup + 5f;
            if (cur == null || loadedSave == null) { rowsBuf.Length = 0; eventsBuf.Length = 0; logBuf.Length = 0; return; }
            string dir = FolderOf(cur);
            if (dir == null) return;
            try
            {
                Directory.CreateDirectory(dir);
                if (rowsBuf.Length > 0)
                {
                    if (!File.Exists(dir + "samples.csv")) File.WriteAllText(dir + "samples.csv", string.Join(",", Columns) + "\n");
                    else UpdateHeader(dir + "samples.csv");
                    File.AppendAllText(dir + "samples.csv", rowsBuf.ToString());
                    rowsBuf.Length = 0;
                }
                if (eventsBuf.Length > 0) { File.AppendAllText(dir + "events.jsonl", eventsBuf.ToString()); eventsBuf.Length = 0; }
                if (logBuf.Length > 0) { File.AppendAllText(dir + "game-log.txt", logBuf.ToString()); logBuf.Length = 0; }
                if (all || (summaryDirty && Time.realtimeSinceStartup >= summaryAt))   // FORK: R4-18 (r4) -- only when something was recorded
                {
                    summaryAt = Time.realtimeSinceStartup + 30f;
                    summaryDirty = false;
                    File.WriteAllText(dir + "summary.json", Json.Write(Describe(cur, true)));
                    SaveMissions();
                }
            }
            catch (Exception ex) { if (errors++ < 5) BridgeHost.LogWarn("flight recorder: " + ex.Message); }
        }

        static void AppendTo(Mission m, string file, string text)
        {
            string dir = FolderOf(m);
            if (dir == null) return;
            try { Directory.CreateDirectory(dir); File.AppendAllText(dir + file, text); }
            catch (Exception ex) { BridgeHost.LogWarn("flight recorder: " + ex.Message); }
        }

        static void SaveMissions()
        {
            if (GameDir == null) return;
            var list = new List<object>();
            foreach (Mission m in missions) list.Add(Store(m));
            File.WriteAllText(GameDir + "flights.json", Json.Write(new JObj().Add("game", loadedSave).Add("every_s", EveryS).Add("missions", list)));
        }

        void LoadGame(string save)
        {
            missions.Clear(); cur = null; inFlight = false; loadedSave = save;
            gameDir = save != null ? SaveData.Dir : null;
            EveryS = 1f;
            Baselines();
            if (save == null || GameDir == null) return;
            try
            {
                string path = GameDir + "flights.json";
                if (!File.Exists(path)) return;
                var a = new Args(Json.Parse(File.ReadAllText(path)));
                EveryS = Mathf.Clamp((float)a.Num("every_s", 1), 1f, 60f);
                List<object> list = a.List("missions");
                if (list != null) foreach (object o in list) if (o is Dictionary<string, object> d) missions.Add(Restore(new Args(d)));
                // (cs17 1.4.0: a flights.json from before Dup: number the missions that share a launch ID, oldest first)
                foreach (Mission r in missions) if (r.Dup == 1 && r.Try == 1) r.Dup = NextDup(r.LaunchId, r.MissionId, r);
                if (missions.Count > 0) cur = missions[missions.Count - 1];
            }
            catch (Exception ex) { BridgeHost.LogWarn("flight recorder: flights.json: " + ex.Message); }
        }

        /// <summary>The sample interval, kept for this game.</summary>
        public static void SetEvery(float seconds)
        {
            EveryS = Mathf.Clamp(seconds, 1f, 60f);
            try { SaveMissions(); } catch (Exception ex) { BridgeHost.LogWarn("flight recorder: " + ex.Message); }
        }

        static JObj Store(Mission m)
        {
            var o = new JObj().Add("mission_id", m.MissionId).Add("launch_id", m.LaunchId).Add("ship", m.Ship).Add("folder", m.Folder)
                .Add("began_local", m.BeganLocal).Add("began_ut", N(m.BeganUT)).Add("liftoff_ut", N(m.LiftoffUT)).Add("ended_local", m.EndedLocal).Add("ended_ut", N(m.EndedUT))
                .Add("try", m.Try).Add("dup", m.Dup).Add("outcome", m.Outcome).Add("reverted_from", m.RevertedFrom.Length > 0 ? m.RevertedFrom : null)
                .Add("real_s", Math.Round(m.RealS, 2)).Add("flight_s", Math.Round(m.FlightS, 2)).Add("pad_real_s", Math.Round(m.PadRealS, 2)).Add("game_s", Math.Round(m.GameS, 1))
                .Add("warp_game_s", Math.Round(m.WarpGameS, 1)).Add("warp_max_rate", Math.Round(m.WarpMaxRate, 1))
                .Add("clock_s", States(ClockStates, m.Clock)).Add("flying_by_s", States(ByStates, m.By)).Add("ai_s", States(AiStates, m.Ai))
                .Add("holds", m.Holds).Add("hold_longest_s", Math.Round(m.HoldLongestS, 1)).Add("run_ons", m.RunOns).Add("take_controls_asked", m.TakeAsked).Add("take_controls_taken", m.TakeYes)
                .Add("pause_ai", m.PauseAi).Add("quickloads", m.Quickloads).Add("warps", m.Warps).Add("rows", m.Rows).Add("events", m.Events).Add("log_lines", m.LogLines).Add("game_errors", m.GameErrors)
                .Add("max", new JObj().Add("alt_m", Math.Round(m.MaxAltM)).Add("speed_ms", Math.Round(m.MaxSpeedMs, 1)).Add("g", Math.Round(m.MaxG, 2)).Add("q_kpa", Math.Round(m.MaxQKpa, 2)).Add("crew_g_budget", Math.Round(m.MaxCrewG)))
                .Add("start", m.Start).Add("end", m.End).Add("crew", new List<object>(m.Crew));
            if (m.Simulated) o.Add("simulated", true).Add("simulation_actions", m.SimActions);  // FORK: cs67 (r4)
            if (m.Gaps > 0) o.Add("launched_with_gaps", m.Gaps);  // FORK: cs68 (r4)
            return o;
        }

        static Mission Restore(Args a)
        {
            var m = new Mission
            {
                MissionId = (uint)a.Num("mission_id"), LaunchId = (uint)a.Num("launch_id"), Ship = a.Str("ship", ""), Folder = a.Str("folder", ""),
                BeganLocal = a.Str("began_local", ""), BeganUT = a.Num("began_ut", double.NaN), LiftoffUT = a.Num("liftoff_ut", double.NaN),
                EndedLocal = a.Str("ended_local", ""), EndedUT = a.Num("ended_ut", double.NaN), Outcome = a.Str("outcome", "flying"),
                Try = Math.Max(1, a.Int("try", 1)), Dup = Math.Max(1, a.Int("dup", 1)), RevertedFrom = a.Str("reverted_from", ""),
                RealS = a.Num("real_s"), FlightS = a.Num("flight_s"), PadRealS = a.Num("pad_real_s"), GameS = a.Num("game_s"),
                WarpGameS = a.Num("warp_game_s"), WarpMaxRate = a.Num("warp_max_rate"),
                Holds = a.Int("holds"), HoldLongestS = a.Num("hold_longest_s"), RunOns = a.Int("run_ons"), TakeAsked = a.Int("take_controls_asked"), TakeYes = a.Int("take_controls_taken"),
                PauseAi = a.Int("pause_ai"), Quickloads = a.Int("quickloads"), Warps = a.Int("warps"), Rows = a.Int("rows"), Events = a.Int("events"), LogLines = a.Int("log_lines"), GameErrors = a.Int("game_errors")
            };
            Args mx = a.Obj("max");
            if (mx != null) { m.MaxAltM = mx.Num("alt_m"); m.MaxSpeedMs = mx.Num("speed_ms"); m.MaxG = mx.Num("g"); m.MaxQKpa = mx.Num("q_kpa"); m.MaxCrewG = mx.Num("crew_g_budget"); }
            Fill(a.Obj("clock_s"), ClockStates, m.Clock); Fill(a.Obj("flying_by_s"), ByStates, m.By); Fill(a.Obj("ai_s"), AiStates, m.Ai);
            m.Start = Copy(a.Obj("start")); m.End = Copy(a.Obj("end"));
            foreach (string c in a.Strings("crew")) m.Crew.Add(c);
            m.Simulated = a.Bool("simulated", false); m.SimActions = a.Int("simulation_actions");  // FORK: cs67 (r4)
            m.Gaps = a.Int("launched_with_gaps");  // FORK: cs68 (r4)
            if (string.IsNullOrEmpty(m.Folder)) m.Folder = m.LaunchId.ToString("D4", CultureInfo.InvariantCulture) + " " + Safe(m.Ship);
            return m;
        }

        static JObj States(string[] names, double[] s)
        {
            var o = new JObj();
            for (int i = 0; i < names.Length; i++) o.Add(names[i], Math.Round(s[i], 1));
            return o;
        }

        static void Fill(Args a, string[] names, double[] into)
        {
            if (a == null) return;
            for (int i = 0; i < names.Length; i++) into[i] = a.Num(names[i]);
        }

        static JObj Copy(Args a)
        {
            if (a == null) return null;
            var o = new JObj();
            foreach (KeyValuePair<string, object> kv in a.Map) o.Add(kv.Key, kv.Value);
            return o;
        }

        // ------------------------------------------------------------------ for flight_data and the panel

        public static List<Mission> Missions => missions;
        public static Mission Current => cur;
        public static bool InFlight => inFlight;
        public static string Game => loadedSave;

        public static Mission Find(uint missionId)
        {
            for (int i = missions.Count - 1; i >= 0; i--) if (missions[i].MissionId == missionId) return missions[i];
            return null;
        }

        public static Mission ByLaunch(long launchId, int dup = 1)
        {
            for (int i = missions.Count - 1; i >= 0; i--) if (missions[i].LaunchId == launchId && missions[i].Dup == dup) return missions[i];
            return null;
        }

        /// <summary>The Dup for a mission with this launch ID and mission ID: the one an earlier try or record of the same
        /// craft has, else one more than the highest among other craft with the launch ID (cs17 1.4.0, N13).</summary>
        static int NextDup(uint launchId, uint missionId, Mission self = null)
        {
            int high = 0;
            foreach (Mission o in missions)
            {
                if (o == self || o.LaunchId != launchId) continue;
                if (o.MissionId == missionId) return o.Dup;
                if (self == null || missions.IndexOf(o) < missions.IndexOf(self)) high = Math.Max(high, o.Dup);
            }
            return high + 1;
        }

        /// <summary>A mission by its key: "12" the latest try of launch 12, "12-2" its second try.</summary>
        public static Mission ByKey(string key)
        {
            string[] p = (key ?? "").Trim().Split('-');
            string[] ld = p[0].Split('.');   // (cs17 1.4.0: "1.2", the second craft with launch ID 1)
            int dup = 1;
            if (p.Length > 2 || ld.Length > 2 || !long.TryParse(ld[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long launch)) return null;
            if (ld.Length == 2 && !int.TryParse(ld[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out dup)) return null;
            if (p.Length == 1) return ByLaunch(launch, dup);
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int attempt)) return null;
            for (int i = missions.Count - 1; i >= 0; i--) if (missions[i].LaunchId == launch && missions[i].Dup == dup && missions[i].Try == attempt) return missions[i];
            return null;
        }

        /// <summary>A mission as flight_data gives it: in brief for the list, in full for its summary.</summary>
        public static JObj Describe(Mission m, bool full)
        {
            var o = new JObj().Add("mission", m.Key).Add("launch_id", m.LaunchId).Add("try", m.Try).Add("mission_id", m.MissionId).Add("ship", m.Ship)
                .Add("began", m.BeganLocal).Add("began_ut", N(m.BeganUT)).Add("ended", m.EndedLocal.Length > 0 ? m.EndedLocal : null).Add("ended_ut", N(m.EndedUT))
                .Add("outcome", m.Outcome).Add("ai_freeze_pct", m.Pct).Add("real_min", Math.Round(m.RealS / 60.0, 1)).Add("flight_min", Math.Round(m.FlightS / 60.0, 1))
                .Add("frozen_for_ai_min", Math.Round(m.Clock[4] / 60.0, 1)).Add("player_pauses_min", Math.Round(m.Clock[5] / 60.0, 1))
                .Add("ai_warp_min", Math.Round(m.WarpRealS / 60.0, 1)).Add("ai_warp_game_min", Math.Round(m.WarpGameS / 60.0, 1))
                .Add("rows", m.Rows).Add("events", m.Events);
            if (m == cur && inFlight) o.Add("flying_now", true);
            if (m.RevertedFrom.Length > 0) o.Add("reverted_from", m.RevertedFrom);
            if (m.Simulated) o.Add("simulated", true).Add("simulation_actions", m.SimActions);  // FORK: cs67 (r4)
            if (m.Gaps > 0) o.Add("launched_with_gaps", m.Gaps);  // FORK: cs68 (r4)
            string dir = FolderOf(m);
            o.Add("folder", dir != null ? SaveData.Shown(dir) : null);
            if (!full) return o;
            o.Add("liftoff_ut", N(m.LiftoffUT)).Add("before_liftoff_min", Math.Round(m.PadRealS / 60.0, 1)).Add("game_time_s", Math.Round(m.GameS, 1))
             .Add("clock_min", Minutes(ClockStates, m.Clock)).Add("flying_by_min", Minutes(ByStates, m.By)).Add("ai_min", Minutes(AiStates, m.Ai))
             .Add("ai_warp_rate_mean", m.WarpRealS > 0.5 ? (object)Math.Round(m.WarpGameS / m.WarpRealS, 1) : null).Add("ai_warp_rate_max", Math.Round(m.WarpMaxRate, 1))
             .Add("holds", m.Holds).Add("hold_longest_s", Math.Round(m.HoldLongestS, 1)).Add("hold_mean_s", m.Holds > 0 ? (object)Math.Round(m.Clock[4] / m.Holds, 1) : null)
             .Add("run_ons", m.RunOns).Add("take_controls_asked", m.TakeAsked).Add("take_controls_taken", m.TakeYes).Add("pause_ai", m.PauseAi)
             .Add("quickloads", m.Quickloads).Add("warps", m.Warps).Add("log_lines", m.LogLines).Add("game_errors", m.GameErrors)
             .Add("max", new JObj().Add("alt_m", Math.Round(m.MaxAltM)).Add("speed_ms", Math.Round(m.MaxSpeedMs, 1)).Add("g", Math.Round(m.MaxG, 2)).Add("q_kpa", Math.Round(m.MaxQKpa, 2)).Add("crew_g_budget", Math.Round(m.MaxCrewG)))
             .Add("start", m.Start).Add("end", m.End).Add("crew", new List<object>(m.Crew));
            return o;
        }

        /// <summary>The game's totals over all its missions.</summary>
        public static JObj Totals()
        {
            double real = 0, flight = 0, warpGame = 0;
            var clock = new double[6];
            foreach (Mission m in missions) { real += m.RealS; flight += m.FlightS; warpGame += m.WarpGameS; for (int i = 0; i < 6; i++) clock[i] += m.Clock[i]; }
            return new JObj().Add("missions", missions.Count).Add("ai_freeze_pct", Freeze(real, flight, clock[5]))
                .Add("real_min", Math.Round(real / 60.0, 1)).Add("flight_min", Math.Round(flight / 60.0, 1))
                .Add("ai_warp_min", Math.Round((clock[1] + clock[2]) / 60.0, 1)).Add("ai_warp_game_min", Math.Round(warpGame / 60.0, 1))
                .Add("clock_min", Minutes(ClockStates, clock));
        }

        static JObj Minutes(string[] names, double[] s)
        {
            var o = new JObj();
            for (int i = 0; i < names.Length; i++) o.Add(names[i], Math.Round(s[i] / 60.0, 1));
            return o;
        }

        /// <summary>
        /// The panel's line in flight: "AI Freeze 83% · 1 h 40 min of flight in 2 h 00 min · frozen for the AI 18 min", the figure
        /// colored (green from 90%, amber from 75%, red below), and its tooltip; null out of flight.
        /// </summary>
        public static string PanelLine(out string tip, out string brief)
        {
            tip = brief = null;
            if (!inFlight || cur == null) return null;
            Mission m = cur;
            double pct = m.Pct;
            string color = pct >= 90 ? "#7ee07e" : pct >= 75 ? "#ffb040" : "#ff7060";
            string figure = "<color=" + color + ">AI Freeze " + Pct(m) + "%</color>";
            brief = figure;
            tip = "AI Freeze %: this mission's flight time over its real time (time warp counts as normal speed; the game frozen for the AI and slowing down do not; your own Esc pauses are left out). "
                + "Real " + Span(m.RealS) + ", flight " + Span(m.FlightS) + ". Frozen for the AI " + Span(m.Clock[4]) + " (" + m.Holds + (m.Holds == 1 ? " hold" : " holds")
                + (m.Holds > 0 ? ", the longest " + Math.Round(m.HoldLongestS) + " s" : "") + "), other pauses " + Span(m.Clock[5]) + ", slowed " + Span(m.Clock[3]) + ".";
            return figure + " · " + Span(m.FlightS) + " of flight in " + Span(m.RealS - m.Clock[5]) + " · frozen for the AI " + Span(m.Clock[4]);
        }

        // ------------------------------------------------------------------ words and numbers

        static string Pct(Mission m) => Math.Round(m.Pct).ToString(CultureInfo.InvariantCulture);

        static string Span(double s)
        {
            if (s < 60) return Math.Round(s) + " s";
            // (minutes and seconds under 10 minutes: whole minutes made "5 min of flight in 5 min" beside 88%, in Flight 14)
            if (s < 600) { long t = (long)Math.Round(s); return t / 60 + " min " + (t % 60).ToString("00", CultureInfo.InvariantCulture) + " s"; }
            if (s < 3600) return Math.Round(s / 60.0) + " min";
            return Math.Floor(s / 3600.0) + " h " + (Math.Floor(s / 60.0) % 60).ToString("00", CultureInfo.InvariantCulture) + " min";
        }

        static string Local() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        static string Num(double d, int places) => double.IsNaN(d) || double.IsInfinity(d) ? "" : Math.Round(d, places).ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// FORK: R4-360 (r4) -- point_err_deg (the angle between the nose and where the attitude hold points it, as the autopilot steers
        /// by it), point_to_pitch_deg and point_to_heading_deg (that direction above the horizon and its compass heading). Empty with no
        /// hold on this craft.
        /// </summary>
        static void PointColumns(List<string> c, Vessel v)
        {
            try
            {
                Autopilot ap = Autopilot.I;
                if (ap != null && ap.Mode != AttitudeMode.Off && ap.Vessel == v)
                {
                    Vector3d d = Guidance.Direction(v, ap);
                    if (d.sqrMagnitude > 1e-12)
                    {
                        d = d.normalized;
                        Vector3d up = Guidance.Up(v);
                        double pitch = Math.Asin(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(d, up)))) * 180.0 / Math.PI;
                        double heading = Math.Atan2(Vector3d.Dot(d, Guidance.East(v)), Vector3d.Dot(d, Guidance.North(v))) * 180.0 / Math.PI;
                        if (heading < 0) heading += 360.0;
                        c.Add(Num(ap.AngleError, 1)); c.Add(Num(pitch, 1)); c.Add(pitch > 89.5 ? "" : Num(heading, 0));
                        return;
                    }
                }
            }
            catch (Exception) { }
            c.Add(""); c.Add(""); c.Add("");
        }

        /// <summary>
        /// FORK: R4-356 (r4) -- lan_deg .. mean_anomaly_deg (the orbit in full, the mean anomaly at this row's time) and next_patch ..
        /// next_in_s (how the game's predicted path goes on: the kind of change at the end of this patch, the body of the next one, its
        /// periapsis and how long until the change). Empty when landed, splashed or with no orbit; the next_* columns also when the
        /// path ends in no change.
        /// </summary>
        static void OrbitColumns(List<string> c, Orbit o)
        {
            if (o == null || o.referenceBody == null) { for (int i = 0; i < 10; i++) c.Add(""); return; }
            double ut = Planetarium.GetUniversalTime();
            double a = Math.Abs(o.semiMajorAxis);
            double n = a > 0 ? Math.Sqrt(o.referenceBody.gravParameter / (a * a * a)) : double.NaN;
            double ma = o.meanAnomalyAtEpoch + n * (ut - o.epoch);
            if (o.eccentricity < 1.0) { ma %= 2.0 * Math.PI; if (ma < 0) ma += 2.0 * Math.PI; }
            c.Add(Num(o.LAN, 6)); c.Add(Num(o.argumentOfPeriapsis, 6)); c.Add(Num(o.inclination, 6)); c.Add(Num(o.eccentricity, 9));
            c.Add(Num(o.semiMajorAxis, 1)); c.Add(Num(ma * 180.0 / Math.PI, 6));
            Orbit next = o.nextPatch;
            bool goesOn = o.patchEndTransition != Orbit.PatchTransitionType.FINAL && o.patchEndTransition != Orbit.PatchTransitionType.INITIAL;
            if (!goesOn) { for (int i = 0; i < 4; i++) c.Add(""); return; }
            c.Add(o.patchEndTransition.ToString().ToLowerInvariant());
            bool known = next != null && next.activePatch && next.referenceBody != null;
            c.Add(known ? Places.Name(next.referenceBody) : "");
            c.Add(known ? Num(next.PeA, 0) : "");
            c.Add(Num(o.EndUT - ut, 1));
        }
        static string Signed(double d, int places) => (d >= 0 ? "+" : "") + Math.Round(d, places).ToString("N" + places, CultureInfo.InvariantCulture);
        static object N(double d) => double.IsNaN(d) ? null : (object)Math.Round(d, 1);

        static string Csv(string s) => s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"").Replace('\n', ' ').Replace('\r', ' ') + "\"";

        static string Safe(string name)
        {
            var sb = new StringBuilder();
            foreach (char ch in name ?? "")
                sb.Append(char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-' || ch == '_' || ch == '.' ? ch : '_');
            string s = sb.ToString().Trim('.', ' ');
            return s.Length == 0 ? "ship" : s.Length > 60 ? s.Substring(0, 60) : s;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs17 (each flight's "AI Freeze %", tracked by
//                     mission, a documented dump API to take the data out, kept in the save's
//                     data area).
// 2026-12-02 - 1.0.1: Minutes and seconds under 10 minutes in the panel's line (Flight 14's
//                     "5 min of flight in 5 min" beside 88%).
// 2026-12-02 - 1.1.0: From Flight 14 (the AI Freeze did not reset for the new flight): a revert
//                     to launch keeps the game's ids and stays in
//                     flight, so the flight after it was added to the reverted mission; now it is
//                     the launch's next try ("12-2"), its own mission. A revert no longer also
//                     counted as a quickload (the game fires its post-load event first). The
//                     clocks and AI Freeze % from lift-off, the pad's time apart (the AI needs no
//                     pause while it plans on the pad).
// 2026-12-02 - 1.2.0: AI Warp, any time warp (the time the AI spends faster than 1x, as a stat
//                     for the log): ai_warp_min, ai_warp_game_min, the mean and highest rate, in the
//                     summary and the game's totals; each warp's event at its end says how long
//                     and how far, at its start the rate asked for (it said "1x on rails").
// 2026-12-02 - 1.2.1: From Flight 14-2: funds, science and reputation measured from the values
//                     the game holds once a flight is ready (Baselines); after a revert the
//                     reverted try's stood, so a recovery that gained 3,056 read "funds -6,544".
// 2026-12-02 - 1.2.2: The AI's own pause (cs15's ksp_time) counted as frozen for the AI
//                     (paused_ai), not as the player's pause.
// 2026-12-03 - 1.2.3: From the test bench's batch 3 (f4): the recorder keeps the folder of the
//                     game whose missions it holds. At a save switch (new_save from the career)
//                     its last flush of the career ran after the game named the new save, and
//                     wrote the career's open mission (Flight 14, "Orbiter 2") and its list into
//                     the test save's folder.
// 2026-12-03 - 1.2.4: A recovered mission's last event by the craft's shown name, not a stock
//                     craft's "#autoLOC_" tag.
// 2026-12-04 - 1.3.0: aoa_deg and sideslip_deg in samples.csv, once a second, as the attitude
//                     hold measures them (a tester's recommendation, added before the tries;
//                     cs32's test 2 reads the angle held from here). Added after "event"; a
//                     mission's file begun by an older build gets the full header once. With
//                     them, on the testers' requests: hold_deg, the angle the attitude hold is
//                     set to, and rho_kgm3, the air's density.
// 2026-12-05 - 1.3.1: F40 (test flight 007): each flight-log line in events.jsonl with the
//                     game time and mission time it happened at (FlightLog.ForEachSince), not the
//                     time the recorder read it; lines from before the flight was ready no longer
//                     all carry its start time.
// 2026-12-07 - 1.4.0: N13 (r3's install, both test games' bridge_check "missions unique" failed): under
//                     LunaMultiplayer every game counts launches from 1 and craft from other games keep
//                     their launch IDs, so many missions were "1" ("0001 Station Core", "0001 Testy Pod").
//                     A mission now also has Dup: the second craft with a launch ID is "1.2" (folder
//                     "0001.2 ..."), a revert's next try keeps it ("1.2-2"); an older flights.json is
//                     numbered at load, oldest first. flight_data takes "1.2".
// 2026-12-07 - 1.5.0: N34 (r3 Test 3 C5e: an 8 g opening at 173 m/s after a fins-up flip showed only
//                     in the samples afterwards): a "parachute" event for each parachute state change
//                     (stowed, armed, active, semi-deployed, deployed, cut) with the surface speed,
//                     altitude, height above the ground and g of that moment. Parachutes of a craft
//                     switched to are taken as they are, without events.
// 2026-12-07 - 1.5.1: N34 (r3 Test 4 C5c): the parachute lines go into the flight log, so ksp_events and
//                     ksp_wait show them live (1.5.0 wrote them only to events.jsonl); the recorder takes
//                     them from the log as kind "parachute".
// 2026-12-07 - 1.6.0: N42 (r3 Test 5 C5e: "player 0.1 min" with take_controls 0): flying_by gains
//                     "none", nothing flying it (a coast, a fall under a parachute, the gap between two
//                     AI programs); "player" only while the player's own keys or stick moved in the last
//                     2 s. "none" is last in the states, so an older flights.json reads 0 there.
// 2026-12-08 - 1.7.0: R4-18, R4-19 (r3 test-9, test-10): under LunaMultiplayer a funds, science
//                     or reputation change with no reason (the server setting the total) is
//                     marked "from the server" in flight and left out once the mission has
//                     ended; summary.json rewritten only when something was recorded; the
//                     flight log's lines from outside the flight scene (clock jumps at a join or
//                     rejoin) no longer replayed into the next mission, and a clock jump at
//                     game time ~0 (the save loading) left out.
// 2026-12-10 - 1.8.0: cs67 (r4): a mission placed or re-timed by Simulation mode marked
//                     "simulated" (MarkSimulated), in flights.json and flight_data; the
//                     "simulation: ..." flight log lines recorded as kind "simulation".
// 2026-12-10 - 1.9.0: cs68 (r4), R4-136: a mission launched offline with allow_gap (parts not
//                     touching what they are attached to) marked "launched_with_gaps" with
//                     how many (MarkGaps), in flights.json and flight_data.
// 2026-12-10 - 1.10.0: cs67 Release 2 (r4): MarkSimulated takes a craft that is not loaded
//                     (its mission from its stored root part) or a mission id (a craft just
//                     spawned or copied by Simulation mode).
// 2026-12-16 - R4-360 (r4): point_err_deg, point_to_pitch_deg, point_to_heading_deg in samples.csv (PointColumns): under any
//   attitude hold, a program's included, the angle between the nose and where the hold points it, and that direction.
// 2026-12-14 - R4-246 (r4): the aero check line gives the air's density times the speed, the estimate as it was before
//   (the old way), and for the 8 most different parts each one's drag and body lift in both reckonings (AirApi.Detail); it
//   also fires when only the old way differs, so a closed gap still shows.
// 2026-12-14 - R4-246 (r4): and the estimate at each part's own airflow (the first A8 line had the front parts' airflow
//   0.4-1.24 deg off the craft's at the pitch-over: the craft's turning, which the game's figure holds and the estimate not);
//   a second aero check from Mach 0.85.
// 2026-12-13 - R4-246 (r4): air_margin_game_m and air_margin_estimate_m in samples.csv (AirApi.Margins),
//                     and one aero_check event per mission when the game has the craft unstable
//                     where ksp_build's estimate says stable. Once per mission, when the two differ by
//                     over 0.3 m, every part's share goes to KSP.log (control surfaces marked).
// 2026-12-13 - 1.11.0: R4-252 v2 (r4): nose_off_airflow_deg in samples.csv, the whole angle between
//                     the nose and the airflow (aoa_deg and sideslip_deg are its parts).
//-------------------------------------------------------------------------------------/
