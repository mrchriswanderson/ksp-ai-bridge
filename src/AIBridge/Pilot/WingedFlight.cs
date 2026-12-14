//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Pilot/WingedFlight.cs
// Version: 1.0.0
// Changed: 2026-12-04 01:34:35 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs32: what a winged
//   craft coming home from orbit needs from the bridge, found in the second game's
//   Dynawing flight (flight 005, 2026-12-04):
//     the re-entry hold: an angle of attack about the airflow, the lift tilted by a bank
//       (ksp_attitude mode angle_of_attack);
//     F32: the speed hold leaves engines that burn monopropellant, the RCS's fuel, at
//       zero throttle;
//     F36: the landing's minimum speed worked out for the air the craft is in now, and
//       its approach speed for the runway's air, not the air where the landing started.
//   The calls into these sit in upstream's files, each marked "FORK: cs32".
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;

namespace AIBridge.Pilot
{
    /// <summary>Re-entry and landing helpers for winged craft (change set cs32).</summary>
    public static class WingedFlight
    {
        // ------------------------------------------------------------------ the re-entry hold

        /// <summary>
        /// Where the nose points for an angle of attack (degrees) above the airflow, the lift tilted by a bank
        /// (degrees, positive with the right wing down, as <see cref="Aero.Bank"/>). The nose follows the flight
        /// path as it steepens, which a fixed pitch above the horizon does not.
        /// </summary>
        public static Vector3d FromAngleOfAttack(Vessel v, double aoaDeg, double bankDeg)
        {
            Vector3d air = Aero.AirVelocity(v);
            if (air.magnitude < 1) return Guidance.FromPitchHeading(v, aoaDeg, Aero.NoseHeading(v));
            Vector3d along = air.normalized;
            Vector3d up = Guidance.Up(v);
            Vector3d lift = up - Vector3d.Dot(up, along) * along;
            if (lift.sqrMagnitude < 1e-6) return along;     // straight up or down: no "above the airflow"
            lift = lift.normalized;
            // Aero.Bank's right is Cross(up, nose); with the nose along the airflow that is Cross(lift, along).
            Vector3d right = Vector3d.Cross(lift, along).normalized;
            double a = aoaDeg * Aero.Deg2Rad, b = bankDeg * Aero.Deg2Rad;
            Vector3d tilted = Math.Cos(b) * lift + Math.Sin(b) * right;
            return (Math.Cos(a) * along + Math.Sin(a) * tilted).normalized;
        }

        // ------------------------------------------------------------------ F32: the RCS's fuel

        static Guid monoVessel;
        static double monoCheckedUT = -1;
        static bool monoLit;
        static string monoNames = "";

