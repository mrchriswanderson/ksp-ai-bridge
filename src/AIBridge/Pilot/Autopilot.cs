using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Pilot
{
    public enum AttitudeMode
    {
        Off, Prograde, Retrograde, Normal, AntiNormal, RadialOut, RadialIn,
        SurfacePrograde, SurfaceRetrograde, Up, Target, AntiTarget,
        TargetPrograde, TargetRetrograde, Maneuver, PitchHeading, Fixed,
        // FORK: cs32 -- the re-entry hold: an angle of attack about the airflow
        AngleOfAttack
    }

    /// <summary>
    /// Everything that has to react faster than an AI can think: holding an attitude, holding a throttle,
    /// staging when engines burn out, and running multi-minute flight programs. It runs once per physics
    /// frame and writes its commands through the vessel's fly-by-wire hook, the same way stock SAS does.
    /// </summary>
    public sealed class Autopilot
    {
        public static Autopilot I { get; private set; } = new Autopilot();

        // Static entry points used by the host object.
        public static bool Engaged => I.IsEngaged;
        public static void FixedTick()
        {
            try { SettleGate.Watch(); }   // FORK: cs72 (r4) -- what last shook the craft, for the settle gate
            catch (Exception ex) { BridgeHost.LogWarn("settle watch failed: " + ex.Message); }
            I.Tick();
        }
        public static string Describe() => I.DescribeState();
        /// <summary>Hand the vessel back to the player exactly as it is, throttle included.</summary>
        public static void Disengage(string reason) => I.Release(reason, false);
        public static void Shutdown() { I.Release("AI Bridge unloaded", true); EvaControl.ReleaseAll(); Api.VoiceApi.Shutdown(); I.Unbind(); I.Log.Unhook(); }

        public Vessel Vessel { get; private set; }
        public readonly FlightLog Log = new FlightLog();
        public readonly AutoStager Stager = new AutoStager();
        /// <summary>The ship's-computer commentary read out by the voice edition.</summary>
        public readonly Narrator Narrator = new Narrator();
        /// <summary>Aircraft heading/altitude/speed hold; outlives the program that engaged it.</summary>
        public readonly AircraftHold Plane = new AircraftHold();

        // --- attitude target ---
        public AttitudeMode Mode = AttitudeMode.Off;
        public double Pitch, Heading;
        // FORK: cs32 -- the re-entry hold's angle of attack; F37: trim for pitch_heading and the re-entry hold while in the air, set by the attitude command
        public double Aoa;
        public bool TrimInAir;
        public Vector3d FixedDirection;
        public double? RollTarget;
        /// <summary>
        /// Roll by reference instead of by bank angle: turn about the nose until RollFrom (a direction fixed
        /// to this vessel, in world axes) lines up with RollToward. Used where there is no horizon, as in docking.
        /// </summary>
        public Vector3d? RollFrom, RollToward;
        public double AngleError { get; private set; } = double.NaN;
        public double MaxTurnRate = 0.30;

        // --- throttle ---
        public double? Throttle;
        // FORK: R4-280 (r4) -- a throttle given for so long (ksp_control for_s): shut by itself at this game time, if nothing has
        // set the throttle since (a 0.15 throttle meant for 3 s stayed open 8.7 s while the AI made its next call: a hop to 3.4 km)
        double throttleCutUT = -1, throttleCutValue, throttleCutFor;

        // --- wheel controls held by a program (rovers, taxiing aircraft) ---
        public float? WheelThrottle, WheelSteer;
        /// <summary>Rudder command added on top of the attitude controller (runway steering).</summary>
        public float? YawOverride;

        /// <summary>RCS translation held by a program, as an acceleration direction in world axes (length 0..1 = thruster effort).</summary>
        public Vector3d? Translation;

        // --- raw stick input, held until an expiry time ---
        public float InPitch, InYaw, InRoll, InX, InY, InZ, InWheelSteer, InWheelThrottle;
        float inputUntil = -1f;

        /// <summary>
        /// FORK: R4-69 (r4) -- SAS as ksp_control last set it while the bridge held the attitude (null: not set since the hold began). The
        /// hand-back at the end of a program keeps an "off": a lander's program turned SAS back on 2 s after the AI had switched it off
        /// at touchdown, and SAS held the craft upright where it would have tipped.
        /// </summary>
        public bool? SasChosen;
        string sasHandBack;

        /// <summary>Set while a program is being stopped for the player, so it leaves the throttle where it is.</summary>
        public bool HandingOver { get; private set; }

        // --- high-level program ---
        public Program Program { get; private set; }

        // FORK: R4-189 (r4) -- control lost (and back) while a program flies, said once each way as a flight event: a capsule's charge ran
        // out at 35-44 km in an entry and nothing said so; from there it was not held tail-first and came down 6-9 km off
        Guid controlVessel = Guid.Empty;
        bool wasControllable;
        float controlChangedAt = -1f;

        void WatchControl(Vessel v)
        {
            bool now = v.IsControllable;
            if (controlVessel != v.id) { controlVessel = v.id; wasControllable = now; controlChangedAt = -1f; return; }
            if (now == wasControllable) { controlChangedAt = -1f; return; }
            // (held a second of real time first: a staging or a moment without signal is not said)
            if (controlChangedAt < 0) { controlChangedAt = Time.realtimeSinceStartup; return; }
            if (Time.realtimeSinceStartup - controlChangedAt < 1f) return;
            controlChangedAt = -1f;
            wasControllable = now;
            string where = v.mainBody != null && v.mainBody.atmosphere && v.altitude < v.mainBody.atmosphereDepth ? " at " + Math.Round(v.altitude / 1000.0, 1) + " km, in the air" : " at " + Math.Round(v.altitude / 1000.0, 1) + " km";
            if (!now)
            {
                Power.Stored(v, out double ec, out double max);
                string why = max > 0 && ec < 0.05 ? "no electric charge (" + Math.Round(ec, 2) + " of " + Math.Round(max, 1) + " EC)" : "no crew, signal or charge to command it";
                Log.Add("control lost" + where + ": " + why + ". " + Program.Name + " can no longer turn or throttle the craft: it goes where the air and its own spin take it"
                    + (max > 0 && ec < 0.05 ? " until the charge comes back (panels in the sunlight)" : ""));
            }
            else Log.Add("control back" + where + ": " + Program.Name + " flies the craft again");
        }
        public string LastProgramSummary;
        /// <summary>The craft in control when the last program ended: last_program is shown only while it is (N35: a new
        /// launch kept showing an earlier craft's "boarding ... finished").</summary>
        public Guid LastProgramVessel;
        public bool LastProgramFailed { get; private set; }
        public Program LastProgram { get; private set; }
        public int ProgramsFinished { get; private set; }

        /// <summary>Flight recorder: a few samples a second of attitude and the controls being applied, for tuning and post-mortems.</summary>
        public readonly List<string> Trace = new List<string>();
        public const string TraceColumns = "t,state,speed,alt,vs,pitch,bank,heading,track,aoa,c_pitch,c_roll,c_yaw,c_wheel,throttle,phase";
        double lastTraceUT = -1;

        /// <summary>Let the attitude controller build up a holding ("trim") stick position; switched on for aircraft.</summary>
        public bool UseTrim;
        const float TrimTime = 1.0f;
        Vector3 trim;

        Vector3 torque = Vector3.one;
        int torqueAge = 1000;
        Vector3 lastCmd;
        // FORK: R4-59 v2 (r4) -- the pitch stick the attitude controller gives now, trim included (positive: nose up), for the aircraft hold's elevator limit
        public float PitchOutput => lastCmd.x;
        FlightInputCallback hook;

        public bool IsEngaged => Mode != AttitudeMode.Off || Throttle.HasValue || Program != null || Stager.Enabled || Plane.Enabled || Translation.HasValue || Time.realtimeSinceStartup < inputUntil;

        // ------------------------------------------------------------------ lifecycle

        // FORK: cs27 -- the craft bound, by id: LunaMultiplayer rebuilds a craft as a new object with the same id
        Guid boundId;
        string boundName;   // FORK: R4-155 (r4) -- for the release text when the craft is gone

        void Bind(Vessel v)
        {
            Vessel = v;
            boundId = v != null ? v.id : Guid.Empty;
            boundName = v != null ? v.GetDisplayName() : null;
            if (v == null) return;
            hook = OnFlyByWire;
            v.OnFlyByWire += hook;
            torqueAge = 1000;
            Log.Hook();
        }

        void Unbind()
        {
            if (Vessel != null && hook != null)
            {
                try { Vessel.OnFlyByWire -= hook; } catch { }
            }
            Vessel = null;
            hook = null;
        }

        float noVesselSince = -1f;

        void Tick()
        {
            Log.Tick();  // FORK: R4-74 (r4) -- held autostrut lines
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || !FlightGlobals.ready || FlightGlobals.ActiveVessel == null)
            {
                // (Still in flight, the game can be between one craft and the next for a moment: as two craft dock it hands the
                // flight to the joined one, and for a frame there may be none. A docking program let go of then said "FAILED:
                // aborted (left the flight scene)" for a docking that had latched (2026-10-25). In flight such a moment is waited
                // out for a second and a half; leaving the flight scene still lets go at once.)
                if (HighLogic.LoadedScene == GameScenes.FLIGHT && IsEngaged)
                {
                    if (noVesselSince < 0f) noVesselSince = Time.realtimeSinceStartup;
                    if (Time.realtimeSinceStartup - noVesselSince < 1.5f) return;
                }
                noVesselSince = -1f;
                if (Vessel != null || IsEngaged)
                {
                    if (IsEngaged) Release("left the flight scene", false);
                    Unbind();
                }
                return;
            }
            noVesselSince = -1f;
            Vessel active = FlightGlobals.ActiveVessel;
            if (active != Vessel)
            {
                // FORK: R4-155 (r4) -- a craft was bound if its id was: a destroyed Vessel reads as null in Unity, so with
                // "Vessel != null" a program whose craft was destroyed ran on in whatever the game flew next (the settle watch on the
                // next pad craft); now every program is kept or ended by its own SurvivesVesselChange
                bool hadVessel = boundId != Guid.Empty;
                bool gone = hadVessel && Vessel == null;
                string wasName = boundName;
                Guid wasId = boundId;
                Unbind();
                Bind(active);
                // FORK: cs27 -- the same craft rebuilt, as LunaMultiplayer does when another player boards it or changes it: the
                // holds carry on; a program carries on unless it keeps the old craft's parts
                if (wasId != Guid.Empty && active.id == wasId)
                {
                    if (IsEngaged)
                    {
                        string rebuilt = "'" + active.GetDisplayName() + "' was rebuilt by the game (the same craft as a new object: in multiplayer, after another player boarded or changed it)";
                        if (Program != null && !Program.SurvivesRebuild(active)) Release(rebuilt + "; " + Program.Name + " keeps the old craft's parts, so it stopped: start it again", false);
                        else { Log.Add(rebuilt + "; the autopilot carries on"); BridgeHost.Instance?.Note("autopilot: " + rebuilt + "; carrying on"); }
                    }
                }
                else if (hadVessel && IsEngaged)
                {
                    // Staging can hand focus to a new vessel object, and so can docking; anything else means
                    // the player switched ships.
                    if (Program != null && Program.SurvivesVesselChange(active)) Log.Add("active vessel is now '" + active.GetDisplayName() + "'");
                    else if (Stager.SecondsSinceStaging < 3.0) Log.Add("active vessel is now '" + active.GetDisplayName() + "' after staging");
                    else Release(gone
                        ? "'" + (wasName ?? "the craft") + "' is gone (destroyed, or joined to another craft) and the game now flies '" + active.GetDisplayName() + "'"
                        : "active vessel changed to '" + active.GetDisplayName() + "'", false);
                }
            }

            Program?.Gate?.Touch();   // FORK: cs72 (r4) -- on rails the gate cannot step, but its program is still there
            if (Vessel.packed) return;

            if (Program != null)
            {
                try
                {
                    // FORK: cs72 (r4) -- a powered start waits to settle before its first step
                    if (Program.Gate != null && !Program.Gate.Done) StepGate(Program);
                    else Program.Tick(this, Vessel);
                }
                catch (Exception ex)
                {
                    BridgeHost.LogWarn("program " + Program.Name + " failed: " + ex);
                    Program.Fail("internal error: " + ex.Message);
                }
                if (Program != null && !Program.Done) WatchProgram(Program);
                if (Program != null && !Program.Done) WatchControl(Vessel);   // FORK: R4-189 (r4)
                if (Program != null && Program.Done) EndProgram();
            }
            else controlVessel = Guid.Empty;
            if (Plane.Enabled)
            {
                try { Plane.Tick(this, Vessel); }
                catch (Exception ex) { BridgeHost.LogWarn("aircraft hold failed: " + ex); Plane.Disengage(); }
            }
            Stager.Tick(this, Vessel);

            // FORK: R4-280 (r4) -- a timed throttle shut when its time is up (game time: a paused game burns nothing either), unless
            // a program has the throttle now or something has set another since
            if (throttleCutUT > 0 && Planetarium.GetUniversalTime() >= throttleCutUT)
            {
                throttleCutUT = -1;
                if (Program == null && Throttle.HasValue && Math.Abs(Throttle.Value - throttleCutValue) < 1e-6)
                {
                    SetThrottle(0);
                    Log.Add("throttle shut by itself after " + Math.Round(throttleCutFor, 1) + " s (ksp_control for_s)");
                }
            }

            if (Throttle.HasValue && FlightInputHandler.state != null)
                FlightInputHandler.state.mainThrottle = (float)Throttle.Value;
        }

        // FORK: cs72 (r4) -- the settle gate's step: the throttle held shut; passed, the program starts; failed, it fails
        void StepGate(Program p)
        {
            SettleGate g = p.Gate;
            if (g.Tick(Vessel))
            {
                p.WaitingFor = null;
                p.Phase = "starting";
                Log.Add(p.Name + ": " + g.Summary);
                return;
            }
            if (g.Failed != null) { SetThrottle(0); p.Fail(g.Failed); return; }
            p.WaitingFor = g.WaitingFor;
        }

        // FORK: R4-167 (r4) -- pattern A: the whole program's time limit, and a flight event once a wait has lasted 5 s
        double waitingSince = -1;
        bool waitingLogged;

        void WatchProgram(Program p)
        {
            double ut = Planetarium.GetUniversalTime();
            if (p.TimeLimitS > 0 && ut - p.StartedUT > p.TimeLimitS)
            {
                SetThrottle(0);
                p.Fail("time limit of " + Math.Round(p.TimeLimitS) + " s reached (time_limit_s), in phase '" + p.Phase + "'" + (p.WaitingFor != null ? ", " + p.WaitingFor : ""));
                return;
            }
            if (p.WaitingFor == null) { waitingSince = -1; waitingLogged = false; return; }
            if (waitingSince < 0) waitingSince = ut;
            if (!waitingLogged && ut - waitingSince > 5.0)
            {
                waitingLogged = true;
                Log.Add(p.Name + ": " + p.WaitingFor);
            }
        }

        // ------------------------------------------------------------------ commands

        public void SetAttitude(AttitudeMode mode)
        {
            RequireVessel();
            if (mode != AttitudeMode.Off && Mode == AttitudeMode.Off)
            {
                // Stock SAS would fight the bridge's own controller.
                Vessel.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
                SasChosen = null;  // FORK: R4-69 (r4) -- a new hold: no choice made during it yet
            }
            if (mode == AttitudeMode.Off && Mode != AttitudeMode.Off) HandBackToSas();
            if (mode == Mode) return;
            if (mode == AttitudeMode.Off || Mode == AttitudeMode.Off) trim = Vector3.zero;
            Mode = mode;
            AngleError = double.NaN;
            lastCmd = Vector3.zero;
        }

        public void SetPitchHeading(double pitch, double heading)
        {
            Pitch = Math.Max(-90, Math.Min(90, pitch));
            Heading = ((heading % 360) + 360) % 360;
            SetAttitude(AttitudeMode.PitchHeading);
        }

        // FORK: cs32 -- the re-entry hold
        public void SetAngleOfAttack(double aoa)
        {
            Aoa = Math.Max(-30, Math.Min(80, aoa));
            SetAttitude(AttitudeMode.AngleOfAttack);
        }

        public void SetThrottle(double? value)
        {
            RequireVessel();
            throttleCutUT = -1;   // FORK: R4-280 (r4) -- a new throttle replaces a timed one
            Throttle = value.HasValue ? Math.Max(0, Math.Min(1, value.Value)) : (double?)null;
            if (value.HasValue && FlightInputHandler.state != null) FlightInputHandler.state.mainThrottle = (float)Throttle.Value;
        }

        /// <summary>FORK: R4-280 (r4) -- the throttle just set shut by itself after so many seconds of game time.</summary>
        public void CloseThrottleAfter(double seconds)
        {
            if (!Throttle.HasValue) return;
            throttleCutFor = seconds;
            throttleCutValue = Throttle.Value;
            throttleCutUT = Planetarium.GetUniversalTime() + seconds;
        }

        /// <summary>FORK: R4-280 (r4) -- game seconds until a timed throttle shuts, or NaN with none.</summary>
        public double ThrottleClosesIn => throttleCutUT > 0 ? Math.Max(0, throttleCutUT - Planetarium.GetUniversalTime()) : double.NaN;

        public void HoldInput(float seconds)
        {
            RequireVessel();
            inputUntil = Time.realtimeSinceStartup + Mathf.Clamp(seconds, 0.05f, 120f);
        }

        public void ClearInput()
        {
            InPitch = InYaw = InRoll = InX = InY = InZ = InWheelSteer = InWheelThrottle = 0f;
            inputUntil = -1f;
        }

        // FORK: cs18 -- sec. 3.10: the program a new one replaced, and how many so far, for the new command's reply
        public string Replaced;
        public int ReplacedCount;

        public void Start(Program program)
        {
            RequireVessel();
            throttleCutUT = -1;   // FORK: R4-280 (r4) -- the program has the throttle now
            if (Program != null)
            {
                // FORK: cs18 -- sec. 3.10: what was replaced, kept for the reply
                Replaced = Program.Name;
                ReplacedCount++;
                Program.Abort("replaced by " + program.Name);
                EndProgram();
            }
            Program = program;
            waitingSince = -1; waitingLogged = false;   // FORK: R4-167 (r4)
            TrimInAir = false;  // FORK: cs32 -- F37: the attitude command's trim is not carried into a program
            program.StartedUT = Planetarium.GetUniversalTime();
            Log.Add("program started: " + program.Name);
            // FORK: cs72 (r4) -- a powered start from rest, a stable orbit or the pad settles first (SettleGate), the throttle shut meanwhile
            if (program.Powered && !program.SkipSettle && (program.Gate = SettleGate.For(Vessel)) != null)
            {
                program.Gate.Begin();
                program.Phase = "settling";
                SetThrottle(0);
                Log.Add(program.Name + ": settling first (" + program.Gate.Where + ": " + Math.Round(program.Gate.NeedS) + " s since a scene load, switch, unpack or clock jump"
                    + (program.Gate.Quiet ? ", two quiet reads" : "") + (Api.Multiplayer.Connected ? ", in step" : "") + "; now " + Math.Round(SettleGate.SettledS) + " s since " + SettleGate.LastShake + ")");
            }
            Narrator.OnProgramStart(program);
            BridgeHost.Instance?.Note("autopilot: " + program.Name);
            Announce("AI autopilot: " + program.Name);
        }

        /// <summary>Stop the running program now (its clean-up included), leaving holds such as the aircraft hold engaged.</summary>
        public void AbortProgram(string reason)
        {
            if (Program == null) return;
            Program.Abort(reason);
            EndProgram();
        }

        void EndProgram()
        {
            Program p = Program;
            Program = null;
            if (p == null) return;
            sasHandBack = null;  // FORK: R4-69 (r4)
            p.Gate?.End();       // FORK: cs72 (r4)
            try { p.OnEnd(this); } catch (Exception ex) { BridgeHost.LogWarn("program cleanup failed: " + ex.Message); }
            // Being replaced by the next program is not a failure of this one, and should not read like one.
            bool replaced = p.Failed && p.Result.StartsWith("aborted (replaced by ", StringComparison.Ordinal);
            LastProgramSummary = replaced ? p.Name + " stopped: " + p.Result.Substring(9).TrimEnd(')')
                               : p.Name + (p.Failed ? " FAILED: " : " finished: ") + p.Result;
            if (sasHandBack != null) LastProgramSummary += "; " + sasHandBack;  // FORK: R4-69 (r4) -- where the program left SAS
            string touch = Api.ScienceApi.TouchSummary(p);   // FORK: R4-154 (r4) -- ksp_land's science_on_touch
            if (touch != null) LastProgramSummary += "; " + touch;
            LastProgramFailed = p.Failed;
            LastProgram = p;   // FORK: R4-222 test fix -- which program it was (a plan step stopping one it did not start is not its failure)
            LastProgramVessel = FlightGlobals.ActiveVessel != null ? FlightGlobals.ActiveVessel.id : Guid.Empty; // FORK: N35
            ProgramsFinished++;
            Log.Add("program " + LastProgramSummary);
            Narrator.OnProgramEnd(p);
            BridgeHost.Instance?.Note("autopilot: " + LastProgramSummary);
            Announce("AI autopilot: " + (p.Failed ? "<color=#ff8060>" + p.Name + " failed</color>" : p.Name + " complete"));
        }

        /// <summary>Drop every command the bridge is holding and give the vessel back to the player.</summary>
        public void Release(string reason, bool cutThrottle)
        {
            bool was = IsEngaged;
            if (Program != null)
            {
                HandingOver = !cutThrottle;
                Program.Abort(reason);
                EndProgram();
                HandingOver = false;
            }
            Stager.Enabled = false;
            Plane.Disengage();
            UseTrim = false;
            TrimInAir = false;  // FORK: cs32 -- F37
            RollTarget = null;
            RollFrom = RollToward = null;
            WheelThrottle = WheelSteer = YawOverride = null;
            Translation = null;
            ClearInput();
            throttleCutUT = -1;   // FORK: R4-280 (r4)
            if (Throttle.HasValue)
            {
                if (cutThrottle && FlightInputHandler.state != null) FlightInputHandler.state.mainThrottle = 0f;
                Throttle = null;
            }
            if (Mode != AttitudeMode.Off)
            {
                Mode = AttitudeMode.Off;
                HandBackToSas();
            }
            if (was) Log.Add("autopilot released: " + reason);
        }

        static void Announce(string text)
        {
            try { ScreenMessages.PostScreenMessage(text, 5f, ScreenMessageStyle.UPPER_CENTER); } catch { }
        }

        void HandBackToSas()
        {
            if (Vessel == null) return;
            // FORK: R4-69 (r4) -- SAS switched off with ksp_control during the hold stays off; what was done is said in the program's result
            bool? chosen = SasChosen;
            SasChosen = null;
            if (chosen == false)
            {
                Vessel.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
                sasHandBack = "SAS left off, as ksp_control set it";
                return;
            }
            try
            {
                if (Vessel.Autopilot != null && Vessel.Autopilot.CanSetMode(VesselAutopilot.AutopilotMode.StabilityAssist))
                {
                    Vessel.ActionGroups.SetGroup(KSPActionGroup.SAS, true);
                    Vessel.Autopilot.SetMode(VesselAutopilot.AutopilotMode.StabilityAssist);
                    sasHandBack = "SAS on, stability assist (ksp_control sas=false frees it)";
                }
                else sasHandBack = "SAS cannot hold this craft: it is left free";
            }
            catch { }
        }

        void RequireVessel()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || FlightGlobals.ActiveVessel == null)
                throw new ApiException("No vessel is being flown. Launch one or switch to one first.");
            if (Vessel == null) Bind(FlightGlobals.ActiveVessel);
        }

        // ------------------------------------------------------------------ fly-by-wire

        void OnFlyByWire(FlightCtrlState s)
        {
            if (Vessel == null) return;
            if (Throttle.HasValue) s.mainThrottle = (float)Throttle.Value;
            if (Mode != AttitudeMode.Off) DriveAttitude(s);
            if (WheelThrottle.HasValue) s.wheelThrottle = WheelThrottle.Value;
            if (WheelSteer.HasValue) s.wheelSteer = WheelSteer.Value;
            if (YawOverride.HasValue) s.yaw = YawOverride.Value;
            if (Translation.HasValue)
            {
                // RCS thrusters fire along the stick vector and so push the vessel the other way.
                Vector3 local = Vessel.ReferenceTransform.InverseTransformDirection(-(Vector3)Translation.Value);
                s.X = Mathf.Clamp(local.x, -1f, 1f);
                s.Z = Mathf.Clamp(local.y, -1f, 1f);
                s.Y = Mathf.Clamp(local.z, -1f, 1f);
            }
            if (Time.realtimeSinceStartup < inputUntil)
            {
                if (InPitch != 0f) s.pitch = InPitch;
                if (InYaw != 0f) s.yaw = InYaw;
                if (InRoll != 0f) s.roll = InRoll;
                if (InX != 0f) s.X = InX;
                if (InY != 0f) s.Y = InY;
                if (InZ != 0f) s.Z = InZ;
                if (InWheelSteer != 0f) s.wheelSteer = InWheelSteer;
                if (InWheelThrottle != 0f) s.wheelThrottle = InWheelThrottle;
            }
            if (IsEngaged) Record(s);
        }

        void Record(FlightCtrlState s)
        {
            double ut = Planetarium.GetUniversalTime();
            if (ut - lastTraceUT < 0.2) return;
            lastTraceUT = ut;
            Vessel v = Vessel;
            double bank = Aero.Bank(v);
            Trace.Add(string.Join(",", new[]
            {
                Math.Round(v.missionTime, 1).ToString(), v.Landed ? "L" : v.Splashed ? "S" : "F", Math.Round(v.srfSpeed, 1).ToString(), Math.Round(v.altitude, 1).ToString(), Math.Round(v.verticalSpeed, 1).ToString(),
                Math.Round(Aero.Pitch(v), 1).ToString(), double.IsNaN(bank) ? "" : Math.Round(bank, 1).ToString(), Math.Round(Aero.NoseHeading(v), 1).ToString(), Math.Round(Aero.Track(v), 1).ToString(), Math.Round(Aero.AngleOfAttack(v), 1).ToString(),
                Math.Round(s.pitch, 2).ToString(), Math.Round(s.roll, 2).ToString(), Math.Round(s.yaw, 2).ToString(), Math.Round(s.wheelSteer, 2).ToString(), Math.Round(s.mainThrottle, 2).ToString(),
                Program != null ? Program.Phase.Replace(',', ';') : Plane.Enabled ? "hold" : ""
            }));
            if (Trace.Count > 6000) Trace.RemoveRange(0, Trace.Count - 6000);
        }

        void DriveAttitude(FlightCtrlState s)
        {
            Vector3d wanted = Guidance.Direction(Vessel, this);
            if (wanted.sqrMagnitude < 1e-12) { AngleError = double.NaN; return; }

            Transform t = Vessel.ReferenceTransform;
            Vector3 nose = t.up;
            Vector3 target = ((Vector3)wanted).normalized;
            float angle = Vector3.Angle(nose, target) * Mathf.Deg2Rad;
            AngleError = angle * Mathf.Rad2Deg;
            Vector3 axis = Vector3.Cross(nose, target);
            if (axis.sqrMagnitude < 1e-10f) axis = angle > 1f ? t.right : Vector3.zero;
            else axis.Normalize();
            Vector3 err = t.InverseTransformDirection(axis) * angle;

            if (++torqueAge > 10) { torque = AvailableTorque(Vessel); torqueAge = 0; }
            Vector3 moi = Vessel.MOI;
            Vector3 w = Vessel.angularVelocity;
            float dt = Mathf.Max(TimeWarp.fixedDeltaTime, 0.02f);

            // Roll is held as a bank angle against the horizon (positive = right wing down). Rolling right is
            // a negative turn about the nose axis, hence the sign.
            float rollError = 0f;
            if (RollFrom.HasValue && RollToward.HasValue)
            {
                Vector3 from = Vector3.ProjectOnPlane((Vector3)RollFrom.Value, nose), to = Vector3.ProjectOnPlane((Vector3)RollToward.Value, nose);
                if (from.sqrMagnitude > 0.01f && to.sqrMagnitude > 0.01f) rollError = Vector3.SignedAngle(from, to, nose) * Mathf.Deg2Rad;
            }
            else if (RollTarget.HasValue)
            {
                double bank = Aero.Bank(Vessel);
                if (!double.IsNaN(bank)) rollError = -(float)(Aero.Wrap(RollTarget.Value - bank) * Aero.Deg2Rad);
            }

            Vector3 cmd;
            cmd.x = AxisCommand(err.x, w.x, torque.x, moi.x, dt);
            cmd.y = AxisCommand(rollError, w.y, torque.y, moi.y, dt);
            cmd.z = AxisCommand(err.z, w.z, torque.z, moi.z, dt);
            // FORK: cs32 -- F37: without trim a steady aerodynamic moment leaves a standing error that grows with the dynamic pressure
            if (UseTrim || (TrimInAir && Vessel.dynamicPressurekPa > 0.5))
            {
                // Aircraft carry steady loads (the wing's pitching moment, the weight on the nose wheel at
                // rotation) that a controller reacting only to error never quite overcomes, so remember
                // the stick position that holds them.
                for (int n = 0; n < 3; n++)
                {
                    float total = cmd[n] + trim[n];
                    if (Mathf.Abs(total) < 1f || Mathf.Sign(cmd[n]) != Mathf.Sign(total))
                        trim[n] = Mathf.Clamp(trim[n] + cmd[n] * dt / TrimTime, -1f, 1f);
                    cmd[n] = Mathf.Clamp(cmd[n] + trim[n], -1f, 1f);
                }
            }
            else trim = Vector3.zero;
            cmd = Vector3.Lerp(lastCmd, cmd, 0.6f);
            lastCmd = cmd;
            s.pitch = cmd.x;
            s.roll = cmd.y;
            s.yaw = cmd.z;
        }

        /// <summary>
        /// One axis of the attitude controller. Pick a turn rate that can still be stopped before reaching
        /// the target given the torque actually available, then push toward that rate.
        /// </summary>
        float AxisCommand(float error, float rate, float torqueAvail, float inertia, float dt)
        {
            float accel = Mathf.Max(torqueAvail / Mathf.Max(inertia, 1e-3f), 1e-3f);
            float mag = Mathf.Abs(error);
            float wanted = Mathf.Min(mag * 1.5f, 0.7f * Mathf.Sqrt(2f * accel * mag));
            wanted = Mathf.Min(wanted, (float)MaxTurnRate) * Mathf.Sign(error);
            float response = Mathf.Max(0.25f, 2.5f * dt);
            float alpha = (wanted - rate) / response;
            // Reaction wheels and gimbals apply torque of the opposite sign to the stick value.
            return -Mathf.Clamp(alpha / accel, -1f, 1f);
        }

        /// <param name="gimbals">FORK: R4-191 (r4) -- false: leave out engine gimbals (their torque comes only with thrust).</param>
        public static Vector3 AvailableTorque(Vessel v, bool gimbals = true)
        {
            Vector3 total = Vector3.zero;
            foreach (Part p in v.parts)
            {
                foreach (PartModule m in p.Modules)
                {
                    if (m is ModuleControlSurface surface)
                    {
                        // The stock estimate for control surfaces multiplies the torque by the lever arm a
                        // second time, so work it out from the lift each deflection can add.
                        try
                        {
                            if (p.Rigidbody == null || p.ShieldedFromAirstream) continue;
                            Vector3 arm = p.Rigidbody.worldCenterOfMass - v.CurrentCoM;
                            Vector3 a = v.ReferenceTransform.InverseTransformDirection(Vector3.Cross(arm, surface.GetPotentialLift(true)));
                            Vector3 b = v.ReferenceTransform.InverseTransformDirection(Vector3.Cross(arm, surface.GetPotentialLift(false)));
                            if (!surface.ignorePitch) total.x += Mathf.Max(Mathf.Abs(a.x), Mathf.Abs(b.x));
                            if (!surface.ignoreRoll) total.y += Mathf.Max(Mathf.Abs(a.y), Mathf.Abs(b.y));
                            if (!surface.ignoreYaw) total.z += Mathf.Max(Mathf.Abs(a.z), Mathf.Abs(b.z));
                        }
                        catch { }
                        continue;
                    }
                    if (!(m is ITorqueProvider tp)) continue;
                    if (!gimbals && m is ModuleGimbal) continue;   // FORK: R4-191 (r4)
                    try
                    {
                        tp.GetPotentialTorque(out Vector3 pos, out Vector3 neg);
                        total.x += (Mathf.Abs(pos.x) + Mathf.Abs(neg.x)) * 0.5f;
                        total.y += (Mathf.Abs(pos.y) + Mathf.Abs(neg.y)) * 0.5f;
                        total.z += (Mathf.Abs(pos.z) + Mathf.Abs(neg.z)) * 0.5f;
                    }
                    catch { }
                }
            }
            return total;
        }

        // ------------------------------------------------------------------ status

        string DescribeState()
        {
            if (Program != null) return Program.Name + ": " + Program.Phase + (Program.WaitingFor != null ? " (" + Program.WaitingFor + ")" : "");  // FORK: R4-167 (r4)
            if (Plane.Enabled) return Plane.Describe();
            if (Mode != AttitudeMode.Off) return "holding " + ModeName(Mode) + (Throttle.HasValue ? ", throttle " + Math.Round(Throttle.Value * 100) + "%" : "");
            if (Throttle.HasValue) return "throttle " + Math.Round(Throttle.Value * 100) + "%";
            if (Stager.Enabled) return "auto-staging";
            return null;
        }

        /// <summary>
        /// FORK: R4-331 (r4) -- what keeps the autopilot engaged: a FAILED ksp_land left status reading "engaged" until a release,
        /// and nobody could tell which hold it was.
        /// </summary>
        public List<string> EngagedBy()
        {
            var l = new List<string>();
            if (Program != null) l.Add("program " + Program.Name);
            if (Mode != AttitudeMode.Off) l.Add("attitude hold (" + Mode + ")");
            if (Throttle.HasValue) l.Add("throttle hold " + Math.Round(Throttle.Value, 2));
            if (Stager.Enabled) l.Add("auto-staging");
            if (Plane.Enabled) l.Add("aircraft hold");
            if (Translation.HasValue) l.Add("translation (RCS) hold");
            if (Time.realtimeSinceStartup < inputUntil) l.Add("timed control input");
            return l;
        }

        public JObj Status()
        {
            var o = new JObj();
            o.Add("engaged", IsEngaged);
            if (IsEngaged) o.Add("engaged_by", EngagedBy());   // FORK: R4-331 (r4)
            if (Program != null)
            {
                o.Add("program", Program.Name);
                o.Add("phase", Program.Phase);
                o.Add("running_s", Math.Round(Planetarium.GetUniversalTime() - Program.StartedUT, 1));
                // FORK: R4-167 (r4) -- what holds it up, and its limits
                if (Program.WaitingFor != null) { o.Add("waiting_for", Program.WaitingFor); o.Add("wait_limit_s", Math.Round(Program.Gate != null && !Program.Gate.Done ? SettleGate.LimitS : Program.WaitLimit)); }
                if (Program.Gate != null && Program.Gate.Passed) o.Add("settle", Program.Gate.Summary);   // FORK: cs72 (r4)
                if (Program.TimeLimitS > 0) o.Add("time_limit_s", Math.Round(Program.TimeLimitS));
                JObj detail = Program.Detail();
                if (detail != null && detail.Count > 0) o.Add("detail", detail);
            }
            // FORK: N35 -- only for the craft it ran on (a later launch or another craft has no last program of its own)
            else if (LastProgramSummary != null && (FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.id == LastProgramVessel)) o.Add("last_program", LastProgramSummary);
            o.Add("attitude", ModeName(Mode) + (Mode == AttitudeMode.PitchHeading ? " (pitch " + Math.Round(Pitch, 1) + ", heading " + Math.Round(Heading, 1) + ")" : "")
                + (Mode == AttitudeMode.AngleOfAttack ? " (" + Math.Round(Aoa, 1) + " deg above the airflow, bank " + Math.Round(RollTarget ?? 0, 1) + ")" : ""));  // FORK: cs32
            if (Mode != AttitudeMode.Off && !double.IsNaN(AngleError)) o.Add("pointing_error_deg", Math.Round(AngleError, 1));
            if (Throttle.HasValue) o.Add("throttle_hold", Math.Round(Throttle.Value, 3));
            if (!double.IsNaN(ThrottleClosesIn)) o.Add("throttle_shuts_in_s", Math.Round(ThrottleClosesIn, 1));  // FORK: R4-280 (r4)
            if (Stager.Enabled) o.Add("autostage", "on, stops before stage " + Stager.StopAtStage);
            if (Plane.Enabled && Vessel != null) o.Add("aircraft_hold", Plane.Status(Vessel));
            return o;
        }

        public static string ModeName(AttitudeMode m)
        {
            switch (m)
            {
                case AttitudeMode.Off: return "off";
                case AttitudeMode.AntiNormal: return "anti_normal";
                case AttitudeMode.RadialOut: return "radial_out";
                case AttitudeMode.RadialIn: return "radial_in";
                case AttitudeMode.SurfacePrograde: return "surface_prograde";
                case AttitudeMode.SurfaceRetrograde: return "surface_retrograde";
                case AttitudeMode.AntiTarget: return "anti_target";
                case AttitudeMode.TargetPrograde: return "target_prograde";
                case AttitudeMode.TargetRetrograde: return "target_retrograde";
                case AttitudeMode.PitchHeading: return "pitch_heading";
                case AttitudeMode.AngleOfAttack: return "angle_of_attack";  // FORK: cs32
                default: return m.ToString().ToLowerInvariant();
            }
        }

        public static AttitudeMode ParseMode(string name)
        {
            string n = (name ?? "").ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
            foreach (AttitudeMode m in Enum.GetValues(typeof(AttitudeMode)))
                if (ModeName(m) == n) return m;
            switch (n)
            {
                case "antinormal": return AttitudeMode.AntiNormal;
                case "radial": case "radial_plus": return AttitudeMode.RadialOut;
                case "anti_radial": case "radial_minus": return AttitudeMode.RadialIn;
                case "node": case "maneuver_node": return AttitudeMode.Maneuver;
                case "srf_prograde": return AttitudeMode.SurfacePrograde;
                case "srf_retrograde": return AttitudeMode.SurfaceRetrograde;
                case "none": case "release": return AttitudeMode.Off;
                case "aoa": case "reentry": case "re_entry": return AttitudeMode.AngleOfAttack;  // FORK: cs32
            }
            throw new ApiException("Unknown attitude mode '" + name + "'. Use one of: off, prograde, retrograde, normal, anti_normal, radial_out, radial_in, surface_prograde, surface_retrograde, up, target, anti_target, target_prograde, target_retrograde, maneuver, pitch_heading, angle_of_attack.");  // FORK: cs32
        }
    }

    /// <summary>Base class for a multi-minute flight routine stepped every physics frame.</summary>
    public abstract class Program
    {
        public abstract string Name { get; }
        public string Phase = "starting";
        public bool Done, Failed;
        public string Result = "";
        public double StartedUT;

        // FORK: R4-167 (r4) -- pattern A of the real-time review: what the program is held up by, and two limits. WaitingFor is set by
        // the program each step while it holds back (the throttle cut while the craft turns: "throttle 0 while turning: 34° off the
        // burn for 12 s") and null when it is not; it shows in the status, the wait brief and, after 5 s, as a flight event.
        // WaitLimitS bounds one such wait (NaN: the program's default; what happens at the limit is the program's: a burn fails, a
        // landing gives up that way down); TimeLimitS bounds the whole program in game seconds (0: none; time_limit_s on the tools).
        public string WaitingFor;
        public double WaitLimitS = double.NaN, TimeLimitS;
        public virtual double DefaultWaitLimitS => 60;
        public double WaitLimit => double.IsNaN(WaitLimitS) ? DefaultWaitLimitS : WaitLimitS;

        // FORK: cs72 (r4) -- a program that opens the throttle from rest, a stable orbit or the pad settles first (SettleGate);
        // settle=false on its command skips that
        public virtual bool Powered => false;
        public bool SkipSettle;
        public SettleGate Gate;

        /// <summary>Read wait_limit_s and time_limit_s from a command's arguments.</summary>
        public void ReadLimits(Args a)
        {
            if (a.Has("wait_limit_s")) WaitLimitS = OrbitMath.Clamp(a.Num("wait_limit_s"), 5, 3600);
            if (a.Has("time_limit_s")) TimeLimitS = Math.Max(0, a.Num("time_limit_s"));
            SkipSettle = !a.Bool("settle", true);   // FORK: cs72 (r4)
        }

        // FORK: cs70 (r4) phase 2 (review H2) -- the UT of the burn this program waits for (NaN: none, or burning now): a game on a
        // LunaMultiplayer server with shared alarms sets one there (Multiplayer.ProgramAlarmTick), so the other games' warps stop before it
        public virtual double BurnAlarmUT => double.NaN;

        public abstract void Tick(Autopilot ap, Vessel v);
        public virtual JObj Detail() => null;
        public virtual void OnEnd(Autopilot ap) { }
        /// <summary>Called when the game makes a different vessel the active one; return true to carry on (docking merges two vessels into one).</summary>
        public virtual bool SurvivesVesselChange(Vessel now) => false;
        // FORK: cs27 -- a program reads the craft each step, so most carry on when it is rebuilt; one that keeps its parts does not
        /// <summary>Called when the active craft is rebuilt as a new object with the same id (LunaMultiplayer); return false if the program keeps the old craft's parts.</summary>
        public virtual bool SurvivesRebuild(Vessel now) => true;

        public void Finish(string message) { Done = true; Result = message; }
        public void Fail(string message) { Done = true; Failed = true; Result = message; }
        public void Abort(string reason) { if (!Done) { Done = true; Failed = true; Result = "aborted (" + reason + ")"; } }
    }
}
