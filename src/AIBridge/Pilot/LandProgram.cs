using System;
using System.Collections.Generic;
using AIBridge.Api;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Powered landing: cancel the sideways speed while holding altitude, drop straight down, then brake
    /// as late as is safe and settle onto the surface at walking pace. Without a target it lands wherever
    /// the vessel happens to be. With one it first flies a de-orbit burn (the prelude), coasts until the
    /// braking curve says "now", and then stops over the spot before letting itself down.
    /// </summary>
    public sealed class LandProgram : Program
    {
        public override string Name => HasTarget ? "landing at " + TargetLabel : "powered landing";
        public override bool Powered => true;   // FORK: cs72 (r4) -- settles first (SettleGate)

        public double TouchdownSpeed = 1.5;
        public double SafetyFactor = 1.2;
        // FORK: R4-58 (r4) -- the last metres straight down: below FinalBand the descent stops until the sideways speed is under
        // 0.3 m/s and the craft within 4 deg of upright (a hover of up to 20 s), then down at TouchdownSpeed + 1 at most; and the
        // touchdown's speeds and tilt in the result. A 9.7 m lander touched down at 1.4-1.6 m/s sideways and 10 deg off upright
        // (the drift nulled only by a 0.08 lean) and fell over each time
        public bool NullDrift = true;
        const double FinalBand = 15.0, DriftOk = 0.3, TiltOk = 4.0, HoverMaxS = 20.0;
        bool straightDown, hoverGaveUp;
        // FORK: R4-311 (r4) -- the final band's drift time from how fast the craft leans, the hover's time, the first contact, lift-off heights
        double bandTau = DriftTau, bandTauUt = -1, bandTurnAccel = double.NaN, hoverMaxUsed = double.NaN, liftMaxH, giveUpDrift, giveUpTilt;
        bool bandTauSaid;
        string firstContact;
        // FORK: R4-151 (r4) -- with NullDrift on an airless body, from the end of the braking down: the drop takes its drift out in short
        // burns (DropDrift) and the final descent tilts the thrust against it all the way (fromDrop), both toward the spot at a walk
        // (WalkVelocity); and the final descent is flown at a thrust-to-weight of FinalTwr at most, the engines' thrust limiters lowered
        // for it and given back at the end (LimitThrust, RestoreThrust)
        const double FinalTwr = 4.0, Walk = 0.25, DriftOn = 0.15, DriftOff = 0.05, DriftTau = 2.0, DropLean = 15.0, FinalLean = 20.0;
        bool fromDrop, driftPulse;
        double behindSince = -1, limitFraction = 1.0;
        List<KeyValuePair<ModuleEngines, float>> limited;
        // FORK: R4-142 v2 (r4) -- the seconds the braking curve allows for turning the engine round at its end, now on airless bodies too
        // (upstream: a constant inside BrakeToTarget, used through thin air only); Coast starts the braking on the same curve
        const double Swing = 2.0;
        // FORK: R4-360 (r4) -- the creep's turn-round time from how fast this craft turns (read once a second), and since when the
        // braking first came within 50 m of the spot (the chase limit)
        double turnRound = 4.0, turnRoundUt = -1, creepSince = -1;
        // FORK: R4-360 (r4) -- after a drop by the chase limit the walk back is faster (WalkVelocity): up to WalkBack m/s, the distance
        // over walkTau s. At the normal walk (0.25 m/s) a test drop 40 m out at 3 m/s away from the spot drifted to 98 m while the slow
        // craft took its drift out and landed 52 m off
        const double WalkBack = 2.0;
        double walkMax = Walk, walkTau = 20.0;
        // FORK: R4-360 v2 (r4) -- a craft that turns slowly (TurnRoundTime over 4 s) brakes on a gentler curve with a longer turn allowance,
        // and its corrections are softer: the height hold and the push across the track by TurnFactor squared, the ride down the curve
        // by TurnFactor. With the light lander's gains a 42.6 t stack (1.06 m/s² of thrust, 11.7 s to turn round) chased its own commands:
        // the wanted pitch swung between -12 and +61 degrees and the heading by up to 75 every 30-40 s (a 1 m/s error in the sink asked
        // for 40 % of its thrust, 2.5 m/s across the track for all of it), the push pointed 30-65 degrees off for most of the braking,
        // it fell behind the curve from its start 14.3 km out and passed the spot at 28 m/s; it stopped 946 m beyond. Light landers
        // (4 s) fly exactly as before.
        double TurnFactor => 4.0 / Math.Max(4.0, turnRound);
        double BrakeShare => 0.8 * Math.Sqrt(TurnFactor);
        double SwingTime => Math.Max(Swing, 0.5 * turnRound);
        void ReadTurnRound(Vessel v)
        {
            double now = Planetarium.GetUniversalTime();
            if (now - turnRoundUt > 1.0 || turnRoundUt < 0) { turnRoundUt = now; turnRound = TurnRoundTime(v); }
#if DEV
            if (devOldCreep) turnRound = 4.0;
#endif
        }
#if DEV
        static bool devOldCreep;
        /// <summary>Dev (R4-360): "on" flies the braking the old way (4 s turn-round, so also the light lander's curve and gains; no chase limit, no thrust while turning
        /// above 30 m/s), for a before/after on one craft.</summary>
        public static string DevOldCreep(string arg) { devOldCreep = arg == "on"; return "old creep " + (devOldCreep ? "on (old)" : "off (new)"); }
#endif
        // FORK: R4-91 v2 (r4) -- the arrival is steep (a hop's arc): braked against the direction of travel, as through thin air
        bool steepArrival;
        // FORK: R4-192 (r4) -- ballistic hops flown toward a far spot instead of a hover-and-creep, when the hop burn began
        int hops;
        double hopSince = -1;
        bool hopHoldTold;   // FORK: R4-301 (r4) -- said once a hop that the start turn's height hold began
        const double HopFrom = 3000;
        // (hops up to three quarters of the body's radius: the damped gravity passes settle out to 1.5 radii, under circular speed;
        // a quarter, the first limit, was 15 km on Minmus and sent a 33 km hop back to the 25 m/s creep: 777 s, about 510 m/s)
        const double HopTo = 0.75;
        // FORK: R4-91 v3 (r4) -- a steep arrival whose braking against the travel would end at or past the spot (it must shed its
        // speed); false: the arc falls short and the sideways speed is needed to get there
        bool steepLong;
        double hoverSince = -1, tdDown = double.NaN, tdSideways, tdTilt;
        // FORK: R4-130 (r4) -- the ground below the centre of mass as the terrain's collider has it (see GroundBelow)
        double ground = double.NaN;
        public bool UseWarp = true;
        public bool AutoStage = true;

        public bool HasTarget;
        public double TargetLat, TargetLon;
        public string TargetLabel = "the target";
        /// <summary>
        /// Set when landing through air: there is no point fighting the wind to cancel sideways speed (drag
        /// does that), so the vessel falls tail-first and makes one braking burn sized on its whole speed.
        /// </summary>
        public bool InAtmosphere;
        /// <summary>
        /// Set when aiming for a spot through air too thin to do the braking (Duna): the vessel arrives
        /// fast and sinking, so the braking burn has to stop the fall as well as the sideways speed, and
        /// ends at <see cref="ArriveHeight"/> above the spot.
        /// </summary>
        public bool ThinAir;
        public double ArriveHeight = 2500;
        /// <summary>True once the sideways speed is gone and the vessel is coming straight down.</summary>
        public bool OverTheSpot => state == State.Drop || state == State.FinalDescent || state == State.Settled;
        /// <summary>A program to finish first (the de-orbit burn), if any.</summary>
        public Program Prelude;
        // FORK: cs70 (r4) phase 2 (review H2) -- the de-orbit burn's alarm (the landing itself: a flight hold, phase 3)
        public override double BurnAlarmUT => Prelude != null && !Prelude.Done ? Prelude.BurnAlarmUT : double.NaN;
        /// <summary>When the de-orbit plan expects to be over the target; NaN without a plan.</summary>
        public double PlannedArrivalUT = double.NaN;
        /// <summary>FORK: R4-261 (r4) follow-up -- the plan's estimate for the descent after the de-orbit burn (m/s), for the finish line.</summary>
        public double EstimateDv = double.NaN;
        int startStage = -1;

        enum State { Coast, Brake, Drop, FinalDescent, Settled, Hop }   // FORK: R4-192 (r4) -- Hop
        State state = State.Brake;
        bool started, stagerWasOn, warping, gearCommanded, railsWarping, nearWarping;
        double bottomOffset, bottomAge = 1e9, settledSince = -1, noThrustSince = -1, startDv, targetAltitude, distance = double.NaN, coastSince = -1;
        // FORK: R4-334 (r4) -- the quiet end: once settled, the hold and SAS let go and the craft is watched QuietS more at rest
        double quietSince = -1, quietTilt;
        bool quietSasChosenOff;
        const double QuietS = 3.0, QuietLeanDeg = 3.0;
        Vector3d toTarget;
        // FORK: R4-167 (r4) -- the untargeted braking through the alignment gate: thrust by the cosine of the error beyond 8 deg
        // (upstream: 0 for as long as the turn took), a steering throttle when the craft does not turn back; past the wait limit it is
        // said once (a landing does not stop for it: the final descent takes over at 300 m)
        readonly AlignGate brakeGate = new AlignGate { What = "the braking direction", FullDeg = 8, Proportional = true };
        /// <summary>FORK: R4-169 (r4) -- beyond this tilt a landed craft has tipped over.</summary>
        public const double TippedDeg = 30;

        /// <summary>
        /// FORK: R4-331 (r4) -- tipped over: more than TippedDeg from upright AND more than TippedDeg off square to the ground under
        /// it. A wide-legged Minmus hopper stood on its six legs 30.5 deg from upright on 21.7 deg ground (square to it within a few
        /// degrees) and the upright bar alone failed the landing and its flight plan; a craft on its side is far off both.
        /// </summary>
        public static bool TippedOver(Vessel v, out double tilt, out double offGround)
        {
            Vector3d axis = Guidance.ThrustAxis(v);
            tilt = Vector3d.Angle(axis, Guidance.Up(v));
            offGround = Vector3d.Angle(axis, FlatGround.GroundNormal(v.mainBody, v.latitude, v.longitude));
            return !v.Splashed && tilt > TippedDeg && offGround > TippedDeg;
        }

#if DEV
        /// <summary>Dev probe (R4-331): the flown craft's tilt, how far off square to the ground, the slope, and the verdict.</summary>
        public static string DevTipProbe(string _)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return "no craft flown";
            bool tipped = TippedOver(v, out double tilt, out double offGround);
            return v.GetDisplayName() + ": tilt " + Math.Round(tilt, 1) + " deg, off square to the ground " + Math.Round(offGround, 1) + " deg, slope "
                + Math.Round(FlatGround.Slope(v.mainBody, v.latitude, v.longitude), 1) + " deg (4 m: normal-to-up " + Math.Round(Vector3d.Angle(FlatGround.GroundNormal(v.mainBody, v.latitude, v.longitude), Guidance.Up(v)), 1)
                + "), situation " + v.situation + ", speed " + Math.Round(v.srfSpeed, 2) + " -> " + (tipped ? "TIPPED" : "standing") + SteepStanding(v, tilt, offGround);
        }
