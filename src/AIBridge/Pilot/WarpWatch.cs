using System;
using AIBridge.Api;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: R4-159, R4-170 (r4) -- one warp watchdog (pattern D of the real-time review). Upstream nothing watched the ground in a
    /// warp: a warp by seconds on a Minmus descent (periapsis -1 km) carried the craft into 3,123 m terrain at 176 m/s (R4-159); a rate
    /// warp set the rate and returned with no stop at all, and a ksp_wait did not end it (R4-170); the programs' own rails warps
    /// checked only the target's clearance.
    ///
    /// ImpactUT finds where the path meets the ground (the terrain, turning under the craft; the sea's surface on a world with one).
    /// ksp_warp by time uses it to stop 30 s before (NavApi.WarpCmd, which watches its own warp). Tick, every frame, watches every
    /// other warp on rails: the programs' warp-to, a rate warp, a warp ksp_warp left running, and the player's own; it slows and
    /// stops one that would reach the ground, 30 s before. A rate warp from ksp_warp is also stopped at the end asked for (seconds or
    /// ut), 30 s before the atmosphere (unless into_atmosphere) and at a sphere-of-influence change; a ksp_wait whose until is met
    /// stops it. Each stop is a flight event.
    /// </summary>
    public static class WarpWatch
    {
        const double GroundLead = 30;   // game seconds before the ground at which a warp ends

        /// <summary>The highest ground of a body above its sea level (m); 0 when unknown.</summary>
        public static double MaxTerrain(CelestialBody b)
        {
            try { if (b != null && b.pqsController != null) return Math.Max(0, b.pqsController.radiusMax - b.Radius); } catch { }
            return 0;
        }

        /// <summary>
        /// The first time in [from, to] at which the craft on this orbit patch meets the ground (NaN: it does not), with the ground's
        /// height and place there. Stepped by a share of the clearance over the speed, so a slope cannot be stepped over; the ground is
        /// looked up only below the body's highest terrain.
        /// </summary>
        public static double ImpactUT(Orbit o, double from, double to, out double ground, out double lat, out double lon)
        {
            ground = lat = lon = double.NaN;
            CelestialBody b = o != null ? o.referenceBody : null;
            if (b == null || !b.hasSolidSurface) return double.NaN;
            if (o.patchEndTransition != Orbit.PatchTransitionType.FINAL && o.EndUT < to) to = o.EndUT;
            if (!(to > from)) return double.NaN;
            double top = b.Radius + MaxTerrain(b) + 50;
            if (o.PeR > top) return double.NaN;
            double now = Planetarium.GetUniversalTime();
            double turn = b.rotates && b.rotationPeriod > 0 ? 360.0 / b.rotationPeriod : 0;
            double t = from;
            for (int n = 0; n < 3000 && t <= to; n++)
            {
                Vector3d rel = o.getRelativePositionAtUT(t).xzy;
                double r = rel.magnitude, clearance;
                if (r > top) clearance = r - top + 50;
                else
                {
                    Vector3d world = b.position + rel;
                    double la = b.GetLatitude(world), lo = b.GetLongitude(world) - (t - now) * turn;
                    double h = b.TerrainAltitude(la, lo, false);
                    clearance = r - b.Radius - h;
                    if (clearance <= 0)
                    {
                        ground = h; lat = la; lon = ((lo + 540.0) % 360.0) - 180.0;
                        return t;
                    }
                }
                double speed = Math.Max(1.0, o.getOrbitalSpeedAt(t));
                t += OrbitMath.Clamp(clearance / speed * 0.3, 0.2, 600);
            }
            return double.NaN;
        }

        /// <summary>The ground meeting in words, for a stop's text.</summary>
        public static string GroundText(Vessel v, double impact, double ground, double lat, double lon, double now)
        {
            return "the craft would meet the ground on " + Places.Name(v.mainBody) + " in " + KSPUtil.PrintTimeCompact(Math.Max(0, impact - now), false)
                + " (terrain " + Math.Round(ground) + " m at latitude " + Math.Round(lat, 2) + ", longitude " + Math.Round(lon, 2) + "; periapsis " + Math.Round(v.orbit.PeA) + " m)";
        }

        // ------------------------------------------------------------------ the watch

        // ksp_warp's own loop marks its warp each frame (it checks the ground itself): the watch leaves that warp alone meanwhile,
        // and takes it over a moment after the loop ends (a warp it left running)
        static float ownedUntil = -1f;
        public static void OwnByWarpCmd() => ownedUntil = UnityEngine.Time.realtimeSinceStartup + 1.5f;
        public static void ReleaseWarpCmd() => ownedUntil = -1f;

        static double autoTarget = double.NaN;
        static float autoSetAt = -100f;

        /// <summary>A "warp to" by the bridge (a program, ksp_warp): its end is known, so the watch acts only if the ground comes first.</summary>
        public static void WarpTo(double ut)
        {
            autoTarget = ut;
            autoSetAt = UnityEngine.Time.realtimeSinceStartup;
            rateArmed = false; stopUT = double.NaN; stopWhy = null;   // (it replaces a rate warp and its stops)
            TimeWarp.fetch.WarpTo(ut);
        }

        // a rate warp from ksp_warp: its end (NaN: none), into the air or not, the body it began around
        static bool rateArmed;
        static double rateUntil = double.NaN;
        static bool rateIntoAir;
        static CelestialBody rateBody;
        static float rateSetAt = -100f;

        public static bool RateArmed => rateArmed;

        /// <summary>A rate warp started by ksp_warp: watched for its end, the air and the sphere, besides the ground.</summary>
        public static void ArmRate(double until, bool intoAir, Vessel v)
        {
            rateArmed = true;
            rateUntil = until;
            rateIntoAir = intoAir;
            rateBody = v != null ? v.mainBody : null;
            rateSetAt = UnityEngine.Time.realtimeSinceStartup;
            autoTarget = double.NaN;
            stopUT = double.NaN; stopWhy = null;
        }

        // the stop being flown: when, and why (null: none yet)
        static double stopUT = double.NaN;
        static string stopWhy;
        static float nextCheck;

        /// <summary>Stop the bridge's rate warp now (a ksp_wait whose until is met); what was done, or null if none ran.</summary>
        public static string StopRate(string why)
        {
            if (!rateArmed || TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0) { rateArmed = false; return null; }
            End("rate warp stopped: " + why);
            return "the rate warp was stopped (" + why + ")";
        }

        static void End(string text)
        {
            try { TimeWarp.fetch.CancelAutoWarp(); TimeWarp.SetRate(0, true, false); } catch { }
            Autopilot.I.Log.Add(text);
            BridgeHost.Instance?.Note(text);
            rateArmed = false;
            autoTarget = double.NaN;
            stopUT = double.NaN; stopWhy = null;
        }

        static void Reset()
        {
            rateArmed = false; autoTarget = double.NaN; stopUT = double.NaN; stopWhy = null;
        }

        /// <summary>Every frame, from the host.</summary>
        public static void Tick()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || TimeWarp.fetch == null || !FlightGlobals.ready) { Reset(); return; }
            float real = UnityEngine.Time.realtimeSinceStartup;
            if (TimeWarp.CurrentRateIndex == 0)
            {
                // (a warp just asked for can take a moment to start)
                if (real - rateSetAt > 1.5f && real - autoSetAt > 3f) Reset();
                return;
            }
            if (real < ownedUntil) return;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH) return;
            double now = Planetarium.GetUniversalTime();
            bool rails = TimeWarp.WarpMode == TimeWarp.Modes.HIGH;

            if (rateArmed && rateBody != null && v.mainBody != rateBody)
            {
                End("rate warp stopped: the craft left " + Places.Name(rateBody) + "'s sphere of influence for " + Places.Name(v.mainBody) + "'s");
                return;
            }

            // what to look for, once a second of real time (cheap enough: the ground is looked up only below the highest terrain)
            if (real >= nextCheck)
            {
                nextCheck = real + 1.0f;
                double rate = Math.Max(1.0, TimeWarp.CurrentRate);
                double window = Math.Max(300, rate * 8);
                double when = double.NaN;
                string why = null;
                if (rateArmed && !double.IsNaN(rateUntil)) { when = rateUntil; why = "reached the end asked for (UT " + Math.Round(rateUntil) + ")"; }
                if (rateArmed && !rateIntoAir && v.mainBody.atmosphere && v.altitude > v.mainBody.atmosphereDepth)
                {
                    double entry = NavApi.AtmosphereEntryUT(v.orbit, now, now + window);
                    if (!double.IsNaN(entry) && (double.IsNaN(when) || entry - 30 < when))
                    { when = Math.Max(now, entry - 30); why = "30 s before the craft enters " + Places.Name(v.mainBody) + "'s atmosphere; into_atmosphere=true warps on"; }
                }
                if (rails)
                {
                    double impact = ImpactUT(v.orbit, now, now + window, out double ground, out double lat, out double lon);
                    if (!double.IsNaN(impact) && (double.IsNaN(when) || impact - GroundLead < when))
                    {
                        // a bridge "warp to" that ends before the ground needs nothing
                        bool autoEndsFirst = !rateArmed && !double.IsNaN(autoTarget) && autoTarget < impact - GroundLead + 10;
                        if (!autoEndsFirst) { when = Math.Max(now, impact - GroundLead); why = GroundText(v, impact, ground, lat, lon, now) + ": stopped " + GroundLead + " s before"; }
                    }
                }
                if (why != null && (stopWhy == null || when < stopUT - 1))
                {
                    bool first = stopWhy == null;
                    stopUT = when; stopWhy = why;
                    // (an automatic warp-to would set the rate back each frame: the watch flies the rate itself from here)
                    if (!rateArmed) { try { TimeWarp.fetch.CancelAutoWarp(); } catch { } autoTarget = double.NaN; rateArmed = false; }
                    if (first && !why.StartsWith("reached the end")) Autopilot.I.Log.Add("warp: slowing down, " + why, true);   // (quiet: the stop itself ends a wait)
                }
            }

            if (stopWhy == null) return;
            // Slow down as the stop comes, one rate step at a time, so the warp ends at it rather than past it
            double left = stopUT - now;
            int index = TimeWarp.CurrentRateIndex;
            if (left <= 0.5 || index <= 0) { End("warp stopped: " + stopWhy); return; }
            double perRealSecond = Math.Max(1.0, TimeWarp.CurrentRate);
            if (left < perRealSecond * 1.5 && index > 0)
            {
                int down = index - 1;
                try { TimeWarp.SetRate(down, true, false); } catch { }
                if (down == 0) End("warp stopped: " + stopWhy);
            }
        }
    }
}
