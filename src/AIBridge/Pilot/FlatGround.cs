using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: R4-152 (r4) -- ground a lander can stand on. Landers came down cleanly (1 m/s down, nothing sideways, under 1 deg)
    /// on 18-20 deg Mun ground and tipped, hopped and slid 45-65 m; the Minmus ramp (32 deg) tipped them too. ksp_land now reads
    /// the slope at the aim and how far this craft can lean before it falls (its feet and its centre of mass), and moves the aim
    /// to the nearest ground flat enough within a radius before the de-orbit burn is planned, saying so.
    /// </summary>
    public static class FlatGround
    {
        /// <summary>
        /// The ground's slope in degrees at a spot: the steeper of two readings, over a lander's footprint (4 m either side) and
        /// over 15 m (as ksp_terrain reads it), each from four samples north, south, east and west.
        /// </summary>
        public static double Slope(CelestialBody b, double lat, double lon)
        {
            return Math.Max(SlopeOver(b, lat, lon, 4.0), SlopeOver(b, lat, lon, 15.0));
        }

        static double SlopeOver(CelestialBody b, double lat, double lon, double half)
        {
            double step = half / b.Radius * 180.0 / Math.PI;
            double cosLat = Math.Max(0.05, Math.Cos(lat * Math.PI / 180.0));
            double n = b.TerrainAltitude(lat + step, lon, true), s = b.TerrainAltitude(lat - step, lon, true);
            double e = b.TerrainAltitude(lat, lon + step / cosLat, true), w = b.TerrainAltitude(lat, lon - step / cosLat, true);
            double gradient = Math.Sqrt(Math.Pow((n - s) / (2 * half), 2) + Math.Pow((e - w) / (2 * half), 2));
            return Math.Atan(gradient) * 180.0 / Math.PI;
        }

        /// <summary>
        /// How far the craft can lean before its centre of mass passes over an edge of its feet (degrees), NaN when it has fewer
        /// than three legs. Each foot is a leg's suspension point (its wheel collider's transform; a leg still stowed sits nearer
        /// the craft, so the figure is on the safe side); the craft's axis is the control point's up, as the landing flies it.
        /// </summary>
        public static double TipDeg(Vessel v, out int legs)
        {
            legs = 0;
            if (v == null || v.parts == null) return double.NaN;
            Vector3d up = v.ReferenceTransform != null ? (Vector3d)v.ReferenceTransform.up : (Vector3d)v.transform.up;
            var feet = new List<Vector3d>();
            foreach (Part p in v.parts)
            {
                if (p == null) continue;
                ModuleWheelBase wheel = p.FindModuleImplementing<ModuleWheelBase>();
                if (wheel == null || wheel.wheelType != WheelType.LEG) continue;
                Transform t = string.IsNullOrEmpty(wheel.wheelColliderTransformName) ? null : p.FindModelTransform(wheel.wheelColliderTransformName);
                feet.Add(t != null ? (Vector3d)t.position : (Vector3d)p.transform.position);
            }
            legs = feet.Count;
            if (feet.Count < 3) return double.NaN;
            Vector3d com = v.CoMD;
            // the plane across the axis: two directions in it
            Vector3d x = Vector3d.Cross(up, Math.Abs(Vector3d.Dot(up, Vector3d.right)) < 0.9 ? Vector3d.right : Vector3d.forward).normalized;
            Vector3d y = Vector3d.Cross(up, x).normalized;
            double height = 0;
            var pts = new List<Vector2d>();
            foreach (Vector3d f in feet)
            {
                Vector3d d = f - com;
                height = Math.Max(height, -Vector3d.Dot(d, up));
                pts.Add(new Vector2d(Vector3d.Dot(d, x), Vector3d.Dot(d, y)));
            }
            if (height < 0.05) return double.NaN;
            // the feet in order round their middle (legs stand round the craft), then the nearest edge to the centre of mass (0, 0)
            Vector2d mid = Vector2d.zero;
            foreach (Vector2d q in pts) mid += q;
            mid /= pts.Count;
            pts.Sort((a, b) => Math.Atan2(a.y - mid.y, a.x - mid.x).CompareTo(Math.Atan2(b.y - mid.y, b.x - mid.x)));
            double edge = double.MaxValue;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2d a = pts[i], b = pts[(i + 1) % pts.Count];
                Vector2d ab = b - a;
                double len = ab.magnitude;
                if (len < 1e-3) continue;
                // signed distance of the centre of mass inside the edge (the feet go round anticlockwise: inside is to the left)
                double inside = (ab.x * (0 - a.y) - ab.y * (0 - a.x)) / len;
                edge = Math.Min(edge, inside);
            }
            if (edge <= 0 || edge == double.MaxValue) return 0;
            return Math.Atan(edge / height) * 180.0 / Math.PI;
        }

        /// <summary>
        /// The slope a craft that can lean tipDeg is given to land on: 40 % of the lean, between 5 and 12 deg (8 when the lean is
        /// not known). The margin is for the leg's give, a touchdown not quite upright, and the slide that steep ground starts.
        /// </summary>
        public static double SafeSlope(double tipDeg) => double.IsNaN(tipDeg) ? 8.0 : Math.Max(5.0, Math.Min(12.0, tipDeg * 0.4));

        /// <summary>
        /// The nearest spot within radius metres whose slope is at most maxSlope, searched on rings 20 m apart (eight points on
        /// the first, more on each next); none: the flattest spot found, and false.
        /// </summary>
        public static bool Find(CelestialBody b, double lat, double lon, double radius, double maxSlope, out double bestLat, out double bestLon, out double bestSlope, out double moved)
        {
            bestLat = lat; bestLon = lon; moved = 0;
            bestSlope = Slope(b, lat, lon);
            if (bestSlope <= maxSlope) return true;
            double flattest = bestSlope, fLat = lat, fLon = lon, fMoved = 0;
            double cosLat = Math.Max(0.05, Math.Cos(lat * Math.PI / 180.0));
            const double ring = 20.0;
            for (double r = ring; r <= radius + 0.1; r += ring)
            {
                int count = Math.Max(8, (int)Math.Round(2 * Math.PI * r / ring));
                double foundSlope = double.MaxValue, foundLat = 0, foundLon = 0;
                for (int k = 0; k < count; k++)
                {
                    double ang = 2 * Math.PI * k / count;
                    double dLat = r * Math.Cos(ang) / b.Radius * 180.0 / Math.PI;
                    double dLon = r * Math.Sin(ang) / b.Radius * 180.0 / Math.PI / cosLat;
                    double s = Slope(b, lat + dLat, lon + dLon);
                    // (under the sea is no landing place)
                    if (b.ocean && b.TerrainAltitude(lat + dLat, lon + dLon, true) < 0) continue;
                    if (s < flattest) { flattest = s; fLat = lat + dLat; fLon = lon + dLon; fMoved = r; }
                    if (s <= maxSlope && s < foundSlope) { foundSlope = s; foundLat = lat + dLat; foundLon = lon + dLon; }
                }
                if (foundSlope <= maxSlope) { bestLat = foundLat; bestLon = foundLon; bestSlope = foundSlope; moved = r; return true; }
            }
            bestLat = fLat; bestLon = fLon; bestSlope = flattest; moved = fMoved;
            return false;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-11 - 1.0.0: First version (R4-152, r4): the slope at a spot, a craft's tip angle in flight, the nearest flat ground
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
