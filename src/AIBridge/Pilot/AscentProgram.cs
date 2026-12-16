using System;
using System.Globalization;
using KSP.UI.Screens;
using AIBridge.Api;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Launch to a circular orbit: straight up, a gravity turn that follows a pitch-versus-altitude curve
    /// while staying close to the airflow, engine cut-off when the apoapsis reaches the target, coast,
    /// then a horizontal burn around apoapsis. Staging is automatic throughout.
    /// </summary>
    public sealed class AscentProgram : Program
    {
        public override string Name => "ascent to " + Math.Round(TargetAltitude / 1000.0) + " km orbit";
        public override bool Powered => true;   // FORK: cs72 (r4) -- settles first (SettleGate)

        public double TargetAltitude = 80000;
        public double Inclination;
        public bool InclinationAsked;   // FORK: R4-199 (r4) -- given (the circularisation then steers to its plane)
        public double TurnStartSpeed = 60;
        public double TurnEndAltitude = double.NaN;
        public double TurnShape = 0.45;
        public double MaxAoA = 5;
        public double MaxQ = 45;
        public bool UseWarp = true;
        /// <summary>FORK: R4-103 (r4) -- jettison a payload fairing staged next once the air is thin (param fairing, default true).</summary>
        public bool JettisonFairing = true;
        bool fairingSeen;

        enum State { Prelaunch, Vertical, Turn, CoastInAtmosphere, CoastToApoapsis, Circularize, ClimbBack }
        State state = State.Prelaunch;

        double heading = 90, turnStartAltitude, stateSince, startedAt = -1, lastAp, lastApUT, apRate, startMass;
        int liftoffStagings;
        double noThrustSince = -1;
        bool warping;
        // FORK: R4-90 (r4) -- the air turning the craft away (aerodynamically unstable): since when, the Mach number held
        // below and the air's push when it began, and the craft's sideways direction at lift-off (to report its roll)
        double upsetSince = -1, tumblingSince = -1, machCap = double.NaN, capPressure;
        Vector3d liftoffRight;
        bool rollReported;
        // FORK: R4-90 v2 (r4) -- the coast's watch: since when the craft is off the airflow, the apoapsis then, since when it points again, said or not
        double coastUpsetSince = -1, coastPointedSince = -1, coastApAtUpset;
        bool coastUpsetTold;
        // FORK: R4-90 v3 (r4) -- the engine steering in the coast: on or not, since when off the airflow, since when held, how often
        bool steerOn;
        double steerOffSince = -1, steerHeldSince = -1;
        int steerCount;
        // FORK: R4-161 (r4) -- the circularisation's alignment gate (12 deg, as before): a craft that does not turn back gets a
        // steering throttle for its gimbal, and off longer than the wait limit (60 s, wait_limit_s) the ascent fails with the reason
        readonly AlignGate circGate = new AlignGate { What = "the circularisation burn", FullDeg = 12, Proportional = false };
        // FORK: R4-169 (r4) -- "in orbit" only with the periapsis above the air (airless: the highest ground); else the burn goes on to
        // make the orbit round at the height reached (the vertical speed taken out too), and says so
        bool roundingOff;

        public override void Tick(Autopilot ap, Vessel v)
        {
            CelestialBody body = v.mainBody;
            double ut = Planetarium.GetUniversalTime();
            if (startedAt < 0) Begin(ap, v, ut);
            WaitingFor = null;   // FORK: R4-161 (r4) -- set again below while the circularisation waits
            Orbit orbit = v.orbit;
            double alt = v.altitude;
            bool hasAir = body.atmosphere && alt < body.atmosphereDepth;

            if (ut - lastApUT > 0.25)
            {
                double rate = (orbit.ApA - lastAp) / (ut - lastApUT);
                apRate = apRate * 0.5 + rate * 0.5;
                lastAp = orbit.ApA;
                lastApUT = ut;
            }

            if (state != State.Prelaunch && (v.situation == Vessel.Situations.LANDED || v.situation == Vessel.Situations.SPLASHED) && ut - startedAt > 10)
            {
                Fail("the vessel is back on the surface");
                return;
            }
            if (!v.IsControllable && state != State.Prelaunch)
            {
                Fail("lost control of the vessel (no crew, power or signal)");
                return;
            }
            if (JettisonFairing && state != State.Prelaunch) FairingWhenThin(ap, v, body, alt);   // FORK: R4-103 (r4)

            switch (state)
            {
                case State.Prelaunch:
                    Phase = "ignition";
                    ap.SetPitchHeading(90, heading);
                    ap.SetThrottle(1);
                    if (v.srfSpeed > 1.0 && v.verticalSpeed > 0.5) { Enter(State.Vertical, ut); break; }
                    if (ut - stateSince > 1.0 + liftoffStagings * 3.0)
                    {
                        // FORK: R4-56 (r4) -- staged for lift-off only while no engine runs (the pad's first ignition), or to release
                        // launch clamps, never a stage with a parachute: on a Mun lander lying on its side, its lit engine pushing it
                        // along the ground, the "ignition" staging threw away the Terrier and its tanks, then the chutes
                        Guidance.EngineStats(v, out double thrust, out double _, out double _, out int burning, out int _);
                        string noStaging = AutoStager.NextStageHoldsParachute(v) ? "the next stage holds a parachute"
                            : burning > 0 && !AutoStager.NextStageReleasesClamps(v) ? burning + " engine(s) already running and the next stage releases no launch clamp (it would drop a stage, maybe with fuel)"
                            : AutoStager.WouldDropLiveEngine(v);   // FORK: R4-368 (r4)
                        if (liftoffStagings >= 4 || v.currentStage <= 0 || (noStaging != null && ut - stateSince > 5.0))
                        {
                            Fail("could not lift off (thrust " + Math.Round(thrust) + " kN for " + Math.Round(v.totalMass, 1) + " t; TWR " + Math.Round(thrust / (v.totalMass * Guidance.LocalGravity(v)), 2) + ")"
                                + (noStaging != null ? "; nothing staged: " + noStaging : ""));
                            break;
                        }
                        if (noStaging == null && StageManager.CanSeparate) { ap.Stager.Fire(ap, "ignition"); liftoffStagings++; }
                    }
                    break;

                case State.Vertical:
                    Phase = "vertical climb";
                    ap.SetPitchHeading(90, heading);
                    ap.SetThrottle(ThrottleFor(v, orbit, 1.0));
                    if (v.srfSpeed >= TurnStartSpeed || (!body.atmosphere && alt - turnStartAltitude > 50))
                    {
                        ReportRoll(ap, v);   // FORK: R4-90 (r4)
                        turnStartAltitude = alt;
                        Enter(State.Turn, ut);
                    }
                    break;

                case State.Turn:
                {
                    double frac = OrbitMath.Clamp((alt - turnStartAltitude) / Math.Max(1.0, TurnEndAltitude - turnStartAltitude), 0, 1);
                    double pitch = 90.0 * (1.0 - Math.Pow(frac, TurnShape));
                    Phase = "gravity turn, pitch " + Math.Round(pitch) + "°";
                    // FORK: R4-343 (r4) -- keep climbing until in orbit: the pitch comes from the altitude alone, so a weak upper stage
                    // burnt at 4-5 deg at full throttle from 45.6 km while it sank (to 32 m/s down), reached its apoapsis going down and
                    // had to climb back out. Below 5 m/s up, the nose comes up to what holding the height needs: gravity less what the
                    // speed along the orbit carries, plus taking the shortfall out over 10 s, as a share of the thrust (53 deg at most;
                    // the air's angle limit below still applies). A normal ascent climbs far faster and never sees it.
                    if (v.verticalSpeed < 5.0 && orbit.PeA < (body.atmosphere ? body.atmosphereDepth : 0.0) && pitch < 53.0)
                    {
                        Guidance.EngineStats(v, out double holdThrust, out double _, out double _, out int _, out int _);
                        double holdAccel = holdThrust / Math.Max(1e-6, v.totalMass);
                        double rHold = (v.CoMD - body.position).magnitude;
                        double along = Vector3d.Exclude(Guidance.Up(v), v.obt_velocity).magnitude;
                        double needUp = body.gravParameter / (rHold * rHold) - along * along / rHold + (5.0 - v.verticalSpeed) / 10.0;
                        double holdPitch = holdAccel > 0.1 ? Math.Asin(OrbitMath.Clamp(needUp / holdAccel, 0.0, 0.8)) * 180.0 / Math.PI : pitch;
                        if (holdPitch > pitch + 0.5)
                        {
                            pitch = holdPitch;
                            Phase = "gravity turn, pitch " + Math.Round(pitch) + "° (up to keep climbing: going " + (v.verticalSpeed < 0 ? "down " : "up ") + Math.Round(Math.Abs(v.verticalSpeed)) + " m/s, "
                                    + Math.Round(along) + " of " + Math.Round(OrbitMath.CircularSpeed(body, rHold)) + " m/s along the orbit)";
                        }
                    }
                    Vector3d wanted = Guidance.FromPitchHeading(v, pitch, heading);
                    if (hasAir && v.srfSpeed > 40 && v.dynamicPressurekPa > 0.5)
                    {
                        // Stay near the airflow while the air is thick, or the rocket tumbles. (The airflow: the craft's
                        // own motion through the air, which with a weather mod's wind is not its motion over the ground.)
                        Vector3d wind = (v.srf_velocity - Api.WeatherApi.WindOn(v)).normalized;
                        double limit = MaxAoA * OrbitMath.Clamp(15.0 / v.dynamicPressurekPa, 1.0, 9.0);
                        double off = Vector3d.Angle(wanted, wind);
                        if (off > limit) wanted = OrbitMath.Slerp(wind, wanted, limit / off);
                    }
                    // Dropping boosters in thick air: fly dead straight into the airflow and keep accelerating,
                    // otherwise the spent boosters slide back into the core.
                    bool separating = hasAir && v.dynamicPressurekPa > 3.0 && v.srfSpeed > 40 &&
                                      (ap.Stager.Pending || ap.Stager.SecondsSinceStaging < 1.5 || AutoStager.TimeToBurnout(v) < 1.5);
                    if (separating) wanted = (v.srf_velocity - Api.WeatherApi.WindOn(v)).normalized;
                    // FORK: R4-90 (r4) -- the air turning the craft away: into the airflow, and slower than where it began
                    if (Unstable(ap, v, ut, hasAir)) wanted = (v.srf_velocity - Api.WeatherApi.WindOn(v)).normalized;
                    if (Done) break;
                    ap.FixedDirection = wanted;
                    ap.SetAttitude(AttitudeMode.Fixed);

                    if (orbit.ApA >= TargetAltitude)
                    {
                        ap.SetThrottle(0);
                        Enter(hasAir ? State.CoastInAtmosphere : State.CoastToApoapsis, ut);
                        break;
                    }
                    double timeToTarget = (TargetAltitude - orbit.ApA) / Math.Max(apRate, 1.0);
                    double throttle = OrbitMath.Clamp(timeToTarget / 2.5, 0.05, 1.0);
                    ap.SetThrottle(separating ? throttle : MachHold(v, ThrottleFor(v, orbit, throttle)));
                    CheckPropulsion(ap, v, ut, "during the gravity turn");
                    break;
                }

                case State.CoastInAtmosphere:
                {
                    Phase = "coasting out of the atmosphere";
                    // FORK: R4-90 v2 (r4) -- into the airflow while the air still pushes (above 0.3 kPa), orbital prograde only above
                    // that: at 45 km and Mach 6.6 the two differ by a few degrees, enough to turn a barely stable stack over
                    AttitudeMode coastMode = v.altitude > body.atmosphereDepth * 0.6 && v.dynamicPressurekPa < 0.3 ? AttitudeMode.Prograde : AttitudeMode.SurfacePrograde;
                    ap.SetAttitude(coastMode);
                    bool upsetInCoast = CoastWatch(ap, v, ut, hasAir, orbit);
                    if (orbit.ApA < TargetAltitude - 300)
                    {
                        // Drag pulled the apoapsis down: nudge it back up.
                        ap.SetAttitude(coastMode);
                        ap.SetThrottle(ap.AngleError < 10 && !upsetInCoast ? OrbitMath.Clamp((TargetAltitude - orbit.ApA) / 4000.0, 0.05, 0.5) : 0);
                        CheckPropulsion(ap, v, ut, "while holding the apoapsis");
                    }
                    else if (orbit.ApA > TargetAltitude + 100) ap.SetThrottle(0);
                    // FORK: R4-90 v3 (r4) -- the engine steers while the air still pushes (after the throttle settings above)
                    bool steering = SteerWithEngine(ap, v, ut, hasAir);
                    SetPhysicsWarp(alt > body.atmosphereDepth * 0.55 && ap.Throttle.GetValueOrDefault() == 0 && orbit.timeToAp > 25 && !upsetInCoast && !steering);
                    if (alt >= body.atmosphereDepth)
                    {
                        SetPhysicsWarp(false);
                        ap.SetThrottle(0);
                        Enter(State.CoastToApoapsis, ut);
                    }
                    else if (v.verticalSpeed < 0 && orbit.ApA < body.atmosphereDepth)
                        Fail("fell back before reaching space (apoapsis " + Math.Round(orbit.ApA / 1000, 1) + " km)");
                    // FORK: R4-329 (r4) -- going down inside the air with the apoapsis above it: the craft is already PAST its apoapsis
                    // (a long, weak upper-stage burn raised the apoapsis behind it), so there is nothing to coast up to. A 90 t bus cut
                    // at 100 x 32 km with 1,270 s to the apoapsis fell back to 47 km at 2,180 m/s and burnt its probe core at 43 km,
                    // with 2,741 m/s of its next stage untouched. A periapsis above the air cannot be had from inside it (the craft is
                    // always between its periapsis and apoapsis), so the craft first climbs back out (ClimbBack), then coasts and
                    // circularises as usual.
                    else if (v.verticalSpeed < -2.0 && orbit.ApA >= body.atmosphereDepth && orbit.PeA < body.atmosphereDepth)
                    {
                        SetPhysicsWarp(false);
                        ap.Log.Add("ascent: past the apoapsis inside the air (" + Math.Round(alt / 1000, 1) + " km, going down " + Math.Round(-v.verticalSpeed) + " m/s; apoapsis "
                            + Math.Round(orbit.ApA / 1000, 1) + " km, " + Math.Round(orbit.timeToAp) + " s away; periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km): no coast, climbing back out under power", false);
                        Enter(State.ClimbBack, ut);
                    }
                    break;
                }

                // FORK: R4-329 (r4) -- see CoastInAtmosphere: past the apoapsis inside the air. Thrust of 1.5 g at most, nose 80 deg
                // above the horizon: near orbital speed, what the burn adds along the orbit raises the apoapsis fast (dev test, aimed
                // at 100 km from 55 km sinking 80 m/s with the apoapsis at 123 km: full thrust of a TWR 4 stage at 18 deg left a 437 km
                // orbit; 1.5 g at 34-79 deg an apoapsis of 195 km), while a push straight up only stops the fall; the coast and the
                // circularisation at the apoapsis add the rest as usual. The next stage is lit when the one burning is spent; once it climbs at 15 m/s with the apoapsis 5 km above
                // the air (or is above the air), the coast goes on as usual. Below 45 % of the air's depth and still going down:
                // given up.
                case State.ClimbBack:
                {
                    double vs = v.verticalSpeed;
                    const double theta = 1.4;   // 80 deg
                    Vector3d wanted = (HorizontalPrograde(v) * Math.Cos(theta) + Guidance.Up(v) * Math.Sin(theta)).normalized;
                    // FORK: R4-343 (r4) -- the nose goes only as far from the flight path as the air lets it: 80 deg above the horizon
                    // at Mach 7 and 6 kPa was a turn a 20 t tug could not make (the air held its nose near prograde), and with the
                    // throttle held at 0 until it got there, its engine gave no turning force either: it sank 36 s at throttle 0, heat
                    // 50 %, until the AI took over. Now the aim is at most aoaMax from the flight path (8 deg at 5 kPa and more, 80 deg in
                    // thin air), and the engine burns while it turns (below).
                    double q = v.dynamicPressurekPa;
                    double aoaMax = OrbitMath.Clamp(80.0 - 14.4 * q, 8.0, 80.0);
                    Vector3d flightPath = v.srfSpeed > 50 ? (Vector3d)v.srf_velocity.normalized : HorizontalPrograde(v);
                    double offPath = Vector3d.Angle(flightPath, wanted);
                    ap.FixedDirection = offPath <= aoaMax ? wanted
                        : (Vector3d)Vector3.Slerp((Vector3)flightPath, (Vector3)wanted, (float)(aoaMax / Math.Max(offPath, 1e-3))).normalized;
                    ap.SetAttitude(AttitudeMode.Fixed);
                    double aimUp = 90.0 - Vector3d.Angle(ap.FixedDirection, Guidance.Up(v));
                    Phase = "climbing back out of the air at " + Math.Round(alt / 1000, 1) + " km, going " + (vs < 0 ? "down " : "up ") + Math.Round(Math.Abs(vs)) + " m/s, nose "
                            + Math.Round(aimUp) + "° up" + (offPath > aoaMax ? " (the air allows " + Math.Round(aoaMax) + "° off the flight path at " + Math.Round(q, 1) + " kPa)" : "")
                            + " (apoapsis " + Math.Round(orbit.ApA / 1000, 1) + " km, periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km)";
                    if (alt >= body.atmosphereDepth || (vs > 15 && orbit.ApA >= body.atmosphereDepth + 5000))
                    {
                        ap.SetThrottle(0);
                        ap.Log.Add("ascent: climbing again at " + Math.Round(alt / 1000, 1) + " km (apoapsis " + Math.Round(orbit.ApA / 1000, 1) + " km): coasting up to it", false);
                        Enter(alt >= body.atmosphereDepth ? State.CoastToApoapsis : State.CoastInAtmosphere, ut);
                        break;
                    }
                    if (vs < 0 && alt < body.atmosphereDepth * 0.45)
                    {
                        ap.SetThrottle(0);
                        Fail("fell back into the air past the apoapsis and could not climb out again: " + Math.Round(alt / 1000, 1) + " km, going down " + Math.Round(-vs) + " m/s (apoapsis "
                             + Math.Round(orbit.ApA / 1000, 1) + " km, periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km)");
                        break;
                    }
                    Guidance.EngineStats(v, out double climbThrust, out double _, out double _, out int lit, out int _);
                    double climbThrottle = climbThrust > 0 ? OrbitMath.Clamp(1.5 * Guidance.LocalGravity(v) * v.totalMass / climbThrust, 0.1, 1.0) : 1.0;
                    // FORK: R4-343 (r4) -- the engine burns while the craft turns (its gimbal is turning force too); less while far off,
                    // nothing only when the nose points more than 90 deg from the aim. Upstream of this fix: throttle 0 until within 15 deg.
                    double offAim = ap.AngleError;
                    ap.SetThrottle(offAim < 15 ? climbThrottle : offAim < 45 ? Math.Max(0.1, 0.5 * climbThrottle) : offAim < 90 ? Math.Max(0.1, 0.25 * climbThrottle) : 0);
                    if (lit == 0)
                    {
                        if (noThrustSince < 0) noThrustSince = ut;
                        if (ut - noThrustSince > 1.5 && StageManager.CanSeparate && v.currentStage > 0 && !AutoStager.NextStageHoldsParachute(v) && !ap.Stager.Pending)
                            ap.Stager.Fire(ap, "ignite the next stage to climb back out of the air");
                    }
                    CheckPropulsion(ap, v, ut, "climbing back out of the air");
                    break;
                }

                case State.CoastToApoapsis:
                {
                    double burn = CircularizeBurnTime(v, orbit, out double dv);
                    Phase = "coasting to apoapsis, " + Math.Round(orbit.timeToAp) + " s (burn " + Math.Round(dv) + " m/s)";
                    ap.FixedDirection = CircDirection(v, out _, out _);   // FORK: R4-199 (r4) -- as the burn will point
                    ap.SetAttitude(AttitudeMode.Fixed);
                    ap.SetThrottle(0);
                    if (double.IsNaN(burn))
                    {
                        // No running engine: let the stager light the next stage, or give up when nothing is left.
                        CheckPropulsion(ap, v, ut, "before the circularisation burn");
                        // FORK: R4-56 (r4) -- never a stage with a parachute; upstream: any next stage
                        if (!Done && noThrustSince >= 0 && ut - noThrustSince > 1.5 && StageManager.CanSeparate && v.currentStage > 0 && !AutoStager.NextStageHoldsParachute(v)) ap.Stager.Fire(ap, "ignite upper stage");
                        break;
                    }
                    noThrustSince = -1;
                    double lead = burn / 2.0 + 1.0;
                    bool pastApoapsis = v.verticalSpeed < 0 && orbit.timeToAp > orbit.period / 2.0;
                    if (orbit.timeToAp <= lead || pastApoapsis)
                    {
                        StopWarp();
                        Enter(State.Circularize, ut);
                        break;
                    }
                    double wait = orbit.timeToAp - lead;
                    if (UseWarp && !warping && wait > 40 && ap.AngleError < 5)
                    {
                        WarpWatch.WarpTo(ut + wait - 12);   // FORK: R4-170 (r4) -- through the warp watch
                        warping = true;
                    }
                    break;
                }

                case State.Circularize:
                {
                    double r = (v.CoMD - body.position).magnitude;
                    Vector3d up = Guidance.Up(v);
                    Vector3d horizontal = HorizontalPrograde(v);
                    double horizontalSpeed = Vector3d.Dot(v.obt_velocity, horizontal);
                    double remaining = OrbitMath.CircularSpeed(body, r) - horizontalSpeed;
                    // FORK: R4-199 (r4) -- with an inclination asked, toward that plane (remaining: the speed still to add along it)
                    Vector3d burnDir = CircDirection(v, out double planeRemaining, out bool toPlane);
                    if (toPlane) remaining = planeRemaining;
                    // FORK: R4-169 (r4) -- the periapsis still in the air (or under the ground) when the circularisation ended: burn the whole
                    // difference to a round orbit at this height, the sinking included
                    double floorAlt = body.atmosphere ? body.atmosphereDepth : WarpWatch.MaxTerrain(body);
                    if (roundingOff)
                    {
                        if (alt < floorAlt) { ap.SetThrottle(0); Fail("not in orbit: the craft sank to " + Math.Round(alt / 1000, 1) + " km, below " + Math.Round(floorAlt / 1000, 1) + " km, before the orbit could be made round (apoapsis " + Math.Round(orbit.ApA / 1000, 1) + " km, periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km)"); break; }
                        Vector3d need = horizontal * OrbitMath.CircularSpeed(body, r) - v.obt_velocity;
                        Guidance.EngineStats(v, out double rMax, out double _, out double _, out int _, out int _);
                        double rAccel = rMax / Math.Max(1e-6, v.totalMass);
                        ap.FixedDirection = need.normalized;
                        ap.SetAttitude(AttitudeMode.Fixed);
                        circGate.LimitS = WaitLimit;
                        double rShare = circGate.Share(v, ap.AngleError, ut);
                        WaitingFor = circGate.Waiting(ut);
                        Phase = "rounding off the orbit, " + Math.Round(need.magnitude, 1) + " m/s to go (periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km)" + (WaitingFor != null ? "; " + WaitingFor : "");
                        if (circGate.TimedOut(ut)) { ap.SetThrottle(0); Fail("could not turn to round off the orbit: " + circGate.TimedOutText(ut) + ". Apoapsis " + Math.Round(orbit.ApA / 1000, 1) + " km, periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km"); break; }
                        if (need.magnitude < 0.5 || orbit.PeA > floorAlt + 2000)
                        {
                            ap.SetThrottle(0);
                            Finish("in orbit around " + Places.Name(body) + ": apoapsis " + Math.Round(orbit.ApA / 1000, 1) + " km, periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km, inclination " + Math.Round(orbit.inclination, 2) + "°; the circularisation left the periapsis under " + Math.Round(floorAlt / 1000, 1) + " km, and the burn went on to raise it" + PlaneSaid());
                            break;
                        }
                        ap.SetThrottle(OrbitMath.Clamp(need.magnitude / Math.Max(0.1, rAccel * 1.2), 0.03, 1.0) * rShare);
                        CheckPropulsion(ap, v, ut, "while raising the periapsis (" + Math.Round(orbit.PeA / 1000, 1) + " km)");
                        break;
                    }
                    Phase = "circularising, " + Math.Round(Math.Max(0, remaining)) + " m/s to go";
                    Guidance.EngineStats(v, out double maxThrust, out double _, out double _, out int burning, out int _);
                    double accel = maxThrust / Math.Max(1e-6, v.totalMass);
                    // Lean against any climb or sink so the orbit ends up round rather than tilted.
                    // FORK: R4-343 (r4) follow-up -- far below orbital speed a weak stage must also hold its height: the push up has to
                    // carry gravity less what the speed along the orbit carries, plus take a sink out over 10 s. Upstream: a lean of at
                    // most 0.3 (17 deg); a tug circularising from 70 km at 765 m/s on a Poodle (1.2 g) sank to 38 km into the air.
                    double gHere = body.gravParameter / (r * r);
                    double needUp = gHere - horizontalSpeed * horizontalSpeed / r - v.verticalSpeed / 10.0;
                    double upShare = accel > 0.1 ? OrbitMath.Clamp(needUp / accel, -0.3, 0.8) : OrbitMath.Clamp(-v.verticalSpeed / 60.0, -0.3, 0.3);
                    double leanAngle = Math.Asin(upShare);
                    ap.FixedDirection = (burnDir * Math.Cos(leanAngle) + up * Math.Sin(leanAngle)).normalized;
                    ap.SetAttitude(AttitudeMode.Fixed);
                    if (leanAngle > 0.35) Phase += "; nose " + Math.Round(leanAngle * 180 / Math.PI) + "° up to hold the height (" + Math.Round(horizontalSpeed) + " of " + Math.Round(OrbitMath.CircularSpeed(body, r)) + " m/s along the orbit)";
                    // FORK: R4-161 (r4) -- the gate: upstream held the throttle at 0 beyond 12 deg with no limit, and a craft that turns only
                    // under thrust never came back (88 s stuck at 36 deg while it fell)
                    circGate.LimitS = WaitLimit;
                    double share = circGate.Share(v, ap.AngleError, ut);
                    WaitingFor = circGate.Waiting(ut);
                    if (WaitingFor != null) Phase = "circularising, " + Math.Round(Math.Max(0, remaining)) + " m/s to go; " + WaitingFor;
                    if (circGate.TimedOut(ut))
                    {
                        ap.SetThrottle(0);
                        Fail("could not turn onto the circularisation burn: " + circGate.TimedOutText(ut) + ". Orbit now: apoapsis " + Math.Round(orbit.ApA / 1000, 1)
                            + " km, periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km" + (orbit.PeA < (body.atmosphere ? body.atmosphereDepth : 0) ? " (not in orbit: it comes back down)" : ""));
                        break;
                    }
                    ap.SetThrottle(Math.Max(OrbitMath.Clamp(remaining / Math.Max(0.1, accel * 1.2), 0.03, 1.0) * share, circGate.SteerFloor(remaining, accel)));   // FORK: R4-167 (r4) test fix -- steering as its own throttle

                    if (remaining <= 0.3 || (orbit.PeA > TargetAltitude - 1500 && orbit.eccentricity < 0.002))
                    {
                        // FORK: R4-169 (r4) -- not "in orbit" with the periapsis in the air: round the orbit off first
                        if (orbit.PeA < floorAlt + 500)
                        {
                            roundingOff = true;
                            circGate.Reset();
                            // FORK: R4-169 (r4) test note (check C1) -- in metres: "periapsis at 70 km, under 70 km" was a rounding
                            ap.Log.Add("ascent: the circularisation ended with the periapsis at " + Math.Round(orbit.PeA).ToString("N0", CultureInfo.InvariantCulture) + " m, under " + Math.Round(floorAlt).ToString("N0", CultureInfo.InvariantCulture) + " m (" + (body.atmosphere ? "the air" : "the highest ground") + "): burning on to round the orbit off at " + Math.Round(alt / 1000, 1) + " km");
                            break;
                        }
                        ap.SetThrottle(0);
                        Finish("in orbit around " + Places.Name(body) + ": apoapsis " + Math.Round(orbit.ApA / 1000, 1) + " km, periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km, inclination " + Math.Round(orbit.inclination, 2) + "°" + PlaneSaid());
                        break;
                    }
                    CheckPropulsion(ap, v, ut, "during circularisation (periapsis " + Math.Round(orbit.PeA / 1000, 1) + " km)");
                    break;
                }
            }
        }

        void Begin(Autopilot ap, Vessel v, double ut)
        {
            startedAt = stateSince = ut;
            startMass = v.totalMass;
            CelestialBody body = v.mainBody;
            lastAp = v.orbit.ApA;
            lastApUT = ut;
            turnStartAltitude = v.altitude;
            if (double.IsNaN(TurnEndAltitude))
                TurnEndAltitude = body.atmosphere ? body.atmosphereDepth * 0.72 : Math.Min(TargetAltitude * 0.6, Math.Max(6000, body.Radius * 0.04));
            if (!body.atmosphere) TurnStartSpeed = Math.Min(TurnStartSpeed, 15);
            heading = LaunchHeading(v, Inclination, TargetAltitude);
            if (v.ReferenceTransform != null) liftoffRight = v.ReferenceTransform.right;   // FORK: R4-90 (r4)
            ap.Stager.Enabled = true;
            if (v.situation != Vessel.Situations.PRELAUNCH && v.situation != Vessel.Situations.LANDED && v.situation != Vessel.Situations.SPLASHED)
            {
                // Started in mid-air: join the profile where the vessel already is.
                turnStartAltitude = 0;
                state = State.Turn;
            }
        }

        void Enter(State next, double ut)
        {
            state = next;
            stateSince = ut;
            noThrustSince = -1;
        }

        /// <summary>Compass heading at lift-off that ends up at the requested inclination, allowing for the planet's spin.</summary>
        static double LaunchHeading(Vessel v, double inclination, double targetAltitude)
        {
            CelestialBody body = v.mainBody;
            double lat = v.latitude * Math.PI / 180.0;
            double inc = Math.Abs(inclination) * Math.PI / 180.0;
            double cosRatio = Math.Cos(inc) / Math.Max(1e-6, Math.Cos(lat));
            double beta = Math.Abs(cosRatio) >= 1.0 ? (cosRatio > 0 ? Math.PI / 2 : -Math.PI / 2) : Math.Asin(cosRatio);
            if (inclination < 0) beta = Math.PI - beta;
            double orbitSpeed = OrbitMath.CircularSpeed(body, body.Radius + targetAltitude);
            double spin = body.rotates && body.rotationPeriod != 0 ? 2.0 * Math.PI * body.Radius * Math.Cos(lat) / body.rotationPeriod : 0;
            double east = orbitSpeed * Math.Sin(beta) - spin;
            double north = orbitSpeed * Math.Cos(beta);
            double h = Math.Atan2(east, north) * 180.0 / Math.PI;
            return (h + 360.0) % 360.0;
        }

        /// <summary>
        /// FORK: R4-90 (r4) -- a rocket whose air pushes ahead of its centre of mass turns away from the airflow however it
        /// steers, typically near Mach 1 where the forward faces' drag rises (a test craft went at Mach 0.92 to 0.97 every
        /// time and tumbled; the ascent kept pressing on until it reported "out of propellant"). More than 10 degrees off
        /// the airflow (or 5 more than the steering allows) for half a second in thick air: said once, the craft is pointed
        /// into the airflow and held below the Mach number where it began until the air's push is a third of what it was
        /// then. Still more than 30 degrees off after 2 s: the ascent ends, saying why. True while the craft is upset.
        /// </summary>
        bool Unstable(Autopilot ap, Vessel v, double ut, bool hasAir)
        {
            if (!hasAir || v.srfSpeed < 40 || v.dynamicPressurekPa < 3.0 || v.ReferenceTransform == null) { upsetSince = tumblingSince = -1; return false; }
            Vector3d air = (v.srf_velocity - Api.WeatherApi.WindOn(v)).normalized;
            double off = Vector3d.Angle(v.ReferenceTransform.up, air);
            double allowed = MaxAoA * OrbitMath.Clamp(15.0 / v.dynamicPressurekPa, 1.0, 9.0);
            bool upset = off > Math.Max(10.0, allowed + 5.0);
            if (!upset) { upsetSince = tumblingSince = -1; return false; }
            if (upsetSince < 0) upsetSince = ut;
            if (off > 30.0) { if (tumblingSince < 0) tumblingSince = ut; } else tumblingSince = -1;
            if (ut - upsetSince < 0.5) return false;
            if (double.IsNaN(machCap))
            {
                machCap = Math.Max(0.5, v.mach - 0.07);
                capPressure = v.dynamicPressurekPa;
                ap.Log.Add("aerodynamically unstable: the craft turned " + Math.Round(off) + "° away from the airflow at Mach " + Math.Round(v.mach, 2) + " (air push " + Math.Round(v.dynamicPressurekPa, 1)
                    + " kPa) although steered into it; pointing it into the airflow and holding below Mach " + Math.Round(machCap, 2) + " until the air is thinner. Next build: fins at the bottom, nose cones on blunt tops, radial payload lower or in a fairing (ksp_build's aero_stability says where it stands)");
            }
            if (tumblingSince >= 0 && ut - tumblingSince > 2.0)
                Fail("aerodynamically unstable: the craft turned " + Math.Round(off) + "° away from the airflow at Mach " + Math.Round(v.mach, 2) + ", " + Math.Round(v.altitude) + " m, air push " + Math.Round(v.dynamicPressurekPa, 1)
                    + " kPa, and could not be brought back (the air pushes ahead of its centre of mass at this speed). Fins at the bottom, nose cones on blunt tops, radial payload lower or in a fairing; ksp_build's aero_stability says where it stands; or climb slower (ksp_ascent max_q_kpa) through Mach 0.9 to 1.1");
            return true;
        }

        /// <summary>
        /// FORK: R4-90 v2 (r4) -- the coast out of the air, watched at any Mach number. A 40.8 t stack cut at 45 km (Mach 6.6,
        /// 0.97 kPa) swung pitch -82/-42/+32/+12 for about 100 s while its apoapsis fell from 72.7 to 50 km, its heat at 91%,
        /// and nothing was said: the watch in the turn needs 3 kPa, and the top-up burn waits for the craft to point. More than
        /// 25 degrees off the airflow for 3 s while the air still pushes: said once, with the apoapsis and how fast it falls;
        /// no physics warp and no top-up burn while it lasts. Back within 10 degrees for 1 s: said, and the top-up goes on.
        /// True while the craft is off.
        /// </summary>
        bool CoastWatch(Autopilot ap, Vessel v, double ut, bool hasAir, Orbit orbit)
        {
            if (!hasAir || v.ReferenceTransform == null || v.srfSpeed < 40 || v.dynamicPressurekPa < 0.02)
            {
                if (coastUpsetTold) ap.Log.Add("coast: out of the air's push; the apoapsis is " + Math.Round(orbit.ApA / 1000.0, 1) + " km");
                coastUpsetSince = coastPointedSince = -1; coastUpsetTold = false;
                return false;
            }
            Vector3d air = (v.srf_velocity - Api.WeatherApi.WindOn(v)).normalized;
            double off = Vector3d.Angle(v.ReferenceTransform.up, air);
            if (off > 25.0)
            {
                coastPointedSince = -1;
                if (coastUpsetSince < 0) { coastUpsetSince = ut; coastApAtUpset = orbit.ApA; }
                if (!coastUpsetTold && ut - coastUpsetSince >= 3.0)
                {
                    coastUpsetTold = true;
                    double falling = (coastApAtUpset - orbit.ApA) / Math.Max(1e-3, ut - coastUpsetSince);
                    ap.Log.Add("coast: the craft cannot hold its attitude: " + Math.Round(off) + "° off the airflow for " + Math.Round(ut - coastUpsetSince) + " s at Mach " + Math.Round(v.mach, 1)
                        + ", " + Math.Round(v.altitude / 1000.0, 1) + " km, air push " + Math.Round(v.dynamicPressurekPa, 2) + " kPa; apoapsis " + Math.Round(orbit.ApA / 1000.0, 1) + " km"
                        + (falling > 1 ? ", falling " + Math.Round(falling) + " m/s" : "") + ". Steering it back into the airflow; no warp, and the apoapsis is topped up once it points again."
                        + " More turning: RCS (ksp_control rcs=true) if it has thrusters; next build: fins at the bottom, a nose cone, a higher turn (ksp_ascent turn_end_altitude_km) so the engine stops in thinner air, ksp_build's aero_stability");
                }
                return coastUpsetSince >= 0 && ut - coastUpsetSince >= 0.5;
            }
            if (coastUpsetSince < 0) return false;
            if (off > 10.0) return true;
            if (coastPointedSince < 0) coastPointedSince = ut;
            if (ut - coastPointedSince < 1.0) return true;
            if (coastUpsetTold)
                ap.Log.Add("coast: pointing into the airflow again after " + Math.Round(ut - coastUpsetSince) + " s; apoapsis " + Math.Round(orbit.ApA / 1000.0, 1) + " km (was " + Math.Round(coastApAtUpset / 1000.0, 1) + " km)"
                    + (orbit.ApA < TargetAltitude - 300 ? ": topping it up to " + Math.Round(TargetAltitude / 1000.0, 1) + " km" : ""));
            coastUpsetSince = coastPointedSince = -1; coastUpsetTold = false;
            return false;
        }

        /// <summary>
        /// FORK: R4-90 v3 (r4) -- in the coast through the air, the engine steers. A stack can be steady under thrust (its engine's
        /// gimbal holds it) and turn over the moment the engine stops, when only the reaction wheels are left against the air:
        /// A Minmus sample-return launcher held 0.1 degrees off the airflow at Mach 6.7 under thrust and was 45 degrees off
        /// 4 s after the cut, then tumbled for 150 s (v2's watch said so; nothing brought it back). Now, off the airflow by more
        /// than 8 degrees for half a second while the air pushes more than 0.3 kPa and the throttle is at 0, the engine runs at 20%
        /// pointing into the airflow until the craft has held within 3 degrees for 2 s; never while it is more than 45 degrees off
        /// (thrust there pushes the wrong way). True while it steers.
        /// </summary>
        bool SteerWithEngine(Autopilot ap, Vessel v, double ut, bool hasAir)
        {
            if (!hasAir || v.ReferenceTransform == null || v.dynamicPressurekPa < 0.3 || v.srfSpeed < 40)
            {
                if (steerOn) { steerOn = false; ap.SetThrottle(0); }
                steerOffSince = steerHeldSince = -1;
                return false;
            }
            Guidance.EngineStats(v, out double maxThrust, out double _, out double _, out int _, out int _);
            if (maxThrust <= 0) return false;
            Vector3d air = (v.srf_velocity - Api.WeatherApi.WindOn(v)).normalized;
            double off = Vector3d.Angle(v.ReferenceTransform.up, air);
            if (!steerOn)
            {
                if (off > 8.0 && off < 45.0 && ap.Throttle.GetValueOrDefault() <= 0.001)
                {
                    if (steerOffSince < 0) steerOffSince = ut;
                    if (ut - steerOffSince >= 0.5)
                    {
                        steerOn = true; steerHeldSince = -1; steerCount++;
                        if (steerCount == 1)
                            ap.Log.Add("coast: the craft turns away from the airflow with the engine off (" + Math.Round(off) + "° at Mach " + Math.Round(v.mach, 1) + ", " + Math.Round(v.dynamicPressurekPa, 2)
                                + " kPa): steering with the engine at 20% (its gimbal) until it holds; the craft is steady only under thrust. Next build: fins at the bottom, the heavy parts low, or a later engine cut (ksp_ascent turn_end_altitude_km)");
                    }
                }
                else steerOffSince = -1;
                return false;
            }
            if (off >= 45.0) { steerOn = false; steerOffSince = -1; ap.SetThrottle(0); return false; }   // (past help from the engine)
            ap.SetAttitude(AttitudeMode.SurfacePrograde);
            ap.SetThrottle(Math.Max(ap.Throttle.GetValueOrDefault(), 0.2));
            if (off < 3.0) { if (steerHeldSince < 0) steerHeldSince = ut; if (ut - steerHeldSince >= 2.0) { steerOn = false; steerOffSince = -1; ap.SetThrottle(0); return false; } }
            else steerHeldSince = -1;
            return true;
        }

        /// <summary>FORK: R4-90 (r4) -- after an upset, the throttle keeps the craft below the Mach number held until the air thins.</summary>
        double MachHold(Vessel v, double wanted)
        {
            if (double.IsNaN(machCap)) return wanted;
            if (v.dynamicPressurekPa < capPressure / 3.0 || !v.mainBody.atmosphere || v.altitude > v.mainBody.atmosphereDepth * 0.4)
            {
                machCap = double.NaN;
                Autopilot.I?.Log.Add("the air is thin enough (push " + Math.Round(v.dynamicPressurekPa, 1) + " kPa at Mach " + Math.Round(v.mach, 2) + "): full ascent again");
                return wanted;
            }
            return Math.Min(wanted, OrbitMath.Clamp(0.5 + (machCap - v.mach) * 10.0, 0.0, 1.0));
        }

        /// <summary>FORK: R4-90 (r4) -- how far the craft rolled between lift-off and the start of the turn, when it is more than a little.</summary>
        void ReportRoll(Autopilot ap, Vessel v)
        {
            if (rollReported || v.ReferenceTransform == null || liftoffRight.sqrMagnitude < 0.5) return;
            rollReported = true;
            Vector3d up = v.ReferenceTransform.up;
            Vector3d a = Vector3d.Exclude(up, liftoffRight), b = Vector3d.Exclude(up, (Vector3d)v.ReferenceTransform.right);
            if (a.sqrMagnitude < 1e-6 || b.sqrMagnitude < 1e-6) return;
            double roll = Vector3d.Angle(a, b) * Math.Sign(Vector3d.Dot(Vector3d.Cross(a, b), up));
            if (Math.Abs(roll) >= 20) ap.Log.Add("the craft rolled " + Math.Round(roll) + "° between lift-off and the start of the turn (turned to fly the launch heading " + Math.Round(heading) + "°)");
        }

        double ThrottleFor(Vessel v, Orbit orbit, double wanted)
        {
            if (MaxQ > 0 && v.dynamicPressurekPa > MaxQ)
                wanted = Math.Min(wanted, OrbitMath.Clamp(1.0 - (v.dynamicPressurekPa - MaxQ) / (0.35 * MaxQ), 0.35, 1.0));
            return wanted;
        }

        static Vector3d HorizontalPrograde(Vessel v)
        {
            Vector3d h = Vector3d.Exclude(Guidance.Up(v), v.obt_velocity);
            return h.sqrMagnitude > 1e-6 ? h.normalized : Guidance.East(v);
        }

        // FORK: R4-199 (r4) -- the circularisation toward the plane asked. The launch heading allows for the world's spin only if the
        // whole orbital speed is built along it; the turn ends when the apoapsis reaches the target, often at a few hundred m/s over
        // the ground, and the circularisation along the horizontal prograde kept the plane of that moment, where the spin's share is
        // large: from KSC, inclination 90 asked gave 76.97 and 100 gave 85.75 (both fit about 560 m/s at the turn's end). Now the
        // burn points along the horizontal speed still needed to be on a round orbit in the plane asked (the speed's direction for
        // that inclination at this latitude, going north or south as the craft goes), so the plane is set while the speed is low and
        // the change is cheap. Not more than 20 degrees from the craft's own plane (a bigger change is left out and said in the result);
        // without an inclination asked, the burn is as before.
        Vector3d CircDirection(Vessel v, out double remaining, out bool toPlane)
        {
            CelestialBody body = v.mainBody;
            Vector3d up = Guidance.Up(v);
            Vector3d horizontal = HorizontalPrograde(v);
            double vc = OrbitMath.CircularSpeed(body, (v.CoMD - body.position).magnitude);
            remaining = vc - Vector3d.Dot(v.obt_velocity, horizontal);
            toPlane = false;
            if (!InclinationAsked) return horizontal;
            Vector3d north = Guidance.North(v), east = Vector3d.Cross(up, north).normalized;
            if (Vector3d.Dot(east, Guidance.East(v)) < 0) east = -east;
            double lat = v.latitude * Math.PI / 180.0;
            double sinB = OrbitMath.Clamp(Math.Cos(Math.Abs(Inclination) * Math.PI / 180.0) / Math.Max(1e-6, Math.Cos(lat)), -1.0, 1.0);
            double cosB = Math.Sqrt(Math.Max(0.0, 1.0 - sinB * sinB));
            if (Vector3d.Dot(horizontal, north) < 0) cosB = -cosB;   // (going south: the descending side of the same plane)
            Vector3d plane = (north * cosB + east * sinB).normalized;
            planeTooFar = Vector3d.Angle(plane, horizontal) > 20.0;   // (as of the latest look: the result says it)
            if (planeTooFar) return horizontal;
            Vector3d need = plane * vc - Vector3d.Exclude(up, v.obt_velocity);
            remaining = Vector3d.Dot(need, plane);
            toPlane = true;
            return need.sqrMagnitude > 1e-6 && remaining > 0 ? need.normalized : plane;
        }
        bool planeTooFar;
        // FORK: R4-199 (r4) -- the inclination asked beside the one reached
        string PlaneSaid() => !InclinationAsked ? "" : " (asked " + Math.Round(Inclination, 2) + "°" + (planeTooFar ? "; the craft's plane was more than 20° from it at the circularisation, so the burn kept the craft's own plane: change it with a manoeuvre (ksp_plan)" : "") + ")";

        double CircularizeBurnTime(Vessel v, Orbit orbit, out double dv)
        {
            CelestialBody body = v.mainBody;
            double rAp = orbit.ApR;
            dv = Math.Max(0, OrbitMath.CircularSpeed(body, rAp) - OrbitMath.SpeedAt(body, rAp, orbit.semiMajorAxis));
            return Guidance.BurnTime(v, dv);
        }

        /// <summary>Fail the program once thrust is needed but nothing is burning and no stage can fix that.</summary>
        void CheckPropulsion(Autopilot ap, Vessel v, double ut, string when)
        {
            Guidance.EngineStats(v, out double _, out double _, out double _, out int burning, out int _);
            if (burning > 0) { noThrustSince = -1; return; }
            if (noThrustSince < 0) { noThrustSince = ut; return; }
            if (ut - noThrustSince < 6.0) return;
            Orbit o = v.orbit;
            // FORK: R4-161 (r4) follow-up -- why nothing burns, said (was always "out of propellant or engines"): a test bot's Vector 1 lost its
            // engine when the adapter above it burnt off in the air, with 3,062 m/s of propellant aboard
            int engines = 0, flamed = 0, dry = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e)) continue;
                    engines++;
                    if (e.EngineIgnited && e.flameout) flamed++;
                    else if (Guidance.DryPropellant(e) != null) dry++;
                }
            string lost = ap.Log.RecentLosses();
            string what = engines == 0 ? "no engine left on the craft" + (lost != null ? " (" + lost + ")" : "")
                : flamed > 0 ? flamed + " engine" + (flamed == 1 ? "" : "s") + " flamed out" + (lost != null ? "; " + lost : "")
                : dry > 0 ? "out of propellant"
                : "no engine lit (" + engines + " aboard, none in the stages fired)";
            string refused = v.currentStage > 0 ? AutoStager.WouldDropLiveEngine(v) : null;   // FORK: R4-368 (r4) -- why nothing was staged
            Fail(what + " " + when + ": apoapsis " + Math.Round(o.ApA / 1000, 1) + " km, periapsis " + Math.Round(o.PeA / 1000, 1) + " km, stage " + v.currentStage
                + (refused != null ? "; nothing staged: " + refused : ""));
        }

        void SetPhysicsWarp(bool on)
        {
            if (!UseWarp) return;
            int wanted = on ? 2 : 0;
            if (TimeWarp.WarpMode == TimeWarp.Modes.LOW && TimeWarp.CurrentRateIndex != wanted) TimeWarp.SetRate(wanted, true, false);
        }

        void StopWarp()
        {
            if (warping || TimeWarp.CurrentRateIndex != 0)
            {
                TimeWarp.fetch.CancelAutoWarp();
                TimeWarp.SetRate(0, true, false);
            }
            warping = false;
        }

        /// <summary>
        /// FORK: R4-103 (r4) -- fires the next stage when everything staging acts on in it is a fairing (ModuleProceduralFairing; no
        /// engine, decoupler, docking port, clamp or parachute: every stageable module with staging on), once the craft is above 85 %
        /// of the air's depth (59.5 km at Kerbin) with the air pushing under 0.5 kPa, at once on a world without air. The auto-stager
        /// leaves such a stage alone on purpose (it stages for engines): a relay's AE-FF1 shell rode an ascent to 104 km and was fired
        /// by hand at 60 km (a test, 2026-12-09). Said in a flight event, once.
        /// </summary>
        void FairingWhenThin(Autopilot ap, Vessel v, CelestialBody body, double alt)
        {
            if (body.atmosphere && (alt < 0.85 * body.atmosphereDepth || v.dynamicPressurekPa > 0.5)) return;
            if (!StageManager.CanSeparate || v.currentStage <= 0 || ap.Stager.Pending || ap.Stager.SecondsSinceStaging < 1.5) return;
            int next = v.currentStage - 1, fairings = 0;
            foreach (Part p in v.parts)
            {
                if (p.inverseStage != next) continue;
                foreach (PartModule m in p.Modules)
                {
                    if (!m.IsStageable() || !m.stagingEnabled) continue;
                    if (m is ModuleProceduralFairing) fairings++;
                    else return;   // something else fires with it: the pilot's (or the AI's) to stage
                }
            }
            if (fairings == 0) return;
            if (!fairingSeen) ap.Log.Add("ascent: " + (fairings == 1 ? "the payload fairing comes" : fairings + " fairings come") + " off at " + Math.Round(alt / 1000.0, 1) + " km"
                + (body.atmosphere ? " (above 85 % of the air's depth, the air pushing " + Math.Round(v.dynamicPressurekPa, 2) + " kPa)" : "") + "; ksp_ascent fairing=false keeps it on");
            fairingSeen = true;
            ap.Stager.Fire(ap, "the payload fairing is jettisoned: the air is thin");
        }

        public override JObj Detail()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return null;
            return new JObj()
                .Add("target_altitude_m", TargetAltitude)
                .Add("heading", Math.Round(startedAt < 0 ? LaunchHeading(v, Inclination, TargetAltitude) : heading, 1))   // FORK: R4-199 (r4) -- not the default 90 before the first frame
                .Add("apoapsis_m", Math.Round(v.orbit.ApA))
                .Add("periapsis_m", Math.Round(v.orbit.PeA))
                .Add("altitude_m", Math.Round(v.altitude));
        }

        public override void OnEnd(Autopilot ap)
        {
            StopWarp();
            if (!ap.HandingOver) ap.SetThrottle(0);
            ap.Throttle = null;
            ap.Stager.Enabled = false;
            ap.SetAttitude(AttitudeMode.Off);
        }
    }
}
