using System;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// The aircraft flight director: holds a ground track, an altitude (or a rate of climb) and a speed by
    /// banking, pitching and moving the throttle. It keeps flying after the program that set it up has
    /// finished, the way an airliner's autopilot holds its last clearance.
    /// </summary>
    public sealed class AircraftHold
    {
        public bool Enabled { get; private set; }

        public double Heading, Altitude;
        /// <summary>Climb rate to hold instead of an altitude (approach and flare).</summary>
        public double? VerticalSpeed;
        /// <summary>Speed to hold with the throttle; without it the throttle stays at <see cref="ThrottleSetting"/>.</summary>
        public double? Speed;
        public double ThrottleSetting = 1.0;
        public double BankLimit = 30, MaxPitch = 20, MinPitch = -15, MaxAoA = 13, MaxClimb = 30, MaxSink = 25;
        /// <summary>Lowest nose attitude allowed (the flare keeps the nose wheel off the ground).</summary>
        public double? PitchFloor;
        /// <summary>Keep the wings level and point the nose along <see cref="Heading"/> with the rudder (flare).</summary>
        public bool WingsLevel;
        /// <summary>Below this speed the nose is lowered whatever the altitude target says.</summary>
        public double MinSpeed;
        /// <summary>
        /// FORK: R4-59 v2 (r4) -- far over the speed asked with the throttle already closed, the descent is eased (the nose
        /// raised toward level) so the craft does not dive faster and faster. Off on a landing's final, where the glide path
        /// comes first and the landing goes around when too fast instead.
        /// </summary>
        public bool EaseDescentWhenFast = true;
        /// <summary>
        /// Height to keep above the ground ahead. The hold looks along its track and climbs above its
        /// set altitude when the terrain demands it, coming back down afterwards. Zero switches this off.
        /// </summary>
        public double TerrainClearance = 300;
        /// <summary>The altitude the terrain ahead currently demands (0 when the set altitude is enough).</summary>
        public double TerrainFloor { get; private set; }
        double terrainCheckUT = -1, terrainClimbRate;
        bool terrainLogged;

        // What the controller is doing, for telemetry.
        public double Aoa, Bank, PitchCommand, BankCommand, Track;

        double aoaFiltered, lastSpeed = double.NaN, accelFiltered;

        // FORK: R4-59 (r4) -- the climb the craft falls short of, and the wing at its limit
        /// <summary>Metres a second the craft sinks more than the hold asks (negative: it climbs more).</summary>
        public double ClimbShortfall { get; private set; }
        /// <summary>The nose at the hold's angle-of-attack limit for 2 s while the craft still sinks more than asked: the wing can give no more at this speed.</summary>
        public bool AtWingLimit { get; private set; }
        double vsLast = double.NaN, vsAccel, wingLimitSince = -1;
        bool wingLimitLogged, belowPath;

        // FORK: R4-59 v2 (r4) -- the throttle from the craft's energy (height and speed together, as a "total energy" autopilot
        // flies). The first R4-59 build gave height its own throttle beside the speed hold's, each with its own memory: in a
        // cruise at 60 m/s they took turns, the throttle went 0 / 0.3 / 1 and the craft swung 200 m and 35 m/s every 45 s.
        /// <summary>Metres a second of climb the craft's energy falls short of what the hold asks, its speed counted as height (negative: too much energy).</summary>
        public double EnergyShortfall { get; private set; }
        /// <summary>The throttle the hold gives now (with a speed to hold).</summary>
        public double ThrottleOut { get; private set; }
        double energyTrim, climbPerThrottle = double.NaN, fullPowerSince = -1, fullPowerLogUT = -1e9;
        bool fullPowerLogged;

        // FORK: R4-59 v2 (r4) -- what this craft can fly, learned in flight. A nose-heavy jet held its nose 9° below the hold's
        // command at 60 m/s with the elevator at full up and only 3.8° angle of attack: the elevator, not the wing, set its
        // slowest speed, and the estimate from the wings (36 m/s at 8°) was far too low for its approach.
        Guid learnedFor;
        /// <summary>Dynamic pressure (Pa, at 1 g) at which the wing or the elevator gave out; 0 while none has been seen.</summary>
        double limitQ;
        string limitWhat;
        // FORK: R4-269 (r4) -- and the Mach number it was seen at, and the two together as the lift the wings had there: dynamic
        // pressure times their lift for the Mach number (MachLift). Kept as dynamic pressure alone, a limit learned at Mach 2.3 and
        // 19.5 km (625 m/s) became 134-147 m/s at 1,500 m, where the same jet flew level at 51-53 m/s, so the speed hold never let
        // it slow for its landing: a stock wing lifts 0.1 as much per unit of pressure at Mach 2.3 as at Mach 0.15
        double limitMach, limitLift;
        Guid machLiftFor;
        int machLiftParts = -1;
        float[] machLift;
        const double MachStep = 0.02;
        const int MachSteps = 300;   // (to Mach 6)
        double limitSince = -1, lastPitch = double.NaN, pitchRateFiltered;
        // The elevator against the angle of attack in steady flight: a straight line, forgotten over about 5 minutes.
        double fitW, fitX, fitY, fitXX, fitXY, fitUT = -1;
        /// <summary>The angle of attack the elevator can hold at full deflection, from the line above (NaN: not known, or beyond the wing's own limit).</summary>
        public double ElevatorLimitAoA { get; private set; } = double.NaN;
        /// <summary>The elevator's line: stick at zero angle of attack and per degree (NaN until measured).</summary>
        public double ElevatorAtZero { get; private set; } = double.NaN;
        public double ElevatorPerDegree { get; private set; } = double.NaN;
        bool fitLogged;

        public void Engage(Vessel v)
        {
            if (!Enabled)
            {
                aoaFiltered = Aero.AngleOfAttack(v);
                energyTrim = v.ctrlState != null ? v.ctrlState.mainThrottle : 0.5;  // FORK: R4-59 v2 (r4)
                lastSpeed = double.NaN;
                accelFiltered = 0;
                vsLast = double.NaN; vsAccel = 0; wingLimitSince = -1;  // FORK: R4-59 (r4)
                wingLimitLogged = false;
                AtWingLimit = false;
                fullPowerSince = -1; fullPowerLogged = false; limitSince = -1;  // FORK: R4-59 v2 (r4)
            }
            Enabled = true;
            Autopilot.I.UseTrim = true;
        }

        public void Disengage()
        {
            Enabled = false;
            VerticalSpeed = null;
            PitchFloor = null;
            WingsLevel = false;
            Speed = null;
            ThrottleSetting = 1.0;
            MinSpeed = 0;
            BankLimit = 30;
            TerrainFloor = 0;
            EaseDescentWhenFast = true;  // FORK: R4-59 v2 (r4)
            terrainLogged = steepLogged = false;
        }

        /// <summary>
        /// FORK: R4-59 v2 (r4) -- the slowest speed this craft holds level flight at in air of the given density, from what was
        /// learned in flight (the wing or the elevator giving out, or the elevator's line); 0 while nothing is known. Says why.
        /// </summary>
        public double SlowestSpeed(Vessel v, double density, out string why) => SlowestSpeed(v, density, v != null && v.speedOfSound > 1 ? v.speedOfSound : 340, out why);

        /// <summary>FORK: R4-269 (r4) -- <see cref="SlowestSpeed(Vessel, double, out string)"/> in air with this speed of sound (m/s):
        /// a limit learned in flight is counted with the wings' lift for each speed's Mach number.</summary>
        public double SlowestSpeed(Vessel v, double density, double sound, out string why)
        {
            why = null;
            if (v == null || v.id != learnedFor || density <= 0.001) return 0;
            double slowest = 0;
            if (limitLift > 0)
            {
                slowest = SpeedForLift(v, limitLift, density, Math.Max(sound, 50));
                why = limitWhat + (Math.Abs(limitMach - slowest / Math.Max(sound, 50)) > 0.2
                    ? " (learned at Mach " + Math.Round(limitMach, 2) + ", counted for Mach " + Math.Round(slowest / Math.Max(sound, 50), 2) + " with the wings' lift there)" : "");
            }
            if (!double.IsNaN(ElevatorLimitAoA))
            {
                double lift = WingedFlight.LiftSpeedAt(v, ElevatorLimitAoA, density);
                if (!double.IsNaN(lift) && lift > slowest)
                {
                    slowest = lift;
                    why = "its elevator at full up holds only " + Math.Round(ElevatorLimitAoA, 1) + "° angle of attack (measured in flight: stick " +
                          Math.Round(ElevatorAtZero, 2) + " + " + Math.Round(ElevatorPerDegree, 3) + " a degree), where the wings lift it at " + Math.Round(lift) + " m/s";
                }
            }
            return slowest;
        }

        /// <summary>FORK: R4-59 v2 (r4) -- <see cref="SlowestSpeed"/> in the air the craft is in now.</summary>
        public double SlowestSpeedHere(Vessel v) => v.atmDensity > 0.01 ? SlowestSpeed(v, v.atmDensity, out _) : 0;

        /// <summary>FORK: R4-59 v2 (r4) -- the speed the throttle aims at: the speed asked, but never below 1.15 times the slowest the craft can fly here.</summary>
        public double SpeedTarget(Vessel v) => Speed.HasValue ? Math.Max(Speed.Value, 1.15 * SlowestSpeedHere(v)) : double.NaN;

        public void Tick(Autopilot ap, Vessel v)
        {
            double dt = Math.Max(0.005, TimeWarp.fixedDeltaTime);
            double ut = Planetarium.GetUniversalTime();
            if (v.id != learnedFor) ForgetCraft(v);  // FORK: R4-59 v2 (r4)
            // Flown by the air, not the ground: speed is airspeed, and the climb angle the one through the air
            // (they are the same without a weather mod's wind).
            Vector3d air = Aero.AirVelocity(v);
            double speed = air.magnitude;
            double rising = v.verticalSpeed - Vector3d.Dot(air, Guidance.Up(v));     // the air's own rise
            double gamma = speed > 5 ? Math.Asin(OrbitMath.Clamp((v.verticalSpeed - rising) / speed, -1, 1)) * Aero.Rad2Deg : 0;
            Aoa = Aero.AngleOfAttack(v);
            aoaFiltered += (Aoa - aoaFiltered) * Math.Min(1.0, dt / 1.5);
            Track = Aero.Track(v);
            double bank = Aero.Bank(v);
            Bank = double.IsNaN(bank) ? 0 : bank;
            if (!double.IsNaN(lastSpeed)) accelFiltered += ((speed - lastSpeed) / dt - accelFiltered) * Math.Min(1.0, dt / 0.6);
            lastSpeed = speed;

            // Vertical: turn the wanted climb rate into a flight-path angle, then aim the nose at that angle
            // plus the angle of attack the wing is flying at.
            double vsWanted;
            belowPath = true;  // FORK: R4-59 (r4)
            if (VerticalSpeed.HasValue) { vsWanted = VerticalSpeed.Value; TerrainFloor = 0; }
            else
            {
                double climb = Math.Min(MaxClimb, 0.2 * speed), sink = Math.Min(MaxSink, 0.2 * speed);
                LookAtTerrain(ap, v);
                double target = Math.Max(Altitude, TerrainFloor);
                vsWanted = OrbitMath.Clamp(0.10 * (target - v.altitude), -sink, climb);
                belowPath = v.altitude < target - 30;  // FORK: R4-59 (r4)
                // Start the climb in time: the hill has to be cleared by the time the aircraft reaches it.
                if (terrainClimbRate > 0) vsWanted = Math.Max(vsWanted, Math.Min(climb, terrainClimbRate * 1.3));
            }
            // FORK: R4-59 (r4) -- the shortfall against the wanted climb, and whether the sink is already shrinking (a pull-out under way)
            if (!double.IsNaN(vsLast)) vsAccel += ((v.verticalSpeed - vsLast) / dt - vsAccel) * Math.Min(1.0, dt / 0.8);
            vsLast = v.verticalSpeed;
            ClimbShortfall = vsWanted - v.verticalSpeed;
            double gammaWanted = Math.Asin(OrbitMath.Clamp((vsWanted - rising) / Math.Max(speed, 25.0), -0.5, 0.5)) * Aero.Rad2Deg;
            double pitch = gammaWanted + aoaFiltered + 1.0 * (gammaWanted - gamma);
            pitch = Math.Min(pitch, gamma + MaxAoA);
            // FORK: R4-59 v2 (r4) -- never below what the craft was seen to need; a minimum speed of 0 (the flare) has no floor at all
            double slowestHere = SlowestSpeedHere(v);
            double floor = MinSpeed > 0 ? Math.Max(MinSpeed, slowestHere) : 0;
            if (floor > 0 && speed < floor)
                pitch = Math.Min(pitch, gamma + aoaFiltered - (floor - speed) * 0.6);   // too slow: give up height for speed
            // FORK: R4-59 v2 (r4) -- far too fast with the throttle closed: ease the descent (never past level), as speed is energy too
            double speedTarget = Speed.HasValue ? Math.Max(Speed.Value, 1.15 * slowestHere) : double.NaN;
            if (EaseDescentWhenFast && Speed.HasValue && ThrottleOut <= 0.02 && speed > speedTarget + 10)
                pitch = Math.Max(pitch, Math.Min(gamma + aoaFiltered + 0.5 * (speed - speedTarget - 10), aoaFiltered + 1.0));
            pitch = OrbitMath.Clamp(pitch, MinPitch, MaxPitch);
            if (PitchFloor.HasValue) pitch = Math.Max(pitch, PitchFloor.Value);
            PitchCommand = pitch;

            // FORK: R4-59 (r4) -- the wing at its limit: nose at the angle-of-attack cap, still sinking more than asked, not pulling out
            bool limited = belowPath && Aoa >= MaxAoA - 1.5 && ClimbShortfall > 2 && vsAccel < 0.5 && speed > 12;
            if (!limited) wingLimitSince = -1; else if (wingLimitSince < 0) wingLimitSince = ut;
            AtWingLimit = wingLimitSince >= 0 && ut - wingLimitSince > 2.0;
            if (AtWingLimit && !wingLimitLogged)
            {
                wingLimitLogged = true;
                ap.Log.Add("the wing is at its limit at " + Math.Round(speed) + " m/s (angle of attack " + Math.Round(Aoa, 1) + "°) and the craft still sinks " +
                           Math.Round(-v.verticalSpeed, 1) + " m/s" + (Speed.HasValue ? "" : " (the throttle is held at " + Math.Round(ThrottleSetting * 100) + "%)"));
                Learn(ap, v, speed, "the wing gave out at " + Math.Round(speed) + " m/s at " + Math.Round(v.altitude) + " m (angle of attack " + Math.Round(Aoa, 1) + "°)");
            }
            else if (!AtWingLimit && wingLimitSince < 0 && ClimbShortfall < 0) wingLimitLogged = false;
            WatchElevator(ap, v, dt, ut, speed);  // FORK: R4-59 v2 (r4)

            // Lateral: bank toward the wanted track over the ground, and keep the nose in line with the airflow
            // (in a crosswind that is off the track: the aircraft crabs into the wind).
            double headingError = Aero.Wrap(Heading - Track);
            BankCommand = WingsLevel ? 0 : OrbitMath.Clamp(headingError * 1.5, -BankLimit, BankLimit);
            double noseHeading = WingsLevel ? Heading : Aero.AirTrack(v);
            ap.FixedDirection = Guidance.FromPitchHeading(v, pitch, noseHeading);
            ap.RollTarget = BankCommand;
            ap.SetAttitude(AttitudeMode.Fixed);

            if (Speed.HasValue && WingedFlight.MonopropEngineLit(ap, v))
            {
                // FORK: cs32 -- F32: the speed hold never burns the RCS's fuel; a throttle given instead of a speed is still obeyed
                ThrottleOut = 0;
                ap.SetThrottle(0);
            }
            else if (Speed.HasValue)
            {
                ThrottleOut = EnergyThrottle(ap, v, dt, ut, speed, speedTarget, vsWanted, v.verticalSpeed - rising);  // FORK: R4-59 v2 (r4)
                ap.SetThrottle(ThrottleOut);
            }
            else { EnergyShortfall = 0; ThrottleOut = ThrottleSetting; ap.SetThrottle(ThrottleSetting); }
        }

        /// <summary>
        /// FORK: R4-59 v2 (r4) -- the throttle for the craft's energy. Height and speed are one store of energy: the shortfall is
        /// the climb wanted less the climb flown, plus the acceleration wanted less the acceleration flown times speed over g
        /// (the climb the same change of speed would buy). The throttle is a remembered setting that holds the energy plus a
        /// part in proportion to the shortfall, both scaled by the climb full throttle adds at this speed (speed x thrust /
        /// weight), so a light jet and a heavy spaceplane get the same response. A craft too fast on a descent closes the
        /// throttle; one sinking below its path at its speed gets power; neither part fights the other.
        /// </summary>
        double EnergyThrottle(Autopilot ap, Vessel v, double dt, double ut, double speed, double target, double vsWanted, double climbNow)
        {
            double g = Math.Max(0.1, Guidance.LocalGravity(v));
            double accelWanted = OrbitMath.Clamp(0.1 * (target - speed), -1.0, 1.0);
            EnergyShortfall = (vsWanted - climbNow) + speed / g * (accelWanted - accelFiltered);
            double capability = ClimbPerThrottle(v, speed, g);
            climbPerThrottle = double.IsNaN(climbPerThrottle) ? capability : climbPerThrottle + (capability - climbPerThrottle) * Math.Min(1.0, dt / 2.0);
            double scale = Math.Max(5.0, climbPerThrottle);
            double throttle = energyTrim + 0.7 * EnergyShortfall / scale;
            bool pinnedHigh = throttle >= 1 && EnergyShortfall > 0, pinnedLow = throttle <= 0 && EnergyShortfall < 0;
            if (!pinnedHigh && !pinnedLow) energyTrim = OrbitMath.Clamp(energyTrim + 0.12 * EnergyShortfall / scale * dt, 0, 1);
            throttle = OrbitMath.Clamp(throttle, 0, 1);

            // Say once when full power is not enough: sinking more than asked at full throttle for 3 s.
            if (throttle >= 0.98 && ClimbShortfall > 3) { if (fullPowerSince < 0) fullPowerSince = ut; }
            else { fullPowerSince = -1; if (throttle < 0.8) fullPowerLogged = false; }
            if (fullPowerSince >= 0 && ut - fullPowerSince > 3 && !fullPowerLogged && ut - fullPowerLogUT > 30)
            {
                fullPowerLogged = true;
                fullPowerLogUT = ut;
                ap.Log.Add("full power and still sinking " + Math.Round(-v.verticalSpeed, 1) + " m/s (" + Math.Round(ClimbShortfall, 1) + " m/s more than wanted) at " + Math.Round(speed) + " m/s");
            }
            return throttle;
        }

        /// <summary>FORK: R4-59 v2 (r4) -- metres a second of climb full throttle adds at this speed: speed x the engines' full thrust here / weight.</summary>
        static double ClimbPerThrottle(Vessel v, double speed, double g)
        {
            double thrust = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.EngineIgnited || !e.isEnabled || e.flameout) continue;
                    // The thrust it gives now over the throttle it runs at (a jet's spooled throttle) is its full thrust in this air and at
                    // this speed; an engine near idle has nothing to divide, so its rated thrust stands in.
                    thrust += e.currentThrottle > 0.05f ? e.finalThrust / e.currentThrottle : e.maxThrust * e.thrustPercentage / 100.0;
                }
            double weight = v.totalMass * g;
            return weight > 0 ? Math.Max(1, speed) * thrust / weight : 0;
        }

        /// <summary>FORK: R4-59 v2 (r4) -- another craft: what was learned about the last one does not apply.</summary>
        void ForgetCraft(Vessel v)
        {
            learnedFor = v.id;
            limitQ = 0; limitWhat = null; limitSince = -1;
            limitMach = limitLift = 0; machLift = null; machLiftParts = -1;  // FORK: R4-269 (r4)
            fitW = fitX = fitY = fitXX = fitXY = 0; fitUT = -1;
            ElevatorLimitAoA = ElevatorAtZero = ElevatorPerDegree = double.NaN;
            climbPerThrottle = double.NaN;
            fitLogged = false;
        }

        /// <summary>
        /// FORK: R4-59 v2 (r4) -- the elevator. In steady flight the stick it takes against the angle of attack is close to a
        /// straight line (more nose-up stick for more angle); where that line reaches full deflection is the most angle of
        /// attack the elevator can hold, and the wings' lift there gives the slowest speed. And when the stick sits at full up
        /// while the nose stays well under the command for 2 s, the craft is at that limit now: the speed it happened at,
        /// counted at 1 g, is learned.
        /// </summary>
        void WatchElevator(Autopilot ap, Vessel v, double dt, double ut, double speed)
        {
            if (v.LandedOrSplashed || speed < 12 || v.dynamicPressurekPa < 0.3) { limitSince = -1; lastPitch = double.NaN; pitchRateFiltered = 0; return; }
            double stick = ap.PitchOutput;
            double pitchNow = Aero.Pitch(v);
            // degrees a second, nose up positive, from the pitch angle itself (no axis sign to get wrong)
            if (!double.IsNaN(lastPitch)) pitchRateFiltered += ((pitchNow - lastPitch) / dt - pitchRateFiltered) * Math.Min(1.0, dt / 0.5);
            lastPitch = pitchNow;
            double pitchRate = pitchRateFiltered;
            double short_ = PitchCommand - pitchNow;
            double gees = Math.Max(1.0, v.geeForce);

            // The line, from steady moments only: nose where it is wanted, not turning much, wings nearly level, stick not at a stop.
            double keep = Math.Exp(-dt / 300.0);
            fitW *= keep; fitX *= keep; fitY *= keep; fitXX *= keep; fitXY *= keep;
            if (Math.Abs(short_) < 2.0 && Math.Abs(pitchRate) < 1.0 && Math.Abs(Bank) < 15 && Math.Abs(stick) < 0.95 && v.dynamicPressurekPa > 1.0)
            {
                fitW += dt; fitX += Aoa * dt; fitY += stick * dt; fitXX += Aoa * Aoa * dt; fitXY += Aoa * stick * dt;
            }
            if (ut - fitUT > 1.0)
            {
                fitUT = ut;
                double spread = fitW > 0 ? fitXX / fitW - (fitX / fitW) * (fitX / fitW) : 0;
                if (fitW > 10 && spread > 0.25)
                {
                    double slope = (fitW * fitXY - fitX * fitY) / (fitW * fitXX - fitX * fitX);
                    double zero = (fitY - slope * fitX) / fitW;
                    ElevatorPerDegree = slope; ElevatorAtZero = zero;
                    double limit = slope > 0.02 ? (0.95 - zero) / slope : double.NaN;
                    ElevatorLimitAoA = !double.IsNaN(limit) && limit < Math.Min(MaxAoA, 8.0) ? Math.Max(1.0, limit) : double.NaN;
                    if (!double.IsNaN(ElevatorLimitAoA) && !fitLogged)
                    {
                        fitLogged = true;
                        double slowest = SlowestSpeed(v, v.atmDensity, out _);
                        ap.Log.Add("the elevator can hold at most " + Math.Round(ElevatorLimitAoA, 1) + "° angle of attack (stick " + Math.Round(zero, 2) + " + " + Math.Round(slope, 3) +
                                   " a degree, measured in flight)" + (slowest > 0 ? ": the slowest level flight here is about " + Math.Round(slowest) + " m/s" : ""));
                    }
                }
            }

            // At the stop now: full up stick, the nose 3° or more under the command and not coming up.
            bool atStop = stick >= 0.95 && short_ > 3 && pitchRate < 0.5 && Math.Abs(Bank) < 30;
            if (!atStop) limitSince = -1;
            else if (limitSince < 0) limitSince = ut;
            else if (ut - limitSince > 2.0)
            {
                limitSince = -1;
                // FORK: R4-269 (r4) -- learned only when the wings' lift there beats the limit known by 3 % (was the pressure alone)
                Learn(ap, v, speed / Math.Sqrt(gees), 1.03, "the elevator was at full up with the nose " + Math.Round(short_, 1) + "° under the " + Math.Round(PitchCommand, 1) + "° asked at " +
                        Math.Round(speed) + " m/s and " + Math.Round(v.altitude) + " m (angle of attack " + Math.Round(Aoa, 1) + "°" + (gees > 1.1 ? ", " + Math.Round(gees, 1) + " g" : "") + ")");
            }
        }

        /// <summary>FORK: R4-59 v2 (r4) -- the craft cannot fly slower than this here (1 g): remember it as a dynamic pressure, so it holds at any height.</summary>
        void Learn(Autopilot ap, Vessel v, double speed1g, string what) => Learn(ap, v, speed1g, 1.0, what);

        /// <summary>FORK: R4-269 (r4) -- <see cref="Learn(Autopilot, Vessel, double, string)"/>, kept as the wings' lift at that speed's Mach
        /// number (a limit learned high and fast is not the same pressure low and slow), when it beats the one known times "beat".</summary>
        void Learn(Autopilot ap, Vessel v, double speed1g, double beat, string what)
        {
            if (v.atmDensity <= 0.001) return;
            double q = 0.5 * v.atmDensity * speed1g * speed1g;
            double mach = v.speedOfSound > 1 ? speed1g / v.speedOfSound : v.mach;
            double lift = q * MachLift(v, mach);
            if (lift <= limitLift * beat) return;
            limitQ = q;
            limitMach = mach;
            limitLift = lift;
            limitWhat = what;
            string line = what + ": this craft cannot hold level flight much below " + Math.Round(speed1g) + " m/s at this height"
                + (mach > 0.6 ? " (Mach " + Math.Round(mach, 2) + "; lower and slower its wings lift more for the same pressure, which is counted)" : "");
            if (Speed.HasValue && 1.15 * speed1g > Speed.Value) line += "; the speed hold keeps at least " + Math.Round(1.15 * speed1g) + " m/s here (" + Math.Round(Speed.Value) + " asked)";
            ap.Log.Add(line);
        }

        /// <summary>
        /// FORK: R4-269 (r4) -- how much this craft's wings lift for the same dynamic pressure at a Mach number, against at rest: their
        /// liftMach curves weighted by lift rating (control surfaces only when it has no other wings; 1 with none). Stock wings:
        /// 1 at rest, 0.5 at Mach 0.3, 0.125 at Mach 1, about 0.1 at Mach 2.3. Sampled every 0.02 Mach once per craft and part count.
        /// </summary>
        double MachLift(Vessel v, double mach)
        {
            if (v == null || v.parts == null) return 1;
            if (machLiftFor != v.id || machLiftParts != v.parts.Count)
            {
                machLiftFor = v.id; machLiftParts = v.parts.Count; machLift = null;
                for (int pass = 0; pass < 2 && machLift == null; pass++)
                {
                    double total = 0;
                    var table = new float[MachSteps + 1];
                    foreach (Part p in v.parts)
                    {
                        if (p == null) continue;
                        foreach (PartModule m in p.Modules)
                        {
                            if (!(m is ModuleLiftingSurface ls) || ls.deflectionLiftCoeff <= 0f || ls.liftMachCurve == null) continue;
                            if (pass == 0 && ls is ModuleControlSurface) continue;
                            total += ls.deflectionLiftCoeff;
                            for (int i = 0; i <= MachSteps; i++) table[i] += ls.deflectionLiftCoeff * ls.liftMachCurve.Evaluate((float)(i * MachStep));
                        }
                    }
                    if (total <= 0) continue;
                    double rest = table[0] / total;
                    if (rest <= 1e-4) continue;
                    for (int i = 0; i <= MachSteps; i++) table[i] = (float)(table[i] / total / rest);
                    machLift = table;
                }
            }
            if (machLift == null) return 1;
            double at = Math.Max(0, mach) / MachStep;
            int n = (int)at;
            if (n >= MachSteps) return machLift[MachSteps];
            return machLift[n] + (machLift[n + 1] - machLift[n]) * (at - n);
        }

        /// <summary>FORK: R4-269 (r4) -- the slowest speed (m/s) at which dynamic pressure times <see cref="MachLift"/> reaches "lift", in air
        /// of this density and speed of sound (6 times the speed of sound when not even there).</summary>
        double SpeedForLift(Vessel v, double lift, double density, double sound)
        {
            double before = 0, beforeSpeed = 0;
            for (int i = 1; i <= MachSteps; i++)
            {
                double speed = i * MachStep * sound;
                double have = 0.5 * density * speed * speed * MachLift(v, i * MachStep);
                if (have >= lift) return beforeSpeed + (speed - beforeSpeed) * (have > before ? (lift - before) / (have - before) : 1.0);
                before = have; beforeSpeed = speed;
            }
            return MachSteps * MachStep * sound;
        }

        /// <summary>Sample the ground along the track for the next minute or so of flight and work out how high the aircraft has to be.</summary>
        void LookAtTerrain(Autopilot ap, Vessel v)
        {
            if (TerrainClearance <= 0) { TerrainFloor = 0; terrainClimbRate = 0; return; }
            double ut = Planetarium.GetUniversalTime();
            if (ut - terrainCheckUT < 0.5) return;
            terrainCheckUT = ut;
            CelestialBody body = v.mainBody;
            double ground = Math.Max(30.0, v.horizontalSrfSpeed);
            double floor = 0, rate = 0;
            // Look along the wanted heading as well as the present track, so a turn does not lead into a hillside.
            foreach (double heading in new[] { Track, Track - 6, Track + 6, Heading })
            {
                foreach (double seconds in new[] { 4.0, 9.0, 15.0, 23.0, 33.0, 45.0, 60.0, 80.0, 105.0, 135.0, 170.0 })
                {
                    Api.SurfaceApi.Spot spot = Api.SurfaceApi.Offset(body, v.latitude, v.longitude, heading, ground * seconds);
                    double needed = Math.Max(0, body.TerrainAltitude(spot.Lat, spot.Lon, true)) + TerrainClearance;
                    if (needed > floor) floor = needed;
                    if (needed > v.altitude) rate = Math.Max(rate, (needed - v.altitude) / seconds);
                }
            }
            terrainClimbRate = rate;
            if (floor > Altitude + 5)
            {
                TerrainFloor = floor;
                if (!terrainLogged)
                {
                    terrainLogged = true;
                    ap.Log.Add("high ground ahead: climbing to " + Math.Round(floor) + " m to stay " + Math.Round(TerrainClearance) + " m above it (set altitude " + Math.Round(Altitude) + " m)");
                }
                double canClimb = Math.Min(MaxClimb, 0.2 * Aero.Airspeed(v));
                if (rate > canClimb * 1.5 && !steepLogged) { steepLogged = true; ap.Log.Add("warning: the ground ahead rises faster than this aircraft climbs (" + Math.Round(rate) + " m/s needed); turn away or slow down"); }
            }
            else
            {
                if (terrainLogged) ap.Log.Add("clear of the high ground: back to " + Math.Round(Altitude) + " m");
                terrainLogged = steepLogged = false;
                TerrainFloor = 0;
            }
        }
        bool steepLogged;

        public string Describe() =>
            "aircraft hold: heading " + Math.Round(Heading) + ", " + (VerticalSpeed.HasValue ? "vertical speed " + Math.Round(VerticalSpeed.Value, 1) + " m/s" : "altitude " + Math.Round(Altitude) + " m") +
            (Speed.HasValue ? ", speed " + Math.Round(Speed.Value) + " m/s" : ", throttle " + Math.Round(ThrottleSetting * 100) + "%");

        public JObj Status(Vessel v)
        {
            var o = new JObj();
            o.Add("heading", Math.Round(Heading, 1));
            if (VerticalSpeed.HasValue) o.Add("vertical_speed", Math.Round(VerticalSpeed.Value, 1)); else o.Add("altitude_m", Math.Round(Altitude));
            if (Speed.HasValue) o.Add("speed", Math.Round(Speed.Value, 1)); else o.Add("throttle", Math.Round(ThrottleSetting, 2));
            // FORK: R4-59 v2 (r4) -- the speed really aimed at, the craft's slowest here and why, and the throttle's energy reading
            if (Speed.HasValue)
            {
                double target = SpeedTarget(v);
                if (target > Speed.Value + 0.5) o.Add("speed_target", Math.Round(target, 1));
                o.Add("energy", new JObj().Add("short_m_s", Math.Round(EnergyShortfall, 1)).Add("throttle", Math.Round(ThrottleOut, 2)).Add("throttle_trim", Math.Round(energyTrim, 2)));
            }
            string why = null;
            double slowest = v.atmDensity > 0.01 ? SlowestSpeed(v, v.atmDensity, out why) : 0;
            if (slowest > 0) o.Add("slowest_here", new JObj().Add("speed", Math.Round(slowest)).Add("why", why));
            else if (!double.IsNaN(ElevatorPerDegree)) o.Add("elevator", new JObj().Add("stick_at_zero_aoa", Math.Round(ElevatorAtZero, 2)).Add("stick_per_degree", Math.Round(ElevatorPerDegree, 3)));
            if (TerrainFloor > 0 && !VerticalSpeed.HasValue) o.Add("terrain_floor_m", Math.Round(TerrainFloor));
            if (AtWingLimit) o.Add("wing_limit", "the wing is at its angle-of-attack limit and the craft still sinks: more speed is needed");
            if (v.radarAltitude < 20000) o.Add("height_above_ground_m", Math.Round(v.radarAltitude));
            o.Add("now", new JObj().Add("track", Math.Round(Track, 1)).Add("altitude_m", Math.Round(v.altitude)).Add("speed", Math.Round(Aero.Airspeed(v), 1)).Add("ground_speed", Math.Round(v.srfSpeed, 1)).Add("vertical_speed", Math.Round(v.verticalSpeed, 1))
                .Add("bank", Math.Round(Bank, 1)).Add("pitch", Math.Round(Aero.Pitch(v), 1)).Add("angle_of_attack", Math.Round(Aoa, 1)));
            return o;
        }
    }
}
