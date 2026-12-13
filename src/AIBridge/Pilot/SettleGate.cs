using System;
using AIBridge.Api;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: cs72 (r4) -- the settle gate: a powered start from rest waits until the craft has settled. On a server a lander's hop
    /// was started 7.7 s after a craft switch, two scene loads and LunaMultiplayer clock jumps of 10-16 s, still flickering between
    /// sub-orbital and landed on its legs; it came down 491 m off and tipped over. The crew's hand rule since (in step, 30 s after
    /// any scene load, switch or clock jump, two quiet reads) is now the bridge's own, before the first throttle of ksp_ascent,
    /// ksp_execute_node, ksp_land, ksp_fly takeoff and a flight plan's control step that opens the throttle.
    ///
    /// What it waits for depends on where the craft is:
    ///   at rest (landed): 30 s of physics since the last scene load, craft switch, coming off rails or clock jump (10 s offline), two
    ///     quiet reads a second apart (under 0.1 m/s, turning under 0.02 rad/s, the attitude moved under 0.5 deg; 0.05 and 2 deg while
    ///     an attitude hold or SAS pushes it), and in multiplayer the game in step: a forced sync of the clock that is pending is let
    ///     in (the bridge's own veto on a jump while a program or plan runs is lifted while the gate waits, the throttle shut), and
    ///     the count starts again after it;
    ///   afloat: the same, without the quiet reads (it bobs);
    ///   in a stable orbit or on the pad (prelaunch): 5 s since the last of those, and the pending sync let in the same way unless
    ///     the bridge's other reasons hold it (a node or a wait inside the jump: then it is said and not waited for);
    ///   in the air, on a sub-orbital path or leaving the sphere: nothing (a falling craft is never held back).
    /// It gives up after 120 s of real time: a craft still not quiet fails the start; one that is quiet starts, with a note.
    /// settle=false on the command skips it.
    /// </summary>
    public sealed class SettleGate
    {
        // ------------------------------------------------------------------ the watch: what last shook the craft

        static GameScenes scene = GameScenes.LOADING;
        static Guid vesselId = Guid.Empty;
        static bool wasPacked = true;
        static double lastUT = double.NaN;
        static float lastRate = 1f, warpSettledAt;
        static double settledS;
        static string lastShake = "the game's start";

        /// <summary>Physics seconds since the last scene load, craft switch, unpack or clock jump.</summary>
        public static double SettledS => settledS;
        /// <summary>What it was.</summary>
        public static string LastShake => lastShake;

        static void Shake(string what) { settledS = 0; lastShake = what; }

        /// <summary>Each physics frame (Autopilot.FixedTick).</summary>
        public static void Watch()
        {
            if (HighLogic.LoadedScene != scene) { scene = HighLogic.LoadedScene; Shake("a scene load"); }
            if (scene != GameScenes.FLIGHT || !FlightGlobals.ready || SceneWatch.Loading || Planetarium.fetch == null)
            {
                if (scene == GameScenes.FLIGHT) Shake("a scene load");
                lastUT = double.NaN;
                return;
            }
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) { lastUT = double.NaN; return; }
            if (v.id != vesselId) { vesselId = v.id; Shake("a switch to " + v.vesselName); }
            double ut = Planetarium.GetUniversalTime();
            if (v.packed) { wasPacked = true; lastUT = ut; return; }
            if (wasPacked) { wasPacked = false; Shake("the craft coming off rails"); }
            // (a clock jump: as the multiplayer watch counts it, any warp and the half second after it left out)
            float rate = TimeWarp.fetch != null ? TimeWarp.CurrentRate : 1f;
            float real = Time.realtimeSinceStartup;
            if (rate > 1.01f || lastRate > 1.01f) warpSettledAt = real + 0.5f;
            lastRate = rate;
            double was = lastUT;
            lastUT = ut;
            if (!double.IsNaN(was) && rate <= 1.01f && real >= warpSettledAt)
            {
                double jump = (ut - was) - Time.fixedDeltaTime;
                if (Math.Abs(jump) >= 2.0) { Shake("a clock jump of " + (jump > 0 ? "+" : "") + Math.Round(jump, 1) + " s"); return; }
            }
            settledS += Time.fixedDeltaTime;
        }

        /// <summary>One line for ksp_status in flight: how long the craft has been settled, and what a powered start would wait for.</summary>
        public static string StatusLine(Vessel v)
        {
            if (v == null) return null;
            string since = Math.Round(settledS) + " s since " + lastShake;
            SettleGate probe = For(v);
            if (probe == null) return since + " (in flight: a powered start is not held back)";
            double left = Math.Max(0, probe.NeedS - settledS);
            return since + "; a powered start " + probe.Where + " waits for " + Math.Round(probe.NeedS) + " s of it"
                + (left > 0 ? " (" + Math.Round(left) + " s more)" : " (met)") + (probe.Quiet ? " and two quiet reads" : "")
                + (Multiplayer.Connected ? ", and the game in step" : "");
        }

        // ------------------------------------------------------------------ the gate

        /// <summary>The gate waiting now, if any: while it does, the bridge lets a pending forced sync in (Multiplayer.Veto).</summary>
        static SettleGate current;
        public static bool LetsSyncIn => current != null && !current.Done && Time.realtimeSinceStartup - current.touched < 3f;

        public const double LimitS = 120;
        public readonly string Where;
        public readonly double NeedS;
        public readonly bool Quiet;
        public bool Done { get; private set; }
        public bool Passed { get; private set; }
        public string Failed { get; private set; }
        public string WaitingFor { get; private set; }
        /// <summary>What it waited for, once passed.</summary>
        public string Summary { get; private set; }

        readonly float started;
        float touched, nextRead, syncSeenAt = -1f;
        int quietReads;
        Quaternion lastAttitude;
        bool haveRead, syncGivenUp, syncWasPending, syncApplied;
        string syncNote, moving;

        SettleGate(string where, double needS, bool quiet)
        {
            Where = where; NeedS = needS; Quiet = quiet;
            started = touched = Time.realtimeSinceStartup;
        }

        /// <summary>The gate for a powered start of this craft now, or null when none is needed (in the air, falling).</summary>
        public static SettleGate For(Vessel v)
        {
            if (v == null) return null;
            switch (v.situation)
            {
                case Vessel.Situations.LANDED:
                    return new SettleGate("at rest", Multiplayer.Connected ? 30 : 10, true);
                case Vessel.Situations.SPLASHED:
                    // (a craft afloat bobs: no quiet reads there)
                    return new SettleGate("afloat", Multiplayer.Connected ? 30 : 10, false);
                case Vessel.Situations.PRELAUNCH:
                    return new SettleGate("on the pad", 5, false);
                case Vessel.Situations.ORBITING:
                    // (an orbit that dips into the air is a way down: not held back)
                    if (v.mainBody != null && v.mainBody.atmosphere && v.orbit != null && v.orbit.PeA < v.mainBody.atmosphereDepth) return null;
                    return new SettleGate("in orbit", 5, false);
                default:
                    return null;
            }
        }

        /// <summary>Start waiting: this gate is the one that lets the sync in.</summary>
        public SettleGate Begin()
        {
            current = this;
            return this;
        }

        /// <summary>The owner is still there though the gate cannot step (the craft on rails).</summary>
        public void Touch() { touched = Time.realtimeSinceStartup; }

        public void End()
        {
            Done = true;
            if (current == this) current = null;
        }

        /// <summary>For a command asked directly (not waiting): what is not met yet besides the quiet reads, or null.</summary>
        public string NotYet()
        {
            if (settledS < NeedS) return Math.Round(settledS) + " of " + Math.Round(NeedS) + " s " + Where + " since " + lastShake + ": " + Math.Ceiling(NeedS - settledS) + " s more";
            if (Multiplayer.ForcedSyncPending(out string because) && Multiplayer.SettleSyncBlocked() == null)
                return "a forced sync of the clock is pending" + (because != null ? " (LunaMultiplayer waits: " + because + ")" : "") + "; it applies by itself while the craft is parked and nothing runs";
            return null;
        }

        /// <summary>One step; true once the craft is settled. A failure sets Failed (and Done).</summary>
        public bool Tick(Vessel v)
        {
            if (Done) return Passed;
            float real = Time.realtimeSinceStartup;
            touched = real;
            if (current != this) current = this;
            if (v == null) return false;
            // ---- quiet: a read a second
            if (Quiet && real >= nextRead)
            {
                nextRead = real + 1f;
                Quaternion att = v.ReferenceTransform != null ? v.ReferenceTransform.rotation : Quaternion.identity;
                double turned = haveRead ? Quaternion.Angle(lastAttitude, att) : 999;
                double spin = v.angularVelocity.magnitude;
                // (an attitude hold or SAS set before the throttle, as a hop plan does, pushes a craft on its legs a little: its turning is
                // allowed more there; its speed over the ground is not)
                bool held = (Autopilot.I != null && Autopilot.I.Mode != AttitudeMode.Off) || (v.ActionGroups != null && v.ActionGroups[KSPActionGroup.SAS]);
                bool quiet = v.srfSpeed < 0.1 && spin < (held ? 0.05 : 0.02) && turned < (held ? 2.0 : 0.5) && v.LandedOrSplashed;
                quietReads = quiet ? quietReads + 1 : 0;
                lastAttitude = att;
                haveRead = true;
                moving = quiet || turned >= 999 ? null : "settling: the craft moves (" + Math.Round(v.srfSpeed, 2) + " m/s, turning " + Math.Round(spin, 3) + " rad/s, "
                    + Math.Round(turned, 2) + " deg in the last second" + (v.LandedOrSplashed ? "" : ", off the ground") + ")";
            }
            // ---- in step: a pending forced sync let in while the craft is parked
            string syncWait = null;
            if (Multiplayer.Connected && !syncGivenUp)
            {
                if (Multiplayer.ForcedSyncPending(out string because))
                {
                    if (syncSeenAt < 0) syncSeenAt = real;
                    syncWasPending = true;
                    string blocked = Multiplayer.SettleSyncBlocked();
                    if (blocked != null) { syncGivenUp = true; syncNote = "a forced sync of the clock is pending but held: " + blocked + "; it comes after the program"; }
                    else if (real - syncSeenAt > 25f) { syncGivenUp = true; syncNote = "a forced sync of the clock stayed pending for 25 s" + (because != null ? " (LunaMultiplayer: " + because + ")" : "") + "; it comes after the program"; }
                    else { syncWait = "settling: a forced sync of the clock is pending, let in while the craft is parked" + (because != null ? " (LunaMultiplayer waits: " + because + ")" : ""); }
                }
                else
                {
                    syncSeenAt = -1f;
                    if (syncWasPending) { syncWasPending = false; syncApplied = true; }
                    double behind = Multiplayer.BehindByS();
                    if (!double.IsNaN(behind) && behind >= 5 && syncNote == null) syncNote = "this game is " + Math.Round(behind) + " s behind another player, and no sync was ordered";
                }
            }
            bool timeOk = settledS >= NeedS;
            bool quietOk = !Quiet || quietReads >= 2;
            if (syncWait == null && timeOk && quietOk) return Pass(null);
            WaitingFor = syncWait ?? (!timeOk ? "settling: " + Math.Round(settledS) + " of " + Math.Round(NeedS) + " s since " + lastShake + (moving != null ? "; " + moving.Substring(10) : "")
                : moving ?? "settling: two quiet reads a second apart (" + quietReads + " of 2)");
            if (real - started > LimitS)
            {
                if (!quietOk)
                {
                    Failed = "not started: the craft did not settle in " + LimitS + " s (" + (WaitingFor ?? "moving") + "). Stop what moves it (brakes, the slope), or give settle=false to start anyway.";
                    End();
                    return false;
                }
                return Pass("started after the " + LimitS + " s limit, still " + WaitingFor.Substring(10));
            }
            return false;
        }

        bool Pass(string note)
        {
            Passed = true;
            float waited = Time.realtimeSinceStartup - started;
            Summary = "settled " + Where + (waited >= 0.5f ? " after waiting " + Math.Round(waited) + " s" : "") + " (" + Math.Round(settledS) + " s since " + lastShake
                + (Quiet ? ", two quiet reads" : "") + (syncApplied ? ", after a pending clock sync was let in" : "") + ")"
                + (syncNote != null ? "; " + syncNote : "") + (note != null ? "; " + note : "");
            WaitingFor = null;
            End();
            return true;
        }
    }
}