#endif

        /// <summary>FORK: R4-331 (r4) -- said in the result when a craft stands steep but square to the ground (not tipped over).</summary>
        public static string SteepStanding(Vessel v, double tilt, double offGround)
        {
            if (v.Splashed || tilt <= TippedDeg) return "";
            return "; it stands " + Math.Round(tilt, 1) + " deg from upright, " + Math.Round(offGround, 1) + " deg off square to the ground (on steep ground, not tipped over)";
        }
        bool brakeGateTold;

        // FORK: R4-195 (r4) -- lift-offs after a touchdown. A lander aimed 16 m from a wreck of the crew's own craft came down with legs on
        // the ground and on the wreck's parts: the game flicked LANDED/SUB_ORBITAL hundreds of times, each flick more than 1 m above the
        // ground below sent the program back to its final descent and the hover lifted it again, for 14 minutes and 700 m/s. From the
        // third lift-off there is no hover, and a craft low and slow stays touched down wherever it rests (on parts, on a rock).
        int liftOffs;
        double firstLiftUT = -1, stillSince = -1;
        bool heldUp;
        const int BounceLimit = 3;

        /// <summary>
        /// FORK: R4-195 (r4) -- the craft on <paramref name="body"/> resting within <paramref name="within"/> m of <paramref name="at"/>
        /// (landed, splashed or on the pad: wrecks, debris, flags, kerbals), nearest first, as "name (N m)", or null; not <paramref name="self"/>.
        /// </summary>
        public static string CraftNear(CelestialBody body, Vector3d at, Vessel self, double within, out double nearest)
        {
            nearest = double.NaN;
            if (body == null || FlightGlobals.Vessels == null) return null;
            var found = new List<KeyValuePair<double, string>>();
            foreach (Vessel o in FlightGlobals.Vessels)
            {
                if (o == null || o == self || o.mainBody != body || o.vesselType == VesselType.SpaceObject) continue;
                if (!o.LandedOrSplashed && o.situation != Vessel.Situations.PRELAUNCH) continue;
                Vector3d pos = o.loaded ? o.GetWorldPos3D() : body.GetWorldSurfacePosition(o.latitude, o.longitude, o.altitude);
                double d = (pos - at).magnitude;
                if (d <= within) found.Add(new KeyValuePair<double, string>(d, o.GetDisplayName() + (o.vesselType == VesselType.Flag ? " (a flag)" : o.vesselType == VesselType.Debris ? " (debris)" : "") + " (" + Math.Round(d) + " m)"));
            }
            if (found.Count == 0) return null;
            found.Sort((x, y) => x.Key.CompareTo(y.Key));
            nearest = found[0].Key;
            var names = new List<string>();
            foreach (KeyValuePair<double, string> f in found) if (names.Count < 4) names.Add(f.Value);
            return string.Join(", ", names.ToArray()) + (found.Count > 4 ? " and " + (found.Count - 4) + " more" : "");
        }

        /// <summary>
        /// FORK: R4-289 (r4) -- craft resting within this many metres of the aim that can catch a lander's legs (not flags, kerbals on EVA or
        /// deployed science), nearest first: "name (N m)". Left out: the craft flown, the one aimed beside (skip), and any named in allowed
        /// (names separated by commas, or "all"). Empty when none.
        /// </summary>
        public static List<string> CraftInTheWay(CelestialBody body, Vector3d at, Vessel self, double within, Vessel skip, string allowed)
        {
            var found = new List<KeyValuePair<double, string>>();
            var names = new List<string>();
            string allow = (allowed ?? "").Trim();
            if (body == null || FlightGlobals.Vessels == null || allow.Equals("all", StringComparison.OrdinalIgnoreCase) || allow.Equals("true", StringComparison.OrdinalIgnoreCase)) return names;
            var allowList = new List<string>();
            foreach (string s in allow.Split(',')) if (s.Trim().Length > 0) allowList.Add(s.Trim());
            foreach (Vessel o in FlightGlobals.Vessels)
            {
                if (o == null || o == self || o == skip || o.mainBody != body) continue;
                switch (o.vesselType)
                {
                    case VesselType.SpaceObject: case VesselType.Flag: case VesselType.EVA:
                    case VesselType.DeployedScienceController: case VesselType.DeployedSciencePart: case VesselType.DeployedGroundPart:
                        continue;
                }
                if (!o.LandedOrSplashed && o.situation != Vessel.Situations.PRELAUNCH) continue;
                string name = o.GetDisplayName();
                if (allowList.Exists(s => s.Equals(name, StringComparison.OrdinalIgnoreCase) || s == o.persistentId.ToString())) continue;
                Vector3d pos = o.loaded ? o.GetWorldPos3D() : body.GetWorldSurfacePosition(o.latitude, o.longitude, o.altitude);
                double d = (pos - at).magnitude;
                if (d <= within) found.Add(new KeyValuePair<double, string>(d, name + " (" + Math.Round(d) + " m)"));
            }
            found.Sort((x, y) => x.Key.CompareTo(y.Key));
            foreach (KeyValuePair<double, string> f in found) names.Add(f.Value);
            return names;
        }

        /// <summary>Direction over the ground to the target and how far it is, following the curve of the surface.</summary>
        void Locate(Vessel v, Vector3d up)
        {
            CelestialBody body = v.mainBody;
            Vector3d spot = body.GetWorldSurfacePosition(TargetLat, TargetLon, targetAltitude);
            Vector3d spotUp = (spot - body.position).normalized;
            distance = Math.Acos(OrbitMath.Clamp(Vector3d.Dot(up, spotUp), -1, 1)) * (body.Radius + targetAltitude);
            Vector3d flat = Vector3d.Exclude(up, spotUp);
            toTarget = flat.sqrMagnitude > 1e-12 ? flat.normalized : Vector3d.zero;
        }

        public override void Tick(Autopilot ap, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            CelestialBody body = v.mainBody;
            WaitingFor = null;   // FORK: R4-167 (r4) -- set again below while the braking waits for the craft to turn
            if (Prelude != null)
            {
                // The de-orbit burn runs as a program of its own; this one takes over when it is done.
                Prelude.Tick(ap, v);
                // FORK: R4-360 v2 (r4) -- the turn-round time under thrust (the gimbals turn too), kept for the braking start in the coast
                if (v.ctrlState != null && v.ctrlState.mainThrottle > 0.5f) ReadTurnRound(v);
                Phase = "de-orbit burn: " + Prelude.Phase;
                WaitingFor = Prelude.WaitingFor;
                if (!Prelude.Done) return;
                Prelude.OnEnd(ap);
                if (Prelude.Failed) { Fail("de-orbit burn failed: " + Prelude.Result); return; }
                ap.Log.Add("de-orbit burn done: " + Prelude.Result);
                Prelude = null;
                return;
            }
            if (!started) Begin(ap, v);
            if (!v.IsControllable) { Fail("lost control of the vessel"); return; }

            if (ut - bottomAge > 2.0) { bottomOffset = LowestPointBelowCoM(v, true); bottomAge = ut; }
            Vector3d up = Guidance.Up(v);
            ground = GroundBelow(v, up);
            double height = ground - bottomOffset;
            Vector3d horizontalVelocity = Vector3d.Exclude(up, v.srf_velocity);
            double horizontalSpeed = horizontalVelocity.magnitude;
            double descentRate = -v.verticalSpeed;
            double gravity = Guidance.LocalGravity(v);

            Guidance.EngineStats(v, out double maxThrust, out double _, out double _, out int burning, out int _);
            double thrustAccel = maxThrust / Math.Max(1e-6, v.totalMass);
            double planAccel = PlanAccel(v, thrustAccel);
            if (HasTarget) Locate(v, up);

            if (v.LandedOrSplashed && state != State.Settled)
            {
                // FORK: R4-58 (r4) -- the touchdown as it was: speeds and tilt, for the result
                if (double.IsNaN(tdDown)) { tdDown = descentRate; tdSideways = horizontalSpeed; tdTilt = Vector3d.Angle(Guidance.ThrustAxis(v), up); firstContact = Contact(v, up); }
                ap.SetThrottle(0);
                state = State.Settled;
                if (settledSince < 0) settledSince = ut;   // FORK: R4-138 (r4) -- kept through the legs' bounce (see Settled)
            }

            if (state != State.Settled && state != State.Coast && burning == 0)
            {
                if (noThrustSince < 0) noThrustSince = ut;
                Phase = "no engine running, waiting for staging";
                ap.SetAttitude(AttitudeMode.SurfaceRetrograde);
                if (ut - noThrustSince > 6.0 || (!AutoStage && ut - noThrustSince > 1.0))
                {
                    string refused = AutoStage && v.currentStage > 0 ? AutoStager.WouldDropLiveEngine(v) : null;   // FORK: R4-368 (r4) -- why nothing was staged
                    Fail("no working engine with fuel at " + Math.Round(height) + " m above the ground, descending at " + Math.Round(descentRate, 1) + " m/s"
                        + (refused != null ? "; nothing staged: " + refused : "") + Power.UnlitEnginesText(v));
                }
                return;
            }
            noThrustSince = -1;

            switch (state)
            {
                case State.Coast:
                {
                    // Falling toward the low point of the descent orbit. Brake when the speed still to be
                    // lost needs all of the distance that is left.
                    double r0 = (v.CoMD - body.position).magnitude;
                    double orbital = Vector3d.Exclude(up, v.obt_velocity).magnitude;
                    double holding = Math.Max(0, gravity - orbital * orbital / r0);
                    if (burning > 0 && TooWeak(v, planAccel, 1.02)) return;
                    double usable = Math.Sqrt(Math.Max(0.01, Math.Pow(planAccel * 0.95, 2) - holding * holding));
                    double along = Vector3d.Dot(horizontalVelocity, toTarget);
                    // FORK: R4-142 v2 (r4) -- and the distance covered in the turn allowance the braking curve now keeps at its end
                    // FORK: R4-360 v2 (r4) -- this craft's braking share and turn allowance (BrakeToTarget's curve; 0.8 and 2 s for a light lander),
                    // from the turn-round time read under the de-orbit burn's thrust; read once here with the engine off only when there was no burn
                    // (the reaction wheels alone: slower, so the braking starts earlier)
                    if (turnRoundUt < 0) ReadTurnRound(v);
                    double needed = along > 0 ? along * along / (2.0 * BrakeShare * usable) + along * SwingTime : 0;
                    bool tooLow = false;
                    double lowIn = double.MaxValue;
                    // FORK: R4-91 (r4) -- also an airless arrival that is falling (a hop's arc, deorbit=false): the braking distance
                    // with the fall in it, and braking at once when the burn would end too low (r3/r4: thin air only; a Mun hop from a
                    // 7-9 km apex braked on the sideways speed alone, or below 1500 m, and overshot by 6.4 km)
                    // (steep: falling faster than a sixth of the sideways speed; a de-orbit's flat arrival keeps the braking it had)
                    bool steep = !ThinAir && descentRate > 10 && descentRate > horizontalSpeed / 6.0;
                    if ((ThinAir || steep) && along > 1)
                    {
                        // Arriving on a slant: the burn goes against the direction of travel, so step it
                        // through to see how far it carries and how much height it uses up.
                        StopPoint(along, descentRate, 0.8 * 0.95 * planAccel, holding, out needed, out double drop);
                        if (steep) steepLong = needed >= 0.9 * distance;   // FORK: R4-91 v3 (r4)
                        double over = Math.Min(height, v.altitude - targetAltitude);
                        tooLow = descentRate > 0 && over - drop < 900;
                        // (roughly when that happens, falling as now: a warp ends well before it)
                        double left = Math.Max(0, over - drop - 900);
                        if (descentRate > 0) lowIn = holding > 1e-3 ? (-descentRate + Math.Sqrt(descentRate * descentRate + 2 * holding * left)) / holding : left / descentRate;
                    }
                    double spare = distance - needed;
                    // The braking estimate only means something once the target is ahead and fairly near;
                    // before that, go by when the de-orbit plan said the vessel would get there.
                    bool closing = along > 0.5 * horizontalSpeed && distance < 0.25 * Math.PI * body.Radius;
                    double eta = closing ? spare / along : double.MaxValue;
                    double arrival = double.IsNaN(PlannedArrivalUT) ? double.NaN : PlannedArrivalUT - ut;
                    Phase = "coasting to the braking point, " + Math.Round(distance / 1000.0, 1) + " km from " + TargetLabel +
                            (closing ? ", braking in " + Math.Round(Math.Max(0, eta)) + " s" : !double.IsNaN(arrival) ? ", overhead in " + Math.Round(arrival) + " s" : "");
                    ap.SetThrottle(0);
                    // FORK: R4-91 v3 (r4) -- a steep arrival points where its braking will: against the travel when it would overshoot,
                    // else mostly up and a little back (the ordinary braking holds the height and keeps the sideways speed)
                    if (steep && !steepLong && horizontalSpeed > 1)
                    {
                        ap.FixedDirection = (up * 0.85 - horizontalVelocity.normalized * 0.5).normalized;
                        ap.SetAttitude(AttitudeMode.Fixed);
                    }
                    else ap.SetAttitude(AttitudeMode.SurfaceRetrograde);
                    if (coastSince < 0) coastSince = ut;
                    if (burning == 0 && thrustAccel <= 0) { Fail("no working engine for the braking burn"); return; }
                    if (UseWarp && TimeWarp.CurrentRateIndex == 0 && ut - coastSince > 2)
                    {
                        // Skip ahead, first to a few minutes before arrival, then to just before the braking point.
                        // FORK: R4-170 (r4) -- through the warp watch: it stops the warp 30 s before ground on the way (a ridge before the spot)
                        if (!closing && !double.IsNaN(arrival) && arrival > 400 && !railsWarping) { WarpWatch.WarpTo(ut + arrival - 300); railsWarping = true; }
                        else if (closing && Math.Min(eta, lowIn) > 90 && !nearWarping) { WarpWatch.WarpTo(ut + Math.Min(eta, lowIn) - 45); nearWarping = true; railsWarping = true; }
                    }
                    if ((closing && eta <= 2.0) || (height < 1500 && descentRate > 0) || tooLow)
                    {
                        if (TimeWarp.CurrentRateIndex != 0) { TimeWarp.fetch.CancelAutoWarp(); TimeWarp.SetRate(0, true, false); }
                        state = State.Brake;
                        steepArrival = steep && steepLong;   // FORK: R4-91 v2, v3 (r4) -- against the travel only when it would overshoot
                        // FORK: R4-142 v2 (r4) -- and why, when it is not the braking curve
                        ap.Log.Add("braking burn started " + Math.Round(distance / 1000.0, 1) + " km from " + TargetLabel + " at " + Math.Round(horizontalSpeed) + " m/s" +
                                   (closing && eta <= 2.0 ? "" : height < 1500 && descentRate > 0 ? " (early: the ground " + Math.Round(height) + " m below)" : " (early: a later burn would end too low)"));
                    }
                    else if (ThinAir && along < 0 && ut - coastSince > 5)
                    {
                        // Past the spot already: stop here rather than fly on.
                        state = State.Brake;
                        ap.Log.Add("past " + TargetLabel + " by " + Math.Round(distance / 1000.0, 1) + " km: braking now");
                    }
                    else if (along < 0 && distance > 20000 && ut - coastSince > 30 && (double.IsNaN(arrival) || arrival < -120))
                    {
                        Fail("flying away from " + TargetLabel + " (" + Math.Round(distance / 1000.0) + " km behind); plan the de-orbit again");
                        return;
                    }
                    break;
                }

                case State.Hop:
                    FlyHop(ap, v, up, thrustAccel, gravity, height, descentRate, ut);   // FORK: R4-192 (r4)
                    break;

                case State.Brake:
                {
                    if (HasTarget)
                    {
                        // FORK: R4-91 v2 (r4) -- a steep arrival too: the burn against the direction of travel, where the coast already
                        // points, and on at once (a hop arc, 2026-12-10: the ordinary braking wanted the thrust nearly straight up,
                        // waited for the lander to turn there with the throttle at 0 for 13 of its first 17 s, fell from 2.7 km at 72 to
                        // 89 m/s and hit 2.2 km short at 25 m/s); the ordinary braking below 60 m/s, as through thin air
                        if ((ThinAir || steepArrival) && v.srfSpeed > 60.0)
                        {
                            BrakeThroughAir(ap, v, up, horizontalVelocity, thrustAccel, planAccel, gravity, height, descentRate);
                            break;
                        }
                        if (BrakeToTarget(ap, v, up, horizontalVelocity, thrustAccel, planAccel, gravity, height, descentRate)) break;
                        return;
                    }
                    if (horizontalSpeed < 2.0)
                    {
                        ap.SetThrottle(0);
                        state = State.Drop;
                        break;
                    }
                    if (TooWeak(v, planAccel, 1.15)) return;
                    Phase = "braking, " + Math.Round(horizontalSpeed) + " m/s sideways, " + Math.Round(height) + " m up";
                    // Tilt the thrust upward just enough that the vessel neither climbs nor sinks while it slows.
                    double r = (v.CoMD - body.position).magnitude;
                    double orbitalHorizontal = Vector3d.Exclude(up, v.obt_velocity).magnitude;
                    double weight = gravity - orbitalHorizontal * orbitalHorizontal / r;
                    double wantedSink = height > 4000 ? Math.Min(40.0, (height - 4000) / 150.0) : 0.0;
                    double upAccel = weight + 0.4 * (descentRate - wantedSink);
                    double sin = OrbitMath.Clamp(upAccel / thrustAccel, -0.15, 0.85);
                    Vector3d direction = (-horizontalVelocity.normalized * Math.Sqrt(1.0 - sin * sin) + up * sin).normalized;
                    ap.FixedDirection = direction;
                    ap.SetAttitude(AttitudeMode.Fixed);
                    // FORK: R4-167 (r4) -- the gate (upstream: full within 8 deg, else 0)
                    brakeGate.LimitS = WaitLimit;
                    double share = brakeGate.Share(v, ap.AngleError, ut);
                    WaitingFor = brakeGate.Waiting(ut);
                    if (brakeGate.TimedOut(ut) && !brakeGateTold) { brakeGateTold = true; ap.Log.Add("landing: " + brakeGate.TimedOutText(ut) + "; braking on at a share of the thrust"); }
                    ap.SetThrottle(OrbitMath.Clamp(horizontalSpeed / Math.Max(0.5, thrustAccel * 1.5), 0.1, 1.0) * share);
                    if (height < 300 && descentRate > 5)
                    {
                        // Ran out of room: stop worrying about sideways speed and save the ship.
                        state = State.FinalDescent;
                    }
                    break;
                }

                case State.Drop:
                {
                    Phase = "falling, " + Math.Round(height) + " m up at " + Math.Round(descentRate) + " m/s";
                    // FORK: R4-151 (r4) -- airless, with NullDrift: the drift is taken out on the way down. Upstream fell with the throttle
                    // at 0, keeping the up to 1.5 m/s the braking may stop with: a 4.3 t lander in an offline test drifted 70-80 m on the
                    // Mun and 180 m from 2.8 km up on Minmus (where a falling craft also drifts east as the ground turns under it)
                    bool holdDrift = NullDrift && !InAtmosphere;
                    if (holdDrift) DropDrift(ap, v, up, horizontalVelocity, gravity, thrustAccel);
                    else
                    {
                        ap.SetThrottle(0);
                        ap.FixedDirection = SteerUpright(up, horizontalVelocity, descentRate, v, Vector3d.zero);
                        ap.SetAttitude(AttitudeMode.Fixed);
                    }
                    if (TooWeak(v, planAccel, 1.02)) return;
                    // FORK: R4-151 (r4) -- the final burn planned on the thrust it will have (see LimitThrust)
                    double cap = holdDrift ? ThrustCap(thrustAccel, gravity) : 1.0;
                    double net = Math.Max(0.1, planAccel * cap - gravity);
                    double stopping = descentRate > 0 ? descentRate * descentRate / (2.0 * net) : 0.0;
                    double trigger = stopping / 0.7 * SafetyFactor + descentRate * 1.0 + 20.0;
                    if (InAtmosphere && descentRate > 0)
                    {
                        // Through air the burn has to kill the sideways speed as well. It takes speed / net
                        // seconds, during which the vessel keeps sinking at up to its present rate.
                        double burnTime = v.srfSpeed / net;
                        trigger = Math.Max(trigger, descentRate * burnTime * 0.6 / 0.7 * SafetyFactor + descentRate * 2.5 + 30.0);
                    }
                    SetPhysicsWarp(height > trigger + Math.Max(600.0, descentRate * 25.0) && !driftPulse);   // FORK: R4-151 (r4) -- not in a burn
                    if (height <= trigger)
                    {
                        SetPhysicsWarp(false);
                        Gear.Set(v, true);
                        state = State.FinalDescent;
                        // FORK: R4-151 (r4) -- the final descent holds the drift from here (see FinalDescent), at the thrust planned on
                        if (holdDrift) { fromDrop = true; driftPulse = false; LimitThrust(ap, v, cap, thrustAccel / Math.Max(1e-6, gravity)); }
                    }
                    break;
                }

                case State.FinalDescent:
                {
                    Phase = "final descent, " + Math.Round(Math.Max(0, height), 1) + " m up at " + Math.Round(descentRate, 1) + " m/s";
                    SetPhysicsWarp(false);
                    if (!gearCommanded || !Gear.IsDown(v)) { Gear.Set(v, true); gearCommanded = true; }
                    // FORK: R4-58 (r4) -- the final band: no drift toward the target in it, a firmer lean against the drift, and a hold
                    // (descent stopped) until the drift and the tilt are small; then straight down
                    bool band = NullDrift && !InAtmosphere && height < FinalBand && thrustAccel > gravity * 1.05;
                    // FORK: R4-281 (r4) -- upright, the hover's lift and the verdict read the engines' push, not the root part (an inverted
                    // lander standing on its legs read 179.9 deg and hovered 51 s for a tilt it could never lose)
                    double tilt = Vector3d.Angle(Guidance.ThrustAxis(v), up);
                    // FORK: R4-151 (r4) -- a hover that ends gives the next its own time (upstream timed every hover from the first: a lander
                    // that bounced on a slope after touching down at 0.1 m/s sideways "gave up after 20 s" at once)
                    if (band && !straightDown && horizontalSpeed < DriftOk && tilt < TiltOk) { straightDown = true; hoverSince = -1; }
                    if (straightDown && (horizontalSpeed > 2 * DriftOk || tilt > 2 * TiltOk)) straightDown = false;
                    bool hold = band && !straightDown && !hoverGaveUp && liftOffs < BounceLimit;   // FORK: R4-195 (r4) -- no hover after bounces
                    // FORK: R4-130 (r4) -- on a small body the hover may last longer (it costs little: gravity's worth of delta-v a
                    // second) and leans harder: a lean's push sideways is gravity times the lean, so the same lean nulled a drift
                    // three times slower on Minmus than on the Mun (2.6 m/s took longer than the 20 s allowed)
                    // FORK: R4-311 (r4) -- in the band the drift is taken out over bandTau (2 s, longer for a craft that leans slowly), and the
                    // hover may last 4 of those
                    if (band && fromDrop && (bandTauUt < 0 || ut - bandTauUt > 1.0)) { bandTauUt = ut; BandTau(ap, v); }
                    double hoverMax = Math.Min(60.0, Math.Max(HoverMaxFor(gravity), 4.0 * bandTau));
                    if (hold) hoverMaxUsed = hoverMax;
                    if (hold) { if (hoverSince < 0) hoverSince = ut; if (ut - hoverSince > hoverMax) { hoverGaveUp = true; hold = false; giveUpDrift = horizontalSpeed; giveUpTilt = tilt; } }
                    if (liftOffs > 0 && !v.LandedOrSplashed && height > liftMaxH) liftMaxH = height;
                    if (!fromDrop)   // FORK: R4-151 (r4) -- after the drop the thrust is tilted against the drift instead (below)
                    {
                        // With a target, keep drifting toward it until the last few metres.
                        Vector3d drift = HasTarget && height > (NullDrift ? FinalBand : 12) && distance > 2 && distance < 2000 ? toTarget * Math.Min(8.0, 0.12 * distance) : Vector3d.zero;
                        ap.FixedDirection = SteerUpright(up, horizontalVelocity, descentRate, v, drift, band ? BandLeanGain(gravity) : 0.08);
                    }
                    if (hold) Phase = "final hover, " + Math.Round(Math.Max(0, height), 1) + " m up: " + Math.Round(horizontalSpeed, 2) + " m/s sideways, " + Math.Round(tilt, 1) + " deg from upright";
                    ap.SetAttitude(AttitudeMode.Fixed);
                    double net = Math.Max(0.1, planAccel - gravity);
                    // Follow a braking curve: at each height, the fastest descent that 70% of the available
                    // deceleration can still stop a few metres above the ground. Riding the curve needs that
                    // deceleration continuously (the feed-forward term); the last term corrects any error.
                    const double share = 0.7, flare = 5.0;
                    double room = Math.Max(0.0, height - flare);
                    double allowed = Math.Sqrt(2.0 * share * net * room) + TouchdownSpeed;
                    double curve = allowed;
                    // FORK: R4-151 (r4) -- after the drop, down to the final band's pace on the same share of the braking before reaching it
                    // (the curve reaches the band at 5-6 m/s, leaving 10 m to get down to 2 m/s: at a thrust-to-weight of about 4 the
                    // throttle was full all the way and the hover began 6 m up)
                    if (fromDrop && !band) allowed = Math.Min(allowed, Math.Sqrt(Math.Pow(TouchdownSpeed + 1.0, 2) + 2.0 * share * net * Math.Max(0.0, height - FinalBand)));
                    if (hold) allowed = 0.0;                                            // FORK: R4-58 (r4) -- the hover
                    else if (band) allowed = Math.Min(allowed, TouchdownSpeed + 1.0);   // FORK: R4-58 (r4) -- then slowly, straight down
                    // While still moving fast sideways (coming in through air), brake on the whole speed.
                    double falling = (InAtmosphere || ThinAir) && v.srfSpeed > 25.0 ? Math.Max(descentRate, v.srfSpeed) : descentRate;
                    double onCurve = OrbitMath.Clamp((falling - 0.8 * allowed) / Math.Max(0.5, 0.2 * allowed), 0.0, 1.0);
                    double feedForward = room > 0.0 ? share * net * onCurve : 0.0;
                    double accel = gravity + feedForward + (falling - allowed) / 0.5;
                    if (fromDrop)
                    {
                        // FORK: R4-151 (r4) -- the thrust tilted to take out the speed across the ground in about DriftTau s (toward the spot
                        // at a walk above the band, none in it), at most FinalLean degrees off upright, the lean worked out on the push the
                        // braking wants (at least the weight), so it gives the same push across the ground at any thrust. Upstream leaned by
                        // the drift times a gain: its push across the ground grew with the thrust (3-5 m/s² at a thrust-to-weight of 9 to
                        // 30), it drifted toward the spot at up to 8 m/s until 15 m up, reached the band at 5-8.5 m/s sideways, and on
                        // Minmus the lander, turning fast on its engine's gimbal at full thrust, could not stop the turn at the hover's 3 %
                        // throttle: 78 degrees off upright, and down at 3.7 m/s sideways
                        Vector3d push = ((band ? Vector3d.zero : WalkVelocity()) - horizontalVelocity) / (band ? bandTau : DriftTau);
                        double upward = Math.Max(accel, gravity), most = upward * Math.Tan(FinalLean * Math.PI / 180.0);
                        if (push.magnitude > most) push = push.normalized * most;
                        ap.FixedDirection = (up * upward + push).normalized;
                    }
                    // FORK: R4-130 (r4) -- in the final band the thrust is tilted against the drift: only its upward share holds the height
                    // FORK: R4-151 (r4) -- and all the way down after the drop
                    double lift = band || fromDrop ? Math.Max(0.7, Vector3d.Dot(Guidance.ThrustAxis(v), up)) : 1.0;
                    double throttle = OrbitMath.Clamp(accel / Math.Max(0.1, thrustAccel * lift), 0.0, 1.0);
                    // FORK: R4-151 (r4) -- the whole engine back if the limited thrust falls behind the braking curve for a second
                    if (limited != null && throttle >= 0.999 && falling > curve + 3.0)
                    {
                        if (behindSince < 0) behindSince = ut;
                        if (ut - behindSince > 1.0) RestoreThrust(ap, ": the final descent fell behind its braking curve and needed the whole engine");
                    }
                    else behindSince = -1;
                    ap.SetThrottle(throttle);
                    // FORK: R4-195 (r4) -- held up by something the game does not call ground (another craft's parts, a rock): still and low
                    // for 3 s while the engine gives under half the weight; the game never says LANDED there, and the program sat in its
                    // final descent
                    if (height < 10.0 && v.srfSpeed < 0.3 && Math.Abs(v.verticalSpeed) < 0.2 && throttle * thrustAccel * lift < 0.5 * gravity)
                    {
                        if (stillSince < 0) stillSince = ut;
                        if (ut - stillSince > 3.0)
                        {
                            stillSince = -1; heldUp = true;
                            if (double.IsNaN(tdDown)) { tdDown = descentRate; tdSideways = horizontalSpeed; tdTilt = Vector3d.Angle(Guidance.ThrustAxis(v), up); }
                            ap.SetThrottle(0);
                            state = State.Settled;
                            settledSince = ut;
                            ap.Log.Add("landing: resting " + Math.Round(height, 1) + " m above the ground below, held up by something that is not the ground"
                                + (CraftNear(body, v.GetWorldPos3D(), v, 100, out double _) is string by ? " (craft within 100 m: " + by + ")" : ""), true);
                        }
                    }
                    else stillSince = -1;
                    break;
                }

                case State.Settled:
                    Phase = "touchdown";
                    ap.SetThrottle(0);
                    // FORK: R4-138 (r4) -- legs settling on the ground make the game flick between LANDED and SUB_ORBITAL (a girder-legged lander:
                    // about 80 times in 80 s); each flick sent the program back to its final descent, restarted the 2.5 s and could
                    // fire the engine, so it never finished. Within 1 m of the ground and slower than 1 m/s it stays touched down
                    // (throttle 0); only a real lift-off (higher, or faster) goes back to the final descent.
                    if (!v.LandedOrSplashed)
                    {
                        if (height < 1.0 && v.srfSpeed < 1.0) Phase = "touchdown, the legs settling";
                        // FORK: R4-195 (r4) -- after BounceLimit lift-offs: low and slow, it rests on something that is not the ground
                        else if ((liftOffs >= BounceLimit || heldUp) && height < 10.0 && v.srfSpeed < 3.0 && v.verticalSpeed > -3.0) Phase = "touchdown, resting " + Math.Round(height, 1) + " m above the ground below";
                        else
                        {
                            state = State.FinalDescent; settledSince = -1; quietSince = -1;   // FORK: R4-334 (r4) -- quietSince
                            // FORK: R4-195 (r4) -- counted, and said once at the limit with the craft nearby
                            liftOffs++;
                            if (firstLiftUT < 0) firstLiftUT = ut;
                            if (liftOffs == BounceLimit)
                            {
                                string near = CraftNear(body, v.GetWorldPos3D(), v, 100, out double _);
                                ap.Log.Add("landing: the legs touched down and lifted off " + liftOffs + " times in " + Math.Round(ut - firstLiftUT) + " s"
                                    + (near != null ? "; craft resting within 100 m: " + near + " (their parts can hold the legs off the ground)" : "")
                                    + ": no more hovering; it comes down straight and stays down when low and slow", true);
                            }
                            break;
                        }
                    }
                    if (ut - settledSince > 2.5 && (v.srfSpeed < 0.5 || ut - settledSince > 10.0))
                    {
                        // FORK: R4-58 (r4) -- the touchdown's speeds and tilt, the tilt now, and a hover that ran out
                        string touch = double.IsNaN(tdDown) ? "" : "; touched down at " + Math.Round(tdDown, 1) + " m/s down, " + Math.Round(tdSideways, 1) + " m/s sideways, "
                            + Math.Round(tdTilt, 1) + " deg from upright (now " + Math.Round(Vector3d.Angle(Guidance.ThrustAxis(v), up), 1) + " deg)"
                            + (hoverGaveUp ? "; the final hover gave up after " + Math.Round(double.IsNaN(hoverMaxUsed) ? HoverMaxFor(gravity) : hoverMaxUsed) + " s with the drift not nulled ("   // FORK: R4-311 (r4) -- which limit
                               + Math.Round(giveUpDrift, 2) + " m/s sideways, " + DriftOk + " allowed; " + Math.Round(giveUpTilt, 1) + " deg from upright, " + TiltOk + " allowed"
                               + (double.IsNaN(bandTurnAccel) ? "" : "; the craft turns at " + Math.Round(bandTurnAccel * 180.0 / Math.PI, 1) + " deg/s² at the hover's thrust: more reaction wheel torque helps") + ")" : "")
                            + (bandTau > DriftTau + 0.05 ? "; the craft leans slowly (" + Math.Round(bandTurnAccel * 180.0 / Math.PI, 1) + " deg/s² at the final band's thrust): the drift was taken out over " + Math.Round(bandTau, 1) + " s, not " + DriftTau : "")   // FORK: R4-311 (r4)
                            + (firstContact != null ? "; first ground contact: " + firstContact : "")   // FORK: R4-311 (r4)
                            + (liftOffs > 0 ? "; it lifted off again " + liftOffs + " time" + (liftOffs == 1 ? "" : "s") + " after touching down" + (liftMaxH >= 0.5 ? ", at most " + Math.Round(liftMaxH, 1) + " m up" : " (under half a metre up: a slide or a bounce on the legs)") : "")   // FORK: R4-195 (r4), R4-311 (r4)
                            + (!v.LandedOrSplashed && height >= 1.0 ? "; resting " + Math.Round(height, 1) + " m above the ground below (on parts or a rock): " + (CraftNear(body, v.GetWorldPos3D(), v, 100, out double _) ?? "no other craft within 100 m") : "");
                        string landed = Places.Name(body) + " at latitude " + Math.Round(v.latitude, 4) + ", longitude " + Math.Round(v.longitude, 4) +
                               ", altitude " + Math.Round(v.altitude) + " m" + (HasTarget ? ", " + Math.Round(distance) + " m from " + TargetLabel : "") + "; " + RemainingDv(v) + " m/s of delta-v left" + touch
                               + "; ground slope " + Math.Round(FlatGround.Slope(body, v.latitude, v.longitude), 1) + " deg"   // FORK: R4-152 (r4)
                               + DvUsedNote(v);   // FORK: R4-261 (r4) follow-up
                        // FORK: R4-169 (r4) -- a craft that has tipped over: a failure (a flight plan stops), not "landed"
                        // FORK: R4-331 (r4) -- from upright AND from square to the ground (a craft standing on steep ground is not tipped)
                        if (TippedOver(v, out double tiltNow, out double offGround))
                            Fail("tipped over: the craft lies " + Math.Round(tiltNow) + " deg from upright and " + Math.Round(offGround) + " deg off square to the ground after coming down on " + landed);
                        else
                        {
                            // FORK: R4-334 (r4) -- a quiet end: the hold and SAS let go (stock SAS kept a landed lander's engine gimbal
                            // hunting on the ground) and the craft watched QuietS at rest. Leaning more than QuietLeanDeg meanwhile: SAS
                            // back on, and said (it stood only while held). SAS switched on by ksp_control during the program stays on.
                            string quiet = null;
                            if (ap.SasChosen != true && !v.Splashed)
                            {
                                if (quietSince < 0)
                                {
                                    quietSince = ut; quietTilt = tiltNow;
                                    quietSasChosenOff = ap.SasChosen == false;   // (the hand-back below forgets it)
                                    ap.SetAttitude(AttitudeMode.Off);
                                    v.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
                                    Phase = "touchdown, at rest with SAS off";
                                    break;
                                }
                                if (ut - quietSince < QuietS && tiltNow - quietTilt <= QuietLeanDeg) break;
                                if (tiltNow - quietTilt > QuietLeanDeg && quietSasChosenOff)
                                    quiet = "; SAS left off as ksp_control set it, BUT the craft leaned " + Math.Round(tiltNow - quietTilt, 1) + " deg in " + Math.Round(ut - quietSince, 1)
                                          + " s with nothing holding it (ground too steep or the stance too narrow): it may tip";
                                else if (tiltNow - quietTilt > QuietLeanDeg)
                                {
                                    v.ActionGroups.SetGroup(KSPActionGroup.SAS, true);
                                    try { v.Autopilot?.SetMode(VesselAutopilot.AutopilotMode.StabilityAssist); } catch { }
                                    quiet = "; SAS left ON: with it off the craft leaned " + Math.Round(tiltNow - quietTilt, 1) + " deg in " + Math.Round(ut - quietSince, 1)
                                          + " s (ground too steep or the stance too narrow for it to stand unheld; it stands only while SAS and the charge hold it)";
                                }
                                else quiet = "; SAS off and the craft at rest " + Math.Round(QuietS) + " s unheld (ksp_control sas=true turns it on)";
                            }
                            Finish((v.Splashed ? "splashed down on " : "landed on ") + landed + SteepStanding(v, tiltNow, offGround) + (quiet ?? ""));
                        }
                    }
                    break;
            }
        }

        void Begin(Autopilot ap, Vessel v)
        {
            started = true;
            stagerWasOn = ap.Stager.Enabled;
            if (AutoStage) ap.Stager.Enabled = true;
            bottomOffset = LowestPointBelowCoM(v, true);
            bottomAge = Planetarium.GetUniversalTime();
            Vector3d up = Guidance.Up(v);
            double horizontal = Vector3d.Exclude(up, v.srf_velocity).magnitude;
            state = horizontal > 20.0 && !InAtmosphere ? State.Brake : State.Drop;
            if (ThinAir) InAtmosphere = false;      // flown like an airless landing; what air there is only helps
            if (HasTarget && !InAtmosphere)
            {
                targetAltitude = Math.Max(0, v.mainBody.TerrainAltitude(TargetLat, TargetLon, true));
                Locate(v, up);
                state = distance > 3000 && horizontal > 50 ? State.Coast : State.Brake;
                // FORK: R4-192 (r4) -- far from the spot and slow (a hop begun nearly straight up): a ballistic hop, not the braking's creep
                if (state == State.Brake && distance > HopFrom && distance < HopTo * v.mainBody.Radius) StartHop(ap, v, horizontal);
            }
            VesselDeltaV dv = v.VesselDeltaV;
            startDv = dv != null && dv.IsReady ? dv.TotalDeltaVActual : double.NaN;
            startStage = v.currentStage;   // FORK: R4-261 (r4) follow-up
        }

        /// <summary>FORK: R4-261 (r4) follow-up -- the stock delta-v the descent used (from after the de-orbit burn), against the plan's
        /// estimate. A stage dropped on the way counts as used: a test landing read 506 m/s against 263 where 233 was a stage dropped full.</summary>
        string DvUsedNote(Vessel v)
        {
            VesselDeltaV dv = v.VesselDeltaV;
            if (double.IsNaN(startDv) || dv == null || !dv.IsReady) return "";
            double used = startDv - dv.TotalDeltaVActual;
            // FORK: R4-311 (r4) -- a craft placed in flight a moment before (Simulation) read 0 at the start: "used about -2683 m/s"
            if (used < 0) return "";
            return "; the descent used about " + Math.Round(used) + " m/s of stock delta-v"
                + (double.IsNaN(EstimateDv) ? "" : " (estimate " + Math.Round(EstimateDv) + ")")
                + (startStage >= 0 && v.currentStage != startStage ? ", a stage dropped on the way included" : "");
        }

        /// <summary>
        /// (2026-10-18) The engines' push for each tonne at the bottom of the descent, where the air is thickest, and never more than
        /// now: what the braking is planned on (the throttle is still set on what they give now). Planned on what the engine gave
        /// high up, the stock Kerbal X's upper stage, its Terrier giving a quarter of its thrust at sea level, meant to stop 2.5 km up
        /// and hit the ground at 384 m/s (2026-10-10).
        /// </summary>
        double PlanAccel(Vessel v, double thrustAccel)
        {
            CelestialBody body = v.mainBody;
            if (body == null || !body.atmosphere || thrustAccel <= 0) return thrustAccel;
            double ground = HasTarget && targetAltitude > 0 ? targetAltitude : Math.Max(0, v.terrainAltitude);
            double atm = FlightGlobals.getStaticPressure(ground, body) * PhysicsGlobals.KpaToAtmospheres;
            return Math.Min(thrustAccel, Guidance.ThrustAt(v, atm) / Math.Max(1e-6, v.totalMass));
        }

        /// <summary>
        /// Whether the engines cannot hold the vessel up where it is to land, with a margin (1.15 as the braking always asked; 1.02,
        /// just able to hover there, before it, while falling or coasting), and if so the program ends, saying so and what to do
        /// instead, before the braking begins rather than at the bottom.
        /// </summary>
        bool TooWeak(Vessel v, double planAccel, double margin)
        {
            CelestialBody body = v.mainBody;
            double ground = HasTarget && targetAltitude > 0 ? targetAltitude : Math.Max(0, v.terrainAltitude);
            double g = body.gravParameter / Math.Pow(body.Radius + ground, 2);
            if (planAccel >= g * margin) return false;
            double vacuum = Guidance.ThrustAt(v, 0), there = planAccel * v.totalMass;
            Fail("thrust is too weak to land here: the engines give " + Math.Round(there, 1) + " kN where the vessel would land" +
                 (body.atmosphere && vacuum > there * 1.05 ? " (" + Math.Round(vacuum, 1) + " kN in a vacuum: the air there takes the rest)" : "") +
                 ", " + Math.Round(planAccel, 2) + " m/s² against gravity of " + Math.Round(g, 2) + " m/s²; "
                 // FORK: R4-152 (r4) test note (check j) -- no parachute or thinner-air advice on an airless world
                 + (body.atmosphere ? "come down under parachutes (land with stage: true), or land where the air is thinner"
                    : "with no air here only the engines can land it: a stronger stage, a lighter craft, or thrust limiters back at 100%"));
            return true;
        }

        /// <summary>
        /// FORK: R4-192 (r4) -- the surface velocity of a ballistic hop from here to the spot, leaving at 45 degrees: v^2 = g d^2 / (d + h)
        /// over flat ground (h: the height over the spot), with gravity less the centrifugal share of the sideways speed (a 15 km hop on
        /// Minmus is 14 degrees of its curve). The braking at the far end is the ordinary one.
        /// </summary>
        Vector3d HopVelocity(Vessel v, Vector3d up, double gravity)
        {
            double r = (v.CoMD - v.mainBody.position).magnitude;
            double h = Math.Max(-0.5 * distance, v.altitude - targetAltitude);
            double g = gravity, speed = 0;
            // (damped: undamped, the passes swung about the answer on hops long against the body's radius)
            for (int n = 0; n < 6; n++)
            {
                speed = Math.Sqrt(Math.Max(0, g * distance * distance / Math.Max(1.0, distance + h)));
                double sideways = speed / Math.Sqrt(2.0);
                g = 0.5 * g + 0.5 * Math.Max(0.2 * gravity, gravity - sideways * sideways / r);
            }
            double each = speed / Math.Sqrt(2.0);
            return toTarget * each + up * each;
        }

        /// <summary>
        /// FORK: R4-192 (r4) -- far from the spot (over HopFrom) and slow: a ballistic hop. The braking's creep, made for the last few hundred
        /// metres, held the height and crept at 25 m/s: from 14.8 km on Minmus it hovered 700 s at throttle 0.05 and spent about 340 of
        /// the hop's 460 m/s (twice; an ideal hop costs about 176). Said in a flight event with the hover it saves.
        /// </summary>
        void StartHop(Autopilot ap, Vessel v, double horizontalSpeed)
        {
            hops++;
            hopSince = -1;
            hopHoldTold = false;
            state = State.Hop;
            double gravity = Guidance.LocalGravity(v);
            Vector3d up = Guidance.Up(v);
            double hop = (HopVelocity(v, up, gravity) - v.srf_velocity).magnitude;
            double hover = distance / 25.0 * gravity;
            ap.Log.Add("hop: " + Math.Round(distance / 1000.0, 1) + " km to " + TargetLabel + " at " + Math.Round(horizontalSpeed) + " m/s sideways: a ballistic hop (about "
                       + Math.Round(hop) + " m/s now and the braking there) instead of creeping over at 25 m/s (about " + Math.Round(hover) + " m/s of hovering)");
        }

        /// <summary>FORK: R4-192 (r4) -- the hop's burn: toward the velocity still to be gained, the throttle by how well the craft points; then the coast.</summary>
        void FlyHop(Autopilot ap, Vessel v, Vector3d up, double thrustAccel, double gravity, double height, double descentRate, double ut)
        {
            if (hopSince < 0) hopSince = ut;
            // (worked out again each frame from where the craft has got to, so a long burn does not carry it past the spot)
            Vector3d wanted = HopVelocity(v, up, gravity);
            Vector3d gain = wanted - v.srf_velocity;
            double need = gain.magnitude;
            Phase = "hop toward " + TargetLabel + ", " + Math.Round(distance / 1000.0, 1) + " km: " + Math.Round(need) + " m/s to go";
            if (height < 60 && descentRate > 3)
            {
                // too near the ground for the turn: the braking's height hold first
                ap.SetThrottle(0);
                state = State.Brake;
                ap.Log.Add("hop: given up " + Math.Round(height) + " m above the ground, coming down at " + Math.Round(descentRate, 1) + " m/s: braking");
                return;
            }
            bool timedOut = ut - hopSince > 120;
            if (need < Math.Max(1.0, 0.02 * wanted.magnitude) || timedOut)
            {
                ap.SetThrottle(0);
                state = State.Coast;
                coastSince = -1;
                railsWarping = nearWarping = false;
                ap.Log.Add("hop: on its way to " + TargetLabel + " at " + Math.Round(v.srfSpeed) + " m/s, " + Math.Round(distance / 1000.0, 1) + " km off"
                           + (timedOut ? " (" + Math.Round(need) + " m/s short after 120 s)" : "") + "; coasting to the braking");
                return;
            }
            // (closing the gap in about half a second, with gravity held off: a push of just the gap trailed the moving answer by
            // 0.7 to 1 g, so where gravity is over about 1.4 m/s2 (the Mun) the burn never got within 1 m/s and ran to its time
            // limit. Simulated so: converges on Minmus, Ike, the Mun, Vall and Moho, 5 and 15 km, landing up to 4 % short; a review find)
            Vector3d push = gain / 0.5 + up * gravity;
            ap.FixedDirection = push.normalized;
            ap.SetAttitude(AttitudeMode.Fixed);
            double off = double.IsNaN(ap.AngleError) ? 90 : ap.AngleError;
            double share = off < 10 ? 1.0 : off < 30 ? (30 - off) / 20.0 : 0.0;
            double throttle = OrbitMath.Clamp(push.magnitude / Math.Max(0.5, thrustAccel), 0.05, 1.0) * share;
            // FORK: R4-301 (r4) -- low down, the start turn holds the height with the engine along the way it points now. The burn
            // points 38-45 deg above the horizon and a hop starts near upright, so the craft turns 12-15 deg before the gate above lets
            // the throttle up; a heavy hopper (3.7 t, 1.6-2.8 deg/s) fell to 3 m/s under 60 m still unburnt and the hop gave up 17 m
            // over the ground, then crept to the spot at 25 m/s. Held only while the engines point within 60 deg of up and their
            // sideways push is not against the burn's (within 18 deg of up, any way), aiming at a slow 2 m/s climb.
            Vector3d axis = Guidance.ThrustAxis(v);
            double cosUp = Vector3d.Dot(axis, up);
            bool onTheWay = cosUp > 0.95 || Vector3d.Dot(Vector3d.Exclude(up, axis), Vector3d.Exclude(up, push)) >= 0;
            if (height < 100 && share < 1.0 && cosUp > 0.5 && onTheWay && thrustAccel > 0)
            {
                double hold = OrbitMath.Clamp((gravity + 0.5 * (descentRate + 2.0)) / (thrustAccel * cosUp), 0.0, 1.0);
                if (hold > throttle)
                {
                    throttle = hold;
                    if (!hopHoldTold)
                    {
                        hopHoldTold = true;
                        ap.Log.Add("hop: holding the height with the engine at " + Math.Round(height) + " m while it turns " + Math.Round(off) + " deg onto the burn");
                    }
                }
            }
            ap.SetThrottle(throttle);
        }

        static string RemainingDv(Vessel v)
        {
            VesselDeltaV dv = v.VesselDeltaV;
            return dv != null && dv.IsReady ? Math.Round(dv.TotalDeltaVVac).ToString() : "unknown";
        }

        /// <summary>
        /// Braking with somewhere to be: hold height, shed speed along a curve that reaches zero at the
        /// target, and push sideways against whatever is carrying the vessel off the line to it.
        /// Returns false when the program has ended.
        /// </summary>
        bool BrakeToTarget(Autopilot ap, Vessel v, Vector3d up, Vector3d horizontalVelocity, double thrustAccel, double planAccel, double gravity, double height, double descentRate)
        {
            CelestialBody body = v.mainBody;
            double horizontalSpeed = horizontalVelocity.magnitude;
            if (TooWeak(v, planAccel, 1.15)) return false;
            if (distance < 25 && horizontalSpeed < 1.5)
            {
                ap.SetThrottle(0);
                state = State.Drop;
                ap.Log.Add("stopped " + Math.Round(distance) + " m from " + TargetLabel + ", " + Math.Round(height) + " m up; descending");
                return true;
            }
            // FORK: R4-360 (r4) -- a limit on stopping over the spot. The braking holds the height while it creeps to within 25 m at under
            // 1.5 m/s; a craft that turns slowly overshot on every pass (a 42.6 t stack on two Terriers, about 1.2 deg/s²: 332 s within 200 m
            // of the spot, 2-60 m off at 1-6 m/s, hovering 3 km up until the oxidizer ran out). Counted from the first time it comes within
            // 50 m (it has arrived; a creep in from 200 m takes a light Minmus lander 45-60 s): after four turn-round times (45 s at least) it
            // descends from under 100 m at under 3 m/s, after twice that from under 200 m at under 5 m/s. The drop walks toward the spot and
            // the final descent steers the rest of the way (up to 8 m/s across the ground).
            double now = Planetarium.GetUniversalTime();
            ReadTurnRound(v);
            bool oldCreep = false;
#if DEV
            oldCreep = devOldCreep;
#endif
            double soft = TurnFactor * TurnFactor;   // FORK: R4-360 v2 (r4) -- 1 for a light lander
            if (distance < 50 && creepSince < 0) creepSince = now;
            double chase = creepSince < 0 ? 0 : now - creepSince, chaseLimit = Math.Max(45.0, 4.0 * turnRound);
            if (!oldCreep && ((chase > chaseLimit && distance < 100 && horizontalSpeed < 3.0) || (chase > 2.0 * chaseLimit && distance < 200 && horizontalSpeed < 5.0)))
            {
                ap.SetThrottle(0);
                state = State.Drop;
                walkMax = WalkBack; walkTau = Math.Max(30.0, 3.0 * turnRound);
                ap.Log.Add("landing: stopping over " + TargetLabel + " has taken " + Math.Round(chase) + " s since it first came within 50 m (the craft takes about " + Math.Round(turnRound, 1)
                    + " s to turn round" + (turnRound > 4.05 ? ": it turns slowly" : "") + "); descending from here, " + Math.Round(distance) + " m from it at " + Math.Round(horizontalSpeed, 1) + " m/s across the ground, "
                    + Math.Round(height) + " m up: the drift comes out on the way down and it walks back toward the spot at up to " + WalkBack + " m/s (the distance over " + Math.Round(walkTau) + " s)");
                return true;
            }
            // FORK: R4-91 v3 (r4) -- still away from the spot (200 m or more): the final descent only below 100 m; else 300 m as before
            // (ground rising toward the spot took a walking lander under 300 m 440 m short, and the final descent cannot steer there)
            if (height < (distance >= 200 ? 100 : 300) && descentRate > 5) { state = State.FinalDescent; return true; }

            double r = (v.CoMD - body.position).magnitude;
            double orbital = Vector3d.Exclude(up, v.obt_velocity).magnitude;
            double weight = gravity - orbital * orbital / r;
            double along = Vector3d.Dot(horizontalVelocity, toTarget);
            double wantedSink = height > 3000 ? Math.Min(40.0, (height - 3000) / 120.0) : 0.0;
            // FORK: R4-91 v3 (r4) -- and climb back to 300 m over the ground while the spot is 200 m away or more
            if (height < 300 && distance >= 200) wantedSink = -Math.Min(10.0, (300 - height) / 20.0);
            double upAccel = OrbitMath.Clamp(weight + 0.4 * soft * (descentRate - wantedSink), -0.2 * planAccel, 0.85 * planAccel);
            double usable = Math.Sqrt(Math.Max(0.01, Math.Pow(planAccel * 0.97, 2) - upAccel * upAccel));

            Vector3d across = horizontalVelocity - toTarget * along;
            // Speed still allowed at this distance if 80% of the sideways thrust is to stop the vessel there.
            double decel = BrakeShare * usable, room = Math.Max(0, distance - 3);   // FORK: R4-360 v2 (r4) -- BrakeShare (was 0.8)
            // FORK: R4-192 (r4) -- far from the spot and too slow toward it for the distance: stopping there would take braking far
            // below gravity, so the height hold would be mostly hover. A hop instead. (A test came off a ballistic climb at 75 m/s
            // sideways, coasted, began braking 22.7 km out at 59 m/s, 0.08 m/s2 of braking against 0.49 of gravity, and hovered
            // 270 s for 224 m/s with 10.4 km still to go: the hop was only looked for in the creep below 25 m/s.)
            double stopRate = along > 0 ? along * along / (2.0 * Math.Max(1.0, room)) : 0.0;
            if (distance > HopFrom && distance < HopTo * body.Radius && hops < 2 && !InAtmosphere && stopRate < 0.5 * Math.Max(0.05, weight))
            {
                StartHop(ap, v, horizontalSpeed);
                return true;
            }
            double allowed = Math.Sqrt(2.0 * decel * room);
            // A light lander with a strong engine (the usual case after a long burn through thin air) would
            // arrive too fast to stop and swing back and forth over the spot: allow the two seconds it
            // takes to turn the engine round.
            // FORK: R4-142 v2 (r4) -- on airless bodies too (upstream: through thin air only). The curve then ends in a tail that slows
            // gradually, so the push turns up toward the hover a little at a time; on a 4.4 t Mun lander offline (a thrust-to-weight of 8
            // to 11) the old curve kept the full braking to the last metres, the push then swung up 80 degrees at once, the throttle
            // waited for the turn, and with a few metres of error across the track the lander passed the spot at 11-12 m/s
            // FORK: R4-360 v2 (r4) -- SwingTime: half this craft's turn-round, 2 s at least (was 2 s)
            double swing = SwingTime;
            allowed = Math.Sqrt(decel * decel * swing * swing + 2.0 * decel * room) - decel * swing;
            double alongAccel;
            if (along > allowed) alongAccel = (allowed - along) * TurnFactor / 1.5 - decel * (allowed > 1 ? 1 : 0);          // on or over the curve: ride it down
            // FORK: R4-142 v2 (r4) -- under the curve and fast: brake at the steady rate that stops at the spot (it points the push
            // where the braking will need it). Upstream coasted: the push only held the height, nearly straight up near orbital speed,
            // so a braking begun early (the ground less than 1500 m below, 12 s before the curve) turned the craft up to 75 degrees
            // with the throttle at 0, began braking 6 km from the spot at 581 m/s and passed it at 420 m/s
            else if (along > 25) alongAccel = -Math.Min(decel, along * along / (2.0 * Math.Max(1.0, room)));
            else
            {
                // FORK: R4-142 v2 (r4) -- slow: creep the rest of the way at a pace the craft can stop from. Toward the spot it leans at
                // most about 30 degrees off upright (0.6 of gravity, 0.3 m/s² at least, 2 m/s² at most), and it aims for the speed it can
                // shed at half that after 4 s of turning round; moving away it brakes harder the faster it goes (all the thrust at 300
                // m/s). Upstream aimed for the braking curve of the whole engine (19 m/s 17 m out on that lander), pushed toward the spot
                // at 2 m/s² at most (also when moving away: 420 m/s took 48 km to stop), and the push had to turn 100 degrees to stop:
                // it passed the spot at 20-25 m/s each way, 200-300 m either side, for 700 s until the fuel ran out
                // FORK: R4-192 (r4) -- still far: a ballistic hop instead (creeping 14.8 km at 25 m/s on Minmus hovered 700 s for 340 m/s)
                if (distance > HopFrom && distance < HopTo * body.Radius && hops < 2 && !InAtmosphere)
                {
                    StartHop(ap, v, horizontalSpeed);
                    return true;
                }
                double creep = Math.Min(Math.Min(2.0, usable), Math.Max(0.3, 0.6 * gravity));
                double creepDecel = 0.5 * creep;
                // FORK: R4-360 (r4) -- turnRound: this craft's (TurnRoundTime, 4 s at least; was a constant 4 s)
                double creepSpeed = Math.Min(25.0, Math.Sqrt(creepDecel * creepDecel * turnRound * turnRound + 2.0 * creepDecel * room) - creepDecel * turnRound);
                alongAccel = OrbitMath.Clamp((creepSpeed - along) * TurnFactor / 2.0, -usable, Math.Min(usable, creep + Math.Max(0, -along) / 2.0));
            }
            Vector3d wanted = toTarget * alongAccel - across * soft / 2.5;
            if (wanted.magnitude > usable) wanted = wanted.normalized * usable;

            Vector3d thrust = wanted + up * upAccel;
            Phase = "braking, " + Math.Round(horizontalSpeed) + " m/s, " + (distance > 2000 ? Math.Round(distance / 1000.0, 1) + " km" : Math.Round(distance) + " m") + " from " + TargetLabel + ", " + Math.Round(height) + " m up";
            if (thrust.magnitude < 0.03 * thrustAccel)
            {
                ap.SetThrottle(0);
                ap.FixedDirection = (up * 0.3 - horizontalVelocity.normalized).normalized;
                ap.SetAttitude(AttitudeMode.Fixed);
                return true;
            }
            ap.FixedDirection = thrust.normalized;
            ap.SetAttitude(AttitudeMode.Fixed);
            // FORK: R4-91 v2 (r4) -- falling fast, the engine burns while the craft turns (within 45 degrees): any direction between
            // against the travel and up slows it, and a turn with the throttle at 0 lets the fall grow
            bool aligned = !double.IsNaN(ap.AngleError) && (ap.AngleError < 10.0 || (descentRate > 10.0 && ap.AngleError < 45.0));
            // FORK: R4-142 v2 (r4) -- slow (under 30 m/s across the ground) and still turning: the share of the push that goes where it
            // should (the cosine of the error), not 0. With the throttle at 0 the engine's gimbal gives no turning force: that lander
            // turned on its reaction wheel alone at about 1 deg/s² and fell at up to 1.5 m/s more each second while it turned
            // FORK: R4-360 (r4) -- at any speed (R4-142 v2: under 30 m/s only). Above it the throttle went to 0 while the error was over 45
            // degrees: a slow-turning stack whose pointing wandered 30-57 degrees at 31-41 m/s came back on its small reaction wheel alone,
            // 12 s with no braking, and passed the spot at 25 m/s
            bool shareFast = true;
#if DEV
            if (devOldCreep) shareFast = false;
#endif
            double share = aligned ? 1.0 : (horizontalSpeed < 30.0 || shareFast) && !double.IsNaN(ap.AngleError) ? Math.Max(0.0, Math.Cos(ap.AngleError * Math.PI / 180.0)) : 0.0;
            ap.SetThrottle(OrbitMath.Clamp(thrust.magnitude / thrustAccel, 0.0, 1.0) * share);
            return true;
        }

        /// <summary>
        /// Where a burn against the direction of travel brings the vessel (nearly) to rest: how far over the
        /// ground it carries and how much height it loses. Gravity bends the path downward as the speed
        /// goes, so this is stepped through rather than worked out in one line. Air is left out; it only
        /// shortens the result.
        /// </summary>
        static void StopPoint(double sideways, double sinking, double decel, double weight, out double ground, out double drop)
        {
            ground = drop = 0;
            const double dt = 0.5;
            for (int n = 0; n < 600; n++)
            {
                double speed = Math.Sqrt(sideways * sideways + sinking * sinking);
                if (speed < 10) break;
                double ax = -decel * sideways / speed, az = weight - decel * sinking / speed;
                ground += sideways * dt + 0.5 * ax * dt * dt;
                drop += sinking * dt + 0.5 * az * dt * dt;
                sideways += ax * dt;
                sinking += az * dt;
            }
        }

        /// <summary>
        /// The fast part of braking toward a spot through thin air. The engine points against the direction
        /// of travel, where the air holds the vessel steady (and where sideways speed and sink rate are
        /// lost together), leaning only a little to stay on the line to the spot; the throttle is set so
        /// that the burn ends over it. Below 60 m/s the ordinary routine takes over.
        /// </summary>
        void BrakeThroughAir(Autopilot ap, Vessel v, Vector3d up, Vector3d horizontalVelocity, double thrustAccel, double planAccel, double gravity, double height, double descentRate)
        {
            CelestialBody body = v.mainBody;
            double r = (v.CoMD - body.position).magnitude;
            double orbital = Vector3d.Exclude(up, v.obt_velocity).magnitude;
            double weight = Math.Max(0, gravity - orbital * orbital / r);
            double horizontalSpeed = horizontalVelocity.magnitude;
            double along = Vector3d.Dot(horizontalVelocity, toTarget);
            Vector3d across = horizontalVelocity - toTarget * along;
            Vector3d retrograde = -v.srf_velocity.normalized;
            // (what the air pushes against: the motion through the air, which with a weather mod's wind is not the motion
            // over the ground; the braking itself is still worked out over the ground, where the spot is)
            Vector3d airRetrograde = -(v.srf_velocity - Api.WeatherApi.WindOn(v)).normalized;

            // Too close to the ground to think about the spot any more: stop the fall.
            StopPoint(horizontalSpeed, descentRate, 0.95 * planAccel, weight, out double _, out double leastDrop);
            if (descentRate > 0 && height - leastDrop < 150) { state = State.FinalDescent; return; }

            // How hard to brake so that the burn ends over the spot: compare where a burn at 80% would end
            // with how far the spot is. Ending too low for comfort overrides that.
            StopPoint(Math.Max(1, along), descentRate, 0.8 * 0.95 * planAccel, weight, out double reach, out double drop);
            double share = along > 1 ? 0.8 * reach / Math.Max(1.0, distance - 15) : 1.0;
            if (descentRate > 0 && Math.Min(height, v.altitude - targetAltitude) - drop < 600) share = 1.0;
            share = OrbitMath.Clamp(share, 0.2, 1.0);

            // Lean against whatever is carrying it off the line, but stay close to tail-first while the air
            // is pushing hard: a lander side-on to a fast airflow cannot be held.
            Vector3d wanted = retrograde * (share * thrustAccel) - across / 3.0;
            double pressure = v.dynamicPressurekPa;
            double cone = OrbitMath.Clamp(40.0 / Math.Max(0.05, pressure), 8.0, 60.0);
            double off = Vector3d.Angle(wanted, airRetrograde);
            // (OrbitMath.Slerp, not the game's Vector3d.Slerp, which is an empty stub that fails when called.)
            Vector3d direction = off > cone ? OrbitMath.Slerp(airRetrograde, wanted.normalized, cone / off) : wanted.normalized;

            Phase = "braking, " + Math.Round(v.srfSpeed) + " m/s, " + (distance > 2000 ? Math.Round(distance / 1000.0, 1) + " km" : Math.Round(distance) + " m") + " from " + TargetLabel + ", " + Math.Round(height) + " m up";
            ap.FixedDirection = direction;
            ap.SetAttitude(AttitudeMode.Fixed);
            // Keep some thrust on even when pointing a little wrong: the engine's swivel is most of the steering.
            double error = double.IsNaN(ap.AngleError) ? 0 : ap.AngleError;
            ap.SetThrottle(share * OrbitMath.Clamp((40.0 - error) / 25.0, 0.3, 1.0));
        }

        /// <summary>
        /// True when a vessel coasting toward a spot is within 'lead' seconds of the point where it must
        /// start braking to stop there. For a program that wants to hand over to this one in good time.
        /// </summary>
        public static bool NearBrakingPoint(Vessel v, double lat, double lon, double thrustAccel, double lead, out double distance)
        {
            CelestialBody body = v.mainBody;
            Vector3d up = Guidance.Up(v);
            double ground = Math.Max(0, body.TerrainAltitude(lat, lon, true));
            Vector3d spotUp = (body.GetWorldSurfacePosition(lat, lon, ground) - body.position).normalized;
            distance = Math.Acos(OrbitMath.Clamp(Vector3d.Dot(up, spotUp), -1, 1)) * (body.Radius + ground);
            Vector3d flat = Vector3d.Exclude(up, spotUp);
            if (flat.sqrMagnitude < 1e-12 || thrustAccel <= 0) return true;
            double along = Vector3d.Dot(Vector3d.Exclude(up, v.srf_velocity), flat.normalized);
            if (along <= 1) return along < 0;           // already past it
            double needed = along * along / (2.0 * 0.8 * thrustAccel * 0.6);       // generous: this only decides when to hand over
            return distance - needed < along * lead;
        }

        /// <summary>
        /// Point against the motion while it is fast; once nearly stopped stand upright and lean gently
        /// toward the sideways speed that is wanted (none, unless there is a target to drift to).
        /// </summary>
        // FORK: R4-58 (r4) -- gain: how hard to lean against the drift (0.2 in the final band); upstream: 0.08 always
        static Vector3d SteerUpright(Vector3d up, Vector3d horizontalVelocity, double descentRate, Vessel v, Vector3d wantedDrift, double gain = 0.08)
        {
            if (v.srfSpeed > 25.0 && descentRate > 5.0 && wantedDrift.sqrMagnitude < 1e-6) return -v.srf_velocity.normalized;
            Vector3d lean = (wantedDrift - horizontalVelocity) * gain;
            if (lean.magnitude > 0.35) lean = lean.normalized * 0.35;
            return (up + lean).normalized;
        }

        // FORK: R4-130 (r4) -- the final hover's lean gain: the drift taken out in about 4 s whatever the gravity (a lean's sideways push is
        // gravity times the lean), never less than the 0.2 the Mun was flown with; and how long the hover may last (about 25 m/s of
        // delta-v, 20 to 60 s)
        static double BandLeanGain(double gravity) => OrbitMath.Clamp(1.0 / (4.0 * Math.Max(0.05, gravity)), 0.2, 1.0);
        static double HoverMaxFor(double gravity) => OrbitMath.Clamp(25.0 / Math.Max(0.05, gravity), HoverMaxS, 60.0);

        /// <summary>FORK: R4-311 (r4) -- the band's drift time: the thrust leans against the drift to take it out in bandTau s. A craft that
        /// turns slowly (a wide 10 t lander on one Terrier at a quarter throttle, its lean lagging ~2.5 s) swung about a 5 s cycle
        /// at the fixed 2 s, 3 to 16 deg and 0.1 to 0.9 m/s and growing, on flat ground and slopes alike: the hover never saw the
        /// drift and the tilt small together and gave up after 20 s, and it came down 13-16 deg off upright at 0.9 m/s sideways.
        /// Now 2.5 times the time it takes to lean 8 deg (and back) with the torque it has at the present thrust, at least DriftTau,
        /// at most 8 s; read once a second.</summary>