        /// <summary>
        /// True when a lit engine burns monopropellant (the O-10 Puff and the like), the fuel the RCS needs.
        /// Checked once a second; the speed hold then holds the throttle at zero, and says so once.
        /// </summary>
        public static bool MonopropEngineLit(Autopilot ap, Vessel v)
        {
            double ut = Planetarium.GetUniversalTime();
            if (v.id == monoVessel && Math.Abs(ut - monoCheckedUT) < 1.0) return monoLit;
            bool was = monoLit && v.id == monoVessel;
            monoVessel = v.id;
            monoCheckedUT = ut;
            var names = new List<string>();
            foreach (Part p in v.parts)
            {
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.EngineIgnited || !e.isEnabled || e.flameout || e.propellants == null) continue;
                    foreach (Propellant prop in e.propellants)
                    {
                        if (prop.name != "MonoPropellant") continue;
                        string title = p.partInfo != null ? p.partInfo.title : p.name;
                        if (!names.Contains(title)) names.Add(title);
                        break;
                    }
                }
            }
            monoLit = names.Count > 0;
            monoNames = string.Join(", ", names);
            if (monoLit && !was)
                ap.Log.Add("speed hold: the lit " + monoNames + " burn monopropellant, the RCS's fuel, so the throttle stays at 0 " +
                           "(shut them down to let the speed hold use the other engines, or give a throttle instead of a speed)");
            else if (!monoLit && was)
                ap.Log.Add("speed hold: no lit engine burns monopropellant now; the throttle is the speed hold's again");
            return monoLit;
        }

        // ------------------------------------------------------------------ F36: speeds from the right air

        /// <summary>Air density (kg/m³) at a height above sea level, from the body's own tables (no latitude or sun).</summary>
        public static double AirDensityAt(CelestialBody body, double altitude)
        {
            if (body == null || !body.atmosphere) return 0;
            double pressure = body.GetPressure(Math.Max(0, altitude));
            return pressure > 0 ? body.GetDensity(pressure, body.GetTemperature(Math.Max(0, altitude))) : 0;
        }

        /// <summary>FORK: R4-269 (r4) -- the speed of sound (m/s) at a height in a body's air, from its pressure and density (340 without them).</summary>
        public static double SoundAt(CelestialBody body, double altitude, double density)
        {
            if (body == null || !body.atmosphere || density <= 0.001) return 340;
            double a = Math.Sqrt(body.atmosphereAdiabaticIndex * body.GetPressure(Math.Max(0, altitude)) * 1000.0 / density);
            return double.IsNaN(a) || a < 50 ? 340 : a;
        }

        /// <summary>
        /// <see cref="Aero.LiftSpeed"/> for another air density. LiftSpeed uses the air the craft is in when it is
        /// denser than 0.01 kg/m³, else the body's sea-level air; the speed scales with one over the root of the density.
        /// </summary>
        public static double LiftSpeedAt(Vessel v, double aoaDeg, double density)
        {
            double lift = Aero.LiftSpeed(v, aoaDeg);
            if (double.IsNaN(lift) || density <= 0.001) return double.NaN;
            double used = v.atmDensity > 0.01 ? v.atmDensity : AirDensityAt(v.mainBody, 0);
            return used > 0.001 ? lift * Math.Sqrt(used / density) : double.NaN;
        }

        /// <summary>The landing's approach speed: 1.2 times the speed the wings lift the craft at 8° in the runway's air (R4-59 v2: or from what the hold learned, below).</summary>
        public static double ApproachSpeed(Vessel v, double runwayAltitude) => ApproachSpeed(v, runwayAltitude, Autopilot.I != null ? Autopilot.I.Plane : null, out _);

        /// <summary>
        /// FORK: R4-59 v2 (r4) -- the approach speed from what is known of the craft, and how it was found: 1.25 times the slowest
        /// speed it was seen to hold in flight (its elevator's limit, or the wing giving out), counted in the runway's air, when
        /// that is more than the estimate from the wings at 8°. A nose-heavy jet got 43 m/s from its wings and could not fly
        /// below about 52 m/s at sea level: its elevator held only 3.8° angle of attack.
        /// </summary>
        public static double ApproachSpeed(Vessel v, double runwayAltitude, AircraftHold hold, out string how)
        {
            double density = AirDensityAt(v.mainBody, runwayAltitude);
            double lift = LiftSpeedAt(v, 8, density);
            double speed = double.IsNaN(lift) ? 65 : OrbitMath.Clamp(1.2 * lift, 30, 140);
            how = double.IsNaN(lift) ? "65 m/s: the wings' lift could not be worked out" : "1.2 x " + Math.Round(lift) + " m/s, the speed the wings lift the craft at 8° angle of attack in the runway's air";
            string why = null;
            double slowest = hold != null ? hold.SlowestSpeed(v, density, SoundAt(v.mainBody, runwayAltitude, density), out why) : 0;   // FORK: R4-269 (r4)
            if (slowest > 0 && 1.25 * slowest > speed)
            {
                speed = Math.Min(1.25 * slowest, 160);
                how = "1.25 x " + Math.Round(slowest) + " m/s, the slowest this craft holds level flight in the runway's air: " + why;
            }
            return speed;
        }

        /// <summary>
        /// The landing hold's minimum speed for the air the craft is in now: 0.85 of the speed its wings lift it at
        /// 8°. None in air thinner than 0.01 kg/m³ (above about 27 km on Kerbin), where a craft coming home is far
        /// faster than that anyway.
        /// </summary>
        public static double MinSpeedNow(Vessel v)
        {
            if (v.atmDensity < 0.01) return 0;
            double lift = Aero.LiftSpeed(v, 8);
            return double.IsNaN(lift) ? 0 : 0.85 * lift;
        }

        /// <summary>The fastest airspeed <c>ksp_fly land</c> takes a craft over at: 3.5 times its approach speed, and at least 400 m/s.</summary>
        public static double MaxHandOffSpeed(double approachSpeed) => Math.Max(400, 3.5 * approachSpeed);
    }
}

// 2026-12-04 - 1.0.0: First version, change set cs32: the re-entry hold's nose direction; F32's
//                     monopropellant check for the speed hold; F36's speeds from the right air;
//                     F31's hand-off limit.
