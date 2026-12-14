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
        internal const double QkPa = Q;   // FORK: R4-246 (r4) -- (for AirApi's per-part check at the real pressure)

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

            // FORK: R4-246 (r4) -- every part's figures worked out by the game's rules as a flight's start does (weights for all, then what
            // each part's neighbours hide), not only the weights: the editor's own state gave a squat stack "stable, 0.3-0.66 m" that
            // turned over at Mach 0.97, while in flight, with the figures the game had set, this same reckoning matched the game's forces
            // within 0.04 m (both 0.7-1.0 m ahead at Mach 0.86-0.95); a loaded craft gave no reading at all. What changed goes to KSP.log.
            Inputs(ship, out double areaBefore, out double exposedBefore, out List<string> noneBefore);
            int packed = PackChutes(ship);   // FORK: R4-283 (r4)
            foreach (Part p in ship.parts) Weigh(p);
            Inputs(ship, out double areaWeighed, out double exposedWeighed, out List<string> noneWeighed);
            double weighedOnly = double.NaN;
            try { if (phases.Count > 0) weighedOnly = Judge(phases[0], false, info, axis, side, front).Margin; } catch (Exception) { }
            int failed = 0;
            foreach (Part p in ship.parts) if (!Hide(p)) failed++;
            Inputs(ship, out double area, out double exposed, out List<string> none);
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
            BridgeHost.Log("aero estimate inputs (" + ship.shipName + ", " + ship.parts.Count + " parts, " + HighLogic.LoadedScene + "): drag area m2 as found " + R(areaBefore, 3) + " (bare to the air " + R(exposedBefore, 3) + ", parts with none: " + Names(noneBefore)
                + "); weights worked out " + R(areaWeighed, 3) + " (bare " + R(exposedWeighed, 3) + ", none: " + Names(noneWeighed) + ", first stage full: " + R(weighedOnly, 2) + " m behind)"
                + "; with what neighbours hide " + R(area, 3) + " (bare " + R(exposed, 3) + ", none: " + Names(none) + (failed > 0 ? ", " + failed + " parts refused it" : "") + ")" + (packed > 0 ? "; " + packed + " stowed chutes set to their packed drag figures" : "") + "; verdict from these: " + R(worst.Margin, 2) + " m behind");
            var o = new JObj();
            // FORK: R4-246 (r4) -- no stage gave a reading (no push square to the nose was found): say so; it was "stable" with a null margin,
            // and a squat stack read that way turned over at Mach 0.97
            if (double.IsPositiveInfinity(worst.Margin))
            {
                o.Add("verdict", "unknown");
                o.Add("note", "The estimate could not work out the air's push on this craft (no stage gave a reading), so it says nothing about whether the craft flies straight. Fins at the bottom, a nose cone or a fairing on a blunt top keep the push behind the centre of mass; in flight ksp_air measures it (push_behind_centre_of_mass_m).");
                if (none.Count > 0) o.Add("parts_without_drag_figures", none);
                string blunt = BluntTop(ship, axis);
                if (blunt != null) o.Add("top_warning", blunt);
                return o;
            }
            string verdict = worst.Margin < 0 ? "unstable" : worst.Margin < 0.03 * length ? "barely stable" : "stable";
            o.Add("verdict", verdict);
            o.Add("push_behind_centre_of_mass_m", R(worst.Margin, 2)).Add("worst_at", Where(worst, phases.Count) + ", Mach " + R(worst.MarginMach, 2));
            o.Add("length_m", R(length, 1));
            // FORK: R4-246 (r4) -- parts the game has no drag figures for in the editor are left out of the estimate: say which
            if (none.Count > 0) o.Add("parts_without_drag_figures", none);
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
            // FORK: R4-147 (r4) -- a blunt part on top, bare to the air, which the verdict does not see (BluntTop)
            string top = BluntTop(ship, axis);
            if (top != null) o.Add("top_warning", top);
            o.Add("how", "an estimate from the game's own drag and lift figures, the airflow 4 degrees off the nose at Mach 0.5 to 2; it matters while a stage flies in thick air (below about 25 km on Kerbin)");
            return o;
        }

        /// <summary>
        /// FORK: R4-147 (r4) -- a warning when the part at the top of the craft is blunt and bare to the air, or null: a scanner, a dish
        /// or an antenna, or a part with no node on top (nothing can be stacked on it, so no nose cone) and without a nose cone's
        /// shape (its forward face's drag figure 0.7 or more, where a nose cone's or a capsule's is 0.35 to 0.6; not a nose cone or
        /// other aero part, a packed parachute or a docking port, which are made to be there), with no fairing or bay round it. The estimate tips the craft only 4 degrees off the airflow, where such a part's drag acts nearly along the
        /// craft and turns it little: a stack topped by a bare M700 survey scanner on a probe core's top node was "stable" here, and
        /// in a test was held to 26 degrees off the airflow at Mach 1.08, then turned over at Mach 0.8, 5.3 km up; inside a fairing
        /// the same craft flew straight. A warning rather than more drag in the estimate: how far ahead such a part pushes when the
        /// craft is turned well off the airflow cannot be checked against the game at 4 degrees.
        /// </summary>
        static string BluntTop(ShipConstruct ship, Vector3 axis)
        {
            // the part reaching highest along the axis; a small one (an antenna whip, a thermometer) is passed over for the one under it
            Part top = null;
            double best = double.NegativeInfinity;
            foreach (Part p in ship.parts)
            {
                if (p == null || p.partInfo == null || p.DragCubes == null || p.DragCubes.None) continue;
                if (p.DragCubes.WeightedArea[FaceAhead(p, axis)] < 0.05f) continue;
                double h = Highest(p, axis);
                if (h > best) { best = h; top = p; }
            }
            if (top == null) return null;
            var bases = new HashSet<Part>();
            HashSet<Part> covered = EditorApi.UnderFairings(ship, bases);
            if (covered.Contains(top) || bases.Contains(top) || top.ShieldedFromAirstream) return null;

            AttachNode onTop = null;
            foreach (AttachNode node in top.attachNodes)
                if (node.nodeType == AttachNode.NodeType.Stack && Vector3.Dot(top.transform.TransformDirection(node.orientation).normalized, axis) > 0.7f) onTop = node;
            string kind = null;
            if (top.FindModuleImplementing<ModuleOrbitalSurveyor>() != null || top.FindModuleImplementing<ModuleResourceScanner>() != null) kind = "a scanner";
            else if (IsAntenna(top)) kind = "an antenna or dish";
            else if (onTop == null && top.partInfo.category != PartCategories.Aero && top.FindModuleImplementing<ModuleParachute>() == null && top.FindModuleImplementing<ModuleDockingNode>() == null)
            {
                float drag = top.DragCubes.WeightedDrag[FaceAhead(top, axis)];
                if (drag >= 0.7f) kind = "a blunt part (its forward face's drag figure is " + R(drag, 2) + "; a nose cone's is 0.35 to 0.6)";
            }
            if (kind == null) return null;
            string nose = onTop == null ? " (nothing can be stacked on it, so no nose cone)" : onTop.attachedPart == null ? " (its top node is free: a nose cone fits there)" : "";
            return "The top of the craft is " + top.partInfo.title + ", " + kind + ", bare to the air" + nose + ". This estimate tips the craft 4 degrees off the airflow, "
                + "where such a part's drag counts for little; turned further, as an ascent's turn does near Mach 1, it pushes far ahead of the centre of mass and can turn the craft over "
                + "though the verdict says stable (a stack topped by a bare M700 survey scanner turned over at Mach 0.8 in a test; inside a fairing it flew straight). "
                + "Put it inside a fairing (a fairing base under the payload, its shell closed over the top) and build again" + (onTop != null && onTop.attachedPart == null ? ", or a nose cone on its top node" : "") + ".";
        }

        /// <summary>FORK: R4-147 (r4) -- the drag cube face of the part that looks along the craft's axis, toward its nose.</summary>
        static int FaceAhead(Part p, Vector3 axis) => FaceToward(p.partTransform.InverseTransformDirection(axis));

        /// <summary>FORK: R4-147 (r4) -- how far along the axis the part's shape reaches (the box round its prefab's meshes, PartGeometry), or its origin.</summary>
        static double Highest(Part p, Vector3 axis)
        {
            double most = Vector3.Dot(p.transform.position, axis);
            PartGeometry g = PartGeometry.For(p.partInfo);
            if (g == null) return most;
            Bounds b = g.Bounds;
            for (int n = 0; n < 8; n++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((n & 1) == 0 ? -1f : 1f, (n & 2) == 0 ? -1f : 1f, (n & 4) == 0 ? -1f : 1f));
                most = Math.Max(most, Vector3.Dot(p.transform.TransformPoint(corner), axis));
            }
            return most;
        }

        /// <summary>FORK: R4-147 (r4) -- an aerial of the craft's own (a deployable antenna or dish, or a transmitter that is not a probe core's or a pod's internal one).</summary>
        static bool IsAntenna(Part p)
        {
            foreach (PartModule m in p.Modules)
            {
                if (m is ModuleDeployableAntenna) return true;
                if (m is ModuleDataTransmitter t && t.antennaType != AntennaType.INTERNAL) return true;
            }
            return false;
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
            foreach (Part p in parts) PartTurning(p, centre, way, mach, ref force, ref turning);
        }

        /// <summary>One part's share of <see cref="Turning"/>, added to force and turning. FORK: R4-246 (r4) -- also used in flight
        /// (AirApi.Margins) to set the estimate beside the game's own forces for the same parts, airflow and Mach number. FORK: R4-246
        /// (r4) -- "reynolds": the air's density times the speed (kg/m2/s), for the game's drag factor on it (NaN: not known, factor 1,
        /// as in the editor); "oldWay": as before 2026-12-14 (body lift not square to the airflow, no such factor, no drag for a part
        /// without drag cubes), for the aero check to show what the change did.</summary>
        internal static void PartTurning(Part p, Vector3 centre, Vector3 way, float mach, ref Vector3 force, ref Vector3 turning, float reynolds = float.NaN, bool oldWay = false)
        {
            if (p == null || p.partTransform == null) return;
            if (BodyForces(p, way, mach, reynolds, oldWay, out Vector3 drag, out Vector3 lift, out Vector3 _))
            {
                Add(ref force, ref turning, centre, p.partTransform.TransformPoint(p.CoPOffset), drag);
                Add(ref force, ref turning, centre, p.partTransform.TransformPoint(p.CoLOffset), lift);
            }
            if (p.ShieldedFromAirstream) return;
            foreach (PartModule m in p.Modules)
            {
                if (!(m is ModuleLiftingSurface wing)) continue;
                Vector3 keptLift = wing.liftForce, keptDrag = wing.dragForce;   // FORK: R4-246 (r4) -- (in flight: the forces the game applied stay as they were)
                double keptMach = p.machNumber;
                try
                {
                    // FORK: R4-246 (r4) -- a wing's lift and drag take the air's pressure in Pa (the drag cubes and body lift above take kPa;
                    // the KSP Trajectories mod's stock model passes kPa x 1000 here too). Was Q in kPa: every wing and fin had 1/1000 of its
                    // lift, so a finned rocket read unstable in the editor (Minmus Orbiter 1 -6.93 m) and its fins' share in flight was only
                    // their drag (game 0.7-1.46 m each, estimate 0.04-0.19 m). The part's Mach number set as the flight's for the call
                    p.machNumber = mach;
                    wing.SetupCoefficients(way * 100f, out Vector3 nVel, out Vector3 liftVector, out float liftDot, out float absDot);
                    Add(ref force, ref turning, centre, p.partTransform.TransformPoint(p.CoLOffset), wing.GetLiftVector(liftVector, liftDot, absDot, Q * 1000.0, mach));
                    if (wing.useInternalDragModel)
                        Add(ref force, ref turning, centre, p.partTransform.TransformPoint(p.CoPOffset), wing.GetDragVector(nVel, absDot, Q * 1000.0, mach));
                }
                catch (Exception ex)
                {
                    // FORK: R4-246 (r4) -- said once in KSP.log (was swallowed: a wing left out without a word)
                    if (!wingFailTold) { wingFailTold = true; BridgeHost.LogWarn("aero estimate: the lift of " + (p.partInfo != null ? p.partInfo.title : p.name) + " could not be worked out, left out: " + ex); }
                }
                finally { wing.liftForce = keptLift; wing.dragForce = keptDrag; p.machNumber = keptMach; }
            }
        }

        /// <summary>
        /// FORK: R4-246 (r4) -- a part's drag and body lift at Q (kN), the craft moving along "way", as the game works them out (the
        /// open-source KSP Trajectories mod's stock model follows the same rules): the drag from the part's drag cubes, times the
        /// game's factor on the air's density times the speed (DRAG_PSEUDOREYNOLDS in Physics.cfg: 1 from 1 to 100, 0.82 at 200, up
        /// to 4 in near-vacuum); a part without drag cubes (struts, fuel lines) its maximum_drag; the body's lift only for a part
        /// without wings or fins of its own, and only its part square to the airflow ("liftRaw": before that). False: no such forces
        /// (shielded, or nothing to reckon with).
        /// </summary>
        internal static bool BodyForces(Part p, Vector3 way, float mach, float reynolds, bool oldWay, out Vector3 drag, out Vector3 lift, out Vector3 liftRaw)
        {
            drag = Vector3.zero; lift = Vector3.zero; liftRaw = Vector3.zero;
            if (p == null || p.partTransform == null || p.ShieldedFromAirstream || p.DragCubes == null) return false;
            bool bodyDrag = oldWay || BodyDrag(p);
            if (p.DragCubes.None)
            {
                // (2026-12-14: was no drag at all)
                if (oldWay || !bodyDrag || p.maximum_drag <= 0f) return false;
                drag = -way * p.maximum_drag * (float)Q * PhysicsGlobals.DragMultiplier;
                return true;
            }
            float factor = oldWay || float.IsNaN(reynolds) ? 1f : PhysicsGlobals.DragCurvePseudoReynolds.Evaluate(reynolds);
            float dragScale = (float)Q * PhysicsGlobals.DragCubeMultiplier * PhysicsGlobals.DragMultiplier * factor;
            float liftScale = (float)Q * PhysicsGlobals.BodyLiftMultiplier * PhysicsGlobals.BodyLiftCurve.liftMachCurve.Evaluate(mach);
            p.DragCubes.SetDrag(p.partTransform.InverseTransformDirection(-way), mach);
            if (bodyDrag) drag = -way * p.DragCubes.AreaDrag * dragScale;
            // FORK: R4-246 (r4) -- body lift only for a part without wings or fins of its own, as the game gives it (theirs is their
            // lifting surface's); was: every part with a body lift figure
            if (p.bodyLiftMultiplier > 0f && !p.hasLiftModule)
            {
                liftRaw = p.partTransform.TransformDirection(p.DragCubes.LiftForce) * liftScale * p.bodyLiftMultiplier;
                // FORK: R4-246 (r4) -- only its part square to the airflow, as the game applies it (2026-12-14: was all of it; a part
                // whose drag cubes' lift lies along its axis then had no sideways push, where the game turns that into one)
                lift = oldWay ? liftRaw : Vector3.ProjectOnPlane(liftRaw, way);
            }
            return true;
        }

        /// <summary>
        /// FORK: R4-246 (r4) -- whether the game gives this part a drag of its own body (from its drag cubes, or its maximum_drag
        /// without cubes): not for a part whose drag model is NONE, nor for a wing or fin that works out its drag itself
        /// (ModuleLiftingSurface useInternalDragModel; its drag is added with its lift), also in the editor, where the drag model
        /// may not be set yet. In flight the game's drag on a Basic Fin's body was 0 where the estimate gave it 0.15-0.19 kN of
        /// cube drag besides the fin's own (2026-12-14). The open-source KSP Trajectories mod's stock model skips them the same way.
        /// </summary>
        internal static bool BodyDrag(Part p)
        {
            if (p.dragModel == Part.DragModel.NONE) return false;
            for (int i = 0; i < p.Modules.Count; i++)
                if (p.Modules[i] is ModuleLiftingSurface wing && wing.useInternalDragModel) return false;
            return true;
        }

        static bool wingFailTold;   // FORK: R4-246 (r4)

        /// <summary>
        /// FORK: R4-246 (r4) -- for up to "top" wings and fins of a craft in flight, the lift the game applied in its last physics step beside
        /// the lift the estimate works out for the same airflow at the real pressure (kN), and the sine of the angle the estimate sees (the
        /// game's own includes the craft's turning rate at the fin). For KSP.log with the once-per-mission aero check, to show the size of
        /// the estimate's wing lift is the game's.
        /// </summary>
        internal static string WingCheck(Vessel v, int top)
        {
            if (v == null || v.parts == null) return "?";
            Vector3 way = ((Vector3)v.srf_velocity).normalized;
            float mach = (float)v.mach;
            double q = v.dynamicPressurekPa * 1000.0;
            var said = new List<string>();
            foreach (Part p in v.parts)
            {
                if (said.Count >= top) break;
                if (p == null || p.partTransform == null || p.ShieldedFromAirstream) continue;
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleLiftingSurface wing)) continue;
                    string title = p.partInfo != null ? p.partInfo.title : p.name;
                    Vector3 keptLift = wing.liftForce, keptDrag = wing.dragForce;
                    double keptMach = p.machNumber;
                    try
                    {
                        p.machNumber = mach;
                        wing.SetupCoefficients(way * 100f, out Vector3 _, out Vector3 liftVector, out float liftDot, out float absDot);
                        Vector3 lift = wing.GetLiftVector(liftVector, liftDot, absDot, q, mach);
                        string flap = wing is ModuleControlSurface cs ? FlapCheck(p, cs, keptLift, way, q, mach) : "";   // FORK: R4-246 (r4)
                        said.Add(title + ": game " + R(keptLift.magnitude, 3) + " kN, estimate " + R(lift.magnitude, 3) + " kN (sine " + R(absDot, 3) + ")" + flap);
                    }
                    catch (Exception ex) { said.Add(title + ": " + ex.GetType().Name); }
                    finally { wing.liftForce = keptLift; wing.dragForce = keptDrag; p.machNumber = keptMach; }
                    break;
                }
            }
            return said.Count == 0 ? "no wings or fins in the air" : string.Join("; ", said.ToArray());
        }

        /// <summary>
        /// FORK: R4-246 (r4) -- for the wing check, a control surface as two pieces, the way the open-source Kerbal Wind Tunnel mod
        /// models the stock part: a fixed piece with (1 - ctrlSurfaceArea) of its lift rating at the part's own angle, and a flap with
        /// ctrlSurfaceArea of it, turned by the flap's deflection (straight, the two add up to what the estimate gives the part). Which
        /// of them the game's liftForce holds is not known: FAT-455 tail fins read 0.39-0.45 of the straight estimate on rockets under
        /// an attitude hold and 1.04-1.65 on aeroplanes, which fits "the flap only" and "both pieces" alike for some flap angle. So:
        /// the flap's angle from its model (against the part's unmoved prefab), both pieces at the part's own airflow, and which of
        /// "flap only" and "both" the game's figure is nearer. Must run inside the caller's try (the game's figures are put back there).
        /// </summary>
        static string FlapCheck(Part p, ModuleControlSurface cs, Vector3 game, Vector3 way, double q, float mach)
        {
            Part prefab = p.partInfo != null ? p.partInfo.partPrefab : null;
            Transform live = string.IsNullOrEmpty(cs.transformName) ? null : p.FindModelTransform(cs.transformName);
            Transform still = prefab != null && live != null ? prefab.FindModelTransform(cs.transformName) : null;
            if (live == null || still == null) return "; flap: its model was not found";
            // (the flap's turn in the part's frame, live = turn x unmoved, each measured from its own part; then in the world)
            Quaternion turn = (Quaternion.Inverse(p.transform.rotation) * live.rotation) * Quaternion.Inverse(Quaternion.Inverse(prefab.transform.rotation) * still.rotation);
            turn.ToAngleAxis(out float angle, out Vector3 _);
            if (angle > 180f) angle = 360f - angle;
            Quaternion turnWorld = p.transform.rotation * turn * Quaternion.Inverse(p.transform.rotation);
            Vector3 air = p.dragVectorDir.sqrMagnitude > 0.5f ? p.dragVectorDir : way;
            float area = Mathf.Clamp01(cs.ctrlSurfaceArea);
            cs.SetupCoefficients(air * 100f, out Vector3 _, out Vector3 lv, out float dot, out float abs);
            Vector3 straight = cs.GetLiftVector(lv, dot, abs, q, mach);
            // (the flap: the airflow turned back by the flap's turn is the same as the surface turned by it; its lift then turned forward)
            cs.SetupCoefficients(Quaternion.Inverse(turnWorld) * (air * 100f), out Vector3 _, out Vector3 lvFlap, out float dotFlap, out float absFlap);
            Vector3 flap = turnWorld * cs.GetLiftVector(lvFlap, dotFlap, absFlap, q, mach) * area;
            Vector3 both = straight * (1f - area) + flap;
            float offFlap = (game - flap).magnitude, offBoth = (game - both).magnitude;
            Vector3 along = straight.sqrMagnitude > 1e-10f ? straight.normalized : Vector3.zero;
            return "; flap " + R(area, 2) + " of it, turned " + R(angle, 2) + " deg: at the part's own airflow straight " + R(straight.magnitude, 3)
                + " kN; along that: fixed piece " + R(Vector3.Dot(straight * (1f - area), along), 3) + ", flap " + R(Vector3.Dot(flap, along), 3)
                + ", both " + R(Vector3.Dot(both, along), 3) + ", game " + R(Vector3.Dot(game, along), 3) + "; game nearest "
                + (offFlap < offBoth ? "the flap only" : "both pieces") + " (off " + R(Math.Min(offFlap, offBoth), 3) + " kN, the other " + R(Math.Max(offFlap, offBoth), 3) + ")";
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

        /// <summary>
        /// FORK: R4-283 (r4) -- a stowed parachute counted with its packed drag figures only, as the game sets them when it loads a craft
        /// file. A craft ksp_build had just put together had all three of a chute's drag cubes (packed, semi-deployed, deployed) at full
        /// weight, as the chute's load step never ran on a part written without its saved module state: two Mk2-R and two drogue chutes
        /// added 121 m2 of open canopy at the top of a Mun stack, which read 16.45 m unstable against 6.76 m for the same craft loaded
        /// from its file (in flight both read alike). Returns how many chutes it set.
        /// </summary>
        static int PackChutes(ShipConstruct ship)
        {
            int set = 0;
            foreach (Part p in ship.parts)
            {
                if (p == null || p.DragCubes == null || p.DragCubes.None) continue;
                ModuleParachute chute = p.FindModuleImplementing<ModuleParachute>();
                if (chute == null || chute.deploymentState != ModuleParachute.deploymentStates.STOWED) continue;
                var names = new List<string>();
                bool hasPacked = false, open = false;
                foreach (DragCube c in p.DragCubes.Cubes)
                {
                    names.Add(c.Name);
                    if (c.Name == "PACKED") hasPacked = true;
                    else if (c.Weight > 0f) open = true;
                }
                if (!hasPacked || !open) continue;
                foreach (string n in names) p.DragCubes.SetCubeWeight(n, n == "PACKED" ? 1f : 0f);
                set++;
            }
            return set;
        }

        /// <summary>The part's drag figures worked out again by the game's rules: its cubes' weights, then the faces its neighbours hide.</summary>
        static void Refresh(Part p)
        {
            Weigh(p);
            Hide(p);
        }

        /// <summary>FORK: R4-246 (r4) -- the part's combined drag cube from its cubes' weights (the first half of a flight start's setup).</summary>
        static void Weigh(Part p)
        {
            if (p == null || p.DragCubes == null || p.DragCubes.None) return;
            p.DragCubes.ForceUpdate(true, true);
            p.DragCubes.SetDragWeights();
        }

        /// <summary>FORK: R4-246 (r4) -- the faces the part's neighbours hide, as a flight start works them out after the weights of all
        /// parts (EntryPredictor does the same in flight; checked there against a real separation). False if the game refused it.</summary>
        static bool Hide(Part p)
        {
            if (p == null || p.DragCubes == null || p.DragCubes.None) return true;
            try { p.DragCubes.RequestOcclusionUpdate(); p.DragCubes.SetPartOcclusion(); return true; }
            catch (Exception) { return false; }
        }

        /// <summary>FORK: R4-246 (r4) -- the craft's drag figures as they stand: all faces' area (m2), the part of it bare to the air, and
        /// the parts with no area at all (a part the game has no figures for is left out of the estimate).</summary>
        static void Inputs(ShipConstruct ship, out double area, out double exposed, out List<string> none)
        {
            area = 0; exposed = 0; none = new List<string>();
            foreach (Part p in ship.parts)
            {
                if (p == null || p.DragCubes == null || p.DragCubes.None || p.partInfo == null) continue;
                double a = 0, e = 0;
                for (int n = 0; n < 6; n++) { a += p.DragCubes.WeightedArea[n]; e += p.DragCubes.AreaOccluded[n]; }
                area += a; exposed += e;
                if (a < 1e-4) none.Add(p.partInfo.title + (p == ship.parts[0] ? " (root)" : ""));
            }
        }

        static string Names(List<string> names) => names.Count == 0 ? "-" : names.Count > 6 ? string.Join(", ", names.GetRange(0, 6).ToArray()) + " and " + (names.Count - 6) + " more" : string.Join(", ", names.ToArray());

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
// 2026-12-14 - R4-246 (r4): BodyDrag: no body drag for a part whose drag model is NONE, nor for a wing or fin with its own
//   drag model (was cube drag besides the fin's own: 0.15-0.19 kN on each Basic Fin where the game's was 0).
// 2026-12-14 - R4-246 (r4): BodyForces, a part's drag and body lift by the game's rules as the open-source KSP Trajectories
//   mod's stock model has them: the body lift only its part square to the airflow (was all of it: an axial share of a part's
//   cube lift gave no sideways push here, where the game turns it into one); the drag times DRAG_PSEUDOREYNOLDS of the air's
//   density times the speed (in flight; 1 in the editor); a part without drag cubes its maximum_drag (was none). For the safe-
//   side gap on plain-fin craft (estimate 0.3-1.3 m behind the game's push point: Lab B2-B4, Capsule Ferry 8/9, Crewed Mun 9,
//   Minmus Hopper; radial parts such as RV-105 blocks, LT-1 legs and FL-R20 tanks reckoned at a quarter to a third of the game).
// 2026-12-13 - R4-246 (r4): PartTurning, one part's share, so that a flight can set the estimate beside the game's
//   own forces (AirApi.Margins; samples.csv air_margin_game_m / air_margin_estimate_m). No reading: "unknown".
//   The parts' figures worked out as a flight start does (weights of all, then what neighbours hide: Weigh, Hide),
//   not only the weights; KSP.log gets the drag area as found, weighed and hidden, and the reply names parts with none.
//   Wings' and fins' lift and drag given the air's pressure in Pa, as the game's method takes it (was kPa: 1/1000 of
//   their lift, so finned rockets read unstable); body lift only for parts without a lifting surface; a wing whose lift
//   fails is said once in KSP.log; WingCheck (game's and estimate's lift per wing, KSP.log once per mission).
// 2026-12-10 - R4-147 (r4): top_warning, when the part at the top is blunt and bare to the air (a scanner, a dish or an
//   antenna, or a part nothing stacks on without a nose cone's shape) and no fairing or bay is round it: a stack topped by
//   a bare M700 scanner was "stable" here and turned over at Mach 0.8 in a test. A fairing is the remedy given.
//-------------------------------------------------------------------------------------/
