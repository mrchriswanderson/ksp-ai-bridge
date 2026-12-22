using System;
using System.Collections.Generic;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Surface travel: rover driving, and the shared way of naming a spot on the ground.</summary>
    public static class SurfaceApi
    {
        static BridgeHost host;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Sync("drive", "Drive a rover over the ground to a spot. params: {lat, lon | target: vessel name | place: runway|launchpad | heading, distance_m, speed, stop_distance_m (to a vessel: the gap to its nearest part, 0 = until touching it), time_limit_s (default 3x the straight drive + 180 s, 300 at least; 0: none)}", Drive);
            Rpc.Sync("fly", "Aircraft autopilot. params: {mode: takeoff|cruise|goto|land|off, heading, altitude_m, speed, throttle, lat, lon, target, place, runway, approach_speed, glideslope, final_km, rotate_speed, pitch, bank_limit, radius_m, terrain_clearance_m}", Fly);
            Rpc.Sync("terrain", "The ground at a spot: height, slope, biome, what is standing there and the sun there. params: {lat, lon | target | place | heading, distance_m, in_s (the sun so many seconds from now too)}", Terrain).AlwaysAllowed = true;   // FORK: R4-277 (r4) -- the sun, in_s
        }

        /// <summary>A named spot on the ground of a body.</summary>
        public struct Spot
        {
            public double Lat, Lon;
            public string Label;
            public Vessel Vessel;   // FORK: R4-380 (r4) -- the vessel given as target (null for any other spot)
        }

        public static bool HasSpot(Args a) => a.Has("lat") || a.Has("lon") || a.Has("target") || a.Has("place") || a.Has("distance_m");

        /// <summary>Work out which spot the caller means: coordinates, a vessel, a landmark, or a heading and distance from here.</summary>
        public static Spot Resolve(Args a, Vessel v, CelestialBody onBody = null)
        {
            // FORK: R4-188 (r4) -- onBody: a spot on another world than the one the craft is at (a correction from a moon's sphere aimed
            // at a landing at home)
            CelestialBody body = onBody ?? v.mainBody;
            if (a.Has("lat") || a.Has("lon"))
            {
                if (!a.Has("lat") || !a.Has("lon")) throw new ApiException("Give both lat and lon (degrees; west and south are negative).");
                double lat = a.Num("lat"), lon = a.Num("lon");
                if (lat < -90 || lat > 90) throw new ApiException("lat must be between -90 and 90.");
                return new Spot { Lat = lat, Lon = NormLon(lon), Label = "latitude " + Math.Round(lat, 4) + ", longitude " + Math.Round(NormLon(lon), 4) };
            }
            if (a.Has("target"))
            {
                string name = a.Str("target");
                // FORK: R4-152 (r4) test note (check H1) -- by name, a craft on this world first: an older craft of the same name at
                // Kerbin was taken, and the landing refused "is at Kerbin, not The Mun"
                // FORK: R4-345 (r4) -- in FindVessel now (preferOn): two craft of that name on this world are refused with their guids
                Vessel other = NavApi.FindVessel(name, body, v);
                if (other == null) throw new ApiException("No vessel named '" + name + "'. Use vessels to list them.");
                if (other == v) throw new ApiException("That is the vessel being flown.");
                if (other.mainBody != body) throw new ApiException("'" + other.GetDisplayName() + "' (id " + other.persistentId + ") is at " + Places.Name(other.mainBody) + ", not " + Places.Name(body) + ", and no craft of that name is there: give the id of the one you mean (ksp_vessels lists them).");
                if (!other.LandedOrSplashed) throw new ApiException("'" + other.GetDisplayName() + "' is not on the ground (" + other.situation + ").");
                return new Spot { Lat = other.latitude, Lon = NormLon(other.longitude), Label = other.GetDisplayName(), Vessel = other };
            }
            if (a.Has("place"))
            {
                string place = a.Str("place").Trim().Replace(" ", "_");
                if (!body.isHomeWorld) throw new ApiException("Named places exist only on " + Places.Name(FlightGlobals.GetHomeBody()) + ".");
                Dictionary<string, double[]> named = Places.Named();
                if (!named.TryGetValue(place, out double[] ll)) throw new ApiException("Unknown place '" + place + "'. Known: " + string.Join(", ", new List<string>(named.Keys).ToArray()) + ".");
                return new Spot { Lat = ll[0], Lon = ll[1], Label = "the " + place.Replace("_", " ") };
            }
            if (a.Has("distance_m"))
            {
                if (body != v.mainBody) throw new ApiException("heading with distance_m is measured from the craft, which is at " + Places.Name(v.mainBody) + ": give lat and lon, or place, for a spot on " + Places.Name(body) + ".");   // FORK: R4-188 (r4)
                double heading = a.Num("heading", double.NaN);
                if (double.IsNaN(heading)) throw new ApiException("distance_m needs a heading (compass degrees, 90 = east).");
                Spot s = Offset(body, v.latitude, v.longitude, heading, a.Num("distance_m"));
                s.Label = Math.Round(a.Num("distance_m")) + " m on heading " + Math.Round(heading);
                return s;
            }
            throw new ApiException("Say where: lat and lon, target (a landed vessel), place (" + string.Join(", ", new List<string>(Places.Named().Keys).ToArray()) + "), or heading with distance_m.");
        }

        public static double NormLon(double lon)
        {
            while (lon > 180) lon -= 360;
            while (lon < -180) lon += 360;
            return lon;
        }

        /// <summary>The point a given distance along a compass heading from a start point (great circle).</summary>
        public static Spot Offset(CelestialBody body, double latDeg, double lonDeg, double headingDeg, double distance)
        {
            double lat = latDeg * Math.PI / 180, lon = lonDeg * Math.PI / 180, th = headingDeg * Math.PI / 180, d = distance / body.Radius;
            double lat2 = Math.Asin(Math.Sin(lat) * Math.Cos(d) + Math.Cos(lat) * Math.Sin(d) * Math.Cos(th));
            double lon2 = lon + Math.Atan2(Math.Sin(th) * Math.Sin(d) * Math.Cos(lat), Math.Cos(d) - Math.Sin(lat) * Math.Sin(lat2));
            return new Spot { Lat = lat2 * 180 / Math.PI, Lon = NormLon(lon2 * 180 / Math.PI) };
        }

        /// <summary>Distance over the ground between two points.</summary>
        public static double GroundDistance(CelestialBody body, double lat1, double lon1, double lat2, double lon2)
        {
            Vector3d a = body.GetRelSurfaceNVector(lat1, lon1), b = body.GetRelSurfaceNVector(lat2, lon2);
            return Math.Acos(OrbitMath.Clamp(Vector3d.Dot(a, b), -1, 1)) * body.Radius;
        }

        /// <summary>Compass heading from one point toward another.</summary>
        public static double Bearing(double lat1, double lon1, double lat2, double lon2)
        {
            double p1 = lat1 * Math.PI / 180, p2 = lat2 * Math.PI / 180, dl = (lon2 - lon1) * Math.PI / 180;
            double y = Math.Sin(dl) * Math.Cos(p2), x = Math.Cos(p1) * Math.Sin(p2) - Math.Sin(p1) * Math.Cos(p2) * Math.Cos(dl);
            return (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
        }

        // ---------------------------------------------------------------- aircraft

        /// <summary>How far before the threshold (negative) or past it the aircraft is, along the runway's direction.</summary>
        static double Along(Runway r, Vessel v)
        {
            double d = GroundDistance(v.mainBody, r.Lat, r.Lon, v.latitude, v.longitude);
            return d * Math.Cos((Bearing(r.Lat, r.Lon, v.latitude, v.longitude) - r.Heading) * Math.PI / 180);
        }

        static Runway ResolveRunway(Args a, Vessel v)
        {
            Args custom = a.Obj("runway");
            if (custom != null)
            {
                if (!custom.Has("lat") || !custom.Has("lon") || !custom.Has("heading")) throw new ApiException("A custom runway needs lat, lon (where to touch down) and heading (the direction of landing); altitude_m, length_m and width_m are optional.");
                var r = new Runway { Name = custom.Str("name", "the strip"), Lat = custom.Num("lat"), Lon = NormLon(custom.Num("lon")), Heading = ((custom.Num("heading") % 360) + 360) % 360 };
                r.Altitude = custom.Has("altitude_m") ? custom.Num("altitude_m") : Math.Max(0, v.mainBody.TerrainAltitude(r.Lat, r.Lon, true));
                r.Length = custom.Num("length_m", 2000);
                r.Width = custom.Num("width_m", 60);
                return r;
            }
            string name = (a.Str("runway") ?? "ksc").Trim().ToLowerInvariant().Replace(" ", "_").Replace("-", "_");
            if (!v.mainBody.isHomeWorld) throw new ApiException("The named runways are on " + Places.Name(FlightGlobals.GetHomeBody()) + ". Elsewhere give runway: {lat, lon, heading, altitude_m}.");
            switch (name)
            {
                case "ksc_09": case "ksc_east": case "09": return Places.Ksc(true);
                case "ksc_27": case "ksc_west": case "27": return Places.Ksc(false);
                case "ksc": case "runway": case "space_center":
                    // Use whichever end the aircraft is already on the approach side of.
                    { Runway east = Places.Ksc(true); return Along(east, v) < east.Length / 2 ? east : Places.Ksc(false); }
                case "island_09": return Places.Island(true);
                case "island_27": return Places.Island(false);
                case "island": case "island_airfield": case "island_runway":
                    { Runway east = Places.Island(true); return Along(east, v) < east.Length / 2 ? east : Places.Island(false); }
            }
            throw new ApiException("Unknown runway '" + name + "'. Use ksc, ksc_09, ksc_27, island, island_09, island_27, or give runway: {lat, lon, heading, altitude_m, length_m}.");
        }

        static void RequireAircraft(Vessel v)
        {
            if (!v.IsControllable) throw new ApiException("The vessel is not controllable (no crew, no powered probe core, or no signal).");
            if (!v.mainBody.atmosphere) throw new ApiException(Places.Name(v.mainBody) + " has no atmosphere; wings do nothing here.");
            if (Aero.WingRating(v, out FloatCurve _) < 0.05) throw new ApiException("This vessel has no wings.");
        }

        static object Fly(Args a)
        {
            Vessel v = FlightApi.Active();
            Autopilot ap = Autopilot.I;
            string mode = (a.Str("mode") ?? "").Trim().ToLowerInvariant().Replace("-", "").Replace("_", "");
            if (mode == "" || mode == "status") return ap.Status();
            if (mode == "off" || mode == "release")
            {
                ap.Release("aircraft autopilot switched off", false);
                return ap.Status();
            }
            RequireAircraft(v);
            AircraftHold hold = ap.Plane;
            bool onGround = v.LandedOrSplashed;

            switch (mode)
            {
                case "takeoff":
                {
                    if (!v.Landed) throw new ApiException(v.Splashed ? "The aircraft is in the water." : "The aircraft is already flying; use mode cruise, goto or land.");
                    var p = new TakeoffProgram { TargetAltitude = a.Has("altitude_m") ? a.Num("altitude_m") : v.altitude + 1000 };
                    if (p.TargetAltitude < v.altitude + 100) throw new ApiException("altitude_m is the height above sea level to climb to; it must be at least 100 m above the runway (" + Math.Round(v.altitude) + " m).");
                    if (a.Has("heading")) p.HeadingAfter = ((a.Num("heading") % 360) + 360) % 360;
                    if (a.Has("speed")) p.CruiseSpeed = Math.Max(20, a.Num("speed"));
                    if (a.Has("rotate_speed")) p.RotateSpeed = Math.Max(10, a.Num("rotate_speed"));
                    p.RotatePitch = OrbitMath.Clamp(a.Num("pitch", 10), 4, 25);
                    p.SkipSettle = !a.Bool("settle", true);   // FORK: cs72 (r4)
                    ap.Start(p);
                    JObj status = ap.Status();
                    double lift = Aero.LiftSpeed(v, 10);
                    if (!double.IsNaN(lift)) status.Add("estimated_liftoff_speed", Math.Round(lift));
                    return status;
                }

                case "cruise": case "hold":
                {
                    if (onGround) throw new ApiException("The aircraft is on the ground; use mode takeoff.");
                    // End whatever program was flying first, so that its clean-up cannot undo the new settings.
                    ap.AbortProgram("replaced by cruise");
                    bool fresh = !hold.Enabled;
                    hold.Engage(v);
                    if (a.Has("heading")) hold.Heading = ((a.Num("heading") % 360) + 360) % 360; else if (fresh) hold.Heading = Aero.Track(v);
                    if (a.Has("altitude_m")) hold.Altitude = a.Num("altitude_m"); else if (fresh) hold.Altitude = v.altitude;
                    hold.VerticalSpeed = null;
                    hold.WingsLevel = false;
                    hold.PitchFloor = null;
                    ApplySpeed(a, hold, fresh);
                    if (a.Has("bank_limit")) hold.BankLimit = OrbitMath.Clamp(a.Num("bank_limit"), 5, 60);
                    if (a.Has("terrain_clearance_m")) hold.TerrainClearance = OrbitMath.Clamp(a.Num("terrain_clearance_m"), 0, 5000);
                    SetMinSpeed(v, hold);
                    host.Note(hold.Describe());
                    return ap.Status();
                }

                case "goto": case "flyto":
                {
                    if (onGround) throw new ApiException("The aircraft is on the ground; use mode takeoff first.");
                    Spot spot = Resolve(a, v);
                    ap.AbortProgram("replaced by goto");
                    bool fresh = !hold.Enabled;
                    hold.Engage(v);
                    if (a.Has("altitude_m")) hold.Altitude = a.Num("altitude_m"); else if (fresh) hold.Altitude = v.altitude;
                    hold.VerticalSpeed = null;
                    hold.WingsLevel = false;
                    hold.PitchFloor = null;
                    ApplySpeed(a, hold, fresh);
                    // FORK: R4-270 (r4) -- bank_limit in goto too (was read in cruise only: a goto at Mach 2.3 turned at 30° whatever was given)
                    if (a.Has("bank_limit")) hold.BankLimit = OrbitMath.Clamp(a.Num("bank_limit"), 5, 60);
                    SetMinSpeed(v, hold);
                    var p = new FlyToProgram { TargetLat = spot.Lat, TargetLon = spot.Lon, Label = spot.Label, Radius = OrbitMath.Clamp(a.Num("radius_m", 1500), 200, 50000) };
                    ap.Start(p);
                    JObj status = ap.Status();
                    double distance = GroundDistance(v.mainBody, v.latitude, v.longitude, spot.Lat, spot.Lon);
                    status.Add("distance_m", Math.Round(distance));
                    status.Add("bearing", Math.Round(Bearing(v.latitude, v.longitude, spot.Lat, spot.Lon)));
                    if (v.srfSpeed > 20) status.Add("eta_s", Math.Round(distance / v.srfSpeed));
                    status.Add("bank_limit", Math.Round(hold.BankLimit));   // FORK: R4-270 (r4) -- the bank it turns at (5-60)
                    // FORK: R4-273 (r4) -- the turn radius at this speed and bank, and a place inside either turn circle said: a chain of
                    // 100-130 km legs at about 700 m/s spiralled at bank 45-60 (radius 46-62 km): such a place is never reached by turning
                    double g = v.mainBody.gravParameter / Math.Pow(v.mainBody.Radius + v.altitude, 2);
                    double speed = Math.Max(v.srfSpeed, 1.0);
                    double turnRadius = speed * speed / (g * Math.Tan(hold.BankLimit * Math.PI / 180.0));
                    status.Add("turn_radius_m", Math.Round(turnRadius));
                    double off = (Bearing(v.latitude, v.longitude, spot.Lat, spot.Lon) - Aero.Track(v)) * Math.PI / 180.0;
                    double ahead = distance * Math.Cos(off), side = Math.Abs(distance * Math.Sin(off));
                    if (v.srfSpeed > 20 && ahead * ahead + (side - turnRadius) * (side - turnRadius) < turnRadius * turnRadius)
                        status.Add("turn_warning", "the place is inside the turn circle at " + Math.Round(speed) + " m/s and bank " + Math.Round(hold.BankLimit)
                            + " (radius " + Math.Round(turnRadius / 1000.0, 1) + " km): turning toward it circles round it. Slow down (the radius goes with speed squared), "
                            + "raise bank_limit (to 60), or fly on past it and come back; on a route, keep each leg longer than about two turn radii.");
                    return status;
                }

                case "land": case "landing":
                {
                    if (onGround) throw new ApiException("The aircraft is already on the ground.");
                    Runway strip = ResolveRunway(a, v);
                    var p = new RunwayLandProgram
                    {
                        Strip = strip,
                        Glideslope = OrbitMath.Clamp(a.Num("glideslope", 4), 2, 10),
                        FinalDistance = OrbitMath.Clamp(a.Num("final_km", 8), 3, 30) * 1000.0
                    };
                    if (a.Has("approach_speed")) p.ApproachSpeed = Math.Max(15, a.Num("approach_speed"));
                    // FORK: cs32 -- F32: a throttle held instead of the speed hold, 0 to glide; F31: a hand-off far too fast for the approach is refused, not flown away from the field
                    if (a.Has("throttle")) p.FixedThrottle = OrbitMath.Clamp(a.Num("throttle"), 0, 1);
                    // FORK: R4-59 v2 (r4) -- the approach speed from what the aircraft hold learned of this craft too, and how it was found
                    string approachHow = "given";
                    double approach = p.ApproachSpeed ?? WingedFlight.ApproachSpeed(v, strip.Altitude, ap.Plane, out approachHow), airspeed = Aero.Airspeed(v), limit = WingedFlight.MaxHandOffSpeed(approach);
                    if (airspeed > limit)
                        throw new ApiException("Too fast to land from here: " + Math.Round(airspeed) + " m/s airspeed (Mach " + Math.Round(v.mach, 1) + "), and the landing flies its approach at about " +
                            Math.Round(approach) + " m/s. It can lose height in a circle near the field but not this much speed. Slow down first (ksp_fly goto toward the runway with throttle 0, " +
                            "or cruise), then land below " + Math.Round(limit) + " m/s.");
                    JObj terrain = p.LookAtApproach(v);  // FORK: R4-64 (r4) -- the ground under the approach, before the first tick needs it
                    ap.Start(p);
                    JObj status = ap.Status();
                    status.Add("runway", new JObj().Add("name", strip.Name).Add("lat", strip.Lat).Add("lon", strip.Lon).Add("heading", strip.Heading).Add("altitude_m", Math.Round(strip.Altitude)).Add("length_m", strip.Length));
                    status.Add("distance_m", Math.Round(GroundDistance(v.mainBody, v.latitude, v.longitude, strip.Lat, strip.Lon)));
                    status.Add("approach_speed", Math.Round(approach));  // FORK: cs32
                    status.Add("approach_speed_from", approachHow);  // FORK: R4-59 v2 (r4)
                    status.Add("approach_terrain", terrain);  // FORK: R4-64 (r4)
                    // FORK: R4-59 v3 (r4) -- the wheels and their brakes, and a warning when none brakes (touchdown at about 0.85 x the approach speed)
                    WheelBrakes.Count(v.parts, out int wheelCount, out int braked);
                    var brakes = new JObj().Add("wheels", wheelCount).Add("with_brakes", braked);
                    string noBrakes = WheelBrakes.NoBrakesWarning(wheelCount, braked, 0.85 * approach, strip.Length, strip.Name);
                    if (noBrakes != null) brakes.Add("warning", noBrakes);
                    status.Add("wheel_brakes", brakes);
                    if (p.FixedThrottle.HasValue) status.Add("throttle", p.FixedThrottle.Value).Add("note", p.FixedThrottle.Value <= 0 ? "gliding: no engine, and no go-around" : "the throttle is held; no speed hold");
                    return status;
                }
            }
            throw new ApiException("mode must be takeoff, cruise, goto, land or off.");
        }

        static void ApplySpeed(Args a, AircraftHold hold, bool fresh)
        {
            if (a.Has("speed")) { hold.Speed = Math.Max(15, a.Num("speed")); }
            else if (a.Has("throttle")) { hold.Speed = null; hold.ThrottleSetting = OrbitMath.Clamp(a.Num("throttle"), 0, 1); }
            else if (fresh) { hold.Speed = TakeoffProgram.DefaultCruise(FlightApi.Active()); hold.ThrottleSetting = 1; }
        }

        static void SetMinSpeed(Vessel v, AircraftHold hold)
        {
            double lift = Aero.LiftSpeed(v, 10);
            hold.MinSpeed = double.IsNaN(lift) ? 0 : 1.05 * lift;
        }

        // ---------------------------------------------------------------- the ground

        internal static object Terrain(Args a)   // FORK: R4-277 (r4) -- internal: ksp_land predict's hop read
        {
            Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;
            CelestialBody body;
            Spot spot;
            if (a.Has("body"))
            {
                body = Places.Body(a.Str("body"));
                if (body == null) throw new ApiException("No body named '" + a.Str("body") + "'.");
                if (!a.Has("lat") || !a.Has("lon")) throw new ApiException("Give lat and lon.");
                spot = new Spot { Lat = a.Num("lat"), Lon = NormLon(a.Num("lon")) };
            }
            else
            {
                if (v == null) throw new ApiException("Give body, lat and lon (no vessel is being flown).");
                body = v.mainBody;
                spot = HasSpot(a) ? Resolve(a, v) : new Spot { Lat = v.latitude, Lon = NormLon(v.longitude), Label = "under the vessel" };
            }
            if (!body.hasSolidSurface) throw new ApiException(Places.Name(body) + " has no solid surface.");

            var o = new JObj();
            o.Add("body", Places.Name(body));
            o.Add("lat", Math.Round(spot.Lat, 5));
            o.Add("lon", Math.Round(spot.Lon, 5));
            double height = body.TerrainAltitude(spot.Lat, spot.Lon, true);
            o.Add("terrain_altitude_m", Math.Round(height, 1));
            if (body.ocean && height < 0) o.Add("water", "under " + Math.Round(-height) + " m of sea");

            // Slope from four samples 15 m out.
            double step = 15.0 / body.Radius * 180.0 / Math.PI;
            double north = body.TerrainAltitude(spot.Lat + step, spot.Lon, true), south = body.TerrainAltitude(spot.Lat - step, spot.Lon, true);
            double cosLat = Math.Max(0.05, Math.Cos(spot.Lat * Math.PI / 180));
            double east = body.TerrainAltitude(spot.Lat, spot.Lon + step / cosLat, true), west = body.TerrainAltitude(spot.Lat, spot.Lon - step / cosLat, true);
            double gradient = Math.Sqrt(Math.Pow((north - south) / 30.0, 2) + Math.Pow((east - west) / 30.0, 2));
            double slope = Math.Atan(gradient) * 180.0 / Math.PI;
            o.Add("slope_deg", Math.Round(slope, 1));
            o.Add("landing", slope < 5 ? "flat" : slope < 12 ? "sloping: fine for wide landers, risky for tall ones" : "steep: a lander is likely to tip or slide");
            try
            {
                string biome = ScienceUtil.GetExperimentBiome(body, spot.Lat, spot.Lon);
                if (!string.IsNullOrEmpty(biome)) o.Add("biome", ScienceUtil.GetBiomedisplayName(body, biome));
            }
            catch { }
            // FORK: R4-277 (r4) -- the sun at the spot: how high now, day or night, the next sunset and sunrise, and with in_s how high then
            try
            {
                JObj sun = NavApi.SunRead(body, spot.Lat, spot.Lon, a.Num("in_s", 0));
                if (sun != null) o.Add("sun", sun);
            }
            catch (Exception ex) { BridgeHost.LogWarn("terrain sun read failed: " + ex.Message); }

            if (v != null && body == v.mainBody)
            {
                double distance = GroundDistance(body, v.latitude, v.longitude, spot.Lat, spot.Lon);
                o.Add("distance_m", Math.Round(distance));
                if (distance > 1) o.Add("bearing", Math.Round(Bearing(v.latitude, v.longitude, spot.Lat, spot.Lon), 1));
                // FORK: R4-117 (r4) -- heading and distance_m are measured from the craft as it is now, so asked again while it moves the
                // spot moves with it and distance_m stays the one given (read as "the distance does not fall")
                if (a.Has("distance_m") && !a.Has("lat") && !a.Has("lon") && !a.Has("target") && !a.Has("place"))
                    o.Add("spot_note", "heading and distance_m are measured from where the craft is now: asked again after it moves, the spot moves with it. To follow this spot, ask by its lat and lon (above).");
                // Buildings and runways are not part of the terrain; near the vessel a ray finds them.
                if (distance < 30000)
                {
                    Vector3d top = body.GetWorldSurfacePosition(spot.Lat, spot.Lon, Math.Max(height, 0) + 3000);
                    Vector3d down = (body.position - top).normalized;
                    if (Physics.Raycast(top, down, out RaycastHit hit, 6000f, 1 << 15))
                    {
                        double surface = Math.Max(height, 0) + 3000 - hit.distance;
                        if (Math.Abs(surface - height) > 0.5)
                        {
                            o.Add("surface_altitude_m", Math.Round(surface, 1));
                            string what = hit.collider.name;
                            for (Transform t = hit.collider.transform; t != null; t = t.parent)
                                if (t.GetComponent<PQSCity>() != null || t.GetComponent<PQSCity2>() != null || t.GetComponent<Upgradeables.UpgradeableObject>() != null) { what = t.name + " (" + hit.collider.name + ")"; break; }
                            o.Add("standing_there", what);
                        }
                    }
                }
            }
            return o;
        }

        static object Drive(Args a)
        {
            Vessel v = FlightApi.Active();
            if (!v.IsControllable) throw new ApiException("The vessel is not controllable (no crew, no powered probe core, or no signal).");
            if (!v.Landed) throw new ApiException("The vessel is not standing on the ground (" + v.situation + ").");
            int wheels = 0, motors = 0;
            foreach (Part p in v.parts)
            {
                if (p.FindModuleImplementing<ModuleWheelBase>() != null) wheels++;
                var motor = p.FindModuleImplementing<ModuleWheels.ModuleWheelMotor>();
                if (motor != null && motor.motorEnabled) motors++;
            }
            if (wheels == 0) throw new ApiException("This vessel has no wheels.");
            if (motors == 0) throw new ApiException("None of this vessel's wheels has a working motor (landing gear cannot drive). Aircraft taxi with the fly program instead.");
            Spot spot = Resolve(a, v);
            double distance = GroundDistance(v.mainBody, v.latitude, v.longitude, spot.Lat, spot.Lon);
            var p2 = new DriveProgram
            {
                TargetLat = spot.Lat, TargetLon = spot.Lon, Label = spot.Label,
                // FORK: R4-382 (r4) -- the default speed follows the surface gravity, 8 m/s x sqrt(g) within 2..8: 8 on Kerbin, about 3.3 on
                // the Mun, 2 on Minmus (at 8 m/s a Klaw rover bounced over the Mun's ground and tipped over 214 m out; at 3 m/s it drove 352 m clean)
                Speed = OrbitMath.Clamp(a.Num("speed", OrbitMath.Clamp(8.0 * Math.Sqrt(Math.Max(0.0, v.mainBody.GeeASL)), 2, 8)), 1, 40),
                // FORK: R4-380 (r4) -- to a vessel: the gap to its nearest part, 0 (drive on until touching it) to 500
                StopDistance = OrbitMath.Clamp(a.Num("stop_distance_m", a.Has("target") ? 25 : 5), spot.Vessel != null ? 0 : 2, 500),
                TargetVessel = spot.Vessel
            };
            // FORK: R4-172 (r4) -- a limit on the whole drive (a rover going round and round obstacles drove on for ever): time_limit_s,
            // else three times the straight drive at the speed asked plus 3 minutes, 5 minutes at least
            p2.ReadLimits(a);
            if (!a.Has("time_limit_s")) p2.TimeLimitS = Math.Max(300, 3 * distance / p2.Speed + 180);
            Autopilot.I.Start(p2);
            JObj status = Autopilot.I.Status();
            status.Add("distance_m", Math.Round(distance));
            status.Add("bearing", Math.Round(Bearing(v.latitude, v.longitude, spot.Lat, spot.Lon)));
            if (distance > 50000) status.Add("note", "That is " + Math.Round(distance / 1000) + " km: at " + p2.Speed + " m/s it takes about " + Math.Round(distance / p2.Speed / 60) + " minutes of real time (physics warp can be set with warp rate 1-3 on gentle ground).");
            return status;
        }
    }
}
