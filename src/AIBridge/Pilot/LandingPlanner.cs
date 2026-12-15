using System;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// Works out the de-orbit burn that brings a vessel down over a chosen spot on a world without air:
    /// a burn half an orbit earlier that lowers the periapsis to just above the spot and tilts the orbit
    /// so that its track passes overhead when the vessel gets there, allowing for the ground turning
    /// underneath in the meantime.
    /// </summary>
    public static class LandingPlanner
    {
        public sealed class Deorbit
        {
            public double UT, ArrivalUT, PeriapsisAltitude, MissDistance, TerrainAltitude;
            public Vector3d WorldDv;
            // FORK: R4-285 (r4) -- the plane turn of the burn (deg); the predict flown ("the predict 70 s ago": null when searched
            // afresh); why the last predict of this craft was not flown (null when there was none, or it was)
            public double Tilt;
            public string FromPredict, PredictNotUsed;
        }

        /// <summary>Where a point fixed to the ground will be (as a direction from the body's centre, in today's axes) after the body has turned for a while.</summary>
        public static Vector3d GroundDirectionAfter(CelestialBody body, Vector3d direction, double seconds)
        {
            if (!body.rotates || body.rotationPeriod == 0 || seconds == 0) return direction;
            Vector3d axis = ((Vector3d)body.angularVelocity).normalized;
            if (axis.sqrMagnitude < 0.5) return direction;
            Vector3d along = axis * Vector3d.Dot(direction, axis);
            Vector3d across = direction - along;
            double size = across.magnitude;
            if (size < 1e-9) return direction;
            // The ground's own velocity says which way "forward in time" is, so no handedness guesswork.
            Vector3d forward = body.getRFrmVel(body.position + direction * body.Radius);
            if (forward.sqrMagnitude < 1e-12) return direction;
            forward = Vector3d.Exclude(axis, forward).normalized;
            // (by the size of the turn: "forward" is the ground's own way already, backward on a world that turns backward, as Real
            // Worlds' Venus and Pluto do; until 2026-10-20 such a world's ground was not turned at all)
            double angle = 2.0 * Math.PI * seconds / Math.Abs(body.rotationPeriod);
            return along + (across.normalized * Math.Cos(angle) + forward * Math.Sin(angle)) * size;
        }

        public static Vector3d SurfaceDirection(CelestialBody body, double lat, double lon) => body.GetSurfaceNVector(lat, lon).normalized;

        static Orbit After(Orbit current, double ut, Vector3d worldDv)
        {
            var o = new Orbit();
            o.UpdateFromStateVectors(current.getRelativePositionAtUT(ut), current.getOrbitalVelocityAtUT(ut) + worldDv.xzy, current.referenceBody, ut);
            return o;
        }

        /// <summary>Closest the descent orbit's ground track comes to the spot in the half orbit after the burn, in metres over the ground.</summary>
        static double Miss(Orbit descent, CelestialBody body, Vector3d spotNow, double burnUT, double now, out double atUT)
        {
            if (double.IsNaN(descent.semiMajorAxis) || descent.eccentricity >= 1) { atUT = burnUT; return 1e9; }
            double period = descent.eccentricity < 1 ? descent.period : 3600;
            double lo = burnUT + period * 0.25, hi = burnUT + period * 0.75;
            Func<double, double> angle = t =>
            {
                Vector3d ship = descent.getRelativePositionAtUT(t).xzy.normalized;
                return Vector3d.Angle(ship, GroundDirectionAfter(body, spotNow, t - now));
            };
            // Coarse scan first: the miss is not unimodal over half an orbit when the track is well off.
            double best = double.MaxValue;
            atUT = lo;
            for (int n = 0; n <= 40; n++)
            {
                double t = lo + (hi - lo) * n / 40.0, a = angle(t);
                if (a < best) { best = a; atUT = t; }
            }
            double left = Math.Max(lo, atUT - (hi - lo) / 40.0), right = Math.Min(hi, atUT + (hi - lo) / 40.0);
            for (int n = 0; n < 40; n++)
            {
                double m1 = left + (right - left) / 3.0, m2 = right - (right - left) / 3.0;
                if (angle(m1) < angle(m2)) right = m2; else left = m1;
            }
            atUT = (left + right) / 2.0;
            return angle(atUT) * Math.PI / 180.0 * body.Radius;
        }

        /// <summary>
        /// The burn at a given moment that leaves the vessel flying level, at the speed whose far apsis is the
        /// wanted periapsis, in a plane turned by <paramref name="tiltDeg"/> about the vertical. (Turning the
        /// velocity rather than adding a sideways push keeps the speed, and so the periapsis, where it was asked for.)
        /// </summary>
        static Vector3d BurnFor(Orbit current, double ut, double periapsisRadius, double tiltDeg)
        {
            double r = OrbitMath.Radius(current, ut);
            double speed = OrbitMath.SpeedAt(current.referenceBody, r, (r + periapsisRadius) / 2.0);
            double tilt = tiltDeg * Math.PI / 180.0;
            Vector3d level = OrbitMath.Horizontal(current, ut), normal = OrbitMath.Normal(current);
            return (level * Math.Cos(tilt) + normal * Math.Sin(tilt)) * speed - OrbitMath.Velocity(current, ut);
        }

        /// <summary>
        /// Cost of a candidate burn: how far the track misses the spot, in metres, plus what the approach
        /// costs in fuel, at three metres of miss for each metre a second. The fuel is the burn itself,
        /// the extra descent when the track is still above its low point at the spot, and the wasted climb
        /// when it is already past it. Many burns reach the spot: one made opposite it needs an enormous
        /// plane change to move the track sideways at all, one made a third of an orbit before needs a
        /// few degrees and arrives a little high. Counting only the miss and the height took whichever came
        /// first (a 46 degree, 430 m/s burn in one test).
        /// </summary>
        static double Cost(Orbit current, CelestialBody body, Vector3d spotNow, double ut, double tiltDeg, double rPe, double now)
        {
            Vector3d burn = BurnFor(current, ut, rPe, tiltDeg);
            Orbit descent = After(current, ut, burn);
            double miss = Miss(descent, body, spotNow, ut, now, out double at);
            if (miss >= 1e8) return miss;
            Vector3d position = descent.getRelativePositionAtUT(at), velocity = descent.getOrbitalVelocityAtUT(at);
            double high = Math.Max(0, position.magnitude - rPe);
            double gravity = body.gravParameter / (rPe * rPe);
            double climbing = Math.Max(0, Vector3d.Dot(position.normalized, velocity));
            return miss + 3.0 * (burn.magnitude + Math.Sqrt(2.0 * gravity * high) + 2.0 * climbing);
        }

        /// <summary>
        /// FORK: R4-285 (r4) -- the burn times the search tries: 72 an orbit, anchored to the moment the craft last crossed a fixed
        /// direction in space (the orbit frame's x axis laid into the orbit's plane), not to the moment of the call. Upstream counted
        /// them from "now + 60 s", so a predict and the landing started 70 s later tried different moments and polished into
        /// different minima: 126.1 m/s on the predict, 213.4 at the start, same pass (crewed Mun orbit, inclination 172).
        /// </summary>
        static double GridAnchor(Orbit o, double now)
        {
            Vector3d r0 = o.getRelativePositionAtUT(now), v0 = o.getOrbitalVelocityAtUT(now);
            Vector3d h = Vector3d.Cross(r0, v0);
            double hm = h.magnitude;
            if (hm <= 0 || double.IsNaN(hm)) return now;
            Vector3d n = h / hm;
            Vector3d axis = Math.Abs(Vector3d.Dot(n, new Vector3d(1, 0, 0))) < 0.9 ? new Vector3d(1, 0, 0) : new Vector3d(0, 1, 0);
            Vector3d e1 = (axis - n * Vector3d.Dot(axis, n)).normalized, e2 = Vector3d.Cross(n, e1);
            Func<double, double> angle = t =>
            {
                Vector3d r = o.getRelativePositionAtUT(t);
                return Math.Atan2(Vector3d.Dot(r, e2), Vector3d.Dot(r, e1));
            };
            double a0 = angle(now);
            if (a0 < 0) a0 += 2 * Math.PI;
            // Newton on the angle (its rate is |h| / r^2), from the circular guess; the crossing at or before now
            double t = now - a0 * r0.sqrMagnitude / hm, period = o.period, limit = period / 8.0;
            for (int i = 0; i < 40; i++)
            {
                double f = angle(t);
                if (Math.Abs(f) < 1e-10) break;
                double step = f * o.getRelativePositionAtUT(t).sqrMagnitude / hm;
                t -= Math.Max(-limit, Math.Min(limit, step));
            }
            if (t > now) t -= period;
            return t;
        }

        /// <summary>FORK: R4-285 (r4) -- the last predict's plan, kept so the landing started after it flies that same burn.</summary>
        sealed class Kept
        {
            public uint Vessel;
            public double Lat, Lon, Clearance, UT, Tilt, PeriapsisAltitude, Dv, MadeUT, Sma;
            public Vector3d Normal;
        }
        static Kept kept;

        /// <summary>FORK: R4-346 (r4) -- a landing flies a kept predict only for the same aim: within this, the coordinates a reply
        /// gives back rounded (4 decimals: 11 m on Kerbin). Was 200 m: a landing at a spot 160 m from the predict's flew that
        /// predict's burn, for the other spot.</summary>
        const double SameSpotM = 25;

        static Vector3d PlaneNormal(Orbit o, double ut) => Vector3d.Cross(o.getRelativePositionAtUT(ut), o.getOrbitalVelocityAtUT(ut)).normalized;

        /// <summary>
        /// FORK: R4-285 (r4) -- the kept predict's plan when the landing may fly it: the same craft, spot (within SameSpotM, R4-346) and clearance,
        /// the same orbit (size within 0.1 %, plane within 0.1 deg: no burn since) and its burn at least 60 s ahead. null with why
        /// otherwise (why null too when there is no predict of this craft).
        /// </summary>
        static Kept Usable(Vessel v, double lat, double lon, double clearance, double now, out string why, out double apart)
        {
            why = null;
            apart = 0;
            Kept k = kept;
            if (k == null || k.Vessel != v.persistentId) return null;
            CelestialBody body = v.orbit.referenceBody;
            apart = Vector3d.Angle(SurfaceDirection(body, lat, lon), SurfaceDirection(body, k.Lat, k.Lon)) * Math.PI / 180.0 * body.Radius;
            if (apart > SameSpotM) { why = "the predict " + Math.Round(now - k.MadeUT) + " s ago was for a spot " + Math.Round(apart) + " m from this one (lat " + Math.Round(k.Lat, 4) + ", lon " + Math.Round(k.Lon, 4) + ")"; return null; }
            if (Math.Abs(clearance - k.Clearance) > 1) { why = "the predict " + Math.Round(now - k.MadeUT) + " s ago used clearance_m " + Math.Round(k.Clearance); return null; }
            double size = Math.Abs(v.orbit.semiMajorAxis - k.Sma) / k.Sma, turned = Vector3d.Angle(PlaneNormal(v.orbit, now), k.Normal);
            if (size > 1e-3 || turned > 0.1) { why = "the orbit changed since the predict " + Math.Round(now - k.MadeUT) + " s ago (size " + Math.Round(size * 100, 2) + " %, plane " + Math.Round(turned, 2) + " deg)"; return null; }
            if (k.UT < now + 60) { why = "the predict's burn time (" + Math.Round(k.UT - now) + " s from now) is too close or past"; return null; }
            return k;
        }

        /// <summary>
        /// The de-orbit burn for a spot. FORK: R4-285 (r4) -- predict=true keeps the plan for the landing started after it; a landing
        /// (predict=false) flies the kept predict's burn when it may (Deorbit.FromPredict says so), else searches afresh
        /// (Deorbit.PredictNotUsed says why not, when there was a predict of this craft).
        /// </summary>
        public static Deorbit Plan(Vessel v, double lat, double lon, double clearance, bool predict = false)
        {
            Orbit current = v.orbit;
            CelestialBody body = current.referenceBody;
            if (current.eccentricity >= 1.0) throw new ApiException("The vessel is on an escape trajectory; capture into an orbit first.");
            double now = Planetarium.GetUniversalTime();
            Vector3d spotNow = SurfaceDirection(body, lat, lon);
            double terrain = Math.Max(0, body.TerrainAltitude(lat, lon, true));
            double periapsisAltitude = terrain + clearance;
            if (current.PeA < periapsisAltitude + 500) periapsisAltitude = Math.Max(terrain + 800, current.PeA - 500);

            string notUsed = null;
            double seedApart = 0;
            Kept seed = predict ? null : Usable(v, lat, lon, clearance, now, out notUsed, out seedApart);
            if (seed != null) periapsisAltitude = seed.PeriapsisAltitude;
            double anchor = GridAnchor(current, now);

            Deorbit plan = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                double rPe = body.Radius + periapsisAltitude;
                Func<double, double, double> cost = (ut, tilt) => Cost(current, body, spotNow, ut, tilt, rPe, now);
                double period = current.period, bestUT = now + 60, bestCost = double.MaxValue, normalDv = 0;

                // Polish a moment and a tilt together: steps in time, in tilt, then both at once (a narrow valley runs across
                // both: moving one alone stalls in it), halved when none helps.
                Action<double, double, double, double> polish = (ut0, tilt0, stepT, stepN) =>
                {
                    double tryUT = ut0, tryTilt = tilt0, tryCost = cost(ut0, tilt0);
                    for (int iteration = 0; iteration < 300 && (stepT > 0.02 || stepN > 0.0005); iteration++)
                    {
                        bool improved = false;
                        foreach (double dt in new[] { stepT, -stepT })
                        {
                            double ut = tryUT + dt;
                            if (ut < now + 30) continue;
                            double c = cost(ut, tryTilt);
                            if (c < tryCost) { tryCost = c; tryUT = ut; improved = true; break; }
                        }
                        foreach (double dn in new[] { stepN, -stepN })
                        {
                            double c = cost(tryUT, tryTilt + dn);
                            if (c < tryCost) { tryCost = c; tryTilt += dn; improved = true; break; }
                        }
                        if (!improved)
                            foreach (double dt in new[] { stepT, -stepT })
                            {
                                if (improved) break;
                                foreach (double dn in new[] { stepN, -stepN })
                                {
                                    double ut = tryUT + dt;
                                    if (ut < now + 30) continue;
                                    double c = cost(ut, tryTilt + dn);
                                    if (c < tryCost) { tryCost = c; tryUT = ut; tryTilt += dn; improved = true; break; }
                                }
                            }
                        if (!improved) { stepT *= 0.5; stepN *= 0.5; }
                    }
                    if (tryCost < bestCost) { bestCost = tryCost; bestUT = tryUT; normalDv = tryTilt; }
                };

                if (seed != null)
                {
                    // FORK: R4-285 (r4) -- the predict's burn, polished in small steps only (it stays in the predict's valley)
                    polish(seed.UT, seed.Tilt, 2.0, 0.2);
                }
                else
                {
                    // Where in the next orbit to burn and how far to turn the plane. For each of a few tilts try every 5 degrees
                    // of orbit (FORK: R4-285 (r4) -- moments anchored to the orbit, the same for every call); then polish the best
                    // few distinct moments and tilts of all (upstream polished only each tilt's single best moment, and the cheap family
                    // was found from some call moments only), and keep whichever ends up cheapest.
                    double step = period / 72.0;
                    long first = (long)Math.Ceiling((now + 60 - anchor) / step);
                    var found = new System.Collections.Generic.List<double[]>();   // cost, ut, tilt
                    foreach (double startTilt in new[] { 0.0, -5.0, 5.0, -12.0, 12.0, -25.0, 25.0, -45.0, 45.0 })
                    {
                        var row = new double[72];
                        for (int n = 0; n < 72; n++) row[n] = cost(anchor + step * (first + n), startTilt);
                        for (int n = 0; n < 72; n++)
                        {
                            bool low = (n == 0 || row[n] <= row[n - 1]) && (n == 71 || row[n] <= row[n + 1]);
                            if (low && row[n] < 1e8) found.Add(new[] { row[n], anchor + step * (first + n), startTilt });
                        }
                    }
                    found.Sort((x, y) => x[0].CompareTo(y[0]));
                    var starts = new System.Collections.Generic.List<double[]>();
                    foreach (double[] f in found)
                    {
                        if (starts.Count >= 8) break;
                        bool near = false;
                        foreach (double[] s0 in starts) if (Math.Abs(s0[1] - f[1]) < 1.5 * step && Math.Abs(s0[2] - f[2]) < 10) { near = true; break; }
                        if (!near) starts.Add(f);
                    }
                    if (starts.Count == 0) starts.Add(new[] { 0.0, anchor + step * first, 0.0 });
                    foreach (double[] s0 in starts) polish(s0[1], s0[2], step, 4);
                }

                Vector3d dv = BurnFor(current, bestUT, rPe, normalDv);
                Orbit descent = After(current, bestUT, dv);
                double miss = Miss(descent, body, spotNow, bestUT, now, out double arrival);
                plan = new Deorbit { UT = bestUT, ArrivalUT = arrival, PeriapsisAltitude = periapsisAltitude, MissDistance = miss, WorldDv = dv, TerrainAltitude = terrain,
                    Tilt = normalDv, PredictNotUsed = notUsed,
                    FromPredict = seed != null ? "the predict " + Math.Round(now - seed.MadeUT) + " s ago (" + Math.Round(seed.Dv, 1) + " m/s then"
                        + (seedApart >= 1 ? ", for a spot " + Math.Round(seedApart) + " m from this one" : "") + ")" : null };   // FORK: R4-346 (r4) -- its spot said

                // Make sure the last stretch of the approach clears the hills before the spot.
                double shortfall = 0;
                for (double t = arrival - 420; t <= arrival; t += 6)
                {
                    if (t <= bestUT) continue;
                    Vector3d ship = descent.getRelativePositionAtUT(t).xzy;
                    Vector3d ground = GroundDirectionAfter(body, ship.normalized, -(t - now));
                    Vector3d world = body.position + ground * body.Radius;
                    double under = Math.Max(0, body.TerrainAltitude(body.GetLatitude(world), body.GetLongitude(world), true));
                    double gap = ship.magnitude - body.Radius - under;
                    if (gap < 1000) shortfall = Math.Max(shortfall, 1000 - gap);
                }
                if (shortfall <= 0) break;
                periapsisAltitude += shortfall + 300;
                if (periapsisAltitude > current.PeA - 300) break;
            }
            // FORK: R4-285 (r4) -- a predict's plan kept for the landing started after it
            if (predict && plan != null)
                kept = new Kept { Vessel = v.persistentId, Lat = lat, Lon = lon, Clearance = clearance, UT = plan.UT, Tilt = plan.Tilt,
                    PeriapsisAltitude = plan.PeriapsisAltitude, Dv = plan.WorldDv.magnitude, MadeUT = now, Sma = current.semiMajorAxis, Normal = PlaneNormal(current, now) };
            return plan;
        }
    }
}