#if DEV
        static bool devFixedTau;
        /// <summary>Dev (R4-311): "on" keeps the band's drift time at the fixed DriftTau (the old way), for a before/after on one craft.</summary>
        public static string DevFixedTau(string arg) { devFixedTau = arg == "on"; return "fixed drift time " + (devFixedTau ? "on (old)" : "off (new)"); }
#endif
        void BandTau(Autopilot ap, Vessel v)
        {
#if DEV
            if (devFixedTau) { bandTau = DriftTau; return; }
#endif
            // (kept from the first touchdown on: read again with the engine idle after it, the rate fell to the reaction wheels' alone and
            // the result's figures disagreed with the flight log's)
            if (!double.IsNaN(tdDown)) return;
            try
            {
                Vector3 torque = Autopilot.AvailableTorque(v);
                Vector3 moi = v.MOI;
                double a = Math.Min(torque.x / Math.Max(moi.x, 1e-3f), torque.z / Math.Max(moi.z, 1e-3f));   // rad/s², pitch and yaw
                if (!(a > 1e-4)) return;
                bandTurnAccel = a;
                double turn = 2.0 * Math.Sqrt(8.0 * Math.PI / 180.0 / a);
                bandTau = OrbitMath.Clamp(2.5 * turn, DriftTau, 8.0);
                if (!bandTauSaid && bandTau > DriftTau + 0.05)
                {
                    bandTauSaid = true;
                    ap.Log.Add("landing: the craft leans slowly (" + Math.Round(a * 180.0 / Math.PI, 1) + " deg/s² at this thrust): the final band takes the drift out over "
                        + Math.Round(bandTau, 1) + " s, not " + DriftTau + ", so the lean keeps up (the hover may last " + Math.Round(Math.Min(60.0, Math.Max(HoverMaxFor(Guidance.LocalGravity(v)), 4.0 * bandTau))) + " s)");
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// FORK: R4-360 (r4) -- the seconds the braking's creep allows for turning round: a 45 degree turn from rest to rest at the turning
        /// force the craft has now (reaction wheels, and the gimbals at this thrust: the creep holds the height, so about the hover's),
        /// 4 s at least (the old fixed figure, which light landers keep) and 15 s at most.
        /// </summary>
        static double TurnRoundTime(Vessel v)
        {
            try
            {
                Vector3 torque = Autopilot.AvailableTorque(v);
                Vector3 moi = v.MOI;
                double a = Math.Min(torque.x / Math.Max(moi.x, 1e-3f), torque.z / Math.Max(moi.z, 1e-3f));   // rad/s², pitch and yaw
                if (!(a > 1e-4)) return 15.0;
                return OrbitMath.Clamp(2.0 * Math.Sqrt(45.0 * Math.PI / 180.0 / a), 4.0, 15.0);
            }
            catch (Exception) { return 4.0; }
        }

        /// <summary>FORK: R4-311 (r4) -- the parts touching the ground at the first touchdown, each with its bearing from the craft's
        /// centre (where the craft first met the ground: on a slope the uphill leg comes first).</summary>
        static string Contact(Vessel v, Vector3d up)
        {
            try
            {
                var touching = new List<string>();
                Vector3d com = v.CoMD;
                Vector3d north = Vector3d.Exclude(up, v.mainBody.transform.up).normalized;
                Vector3d east = Vector3d.Cross(up, north);
                foreach (Part p in v.parts)
                {
                    ModuleWheelBase w = p.FindModuleImplementing<ModuleWheelBase>();
                    if (!p.GroundContact && !(w != null && w.isGrounded)) continue;
                    Vector3d off = Vector3d.Exclude(up, (Vector3d)p.transform.position - com);
                    double bearing = (Math.Atan2(Vector3d.Dot(off, east), Vector3d.Dot(off, north)) * 180.0 / Math.PI + 360.0) % 360.0;
                    touching.Add(p.partInfo.title + " (bearing " + Math.Round(bearing) + " from the centre, " + Math.Round(off.magnitude, 1) + " m out)");
                    if (touching.Count >= 4) break;
                }
                return touching.Count > 0 ? string.Join(", ", touching.ToArray()) : null;
            }
            catch (Exception) { return null; }
        }

        // FORK: R4-151 (r4) -- the drift held from the end of the braking down, and the thrust limited for the final descent

        /// <summary>
        /// (R4-151) The speed across the ground wanted from the end of the braking down: toward the spot at a walk, slowing over its
        /// last 5 m; none without a spot. (R4-360) After a drop by the chase limit, faster: up to WalkBack m/s, the distance over walkTau s.
        /// </summary>
        Vector3d WalkVelocity() => HasTarget && !double.IsNaN(distance) && distance > 0.5 ? toTarget * Math.Min(walkMax, distance / walkTau) : Vector3d.zero;

        /// <summary>
        /// (R4-151) The share of the engines' thrust the final descent is flown at: a thrust-to-weight of FinalTwr here, all of it when
        /// that is near (a light lander on Minmus has about 30, on the Mun 8 to 9).
        /// </summary>
        static double ThrustCap(double thrustAccel, double gravity)
        {
            double share = FinalTwr * gravity / Math.Max(1e-6, thrustAccel);
            return share < 0.95 ? share : 1.0;
        }

        /// <summary>
        /// (R4-151) The drop's drift taken out in short burns: when the speed across the ground is more than DriftOn m/s off the wanted
        /// one, the craft leans DropLean degrees into the push and burns until it is within DriftOff; between the burns it falls upright
        /// with the throttle at 0. The thrust is what the craft as it points now needs for the push across the ground (it turns toward
        /// the lean meanwhile, and the gimbal helps once it burns): none while it points the wrong way or nearly straight up, and never
        /// more upward push than the weight or the lean's. Waiting for the lean with the throttle at 0, a lander whose braking had left
        /// it turning the other way drifted 35 m in the model before its first burn.
        /// </summary>
        void DropDrift(Autopilot ap, Vessel v, Vector3d up, Vector3d horizontalVelocity, double gravity, double thrustAccel)
        {
            Vector3d error = WalkVelocity() - horizontalVelocity;
            double off = error.magnitude;
            if (driftPulse && off < DriftOff) driftPulse = false;
            else if (!driftPulse && off > DriftOn) driftPulse = true;
            ap.SetAttitude(AttitudeMode.Fixed);
            if (!driftPulse)
            {
                ap.SetThrottle(0);
                ap.FixedDirection = up;
                return;
            }
            Vector3d push = error / DriftTau;
            double most = Math.Min(0.5, 0.4 * gravity);
            if (push.magnitude > most) push = push.normalized * most;
            double upward = push.magnitude / Math.Tan(DropLean * Math.PI / 180.0);
            ap.FixedDirection = (up * upward + push).normalized;
            Vector3d nose = Guidance.ThrustAxis(v);   // FORK: R4-281 (r4) -- the engines' push, not the root part
            Vector3d flat = Vector3d.Exclude(up, nose);
            double toward = Vector3d.Dot(flat, push.normalized);
            double thrust = toward > Math.Sin(3.0 * Math.PI / 180.0) && toward > 0.7 * flat.magnitude
                ? Math.Min(push.magnitude / toward, Math.Max(gravity, upward) / Math.Max(0.1, Vector3d.Dot(nose, up))) : 0.0;
            ap.SetThrottle(OrbitMath.Clamp(thrust / Math.Max(1e-6, thrustAccel), 0.0, 1.0));
            Phase += ", taking out " + Math.Round(off, 1) + " m/s of drift";
        }

        /// <summary>
        /// (R4-151) Lowers the thrust limiter of every engine that is burning to <paramref name="share"/> of its setting (in the menu's
        /// 0.5 % steps, never below the share asked for), keeps the settings for RestoreThrust, and says so in the flight log. A
        /// throttle near 3 % to hover leaves the attitude to the reaction wheels: the gimbal's turning force goes with the thrust,
        /// and a turn begun at full thrust cannot be stopped at the hover's.
        /// </summary>
        void LimitThrust(Autopilot ap, Vessel v, double share, double twr)
        {
            if (limited != null || share >= 1.0) return;
            limited = new List<KeyValuePair<ModuleEngines, float>>();
            var shown = new List<string>();
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.EngineIgnited || !e.isEnabled || e.flameout || e.throttleLocked) continue;
                    float was = e.thrustPercentage;
                    float now = Mathf.Min(was, Mathf.Max(0.5f, Mathf.Ceil((float)(was * share) * 2f) / 2f));
                    limited.Add(new KeyValuePair<ModuleEngines, float>(e, was));
                    e.thrustPercentage = now;
                    string text = now.ToString("0.#");
                    if (!shown.Contains(text)) shown.Add(text);
                }
            if (limited.Count == 0) { limited = null; return; }
            limitFraction = share;
            ap.Log.Add("thrust limited to " + string.Join("/", shown.ToArray()) + " % for the final descent (a thrust-to-weight of " + FinalTwr + " instead of " +
                       Math.Round(twr, 1) + "); restored after");
        }

        /// <summary>
        /// (R4-151) Gives the engines back the thrust limits LimitThrust lowered. Handing the craft to the player, the throttle is
        /// lowered to match, so the thrust stays what it was.
        /// </summary>
        void RestoreThrust(Autopilot ap, string why)
        {
            if (limited == null) return;
            var shown = new List<string>();
            foreach (KeyValuePair<ModuleEngines, float> kv in limited)
            {
                if (kv.Key == null) continue;   // (gone with its part)
                kv.Key.thrustPercentage = kv.Value;
                string text = kv.Value.ToString("0.#");
                if (!shown.Contains(text)) shown.Add(text);
            }
            limited = null;
            if (ap.HandingOver && FlightInputHandler.state != null) FlightInputHandler.state.mainThrottle *= (float)limitFraction;
            if (shown.Count > 0) ap.Log.Add("thrust limit restored to " + string.Join("/", shown.ToArray()) + " %" + why);
        }

        /// <summary>
        /// (R4-130) How far below the centre of mass the ground is, straight down, as the terrain's collider has it: a ray to the
        /// terrain when it is near, the game's radar altitude otherwise or when the ray finds nothing. The radar altitude is worked
        /// out from the terrain's height formula, and the collider the legs land on follows it only at its corners: on Minmus's
        /// highlands it read 8.1 m on a lander sitting on its legs 4.3 m below the centre of mass, so the program hovered "4 m up"
        /// half a metre off the ground and touched down 4 m sooner than it planned, at 3.5 m/s.
        /// </summary>
        static double GroundBelow(Vessel v, Vector3d up)
        {
            double radar = v.radarAltitude;
            if (radar > 2000 || v.mainBody == null) return radar;
            if (!Physics.Raycast((Vector3)v.CoMD, -(Vector3)up, out RaycastHit hit, (float)(radar + 500), 1 << 15, QueryTriggerInteraction.Ignore)) return radar;
            double found = hit.distance;
            if (v.mainBody.ocean) found = Math.Min(found, Math.Max(0, v.altitude));    // (the sea's surface, not its floor)
            return found;
        }

        /// <summary>How far the lowest collider reaches below the centre of mass, measured straight down.</summary>
        // FORK: R4-130 (r4) -- wheels: with a landing leg's or wheel's foot at its suspension's full stretch (a wheel collider's
        // bounds need not reach its foot); the landing program asks for it
        public static double LowestPointBelowCoM(Vessel v, bool wheels = false)
        {
            Vector3d down = -Guidance.Up(v);
            double lowest = 0.5;
            foreach (Part p in v.parts)
            {
                foreach (Collider c in p.GetComponentsInChildren<Collider>())
                {
                    if (c == null || !c.enabled || c.isTrigger) continue;
                    Bounds b = c.bounds;
                    Vector3d centre = (Vector3d)b.center - v.CoMD;
                    double reach = Vector3d.Dot(centre, down) + Math.Abs(down.x) * b.extents.x + Math.Abs(down.y) * b.extents.y + Math.Abs(down.z) * b.extents.z;
                    if (wheels && c is WheelCollider wc)
                    {
                        Transform t = wc.transform;
                        Vector3d foot = (Vector3d)t.TransformPoint(wc.center) - (Vector3d)t.up * ((wc.suspensionDistance + wc.radius) * Math.Abs(t.lossyScale.y));
                        reach = Math.Max(reach, Vector3d.Dot(foot - v.CoMD, down));
                    }
                    if (reach > lowest) lowest = reach;
                }
            }
            return Math.Min(lowest, 60.0);
        }

        void SetPhysicsWarp(bool on)
        {
            if (!UseWarp && !warping) return;
            int wanted = on && UseWarp ? 2 : 0;
            if (TimeWarp.WarpMode == TimeWarp.Modes.LOW && TimeWarp.CurrentRateIndex != wanted)
            {
                TimeWarp.SetRate(wanted, true, false);
                warping = wanted != 0;
            }
        }

        public override JObj Detail()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return null;
            if (Prelude != null) return Prelude.Detail();
            JObj o = new JObj()
                .Add("height_above_ground_m", Math.Round((double.IsNaN(ground) ? v.radarAltitude : ground) - bottomOffset, 1))
                .Add("vertical_speed", Math.Round(v.verticalSpeed, 1))
                .Add("horizontal_speed", Math.Round(v.horizontalSrfSpeed, 1));
            if (HasTarget && !double.IsNaN(distance)) o.Add("distance_to_target_m", Math.Round(distance));
            return o;
        }

        public override void OnEnd(Autopilot ap)
        {
            // FORK: R4-151 (r4) -- the thrust limits back at every end: landed, failed, stopped, replaced, the craft or the scene left
            try { RestoreThrust(ap, ""); } catch (Exception ex) { BridgeHost.LogWarn("thrust limits not restored: " + ex.Message); }
            if (Prelude != null) { try { Prelude.Abort("landing stopped"); Prelude.OnEnd(ap); } catch { } Prelude = null; }
            if (railsWarping && TimeWarp.CurrentRateIndex != 0) { TimeWarp.fetch.CancelAutoWarp(); TimeWarp.SetRate(0, true, false); }
            if (TimeWarp.CurrentRateIndex != 0 && TimeWarp.WarpMode == TimeWarp.Modes.LOW) TimeWarp.SetRate(0, true, false);
            if (!ap.HandingOver) ap.SetThrottle(0);
            ap.Throttle = null;
            ap.Stager.Enabled = stagerWasOn;
            ap.SetAttitude(AttitudeMode.Off);
        }
    }
}
