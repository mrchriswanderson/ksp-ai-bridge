using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-90 (r4) -- the editor's estimate of whether the air keeps a rocket pointed into it, stage by stage.
    ///
    /// A rocket flies nose first only while the air's push on it acts behind its centre of mass: tipped a little off the
    /// airflow, the push then turns the nose back. Where the push acts ahead of the centre of mass, the air turns the nose
    /// further away and the craft tumbles; steering can hold that only while the push is small. Blunt and radial parts high
    /// up move the push forward, fins low down move it back, and in the game the forward faces' drag rises steeply near the
    /// speed of sound, so a rocket that flies straight at Mach 0.8 can turn over at Mach 0.95 (a test craft with a radial
    /// goo canister, a Science Jr. and batteries on its top tank did exactly that at Mach 0.92 to 0.97, with or without
    /// inclination, nose cones and extra fins).
    ///
    /// Worked out with the game's own figures: each part's drag from its drag cubes at that Mach number (the faces its
    /// neighbours cover left out), the lift of its body at an angle, and the lift and drag of wings and fins from their own
    /// curves, for the airflow 4 degrees off the nose on each side, in two planes. The figure given is how far behind the
    /// centre of mass the push acts (negative: ahead of it, unstable). Each stage is taken with the parts still on it, at the
    /// start and at the end of its burn (tanks as the game's delta-v reckoning has them), since the centre of mass moves back
    /// as the tanks empty.
    /// </summary>
    static class AeroEstimate
    {
        static readonly float[] Machs = { 0.5f, 0.8f, 0.9f, 0.95f, 1.0f, 1.1f, 1.3f, 1.6f, 2.0f };
        const float Tilt = 4f;       // degrees off the airflow
        const double Q = 20.0;       // kPa; every force is in proportion to it, so the figures do not depend on it

        static double R(double v, int digits = 1) => double.IsNaN(v) || double.IsInfinity(v) ? double.NaN : Math.Round(v, digits);

        sealed class Look
        {
            public int Stage, Order;
            public bool End;
            public double Margin = double.PositiveInfinity;   // metres behind the centre of mass, the least found
            public float MarginMach;
            public float FirstUnstableMach = float.NaN;
        }

        /// <summary>The short form for the reply to a build; null when there is nothing to say (no air, a part or two).</summary>
        public static JObj Brief(ShipConstruct ship)
        {
            try
            {
                if (ship == null || ship.parts.Count < 2) return null;
                return Work(ship);
            }
            catch (Exception ex) { BridgeHost.LogWarn("aero estimate failed: " + ex); return null; }
        }

        static JObj Work(ShipConstruct ship)
        {
            Part root = ship.parts[0];
            Vector3 axis = root.transform.up;
            Vector3 side = root.transform.right, front = root.transform.forward;
            Dictionary<Part, DeltaVPartInfo> info = StructureEstimate.PartInfo(ship);
            List<StructureEstimate.Phase> phases = StructureEstimate.Phases(ship, info, ship.vesselDeltaV);

            Vector3 box = ShipConstruction.CalculateCraftSize(ship);
            double length = Mathf.Max(box.x, Mathf.Max(box.y, box.z));

            foreach (Part p in ship.parts) Refresh(p);
            var looks = new List<Look>();
            try
            {
                foreach (StructureEstimate.Phase ph in phases)
                {
                    var touched = Uncover(ph.Present, ship.parts);
                    try
                    {
                        looks.Add(Judge(ph, false, info, axis, side, front));
                        if (info != null) looks.Add(Judge(ph, true, info, axis, side, front));
                    }
                    finally { foreach (Part p in touched) Refresh(p); }
                }
            }
            finally { foreach (Part p in ship.parts) Refresh(p); }
            if (looks.Count == 0) return null;

            Look worst = looks[0];
            foreach (Look l in looks) if (l.Margin < worst.Margin) worst = l;
            var o = new JObj();
            string verdict = worst.Margin < 0 ? "unstable" : worst.Margin < 0.03 * length ? "barely stable" : "stable";
            o.Add("verdict", verdict);
            o.Add("push_behind_centre_of_mass_m", R(worst.Margin, 2)).Add("worst_at", Where(worst, phases.Count) + ", Mach " + R(worst.MarginMach, 2));
            o.Add("length_m", R(length, 1));
            if (phases.Count > 1 || info != null)
            {
                var rows = new List<object>();
                foreach (Look l in looks)
                {
                    var row = new JObj().Add("stage", l.Stage).Add("when", l.End ? "end of burn" : "start of burn").Add("push_behind_com_m", R(l.Margin, 2)).Add("least_at_mach", R(l.MarginMach, 2));
                    if (!float.IsNaN(l.FirstUnstableMach)) row.Add("unstable_from_mach", R(l.FirstUnstableMach, 2));
                    rows.Add(row);
                }
                o.Add("by_stage", rows);
            }
            if (worst.Margin < 0)
            {
                o.Add("note", "Aerodynamically UNSTABLE " + Where(worst, phases.Count) + (float.IsNaN(worst.FirstUnstableMach) ? "" : " from Mach " + R(worst.FirstUnstableMach, 2))
                    + ": the air's push acts " + R(-worst.Margin, 2) + " m AHEAD of the centre of mass, so once the craft is a little off the airflow the air turns it further and it tumbles in thick air "
                    + "(steering holds it only while the air is thin or slow). Fix: fins at the very bottom (further back works better), nose cones on blunt tops, radial and blunt payload lower down or inside a fairing, "
                    + "heavy parts higher up. If only near Mach 1: an ascent that stays below the Mach number given until the air is thin (about 15 km on Kerbin) gets through. Build again and read this.");
            }
            else if (verdict == "barely stable")
                o.Add("note", "Barely stable " + Where(worst, phases.Count) + " (the air's push acts only " + R(worst.Margin, 2) + " m behind the centre of mass, at Mach " + R(worst.MarginMach, 2) + "): a gust or a hard turn in thick air may tip it over. Fins at the bottom give margin.");
            o.Add("how", "an estimate from the game's own drag and lift figures, the airflow 4 degrees off the nose at Mach 0.5 to 2; it matters while a stage flies in thick air (below about 25 km on Kerbin)");
            return o;
        }

        static string Where(Look l, int phases) => phases > 1 ? "with stage " + l.Stage + (l.End ? " nearly empty" : " full") : (l.End ? "with the tanks nearly empty" : "with full tanks");

        /// <summary>The craft as it is in this stage: its centre of mass, then the turning the air gives it, Mach by Mach.</summary>
        static Look Judge(StructureEstimate.Phase ph, bool end, Dictionary<Part, DeltaVPartInfo> info, Vector3 axis, Vector3 side, Vector3 front)
        {
            var look = new Look { Stage = ph.Stage, Order = ph.Order, End = end };
            Vector3d sum = Vector3d.zero;
            double mass = 0;
            foreach (Part p in ph.Present)
            {
                double fuel = p.GetResourceMass();
                if (info != null && info.TryGetValue(p, out DeltaVPartInfo i))
                {
                    try { fuel = end ? i.GetStageEndMass(ph.Stage) : i.GetStageStartMass(ph.Stage); } catch (Exception) { }
                }
                double m = p.mass + fuel;
                sum += (Vector3d)(p.transform.position + p.transform.rotation * p.CoMOffset) * m;
                mass += m;
            }
            if (mass <= 0) return look;
            Vector3 centre = (Vector3)(sum / mass);

            Vector3[] planes = { side, -side, front, -front };
            foreach (float mach in Machs)
            {
                double least = double.PositiveInfinity;
                foreach (Vector3 k in planes)
                {
                    Vector3 way = Quaternion.AngleAxis(Tilt, k) * axis;   // the craft's motion, 4 degrees off its nose
                    Turning(ph.Present, centre, way, mach, out Vector3 force, out Vector3 turning);
                    Vector3 normal = force - Vector3.Dot(force, axis) * axis;
                    if (normal.magnitude < 1e-4f) continue;
                    // turning about k toward the motion is the air putting the nose back: then the push acts behind the centre
                    double margin = Vector3.Dot(turning, k.normalized) / normal.magnitude;
                    least = Math.Min(least, margin);
                }
                if (double.IsInfinity(least)) continue;
                if (least < look.Margin) { look.Margin = least; look.MarginMach = mach; }
                if (least < 0 && float.IsNaN(look.FirstUnstableMach)) look.FirstUnstableMach = mach;
            }
            return look;
        }

        /// <summary>
        /// The air's push on these parts (kN at Q) and its turning about the centre (kN m), the craft moving along "way":
        /// drag from each part's drag cubes, its body's lift, and the lift and drag of wings and fins, as the game reckons them.
        /// </summary>
        static void Turning(HashSet<Part> parts, Vector3 centre, Vector3 way, float mach, out Vector3 force, out Vector3 turning)
        {
            force = Vector3.zero; turning = Vector3.zero;
            float dragScale = (float)Q * PhysicsGlobals.DragCubeMultiplier * PhysicsGlobals.DragMultiplier;
            float liftScale = (float)Q * PhysicsGlobals.BodyLiftMultiplier * PhysicsGlobals.BodyLiftCurve.liftMachCurve.Evaluate(mach);
            foreach (Part p in parts)
            {
                if (p == null || p.partTransform == null) continue;
                if (p.DragCubes != null && !p.DragCubes.None && !p.ShieldedFromAirstream)
                {
                    p.DragCubes.SetDrag(p.partTransform.InverseTransformDirection(-way), mach);
                    Vector3 drag = -way * p.DragCubes.AreaDrag * dragScale;
                    Add(ref force, ref turning, centre, p.partTransform.TransformPoint(p.CoPOffset), drag);
                    if (p.bodyLiftMultiplier > 0f)
                    {
                        Vector3 lift = p.partTransform.TransformDirection(p.DragCubes.LiftForce) * liftScale * p.bodyLiftMultiplier;
                        Add(ref force, ref turning, centre, p.partTransform.TransformPoint(p.CoLOffset), lift);
                    }
                }
                if (p.ShieldedFromAirstream) continue;
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleLiftingSurface wing)) continue;
                    try
                    {
                        wing.SetupCoefficients(way * 100f, out Vector3 nVel, out Vector3 liftVector, out float liftDot, out float absDot);
                        Add(ref force, ref turning, centre, p.partTransform.TransformPoint(p.CoLOffset), wing.GetLiftVector(liftVector, liftDot, absDot, Q, mach));
                        if (wing.useInternalDragModel)
                            Add(ref force, ref turning, centre, p.partTransform.TransformPoint(p.CoPOffset), wing.GetDragVector(nVel, absDot, Q, mach));
                    }
                    catch (Exception) { }
                }
            }
        }

        static void Add(ref Vector3 force, ref Vector3 turning, Vector3 centre, Vector3 at, Vector3 f)
        {
            if (float.IsNaN(f.x) || float.IsNaN(f.y) || float.IsNaN(f.z)) return;
            force += f;
            turning += Vector3.Cross(at - centre, f);
        }

        /// <summary>
        /// The faces of the parts in this stage that a part already dropped covered, uncovered (the air reaches them once it
        /// is gone). Returns the parts changed; Refresh puts them back.
        /// </summary>
        static List<Part> Uncover(HashSet<Part> present, List<Part> all)
        {
            var touched = new List<Part>();
            if (present.Count == all.Count) return touched;
            foreach (Part p in present)
            {
                if (p.DragCubes == null || p.DragCubes.None) continue;
                bool borders = false;
                foreach (AttachNode node in p.attachNodes) if (node.attachedPart != null && !present.Contains(node.attachedPart)) borders = true;
                if (!borders) continue;
                touched.Add(p);
                float[] exposed = p.DragCubes.AreaOccluded, full = p.DragCubes.WeightedArea;
                foreach (AttachNode node in p.attachNodes)
                {
                    if (node.attachedPart == null || present.Contains(node.attachedPart)) continue;
                    exposed[FaceToward(node.orientation)] = full[FaceToward(node.orientation)];
                }
            }
            return touched;
        }

        static void Refresh(Part p)
        {
            if (p == null || p.DragCubes == null || p.DragCubes.None) return;
            p.DragCubes.ForceUpdate(true, true);
            p.DragCubes.SetDragWeights();
        }

        static int FaceToward(Vector3 direction)
        {
            Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            int best = 0;
            float bestDot = float.NegativeInfinity;
            for (int n = 0; n < 6; n++)
            {
                float d = Vector3.Dot(direction.normalized, faces[n]);
                if (d > bestDot) { bestDot = d; best = n; }
            }
            return best;
        }
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-09 - R4-90 (r4): new file. Aerodynamic stability estimate for the reply to a build: where the air's push
//   acts against the centre of mass, stage by stage, Mach 0.5 to 2, from the game's drag cubes, body lift and wing curves.
//-------------------------------------------------------------------------------------/
