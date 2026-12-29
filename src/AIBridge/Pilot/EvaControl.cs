using System;
using System.Collections.Generic;
using System.Reflection;
using AIBridge.Api;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Puppet strings for a kerbal on EVA. The game reads the keyboard at the start of every physics step
    /// and then runs the kerbal's state machine; this slips the bridge's own "keys" in between by wrapping
    /// each state's update, so walking, the jetpack and ladders respond exactly as they do for a player.
    /// </summary>
    public sealed class EvaControl
    {
        public readonly KerbalEVA Eva;
        /// <summary>World position to walk (or swim, or bound) toward; null to stand still.</summary>
        public Vector3d? WalkTarget;
        /// <summary>Jetpack thrust direction in world axes; zero for none.</summary>
        public Vector3d Jet;
        /// <summary>+1 climbs the ladder being held, -1 goes down it.</summary>
        public int Climb;

        readonly Dictionary<KFSMState, KFSMCallback> originals = new Dictionary<KFSMState, KFSMCallback>();
        static readonly BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo packField = typeof(KerbalEVA).GetField("packTgtRPos", hidden);
        static readonly FieldInfo ladderField = typeof(KerbalEVA).GetField("ladderTgtRPos", hidden);
        static readonly FieldInfo airlockField = typeof(KerbalEVA).GetField("currentAirlockPart", hidden);
        static readonly FieldInfo ladderTriggers = typeof(KerbalEVA).GetField("currentLadderTriggers", hidden);
        static EvaControl current;

        EvaControl(KerbalEVA eva) { Eva = eva; }

        public static EvaControl For(KerbalEVA eva)
        {
            if (current != null && current.Eva == eva) return current;
            if (current != null) current.Remove();
            current = new EvaControl(eva);
            current.Install();
            return current;
        }

        public static void ReleaseAll()
        {
            if (current != null) current.Remove();
            current = null;
        }

        void Install()
        {
            foreach (FieldInfo f in typeof(KerbalEVA).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                if (f.FieldType != typeof(KFSMState)) continue;
                var state = f.GetValue(Eva) as KFSMState;
                if (state == null || originals.ContainsKey(state)) continue;
                KFSMCallback original = state.OnFixedUpdate;
                originals[state] = original;
                state.OnFixedUpdate = () => { Inject(); original?.Invoke(); };
            }
        }

        void Remove()
        {
            foreach (KeyValuePair<KFSMState, KFSMCallback> kv in originals) kv.Key.OnFixedUpdate = kv.Value;
            originals.Clear();
            Stop();
        }

        public void Stop()
        {
            WalkTarget = null;
            Jet = Vector3d.zero;
            Climb = 0;
        }

        void Inject()
        {
            if (Eva == null) return;
            try
            {
                if (WalkTarget.HasValue) Eva.SetWaypoint((Vector3)WalkTarget.Value);
                if (Jet.sqrMagnitude > 1e-6 && packField != null) packField.SetValue(Eva, (Vector3)Jet.normalized);
                if (Climb != 0 && ladderField != null) ladderField.SetValue(Eva, Eva.transform.up * Climb);
            }
            catch { }
        }

        /// <summary>The part whose hatch the kerbal is within reach of, if any.</summary>
        public Part HatchInReach => airlockField != null ? airlockField.GetValue(Eva) as Part : null;

        public bool LadderInReach
        {
            get
            {
                var list = ladderTriggers != null ? ladderTriggers.GetValue(Eva) as List<Collider> : null;
                return list != null && list.Count > 0;
            }
        }

        // FORK: cs23 -- F23: whose ladder it is
        /// <summary>Whether a ladder in reach (or held) belongs to this ship. True where it cannot be told, as before.</summary>
        public bool LadderOn(Vessel ship)
        {
            var list = ladderTriggers != null ? ladderTriggers.GetValue(Eva) as List<Collider> : null;
            if (list == null || list.Count == 0) return true;
            foreach (Collider c in list)
            {
                Part p = c != null ? FlightGlobals.GetPartUpwardsCached(c.gameObject) : null;
                if (p == null || p.vessel == null || p.vessel == ship) return true;
            }
            return false;
        }

        // FORK: R4-425 (r5) -- which PART's ladder: a craft of several crewed parts has a ladder by each hatch
        /// <summary>Whether a ladder in reach (or held) is this part's own. False where it cannot be told.</summary>
        public bool LadderOnPart(Part part)
        {
            var list = ladderTriggers != null ? ladderTriggers.GetValue(Eva) as List<Collider> : null;
            if (list == null || list.Count == 0 || part == null) return false;
            foreach (Collider c in list)
                if (c != null && FlightGlobals.GetPartUpwardsCached(c.gameObject) == part) return true;
            return false;
        }

        public string State => Eva.fsm != null && Eva.fsm.Started ? Eva.fsm.currentStateName : "starting";

#if DEV
        /// <summary>Dev probe: the active kerbal's movement tuning (public float fields); arg "name=value;..." sets some first.</summary>
        public static string DevTuning(string arg)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            KerbalEVA eva = v != null ? v.GetComponent<KerbalEVA>() : null;
            if (eva == null) return "no kerbal on EVA";
            if (!string.IsNullOrEmpty(arg))
                foreach (string kv in arg.Split(';'))
                {
                    string[] p = kv.Split('=');
                    FieldInfo f = p.Length == 2 ? typeof(KerbalEVA).GetField(p[0].Trim(), BindingFlags.Instance | BindingFlags.Public) : null;
                    if (f != null && f.FieldType == typeof(float)) f.SetValue(eva, float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture));
                }
            var sb = new System.Text.StringBuilder();
            foreach (FieldInfo f in typeof(KerbalEVA).GetFields(BindingFlags.Instance | BindingFlags.Public))
                if (f.FieldType == typeof(float) && (f.Name.Contains("bound") || f.Name.Contains("Speed") || f.Name.Contains("Gee"))) sb.Append(f.Name + "=" + f.GetValue(eva) + " ");
            sb.Append("g=" + Math.Round(Guidance.LocalGravity(v), 3) + " state=" + eva.fsm.currentStateName);
            return sb.ToString();
        }
