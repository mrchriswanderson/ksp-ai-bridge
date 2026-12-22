using System;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>Reference directions and angles used by both the autopilot and the telemetry reports.</summary>
    public static class Guidance
    {
        public const double G0 = 9.80665;

        public static Vector3d Up(Vessel v) => (v.CoMD - v.mainBody.position).normalized;

        /// <summary>
        /// FORK: R4-281 (r4) -- the way the craft's engines push it (a unit vector): the thrust-weighted sum of each nozzle's push
        /// (against its exhaust, -thrustTransform.forward) over the ignited engines, else the engines the next stage fires, else all
        /// the engines aboard; with no engine (or engines that cancel out), the control point's nose, else the root part's. A
        /// lander stands upright when this points up, whatever way its root part faces: an inverted build (the root core facing
        /// against the engines, "Control from Here" moved to a port) read "180 deg from upright" against the root part.
        /// source says which: "ignited engines", "next stage's engines", "all engines", "control point", "root part".
        /// </summary>
        public static Vector3d ThrustAxis(Vessel v, out string source)
        {
            Vector3d ignited = Vector3d.zero, next = Vector3d.zero, all = Vector3d.zero;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.isEnabled || e.thrustTransforms == null || e.thrustTransforms.Count == 0) continue;
                    double thrust = e.maxThrust * (e.thrustPercentage / 100.0);
                    if (thrust <= 0) continue;
                    Vector3d push = Vector3d.zero;
                    bool shares = e.thrustTransformMultipliers != null && e.thrustTransformMultipliers.Count == e.thrustTransforms.Count;
                    for (int i = 0; i < e.thrustTransforms.Count; i++)
                    {
                        Transform t = e.thrustTransforms[i];
                        if (t == null) continue;
                        push -= (Vector3d)t.forward * (shares ? e.thrustTransformMultipliers[i] : 1.0 / e.thrustTransforms.Count);
                    }
                    push *= thrust;
                    all += push;
                    if (e.EngineIgnited) ignited += push;
                    else if (p.inverseStage == v.currentStage - 1) next += push;
                }
            const double some = 1e-3;
            if (ignited.magnitude > some) { source = "ignited engines"; return ignited.normalized; }
            if (next.magnitude > some) { source = "next stage's engines"; return next.normalized; }
            if (all.magnitude > some) { source = "all engines"; return all.normalized; }
            if (v.ReferenceTransform != null) { source = "control point"; return ((Vector3d)v.ReferenceTransform.up).normalized; }
            source = "root part";
            return ((Vector3d)v.transform.up).normalized;
        }

        public static Vector3d ThrustAxis(Vessel v) => ThrustAxis(v, out string _);

        /// <summary>
        /// FORK: R4-281 (r4) -- programs steer the control point's nose; when the engines that will burn (ignited, else the next
        /// stage's) push far from it, a burn pointed by the nose pushes the wrong way (an inverted lander's de-orbit burn pushed
        /// pro-grade and left it escaping). The refusal text for an angle over 30 deg, else null. No engines to judge by: null.
        /// </summary>
        public static string ThrustAgainstNose(Vessel v, string what)
        {
            if (v.ReferenceTransform == null) return null;
            Vector3d axis = ThrustAxis(v, out string source);
            if (source != "ignited engines" && source != "next stage's engines") return null;
            double off = Vector3d.Angle(axis, (Vector3d)v.ReferenceTransform.up);
            if (off <= 30) return null;
            Part from = v.GetReferenceTransformPart();
            return "The " + source + " push " + Math.Round(off) + "° away from the nose of the part the craft is controlled from ("
                + (from != null ? from.partInfo.title : "unknown") + "): " + what + " points that nose, so the engines would push "
                + (off > 150 ? "the opposite way" : "far off the course") + ". Nothing was done. Make a part that faces the way the"
                + " engines push the control point (a docking port or command part: ksp_part_action action=do do=\"Control from Here\"),"
                + " check that pitch and heading changed, then start again.";
        }

        public static Vector3d North(Vessel v)
        {
            Vector3d up = Up(v);
            Vector3d pole = v.mainBody.position + (Vector3d)v.mainBody.transform.up * v.mainBody.Radius;
            return Vector3d.Exclude(up, pole - v.CoMD).normalized;
        }

        public static Vector3d East(Vessel v)
        {
            Vector3d spin = v.mainBody.getRFrmVel(v.CoMD);
            Vector3d up = Up(v);
            if (spin.sqrMagnitude > 1e-6) return Vector3d.Exclude(up, spin).normalized;
            return Vector3d.Cross(up, North(v)).normalized;
        }

        public static Vector3d FromPitchHeading(Vessel v, double pitchDeg, double headingDeg)
        {
            double p = pitchDeg * Math.PI / 180.0, h = headingDeg * Math.PI / 180.0;
            return (Math.Cos(p) * (Math.Cos(h) * North(v) + Math.Sin(h) * East(v)) + Math.Sin(p) * Up(v)).normalized;
        }

        public static Vector3d RadialOut(Vessel v)
        {
            Vector3d r = Vector3d.Exclude(v.obt_velocity, Up(v));
            return r.sqrMagnitude > 1e-9 ? r.normalized : Up(v);
        }

        public static Vector3d OrbitNormal(Vessel v) => -Vector3d.Cross(RadialOut(v), v.obt_velocity.normalized);

        /// <summary>World direction the nose should point for the autopilot's current mode; zero when undefined.</summary>
        public static Vector3d Direction(Vessel v, Autopilot ap)
        {
            switch (ap.Mode)
            {
                case AttitudeMode.Prograde: return v.obt_velocity.normalized;
                case AttitudeMode.Retrograde: return -v.obt_velocity.normalized;
                case AttitudeMode.Normal: return OrbitNormal(v);
                case AttitudeMode.AntiNormal: return -OrbitNormal(v);
                case AttitudeMode.RadialOut: return RadialOut(v);
                case AttitudeMode.RadialIn: return -RadialOut(v);
                case AttitudeMode.Up: return Up(v);
                case AttitudeMode.SurfacePrograde: return v.srfSpeed > 0.5 ? v.srf_velocity.normalized : Up(v);
                case AttitudeMode.SurfaceRetrograde: return v.srfSpeed > 0.5 ? -v.srf_velocity.normalized : Up(v);
                case AttitudeMode.PitchHeading: return FromPitchHeading(v, ap.Pitch, ap.Heading);
                case AttitudeMode.AngleOfAttack: return WingedFlight.FromAngleOfAttack(v, ap.Aoa, ap.RollTarget ?? 0);  // FORK: cs32 -- the re-entry hold
                case AttitudeMode.Fixed: return ap.FixedDirection;
                case AttitudeMode.Target:
                case AttitudeMode.AntiTarget:
                {
                    ITargetable t = v.targetObject;
                    if (t == null || t.GetTransform() == null) return Vector3d.zero;
                    Vector3d d = ((Vector3d)t.GetTransform().position - v.CoMD).normalized;
                    return ap.Mode == AttitudeMode.Target ? d : -d;
                }
                case AttitudeMode.TargetPrograde:
                case AttitudeMode.TargetRetrograde:
                {
                    ITargetable t = v.targetObject;
                    if (t == null) return Vector3d.zero;
                    Vector3d rel = v.obt_velocity - t.GetObtVelocity();
                    if (rel.sqrMagnitude < 1e-4) return Vector3d.zero;
                    return ap.Mode == AttitudeMode.TargetPrograde ? rel.normalized : -rel.normalized;
                }
                case AttitudeMode.Maneuver:
                {
                    PatchedConicSolver solver = v.patchedConicSolver;
                    if (solver == null || solver.maneuverNodes.Count == 0) return Vector3d.zero;
                    Vector3d burn = solver.maneuverNodes[0].GetBurnVector(v.orbit);
                    return burn.sqrMagnitude > 1e-6 ? burn.normalized : Vector3d.zero;
                }
                default: return Vector3d.zero;
            }
        }

        /// <summary>Navball angles: pitch above the horizon, compass heading, roll.</summary>
        public static void Attitude(Vessel v, out double pitch, out double heading, out double roll)
        {
            Quaternion surface = Quaternion.LookRotation((Vector3)North(v), (Vector3)Up(v));
            Quaternion rel = Quaternion.Inverse(Quaternion.Euler(90f, 0f, 0f) * Quaternion.Inverse(v.ReferenceTransform.rotation) * surface);
            Vector3 e = rel.eulerAngles;
            heading = e.y;
            pitch = e.x > 180f ? 360f - e.x : -e.x;
            roll = e.z > 180f ? e.z - 360f : e.z;
        }

        public static double LocalGravity(Vessel v)
        {
            double r = (v.CoMD - v.mainBody.position).magnitude;
            return v.mainBody.gravParameter / (r * r);
        }

        /// <summary>
        /// FORK: R4-163 (r4) -- the propellant an engine can draw none of, by its display name, or null when it can draw all it needs.
        /// Charge and air are left to their own checks (R4-174's power check; an intake's air comes and goes with speed).
        /// A contract's Run Test on a carried engine with no fuel left ignites it: the game flames it out only once the throttle asks.
        /// </summary>
        public static string DryPropellant(ModuleEngines e)
        {
            if (e == null || e.part == null || e.propellants == null) return null;
            foreach (Propellant pr in e.propellants)
            {
                if (pr == null || pr.ignoreForIsp || pr.name == "ElectricCharge" || pr.name == "IntakeAir" || pr.name == "IntakeAtm") continue;
                e.part.GetConnectedResourceTotals(pr.id, pr.GetFlowMode(), out double amount, out double _, true);
                if (amount <= 1e-6) return string.IsNullOrEmpty(pr.displayName) ? pr.name : pr.displayName;
            }
            return null;
        }

        /// <summary>Thrust the currently ignited engines produce at full throttle here, and their combined Isp.</summary>
        public static void EngineStats(Vessel v, out double maxThrust, out double currentThrust, out double isp, out int burning, out int flamedOut) =>
            EngineStats(v, out maxThrust, out currentThrust, out isp, out burning, out flamedOut, out int _);

        /// <summary>The same, with the ignited engines left out because they can reach none of a propellant (R4-163) counted in dry.</summary>
        public static void EngineStats(Vessel v, out double maxThrust, out double currentThrust, out double isp, out int burning, out int flamedOut, out int dry)
        {
            maxThrust = currentThrust = 0;
            burning = flamedOut = dry = 0;
            double flow = 0;
            double pressureAtm = v.staticPressurekPa * PhysicsGlobals.KpaToAtmospheres;
            foreach (Part p in v.parts)
            {
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.EngineIgnited || !e.isEnabled) continue;
                    if (e.flameout) { flamedOut++; continue; }
                    if (DryPropellant(e) != null) { dry++; continue; }   // FORK: R4-163 (r4)
                    burning++;
                    double ispHere = e.atmosphereCurve.Evaluate((float)pressureAtm);
                    double ispVac = e.atmosphereCurve.Evaluate(0f);
                    if (ispHere <= 0 || ispVac <= 0) continue;
                    double thrust = e.maxThrust * (e.thrustPercentage / 100.0) * (ispHere / ispVac);
                    maxThrust += thrust;
                    flow += thrust / (ispHere * G0);
                    currentThrust += e.finalThrust;
                }
            }
            isp = flow > 0 ? maxThrust / (flow * G0) : 0;
        }

        /// <summary>
        /// The engines' greatest thrust, counted as EngineStats counts it, at another air pressure (atmospheres): what they will
        /// give lower down. An engine's thrust goes with its Isp at the pressure it works in; one made for a vacuum gives a quarter
        /// of its thrust at Kerbin's sea level (the Terrier: 14.8 kN of 60).
        /// </summary>
        public static double ThrustAt(Vessel v, double pressureAtm)
        {
            double sum = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.EngineIgnited || !e.isEnabled || e.flameout || DryPropellant(e) != null) continue;   // FORK: R4-163 (r4) -- dry left out
                    double ispThere = e.atmosphereCurve.Evaluate((float)pressureAtm), ispVac = e.atmosphereCurve.Evaluate(0f);
                    if (ispThere <= 0 || ispVac <= 0) continue;
                    sum += e.maxThrust * (e.thrustPercentage / 100.0) * (ispThere / ispVac);
                }
            return sum;
        }

        /// <summary>Seconds of full-throttle burn needed for a velocity change, from the rocket equation.</summary>
        // FORK: R4-75 (r4) -- across stages where the game's stage figures have them (StagedBurn); upstream: the engines lit now
        // carried the whole burn (a 430 m/s burn timed at 42 s on a Reliant stage with 16 m/s left; the Terrier then flew 120 s)
        public static double BurnTime(Vessel v, double deltaV)
        {
            if (StagedBurn(v, deltaV, out double total, out double _, out int _, out double _, out double _)) return total;
            return LitBurnTime(v, deltaV);
        }

        /// <summary>R4-75: upstream's burn time, on the engines lit now and the craft's whole mass.</summary>
        public static double LitBurnTime(Vessel v, double deltaV)
        {
            EngineStats(v, out double thrust, out double _, out double isp, out int _, out int _);
            if (thrust <= 0 || isp <= 0) return double.NaN;
            double ve = isp * G0;
            double m0 = v.totalMass;
            return m0 * ve / thrust * (1.0 - Math.Exp(-deltaV / ve));
        }

        /// <summary>
        /// R4-75: a burn across the stages it will take, from the game's own stage figures (vacuum: a node's burn is above the air):
        /// the stage now firing first (from the craft's mass now), then each next one that has delta-v, by its own thrust, Isp and
        /// mass, each burning what it has until the burn is done. total: seconds at full throttle; half: seconds until half the
        /// delta-v is given (the lead before the node, so the burn's delta-v is centred on it: later than half the time, as the
        /// craft gets lighter and, after a staging, often much lighter); stages: how many stages burn; firstStageDv: what the stage
        /// now firing has; short: delta-v the craft's stages lack (0 if they cover it; the time then counts the rest at the last
        /// stage's rate). False when the game has no whole figures now (it is working them out again) or no stage gives thrust.
        /// </summary>
        public static bool StagedBurn(Vessel v, double deltaV, out double total, out double half, out int stages, out double firstStageDv, out double short_)
        {
            total = half = double.NaN; stages = 0; firstStageDv = 0; short_ = 0;
            VesselDeltaV dv = v != null ? v.VesselDeltaV : null;
            if (dv == null || !dv.IsReady || dv.SimulationRunning || deltaV <= 0) return false;
            var list = new System.Collections.Generic.List<DeltaVStageInfo>();
            foreach (DeltaVStageInfo s in dv.OperatingStageInfo)
                if (s != null && s.stage <= v.currentStage) list.Add(s);
            if (list.Count == 0) return false;
            list.Sort((x, y) => y.stage.CompareTo(x.stage));   // firing order: the highest number fires first
            double left = deltaV, done = 0, t = 0, lastRate = double.NaN;
            bool firstWithDv = true;
            foreach (DeltaVStageInfo s in list)
            {
                if (s.deltaVinVac < 0.1f || s.thrustVac <= 0f || s.ispVac <= 0f) continue;
                double ve = s.ispVac * G0, f = s.thrustVac;
                double m0 = firstWithDv && s.stage == v.currentStage ? v.totalMass : s.startMass;
                if (firstWithDv) firstStageDv = s.stage == v.currentStage ? s.deltaVinVac : 0;
                firstWithDv = false;
                double use = Math.Min(left, s.deltaVinVac);
                if (double.IsNaN(half) && done + use >= deltaV / 2.0)
                    half = t + m0 * ve / f * (1.0 - Math.Exp(-(deltaV / 2.0 - done) / ve));
                t += m0 * ve / f * (1.0 - Math.Exp(-use / ve));
                done += use; left -= use; stages++;
                lastRate = f / (m0 * Math.Exp(-use / ve));   // the acceleration at the end of this stage's part, m/s per s
                if (left <= 0.01) break;
            }
            if (stages == 0) return false;
            if (left > 0.01)
            {
                short_ = left;
                double more = left / lastRate;
                if (double.IsNaN(half)) half = t + (deltaV / 2.0 - done) / lastRate;
                t += more;
            }
            total = t;
            return true;
        }
    }
}
