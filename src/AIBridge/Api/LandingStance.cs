using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// How a lander will stand on its legs, worked out in the editor for a craft built standing up: where its feet are round the
    /// craft's axis, how high its centre of mass is over them, and how far it can lean before it falls over.
    ///
    /// The feet are the legs (or, on a craft without legs, the wheels whose travel runs along the craft's axis) as the editor
    /// draws them out: each foot is the lowest point of its part's meshes along the craft's axis, the middle of whatever of it
    /// is within 3 cm of that. They are measured while the legs are still out as the catalog gives them, before the build folds
    /// them for launch, and kept in each part's own frame. Under the craft's weight the legs give a little, which lowers the
    /// centre of mass a few centimetres: the figures are on the safe side.
    ///
    /// The craft that lands is what is still on it when the lowest foot's stage is: the parts that leave the craft with that
    /// stage or later (the game's own staging reckoning, or else the decouplers on the way to the root). Its centre of mass is
    /// given full (as built) and with the propellant of its own engines burnt; the crew is not counted.
    ///
    /// Tipping: the craft falls over when its centre of mass passes over an edge of the polygon its feet make. Seen down the
    /// craft's axis, the nearest edge is so far from the centre of mass, and the centre of mass so high over the feet: it can
    /// lean atan(edge / height) before it goes.
    /// </summary>
    // FORK: R4-66 (r4) -- the landing stance in ksp_build's reply (a lander whose legs sat 0.4 m off its axis, after a good
    // landing, leaned over and fell)
    static class LandingStance
    {
        /// <summary>Where the feet were found: each in its part's own frame.</summary>
        public sealed class Feet
        {
            public readonly Dictionary<Part, Vector3> At = new Dictionary<Part, Vector3>();
            public readonly HashSet<Part> Legs = new HashSet<Part>();
            public int Folded;
        }

        // (a lander that leans this far without falling is wanted)
        const double WantedTipDeg = 25.0;

        static double R(double v, int digits) => double.IsNaN(v) || double.IsInfinity(v) ? double.NaN : Math.Round(v, digits);

        /// <summary>The feet of the craft in the editor, each leg as it is when out; null when it has nothing to stand on.</summary>
        public static Feet Measure(ShipConstruct ship)
        {
            try
            {
                if (ship == null || ship.parts == null || ship.parts.Count == 0 || ship.parts[0] == null) return null;
                Vector3 up = ship.parts[0].transform.up;
                // (a craft that stands on its tail in the editor, as a rocket or a lander is built; an aeroplane lies along its axis)
                if (Vector3.Dot(up, Vector3.up) < 0.7f) return null;
                var feet = new Feet();
                foreach (Part p in ship.parts)
                {
                    if (p == null) continue;
                    ModuleWheelBase wheel = p.FindModuleImplementing<ModuleWheelBase>();
                    if (wheel == null) continue;
                    bool leg = wheel.wheelType == WheelType.LEG;
                    Transform travel = string.IsNullOrEmpty(wheel.wheelColliderTransformName) ? null : p.FindModelTransform(wheel.wheelColliderTransformName);
                    // (a wheel stands the craft up only if it runs up and down along the craft's axis: a rover built standing up)
                    if (!leg && (travel == null || Mathf.Abs(Vector3.Dot(travel.up, up)) < 0.8f)) continue;
                    // FORK: R4-66 (r4) -- each leg measured at the deployed end of its deploy animation, whatever its state (the model as
                    // drawn is folded: an LT-1's foot is about 1 m from its mount folded, 2 m out), then put back exactly as it was
                    var deploy = p.FindModuleImplementing<ModuleWheels.ModuleWheelDeployment>();
                    bool found;
                    Vector3 foot;
                    using (var held = DeployedEnd.Hold(p, deploy))
                    {
                        if (deploy != null && !held.Holding && deploy.fsm != null && deploy.fsm.Started && deploy.fsm.CurrentState != deploy.st_deployed) { feet.Folded++; continue; }
                        found = Lowest(p, -up, out foot);
                        // (no mesh to read: where the wheel or foot rests with its travel all out, by the wheel's own numbers)
                        if (!found && travel != null) found = WheelContact(p, wheel, travel, out foot);
                    }
                    if (!found) continue;
                    // (a foot is below what it hangs from)
                    if (Vector3.Dot(foot - p.transform.position, -up) < 0.05f) continue;
                    feet.At[p] = p.transform.InverseTransformPoint(foot);
                    if (leg) feet.Legs.Add(p);
                }
                return feet.At.Count > 0 || feet.Folded > 0 ? feet : null;
            }
            catch (Exception ex) { BridgeHost.LogWarn("landing stance: feet not measured: " + ex.Message); return null; }
        }

        /// <summary>
        /// A leg's deploy animation held at its deployed end while the leg is measured; disposing puts every transform it moves back
        /// as it was (by their own positions, not by playing the animation again, so a leg folded or out stays as the game left it).
        /// </summary>
        // FORK: R4-66 (r4)
        sealed class DeployedEnd : IDisposable
        {
            public bool Holding;
            AnimationState state;
            bool wasEnabled;
            float wasTime, wasWeight;
            Transform[] moved;
            Vector3[] position, scale;
            Quaternion[] rotation;

            public static DeployedEnd Hold(Part p, ModuleWheels.ModuleWheelDeployment deploy)
            {
                var held = new DeployedEnd();
                if (deploy == null || string.IsNullOrEmpty(deploy.animationStateName)) return held;
                Transform holder = string.IsNullOrEmpty(deploy.animationTrfName) ? null : p.FindModelTransform(deploy.animationTrfName);
                Animation anim = holder != null ? holder.GetComponent<Animation>() : null;
                if (anim == null)
                {
                    Animation[] all = p.FindModelAnimators(deploy.animationStateName);
                    if (all != null && all.Length > 0) anim = all[0];
                }
                AnimationState state = anim != null ? anim[deploy.animationStateName] : null;
                if (state == null) return held;
                held.moved = anim.GetComponentsInChildren<Transform>(true);
                int n = held.moved.Length;
                held.position = new Vector3[n]; held.scale = new Vector3[n]; held.rotation = new Quaternion[n];
                for (int i = 0; i < n; i++) { Transform t = held.moved[i]; held.position[i] = t.localPosition; held.rotation[i] = t.localRotation; held.scale[i] = t.localScale; }
                held.state = state;
                held.wasEnabled = state.enabled; held.wasTime = state.normalizedTime; held.wasWeight = state.weight;
                state.enabled = true;
                state.weight = 1f;
                state.normalizedTime = Mathf.Clamp01(deploy.deployedPosition);
                anim.Sample();
                held.Holding = true;
                return held;
            }

            public void Dispose()
            {
                if (!Holding) return;
                Holding = false;
                state.normalizedTime = wasTime; state.weight = wasWeight; state.enabled = wasEnabled;
                for (int i = 0; i < moved.Length; i++)
                {
                    Transform t = moved[i];
                    if (t == null) continue;
                    t.localPosition = position[i]; t.localRotation = rotation[i]; t.localScale = scale[i];
                }
            }
        }

        /// <summary>
        /// Where a wheel or foot touches the ground with its travel all out, by the wheel's own numbers: from its wheel collider, down
        /// that collider's axis by the travel, then by the wheel's radius. (Checked against the LT-1's model: 1.19 m below the collider,
        /// where the lowest point of its drawn foot, deployed, is 1.17 m.)
        /// </summary>
        // FORK: R4-66 (r4)
        static bool WheelContact(Part p, ModuleWheelBase wheel, Transform travel, out Vector3 foot)
        {
            var suspension = p.FindModuleImplementing<ModuleWheels.ModuleWheelSuspension>();
            float reach = suspension != null ? suspension.suspensionDistance : 0f;
            Vector3 centre = travel.TransformPoint(wheel.center + Vector3.down * reach);
            foot = centre - travel.up.normalized * wheel.radius * Mathf.Abs(travel.lossyScale.y);
            return true;
        }

        /// <summary>The lowest point of a part's meshes along 'down' (the middle of what is within 3 cm of it), in world space.</summary>
        static bool Lowest(Part p, Vector3 down, out Vector3 foot)
        {
            var points = new List<Vector3>();
            foreach (MeshFilter mf in p.GetComponentsInChildren<MeshFilter>(false))
            {
                // (the parts attached to it hang under it in the editor: theirs are not its)
                if (mf == null || mf.sharedMesh == null || mf.GetComponentInParent<Part>() != p) continue;
                Mesh mesh = mf.sharedMesh;
                Transform t = mf.transform;
                if (mesh.isReadable) foreach (Vector3 v in mesh.vertices) points.Add(t.TransformPoint(v));
                else
                {
                    // (a mesh whose points are on the graphics card only: the corners of its box)
                    Bounds b = mesh.bounds;
                    for (int c = 0; c < 8; c++)
                        points.Add(t.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1))));
                }
            }
            foreach (SkinnedMeshRenderer sr in p.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (sr == null || sr.sharedMesh == null || sr.GetComponentInParent<Part>() != p) continue;
                var baked = new Mesh();
                try
                {
                    // (baked in the renderer's frame with its scale already in it)
                    sr.BakeMesh(baked);
                    Matrix4x4 frame = Matrix4x4.TRS(sr.transform.position, sr.transform.rotation, Vector3.one);
                    foreach (Vector3 v in baked.vertices) points.Add(frame.MultiplyPoint3x4(v));
                }
                finally { UnityEngine.Object.Destroy(baked); }
            }
            foot = Vector3.zero;
            if (points.Count == 0) return false;
            float deepest = float.MinValue;
            foreach (Vector3 v in points) deepest = Mathf.Max(deepest, Vector3.Dot(v, down));
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (Vector3 v in points) if (Vector3.Dot(v, down) >= deepest - 0.03f) { sum += v; n++; }
            foot = sum / n;
            foot += down * (deepest - Vector3.Dot(foot, down));
            return true;
        }

        /// <summary>
        /// The landing_stance block for the craft in the editor, from feet measured earlier; null when it has none. idOf names a part as
        /// the build's list does; notes gets a line for each set of legs saying which way its feet point.
        /// </summary>
        // FORK: R4-66 (r4) -- idOf and notes: which way each set of legs points, and a warning for feet that point inward
        public static JObj Report(ShipConstruct ship, Feet feet, Func<Part, string> idOf = null, List<string> notes = null)
        {
            try
            {
                if (feet == null || ship == null || ship.parts == null || ship.parts.Count == 0 || ship.parts[0] == null) return null;
                if (feet.At.Count == 0)
                    return new JObj().Add("warning", "The legs were folded when they were looked at, so where the feet are is not known.");
                Transform root = ship.parts[0].transform;
                Vector3 up = root.up, right = root.right, forward = root.forward, origin = root.position;
                Vector2 Flat(Vector3 w) { Vector3 d = w - origin; return new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, forward)); }

                // ---- the feet: legs if it has any, else wheels
                bool legs = feet.Legs.Count > 0;
                var all = new List<KeyValuePair<Part, Vector3>>();
                foreach (KeyValuePair<Part, Vector3> kv in feet.At)
                    if (kv.Key != null && ship.parts.Contains(kv.Key) && (!legs || feet.Legs.Contains(kv.Key)))
                        all.Add(new KeyValuePair<Part, Vector3>(kv.Key, kv.Key.transform.TransformPoint(kv.Value)));
                if (all.Count == 0) return null;
                KeyValuePair<Part, Vector3> lowest = all[0];
                foreach (KeyValuePair<Part, Vector3> f in all) if (Vector3.Dot(f.Value, up) < Vector3.Dot(lowest.Value, up)) lowest = f;

                // ---- what is still on the craft when it lands: whatever leaves with the lowest foot's stage or later
                Dictionary<Part, DeltaVPartInfo> info = null;
                VesselDeltaV dv = ship.vesselDeltaV;
                try
                {
                    if (dv != null && dv.IsReady && dv.PartInfo != null && dv.PartInfo.Count > 0)
                    {
                        info = new Dictionary<Part, DeltaVPartInfo>();
                        foreach (DeltaVPartInfo i in dv.PartInfo) if (i != null && i.part != null) info[i.part] = i;
                    }
                }
                catch (Exception) { info = null; }
                int landing = StructureEstimate.Leaves(lowest.Key, info);
                var on = new HashSet<Part>();
                foreach (Part p in ship.parts) if (p != null && StructureEstimate.Leaves(p, info) <= landing) on.Add(p);

                // (the feet on the ground: those still on it, within half a metre of the lowest)
                float ground = Vector3.Dot(lowest.Value, up);
                var touching = new List<Vector3>();
                foreach (KeyValuePair<Part, Vector3> f in all)
                    if (on.Contains(f.Key) && Vector3.Dot(f.Value, up) - ground <= 0.5f) touching.Add(f.Value);
                float level = 0f, highest = ground;
                foreach (Vector3 f in touching) { level += Vector3.Dot(f, up); highest = Mathf.Max(highest, Vector3.Dot(f, up)); }
                level /= touching.Count;

                // ---- its centre of mass, full and with its own engines' propellant burnt
                var burnt = new HashSet<string>();
                foreach (Part p in on)
                    foreach (ModuleEngines e in p.FindModulesImplementing<ModuleEngines>())
                        if (e.propellants != null) foreach (Propellant pr in e.propellants) burnt.Add(pr.name);
                double mass = 0, massEmpty = 0;
                Vector3 sum = Vector3.zero, sumEmpty = Vector3.zero;
                foreach (Part p in on)
                {
                    float full = p.mass + p.GetResourceMass(), propellant = 0f;
                    foreach (PartResource r in p.Resources)
                        if (r != null && r.info != null && burnt.Contains(r.resourceName)) propellant += (float)(r.amount * r.info.density);
                    Vector3 at = p.transform.position + p.transform.rotation * p.CoMOffset;
                    mass += full; sum += at * full;
                    massEmpty += full - propellant; sumEmpty += at * (full - propellant);
                }
                if (mass <= 0) return null;
                Vector3 com = sum / (float)mass;
                bool empties = massEmpty > 0 && mass - massEmpty > 0.001;
                Vector3 comEmpty = empties ? sumEmpty / (float)massEmpty : com;
                double height = Vector3.Dot(com, up) - level, heightEmpty = Vector3.Dot(comEmpty, up) - level;

                // ---- seen down the craft's axis: the feet round it, their middle, the polygon they make
                var flat = new List<Vector2>();
                foreach (Vector3 f in touching) flat.Add(Flat(f));
                Vector2 middle = Vector2.zero;
                foreach (Vector2 f in flat) middle += f;
                middle /= flat.Count;
                double spread = 0;
                foreach (Vector2 f in flat) spread += (f - middle).magnitude;
                spread /= flat.Count;
                Vector2 c = Flat(com), ce = Flat(comEmpty);
                double off = (middle - c).magnitude;
                List<Vector2> hull = Hull(flat);
                bool stands = hull.Count >= 3;
                double edge = stands ? Inside(hull, c) : double.NaN, edgeEmpty = stands ? Inside(hull, ce) : double.NaN;
                double tip = stands && height > 0.01 ? Math.Atan2(edge, height) * Mathf.Rad2Deg : double.NaN;
                double tipEmpty = stands && heightEmpty > 0.01 ? Math.Atan2(edgeEmpty, heightEmpty) * Mathf.Rad2Deg : double.NaN;

                var listed = new List<KeyValuePair<double, JObj>>();
                foreach (Vector2 f in flat)
                {
                    double angle = Math.Atan2(f.y, f.x) * Mathf.Rad2Deg;
                    listed.Add(new KeyValuePair<double, JObj>(angle, new JObj().Add("radius_m", R(f.magnitude, 2)).Add("angle_deg", R(angle, 1))));
                }
                listed.Sort((x, y) => x.Key.CompareTo(y.Key));
                var feetList = new List<object>();
                foreach (KeyValuePair<double, JObj> f in listed) feetList.Add(f.Value);

                var o = new JObj().Add("feet", feetList);
                o.Add("com_height_m", R(height, 2));
                if (empties) o.Add("com_height_empty_m", R(heightEmpty, 2));
                o.Add("footprint_radius_m", R(spread, 2)).Add("footprint_off_com_axis_m", R(off, 2));
                if (stands)
                {
                    o.Add("nearest_edge_m", R(edge, 2));
                    if (height > 0.01) o.Add("edge_to_height", R(edge / height, 2));
                    o.Add("tip_deg", R(tip, 1));
                    if (empties) o.Add("tip_deg_empty", R(tipEmpty, 1));
                }

                // ---- what is wrong with it, if anything
                var wrong = new List<string>();
                if (!stands) wrong.Add("Only " + touching.Count + (touching.Count == 1 ? " foot reaches" : " feet reach") + " the ground (in a line at most): it cannot stand on them. Use three or more legs round the craft.");
                else
                {
                    double worst = empties && !double.IsNaN(tipEmpty) ? Math.Min(tip, tipEmpty) : tip;
                    if (Math.Min(edge, empties ? edgeEmpty : edge) < 0) wrong.Add("The centre of mass is outside the polygon of the feet" + (edge >= 0 ? " once the tanks are empty" : "") + ": it falls over as it lands. Put the legs round the centre of mass.");
                    else if (!double.IsNaN(worst) && worst < WantedTipDeg)
                        wrong.Add("It falls over if it leans more than " + R(worst, 0) + " degrees" + (empties && tip - tipEmpty >= 1 ? " (with its tanks empty; " + R(tip, 0) + " full)" : "") + "; " + WantedTipDeg + " or more is wanted. Spread the feet wider (longer girders or a wider stage), or keep the weight lower.");
                }
                double allowed = Math.Max(0.03, Math.Min(0.1, 0.05 * spread));
                if (off > allowed)
                {
                    double near = double.MaxValue, far = 0;
                    foreach (Vector2 f in flat) { near = Math.Min(near, f.magnitude); far = Math.Max(far, f.magnitude); }
                    wrong.Add("The middle of the feet is " + R(off, 2) + " m off the centre of mass, so it tips over more easily on one side" +
                              (far - near > 0.1 ? " (the feet are " + R(near, 2) + " to " + R(far, 2) + " m from the craft's axis: the legs are not placed symmetrically)" : "") + ".");
                }
                if (highest - ground > 0.1f) wrong.Add("The feet are not level: " + R(highest - ground, 2) + " m between the lowest and the highest, so it stands tilted.");
                if (feet.Folded > 0) wrong.Add(feet.Folded + (feet.Folded == 1 ? " leg was" : " legs were") + " folded when the feet were looked at and " + (feet.Folded == 1 ? "is" : "are") + " left out.");

                // ---- which way each set of legs points: from where it is mounted to its foot, out from the craft's axis or in
                // FORK: R4-66 (r4) -- LT-1s hung under girders put their feet down and IN, all four meeting under the axis
                var sets = new Dictionary<string, Leaning>();
                var order = new List<string>();
                foreach (KeyValuePair<Part, Vector3> f in all)
                {
                    if (!on.Contains(f.Key)) continue;
                    string id = idOf != null ? idOf(f.Key) : null;
                    if (string.IsNullOrEmpty(id)) id = f.Key.partInfo.title;
                    if (!sets.TryGetValue(id, out Leaning set)) { sets[id] = set = new Leaning { Title = f.Key.partInfo.title }; order.Add(id); }
                    Vector3 mount = f.Key.attachMode == AttachModes.SRF_ATTACH && f.Key.srfAttachNode != null ? f.Key.transform.TransformPoint(f.Key.srfAttachNode.position) : f.Key.transform.position;
                    // (out or in along the line from the axis through where the leg is mounted: a foot that crosses the axis is in)
                    Vector2 from = Flat(mount), to = Flat(f.Value);
                    set.Count++; set.Out += from.magnitude > 0.05f ? Vector2.Dot(to - from, from.normalized) : to.magnitude; set.Down += Vector3.Dot(mount - f.Value, up);
                    set.Mount = Math.Max(set.Mount, from.magnitude); set.Foot = Math.Max(set.Foot, to.magnitude);
                }
                var inward = new List<string>();
                foreach (string id in order)
                {
                    Leaning set = sets[id];
                    double outBy = set.Out / set.Count, down = set.Down / set.Count;
                    string way = outBy > 0.2 ? "outward" : outBy < -0.2 ? "inward" : "straight down";
                    notes?.Add("'" + id + "' (" + set.Title + (set.Count > 1 ? " x" + set.Count : "") + "): " + (set.Count > 1 ? "each foot" : "its foot") + " ends " +
                               (way == "straight down" ? "" : R(Math.Abs(outBy), 2) + " m " + (outBy > 0 ? "further out from" : "in towards") + " the craft's axis from where the leg is mounted (" + R(set.Mount, 2) + " m out), and ") +
                               R(down, 2) + " m below it: " + (set.Count > 1 ? "the feet point " : "it points ") + way + ".");
                    if (outBy < -0.2) inward.Add("'" + id + "' (each foot " + R(set.Foot, 2) + " m from the axis, the leg mounted at " + R(set.Mount, 2) + " m)");
                }
                if (inward.Count > 0)
                    wrong.Insert(0, "The feet of " + string.Join(" and ", inward.ToArray()) + " point inward: \"rotate\": 180 on " + (inward.Count == 1 ? "that leg" : "those legs") + " turns them outward.");

                // ---- anything of the landing craft that reaches below its feet: it would stand on that
                // FORK: R4-66 (r4)
                Part deepest = null;
                double depth = 0.05;
                foreach (Part p in on)
                {
                    if (p == null || p.partInfo == null || feet.At.ContainsKey(p) || p.FindModuleImplementing<ModuleWheelBase>() != null) continue;
                    PartGeometry geo = PartGeometry.For(p.partInfo);
                    Vector3[] corners = geo.Corners;
                    if (corners == null || corners.Length == 0)
                    {
                        Bounds b = geo.Bounds;
                        corners = new Vector3[8];
                        for (int k = 0; k < 8; k++) corners[k] = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    }
                    foreach (Vector3 v in corners)
                    {
                        double below = level - Vector3.Dot(p.transform.TransformPoint(v), up);
                        if (below > depth) { depth = below; deepest = p; }
                    }
                }
                if (deepest != null) wrong.Add("The " + deepest.partInfo.title + " reaches " + R(depth, 2) + " m below the feet: the craft would stand on it, not on its legs. Hang the feet lower (longer legs, or the legs lower on the craft).");
                if (wrong.Count > 0) o.Add("warning", string.Join(" ", wrong.ToArray()));
                return o;
            }
            catch (Exception ex) { BridgeHost.LogWarn("landing stance failed: " + ex); return null; }
        }

        /// <summary>A set of legs (one id in the build's list): how far its feet end out from where it is mounted, and below it, added up.</summary>
        // FORK: R4-66 (r4)
        sealed class Leaning
        {
            public string Title;
            public int Count;
            public double Out, Down, Mount, Foot;
        }

        /// <summary>The convex hull of points, anticlockwise (fewer than three points: all on a line).</summary>
        static List<Vector2> Hull(List<Vector2> points)
        {
            var p = new List<Vector2>(points);
            p.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var h = new List<Vector2>();
            if (p.Count < 3) return p;
            for (int pass = 0; pass < 2; pass++)
            {
                int start = h.Count;
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2 q = pass == 0 ? p[i] : p[p.Count - 1 - i];
                    while (h.Count >= start + 2 && Cross(h[h.Count - 2], h[h.Count - 1], q) <= 1e-6f) h.RemoveAt(h.Count - 1);
                    h.Add(q);
                }
                h.RemoveAt(h.Count - 1);
            }
            return h;
        }

        static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

        /// <summary>How far a point is inside an anticlockwise convex polygon: the distance to its nearest edge (negative outside).</summary>
        static double Inside(List<Vector2> hull, Vector2 point)
        {
            double nearest = double.MaxValue;
            for (int n = 0; n < hull.Count; n++)
            {
                Vector2 a = hull[n], b = hull[(n + 1) % hull.Count];
                float length = (b - a).magnitude;
                if (length < 1e-4f) continue;
                nearest = Math.Min(nearest, Cross(a, b, point) / length);
            }
            return nearest;
        }
    }
}