#endif

        public bool In(params KFSMState[] states)
        {
            foreach (KFSMState s in states) if (Eva.fsm.CurrentState == s) return true;
            return false;
        }

        public bool OnGroundAndReady => In(Eva.st_idle_gr, Eva.st_idle_b_gr, Eva.st_walk_acd, Eva.st_walk_fps, Eva.st_run_acd, Eva.st_run_fps, Eva.st_bound_gr_acd, Eva.st_bound_gr_fps, Eva.st_bound_fl, Eva.st_swim_idle, Eva.st_swim_fwd, Eva.st_heading_acquire, Eva.st_land);
    }

    /// <summary>A kerbal going somewhere on foot or by jetpack, and optionally climbing back aboard at the end.</summary>
    public sealed class EvaProgram : Program
    {
        public enum Kind { Walk, Fly, Board }

        public override string Name => Mode == Kind.Board ? "boarding " + Label : (Mode == Kind.Fly ? "jetpack to " : "walking to ") + Label;

        public Kind Mode;
        public KerbalEVA Eva;
        public string Label = "the target";
        public double Lat, Lon, Radius = 1.5, MaxSpeed = 1.5;
        public bool Run = true;
        /// <summary>For flying and boarding: the part to go to (its hatch when it has one).</summary>
        public Part Goal;
        /// <summary>For flying: how far out from the goal to stop.</summary>
        public double StandOff = 0.5;
        // FORK: cs40 -- sec. 3.4, F67: upstream ends the flight on arrival and
        // nothing keeps the kerbal there; EVA 01 drifted from 1 m to 74.5 m. Flown to a named part, the kerbal keeps station
        // by it until the next movement, stop or repair, or HoldSeconds.
        /// <summary>For flying: keep station at the goal after arriving instead of ending.</summary>
        public bool Hold;
        // FORK: R4-425 (r5) -- a part was named: only that part's hatch ends the flight or takes the kerbal in. Two docked craft are
        // one vessel, and "any hatch of the ship" was the hatch the kerbal had just come out of (the ferry's, not the station's).
        /// <summary>For flying and boarding: only the goal part's own hatch counts, not any hatch of its craft.</summary>
        public bool Exact;
        public double HoldSeconds = 600;
        double holdSince = -1;

        EvaControl ctl;
        bool started, boarded, packWasOn;
        bool askedToBoard;   // FORK: R4-378 (r4) -- BoardPart was called: KSP may now be asking about the experiments
        float walkSpeedWas, boundSpeedWas;
        double startUT, bestDistance = double.MaxValue, bestUT, duty, distance, arrivedSince = -1, climbSince = -1, endSince = -1;
        string shipName = "";
#if DEV
        JObj dbg;
#endif

        // FORK: cs27 -- its kerbal and the hatch it goes to are the old craft's parts
        public override bool SurvivesRebuild(Vessel now) => false;

        public override bool SurvivesVesselChange(Vessel now)
        {
            // Boarding swaps the kerbal for the ship as the vessel being flown.
            if (Mode == Kind.Board && Goal != null && Goal.vessel == now) { boarded = true; return true; }
            return false;
        }

        void Begin(Vessel v)
        {
            started = true;
            startUT = bestUT = Planetarium.GetUniversalTime();
            ctl = EvaControl.For(Eva);
            walkSpeedWas = Eva.walkSpeed;
            boundSpeedWas = Eva.boundSpeed;
            packWasOn = Eva.JetpackDeployed;
            if (Goal != null && Goal.vessel != null) shipName = Goal.vessel.GetDisplayName();
        }

        Vector3d GoalPoint(out Vector3d outward)
        {
            if (Goal.airlock != null)
            {
                // The hatch marker's axis runs through the hull; which end is "out" differs between parts, so
                // take the end that points away from the middle of the part.
                Vector3d axis = ((Vector3d)Goal.airlock.forward).normalized;
                Vector3d fromCentre = (Vector3d)Goal.airlock.position - (Vector3d)Goal.transform.TransformPoint(Goal.CoMOffset);
                outward = Vector3d.Dot(axis, fromCentre) >= 0 ? axis : -axis;
                if (fromCentre.magnitude > 0.2 && Math.Abs(Vector3d.Dot(axis, fromCentre.normalized)) < 0.3) outward = fromCentre.normalized;
                return (Vector3d)Goal.airlock.position;
            }
            outward = ((Vector3d)Eva.transform.position - (Vector3d)Goal.transform.position).normalized;
            return (Vector3d)Goal.transform.position + outward * StandOff;
        }

        public override void Tick(Autopilot ap, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            if (boarded || (Mode == Kind.Board && Eva == null)) { Finish("aboard " + shipName); return; }
            if (Eva == null || Eva.vessel != v) { Fail("the kerbal is no longer being controlled"); return; }
            if (!started) Begin(v);
            if (Eva.isRagdoll || ctl.In(Eva.st_ragdoll, Eva.st_recover))
            {
                // A fallen kerbal only gets up when asked to move, so keep asking.
                ctl.Jet = Vector3d.zero;
                ctl.Climb = 0;
                ctl.WalkTarget = (Vector3d)Eva.transform.position + (Vector3d)Eva.transform.forward * 3.0;
                Phase = "getting back up";
                bestUT = ut;
                return;
            }
            if (holdSince < 0 && ut - startUT > 1800) { Fail("gave up after 30 minutes, " + Math.Round(distance, 1) + " m away"); return; }

            switch (Mode)
            {
                case Kind.Walk: Walk(v, ut); break;
                case Kind.Fly: Fly(v, ut, false); break;
                case Kind.Board: Board(v, ut); break;
            }
        }

        void Walk(Vessel v, double ut)
        {
            CelestialBody body = v.mainBody;
            if (Eva.OnALadder) { Fail("the kerbal is holding a ladder; let go first"); return; }
            Vector3d up = Guidance.Up(v);
            Vector3d spot = body.GetWorldSurfacePosition(Lat, Lon, v.altitude);
            Vector3d flat = Vector3d.Exclude(up, spot - v.CoMD);
            distance = flat.magnitude;
            Phase = Math.Round(distance, 1) + " m to go (" + ctl.State + ")";
            // FORK: R4-288 (r4) -- where the gravity is too low to walk (the Mun, Minmus) a kerbal bounds, and a bound in the air
            // cannot be stopped: a 1 m walk on Minmus said "arrived" 1.4 m out in mid-bound and came down 2.9 m out. Near the spot
            // the bounds are made shorter (the game's bound speed, 0.8 m/s, scaled down to 0.3 m/s at 1 m), and the walk only ends
            // once the kerbal is down again; one that came down beyond the spot bounds back.
            bool lowG = Guidance.LocalGravity(v) / 9.80665 < Eva.minWalkingGee;
            if (lowG && boundSpeedWas > 0) Eva.boundSpeed = (float)Math.Min(boundSpeedWas, Math.Max(0.25, 0.15 + 0.15 * distance));
            if (distance <= Radius)
            {
                ctl.Stop();
                if (lowG && ctl.In(Eva.st_bound_fl)) { arrivedSince = -1; Phase = "coming down from a bound " + Math.Round(distance, 1) + " m from " + Label; return; }
                if (arrivedSince < 0) arrivedSince = ut;
                if (ut - arrivedSince > 0.8 || v.srfSpeed < 0.2) Finish("arrived " + Math.Round(distance, 1) + " m from " + Label + " at latitude " + Math.Round(v.latitude, 5) + ", longitude " + Math.Round(v.longitude, 5));
                return;
            }
            arrivedSince = -1;
            if (!v.LandedOrSplashed && !ctl.OnGroundAndReady) { ctl.Stop(); Phase = "in the air, " + Math.Round(distance, 1) + " m to go"; bestUT = ut; return; }
            Eva.walkSpeed = Run ? Eva.runSpeed : walkSpeedWas;
            ctl.WalkTarget = v.CoMD + flat.normalized * Math.Max(3.0, distance);
            if (distance < bestDistance - 0.5) { bestDistance = distance; bestUT = ut; }
            if (ut - bestUT > 25) Fail("stuck " + Math.Round(distance, 1) + " m from " + Label + " (something is in the way, or the slope is too steep)");
        }

        /// <summary>Jetpack flight to the goal. Returns true when in position.</summary>
        bool Fly(Vessel v, double ut, bool forBoarding)
        {
            if (Goal == null || Goal.vessel == null) { Fail("the target is gone"); return false; }
            if (!Eva.HasJetpack) { Fail("this kerbal has no jetpack"); return false; }
            if (Eva.Fuel <= 0.0001) { Fail("the jetpack is out of propellant, " + Math.Round(distance, 1) + " m from " + Label); return false; }
            if (Eva.OnALadder) { Eva.fsm.RunEvent(Eva.On_ladderLetGo); return false; }
            if (!Eva.JetpackDeployed)
            {
                if (ctl.In(Eva.st_idle_gr, Eva.st_idle_b_gr, Eva.st_idle_fl)) Eva.ToggleJetpack();
                Phase = "starting the jetpack";
                return false;
            }

            Vector3d goal = GoalPoint(out Vector3d outward);
            Vector3d here = Eva.transform.position;
            Vector3d gap = goal - here;
            distance = gap.magnitude;
            bool surface = v.mainBody != null && (v.LandedOrSplashed || v.radarAltitude < 300 || Goal.vessel.LandedOrSplashed);
            // Speed relative to the hatch itself, so that a ship turning slowly is followed round.
            Vector3d velocity;
            Rigidbody mine = Eva.part.Rigidbody, theirs = Goal.Rigidbody;
            if (mine != null && theirs != null) velocity = (Vector3d)mine.velocity - (Vector3d)theirs.GetPointVelocity((Vector3)goal);
            else velocity = surface ? v.srf_velocity - Goal.vessel.srf_velocity : v.obt_velocity - Goal.vessel.obt_velocity;
            double power = Eva.linPower / Math.Max(0.01, v.totalMass);
            Vector3d up = Guidance.Up(v);
            double gravity = surface ? Guidance.LocalGravity(v) : 0;
            if (surface && power < gravity * 1.15) { Fail("the jetpack cannot lift a kerbal in " + Places.Name(v.mainBody) + "'s gravity; use a ladder"); return false; }

            Phase = Math.Round(distance, 1) + " m from " + Label + " at " + Math.Round(velocity.magnitude, 2) + " m/s";
            if (!forBoarding && Hold)
            {
                double toPart = ((Vector3d)Goal.transform.position - here).magnitude;
                bool inPlace = distance <= Math.Max(0.3, Radius);
                if (holdSince < 0 && inPlace && velocity.magnitude < 0.15) holdSince = ut;
                if (holdSince >= 0)
                {
                    bestUT = ut;
                    Phase = "holding " + Math.Round(toPart, 1) + " m from " + Label + " (" + Math.Round(Eva.Fuel, 2) + " units of jetpack propellant left)";
                    if (ut - holdSince > HoldSeconds) { ctl.Stop(); Finish("held " + Math.Round(toPart, 1) + " m from " + Label + " for " + Math.Round(HoldSeconds / 60) + " minutes, then let go"); return true; }
                    // Still and in place: no thrust, to spare the propellant. Otherwise the steering below nulls the drift.
                    if (inPlace && velocity.magnitude < 0.05) { ctl.Jet = Vector3d.zero; return true; }
                }
            }
            Part reach = ctl.HatchInReach;
            bool atHatch = reach != null && reach.vessel == Goal.vessel && (!Exact || reach == Goal);   // FORK: R4-425 (r5)
            if (!forBoarding && !Hold && ((distance <= Math.Max(0.3, Radius) && velocity.magnitude < 0.15) || (atHatch && velocity.magnitude < 0.3)))
            {
                ctl.Stop();
                Finish((atHatch ? "at " + (Exact ? Label : "the hatch of " + Goal.vessel.GetDisplayName()) : "holding " + Math.Round(distance, 1) + " m from " + Label) + " with " + Math.Round(Eva.Fuel, 2) + " units of jetpack propellant left"
                       + (turns > 0 ? "; went round " + roundName + " (" + turns + (turns == 1 ? " turn point)" : " turn points)") : ""));
                return true;
            }

            // A hatch can only be reached from in front of it. Coming from the side or from behind, swing
            // wide round the hull to a point out along the hatch's line, then slide onto that line and go in.
            Vector3d aim = gap;
            if (Goal.airlock != null)
            {
                Vector3d rel = here - goal;
                double front = Vector3d.Dot(rel, outward);
                Vector3d side = rel - outward * front;
                double off = side.magnitude;
                Vector3d sideDir = off > 0.05 ? side / off : Vector3d.Exclude(outward, up).normalized;
                if (front < 1.0 && distance > 1.0) aim = goal + outward * 3.0 + sideDir * Math.Max(off, 3.5) - here;
                else if (off > 0.4 + 0.3 * Math.Max(0, front)) aim = goal + outward * Math.Max(front, 2.0) - here;
            }
            Vector3d? turn = TurnPoint(here, here + aim, up, surface, ut, out string noWay);
            if (noWay != null) { ctl.Stop(); Fail(noWay); return false; }
            if (turn.HasValue)
            {
                aim = turn.Value - here;
                Phase = "going round " + roundName + ": " + Math.Round(aim.magnitude, 1) + " m to the turn point, " + Math.Round(distance, 1) + " m from " + Label + " at " + Math.Round(velocity.magnitude, 2) + " m/s";
            }
            // Towards a turn point: slow at the turn, where the next leg starts (inside the corner is the craft).
            double cap = turn.HasValue ? Math.Min(MaxSpeed, 0.3 * aim.magnitude + 0.4) : Math.Min(MaxSpeed, 0.3 * Math.Min(distance, aim.magnitude + 0.5) + 0.08);
            // FORK: cs40 -- sec. 6.0, a test flight: a jetpack bump breaks a deployed
            // panel, so the last 5 m to a part are flown at 0.3 m/s at most
            if (Hold && ((Vector3d)Goal.transform.position - here).magnitude < 5.0 + StandOff) cap = Math.Min(cap, 0.3);
            Vector3d wanted = aim.normalized * cap;
            Vector3d push = (wanted - velocity) / 1.2 + up * gravity;
            double effort = push.magnitude / power;
            // The pack is either on or off, so thrust for a share of the frames.
            duty += Math.Min(1.0, effort);
            if (duty >= 1.0 && effort > 0.03) { duty -= 1.0; ctl.Jet = push.normalized; }
            else ctl.Jet = Vector3d.zero;
#if DEV
            {
                Vector3d e = Guidance.East(v), n = Guidance.North(v);
                Func<Vector3d, string> enu = x => Math.Round(Vector3d.Dot(x, e), 2) + "," + Math.Round(Vector3d.Dot(x, n), 2) + "," + Math.Round(Vector3d.Dot(x, up), 2);
                dbg = new JObj().Add("gap_enu", enu(gap)).Add("outward_enu", enu(outward)).Add("aim_enu", enu(aim)).Add("push_enu", enu(push))
                    .Add("vel_enu", enu(velocity)).Add("effort", Math.Round(effort, 3)).Add("power", Math.Round(power, 3)).Add("gravity", Math.Round(gravity, 3))
                    .Add("pack_on", Eva.JetpackDeployed).Add("airlock", Goal.airlock != null ? Goal.airlock.name : "none").Add("goal_part", Goal.partInfo.name)
                    .Add("hatch_in_reach", ctl.HatchInReach != null ? ctl.HatchInReach.partInfo.name + "@" + ctl.HatchInReach.vessel.GetDisplayName() : "none");
            }
#endif

            if (distance < bestDistance - 0.2) { bestDistance = distance; bestUT = ut; }
            if (ut - bestUT > 120) { Fail("not getting closer than " + Math.Round(bestDistance, 1) + " m to " + Label + " (something is in the way of the hatch)"); return false; }
            return distance < 0.8;
        }

        // FORK: R4-327 (r4) -- the only detour above is at the target's hatch; nothing kept the kerbal from flying into the
        // craft it LEAVES. Leaving a station's hatch for a ferry on the far side, the kerbal pushed against the hull 1 m from
        // the hatch for half a minute with the jetpack burning. Now, while the straight way to the next aim point runs through
        // a part (of any craft but the kerbal's goal part itself), the kerbal flies to a turn point first: the shortest
        // two-leg way of the 182 tried (26 directions round the line x 7 distances up to 25 m) along which a 0.5 m sphere
        // passes clear of every part; never back into the hull the kerbal is next to; on the ground also clear of the
        // terrain and never lower. The turn point moves with the craft it goes round, and the straight way is tried again
        // every second.
        const float ClearRadius = 0.5f;
        static readonly double[] TurnDistances = { 2.5, 4, 6, 9, 13, 18, 25 };
        Vessel turnRef;
        Vector3 turnLocal;
        double nextRoute = -1;
        int turns;
        string roundName = "";

        Vector3d? TurnPoint(Vector3d here, Vector3d target, Vector3d up, bool surface, double ut, out string noWay)
        {
            noWay = null;
            if (turnRef != null && (turnRef.rootPart == null || !turnRef.loaded)) turnRef = null;
            Vector3d? turn = null;
            if (turnRef != null)
            {
                turn = (Vector3d)turnRef.rootPart.transform.TransformPoint(turnLocal);
                if ((turn.Value - here).magnitude < 1.0) { turn = null; turnRef = null; nextRoute = -1; bestUT = ut; }
            }
            if (ut < nextRoute) return turn;
            nextRoute = ut + 1.0;
            if ((target - here).magnitude < 2.5 || !Blocked(here, target, 1.5, false, out Part by, out RaycastHit first)) { turnRef = null; return null; }
            if (turn.HasValue && !Blocked(here, turn.Value, 0, surface, out _, out _)) return turn;
            string what = by != null && by.vessel != null ? by.vessel.GetDisplayName() : "the ground";
            if (turns >= 8) { noWay = "went round " + what + " " + turns + " times and the way to " + Label + " is still blocked; stopped to spare the jetpack propellant"; return null; }
            Vector3d f = (target - here).normalized;
            Vector3d s1 = Vector3d.Cross(f, up);
            if (s1.magnitude < 0.1) s1 = Vector3d.Cross(f, Math.Abs(f.x) < 0.9 ? new Vector3d(1, 0, 0) : new Vector3d(0, 1, 0));
            s1 = s1.normalized;
            Vector3d s2 = Vector3d.Cross(f, s1);
            Vector3d hull = (Vector3d)first.normal;
            bool atHull = first.distance < 2.0f;
            double best = double.MaxValue;
            Vector3d pick = Vector3d.zero;
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                    for (int c = -1; c <= 1; c++)
                    {
                        if (a == 0 && b == 0 && c == 0) continue;
                        Vector3d dir = (f * a + s1 * b + s2 * c).normalized;
                        if (surface && Vector3d.Dot(dir, up) < -0.05) continue;
                        if (atHull && Vector3d.Dot(dir, hull) < -0.1) continue;
                        foreach (double d in TurnDistances)
                        {
                            Vector3d w = here + dir * d;
                            double cost = d + (target - w).magnitude;
                            if (cost >= best) continue;
                            // Blocked this far out along a direction is blocked farther out too.
                            if (Blocked(here, w, 0, surface, out _, out _)) break;
                            if (Blocked(w, target, 1.5, surface, out _, out _)) continue;
                            best = cost;
                            pick = w;
                        }
                    }
            if (best == double.MaxValue)
            {
                noWay = "the straight way to " + Label + " runs through " + what + " and no clear way round it was found within " + TurnDistances[TurnDistances.Length - 1]
                        + " m; dock and move the crew inside, or start from a hatch with a clear line";
                return null;
            }
#if DEV
            Debug.Log("[AIBridge] R4-327 turn: blocked by " + (by != null ? by.partInfo.name + "@" + by.vessel.GetDisplayName() : "ground") + " collider " + (first.collider != null ? first.collider.name : "?")
                      + " at " + first.distance.ToString("F2") + " m of " + (target - here).magnitude.ToString("F2") + ", hit-from-kerbal " + ((Vector3d)first.point - here).magnitude.ToString("F2")
                      + " m, normal.dir " + Vector3d.Dot((Vector3d)first.normal, f).ToString("F2") + "; turn " + (pick - here).magnitude.ToString("F2") + " m, dir.f " + Vector3d.Dot((pick - here).normalized, f).ToString("F2")
                      + ", cost " + best.ToString("F1") + ", on ladder " + Eva.OnALadder + ", state " + ctl.State);
#endif
            Vessel frame = by != null && by.vessel != null && by.vessel.rootPart != null ? by.vessel : Goal.vessel;
            turnRef = frame;
            turnLocal = frame.rootPart.transform.InverseTransformPoint((Vector3)pick);
            turns++;
            roundName = what;
            return pick;
        }

        /// <summary>Whether a 0.5 m sphere from one point to the other (less the last skipEnd metres) meets a part other than
        /// the kerbal's own and the goal part; with terrain, the ground too. The first thing met comes back.</summary>
        bool Blocked(Vector3d from, Vector3d to, double skipEnd, bool terrain, out Part by, out RaycastHit first)
        {
            by = null;
            first = default(RaycastHit);
            Vector3d d = to - from;
            double len = d.magnitude - skipEnd;
            if (len <= 0.05) return false;
            Vector3 dir = (Vector3)(d / d.magnitude);
            bool blocked = false;
            float nearest = float.MaxValue;
            for (int pass = 0; pass < 2; pass++)
            {
                // A thin ray first: the sphere does not see a hull it already overlaps at the start (a kerbal next to the hatch).
                RaycastHit[] hits = pass == 0 ? Physics.RaycastAll((Vector3)from, dir, (float)len, ~0, QueryTriggerInteraction.Ignore)
                                              : Physics.SphereCastAll((Vector3)from, ClearRadius, dir, (float)len, ~0, QueryTriggerInteraction.Ignore);
                foreach (RaycastHit h in hits)
                {
                    if (h.collider == null || h.distance >= nearest) continue;
                    if (pass == 1 && h.distance <= 0f) continue;
                    // Within the first metre, a hull the sphere only brushes (the tank under the hatch the kerbal leaves)
                    // is slid past, not flown into; only a surface facing the way of travel stops the kerbal there.
                    if (pass == 1 && h.distance < 1.0f && Vector3.Dot(h.normal, dir) > -0.3f) continue;
                    Part p = FlightGlobals.GetPartUpwardsCached(h.collider.gameObject);
                    if (p == null)
                    {
                        if (!terrain || h.collider.gameObject.layer != 15) continue;
                    }
                    else if (p.vessel == null || p.vessel == Eva.vessel || p == Goal) continue;
                    blocked = true;
                    nearest = h.distance;
                    by = p;
                    first = h;
                }
            }
            return blocked;
        }

        void Board(Vessel v, double ut)
        {
            if (Goal == null || Goal.vessel == null) { Fail("the ship is gone"); return; }
            // FORK: R4-378 (r4) -- the part cannot store an experiment the kerbal carries (it already holds one of
            // the same subject): KSP asks first and the kerbal stays outside. Stop here and say so; trying again
            // only opens the question again (and a kerbal left to drift used up its jetpack in a test).
            if (askedToBoard)
            {
                string question = DialogApi.BoardingQuestion();
                if (question != null)
                {
                    ctl.Stop();
                    Fail("KSP asks before " + Eva.vessel.vesselName + " boards: " + question + ". The part already holds an experiment of the same subject as one the kerbal carries, so it cannot take that one. "
                        + "To board and LOSE the kerbal's copy: ksp_ui action=click_dialog label=\"Board Anyway\". To keep it: press the other button, then store or transfer the data first (or take it to another part), and board again. "
                        + "The kerbal waits at the hatch; the question stays open until it is answered");
                    return;
                }
            }
            Part hatch = ctl.HatchInReach;
            // FORK: R4-425 (r5) -- with a part named (Exact), only that part's hatch
            if (hatch != null && hatch.vessel == Goal.vessel && (!Exact || hatch == Goal) && hatch.protoModuleCrew.Count < hatch.CrewCapacity)
            {
                // At a hatch of the right ship: get in. (Any part of it with a free seat will do, unless one was named.)
                ctl.Stop();
                Goal = hatch;
                if (ctl.In(Eva.st_idle_fl, Eva.st_idle_gr, Eva.st_idle_b_gr, Eva.st_ladder_idle, Eva.st_swim_idle))
                {
                    Phase = "climbing in";
                    Eva.BoardPart(hatch);
                    askedToBoard = true;   // FORK: R4-378 (r4)
                }
                else Phase = "at the hatch (" + ctl.State + ")";
                return;
            }

            // Holding a ladder: climb it to the hatch.
            // FORK: cs23 -- F23: only this ship's ladder
            // leads to its hatch; another ship's, as the one the kerbal came out on, is let go of below
            // FORK: R4-425 (r5) -- with a part named, a ladder of another PART of the same craft is as good as another ship's:
            // climbing it leads to the wrong hatch (the kerbal held the pod's ladder for two minutes, 10 m from the named cabin)
            bool othersLadder = Eva.OnALadder && (!ctl.LadderOn(Goal.vessel) || (Exact && !ctl.LadderOnPart(Goal)));
            if (Eva.OnALadder && !othersLadder)
            {
                if (climbSince < 0) climbSince = ut;
                Vector3d toHatch = Goal.airlock != null ? (Vector3d)Goal.airlock.position - (Vector3d)Eva.transform.position : Vector3d.zero;
                ctl.WalkTarget = null;
                ctl.Jet = Vector3d.zero;
                ctl.Climb = Vector3d.Dot(toHatch, Eva.transform.up) >= 0 ? 1 : -1;
                distance = toHatch.magnitude;
                Phase = "on the ladder, " + Math.Round(distance, 1) + " m from the hatch";
                // At the end of the rungs with the hatch still out of reach, more climbing will not help.
                if (ctl.In(Eva.st_ladder_end_reached)) { if (endSince < 0) endSince = ut; } else endSince = -1;
                if (endSince >= 0 && ut - endSince > 4) Fail("the ladder ends " + Math.Round(distance, 1) + " m short of the hatch; the ship needs a longer ladder (or one more rung next to the hatch)");
                else if (ut - climbSince > 120) Fail("the ladder does not lead to a hatch with a free seat");
                return;
            }
            climbSince = -1;
            ctl.Climb = 0;

            bool surface = v.LandedOrSplashed || v.radarAltitude < 50;
            double power = Eva.linPower / Math.Max(0.01, v.totalMass);
            bool canFly = Eva.HasJetpack && Eva.Fuel > 0.001 && (!surface || power > Guidance.LocalGravity(v) * 1.15);
            if (canFly) { ctl.WalkTarget = null; Fly(v, ut, true); return; }

            // Too heavy to fly: walk under the hatch and take any ladder that comes within reach.
            // FORK: cs23 -- F23: let go of another ship's
            // ladder and walk; take only this ship's
            if (othersLadder) { ctl.Stop(); Eva.fsm.RunEvent(Eva.On_ladderLetGo); Phase = "letting go of another ship's ladder"; return; }
            if (ctl.LadderInReach && ctl.LadderOn(Goal.vessel) && (!Exact || ctl.LadderOnPart(Goal)) && ctl.In(Eva.st_idle_gr, Eva.st_idle_b_gr, Eva.st_idle_fl, Eva.st_swim_idle, Eva.st_walk_acd, Eva.st_run_acd))
            {
                ctl.Stop();
                Eva.fsm.RunEvent(Eva.On_ladderGrabStart);
                Phase = "taking hold of the ladder";
                return;
            }
            Vector3d up = Guidance.Up(v);
            Vector3d goal = Goal.airlock != null ? (Vector3d)Goal.airlock.position : (Vector3d)Goal.transform.position;
            Vector3d flat = Vector3d.Exclude(up, goal - (Vector3d)Eva.transform.position);
            distance = flat.magnitude;
            double climb = Vector3d.Dot(goal - (Vector3d)Eva.transform.position, up);
            Phase = "walking to " + shipName + ", " + Math.Round(distance, 1) + " m to go";
            Eva.walkSpeed = Run && distance > 4 ? Eva.runSpeed : walkSpeedWas;
            ctl.WalkTarget = distance > 0.3 ? (Vector3d)Eva.transform.position + flat.normalized * 3.0 : (Vector3d?)null;
            if (distance < bestDistance - 0.3) { bestDistance = distance; bestUT = ut; }
            if (ut - bestUT > 20)
                Fail(distance < 2.5 ? "the hatch is " + Math.Round(climb, 1) + " m overhead with no ladder in reach, and the jetpack cannot lift a kerbal here" : "stuck " + Math.Round(distance, 1) + " m from " + shipName);
        }

        public override JObj Detail()
        {
            JObj d = new JObj().Add("distance_m", Math.Round(distance, 2)).Add("state", ctl != null ? ctl.State : "starting");
#if DEV
            if (dbg != null) d.Add("dbg", dbg);
#endif
            if (Hold && Goal != null && Eva != null) d.Add("distance_to_part_m", Math.Round(((Vector3d)Goal.transform.position - (Vector3d)Eva.transform.position).magnitude, 2)).Add("holding", holdSince >= 0);
            if (turns > 0) d.Add("turn_points", turns).Add("going_round", turnRef != null ? roundName : "no (straight on)");
            return d;
        }

        public override void OnEnd(Autopilot ap)
        {
            if (ctl != null) ctl.Stop();
            if (Eva != null) Eva.walkSpeed = walkSpeedWas > 0 ? walkSpeedWas : Eva.walkSpeed;
            if (Eva != null && boundSpeedWas > 0) Eva.boundSpeed = boundSpeedWas;
        }
    }
}
