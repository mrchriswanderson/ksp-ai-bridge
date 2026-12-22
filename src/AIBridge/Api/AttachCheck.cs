//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/AttachCheck.cs
// Version: 1.0.0
// Changed: 2026-12-10 12:02:05 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs68 (r4): attached parts only. The game joins a part to its parent by the attachment,
//   not by touching: a part moved off its parent (by ksp_build's "outset" or "shift", or by
//   the editor's offset tool) is held across the gap as if by an invisible stiff arm, which
//   no real craft has. (Landers had been flown with their landing legs 0.5 m off their
//   tank.) A part counts as attached when the point it is attached by lies on its parent,
//   within Tolerance (0.05 m: room for the editor's own small offsets and for rounding):
//     surface   its surface-attach node on the parent's shape, or inside it. The shape is
//               the parent's colliders (what the editor's own surface attachment aims at)
//               or its drawn shape (what ksp_build aims at), whichever is nearer.
//     stack     its node on the parent's node it is attached to; or, moved into the
//               parent (which is no gap), on or inside the parent's shape.
//   Not measured: struts and fuel lines (their far end is not an attachment), launch clamps
//   (they stay on the ground at lift-off; moving them down to reach it is usual), a robotic
//   part and a part on one (the servo moves them), and in flight a docking, a grab or a kerbal
//   in a seat.
//   The ship: Of(ShipConstruct) the editor's (the parts as they are: their colliders and
//   nodes), Of(Vessel) a craft in flight (as launched: orgPos and orgRot, not bent by its
//   loads), Of(ConfigNode) a craft file (each part's own shape in the look it was saved
//   with, and the node positions the file saved), and Of(CraftBuilder's parts) before a
//   build is written. Find lists the gaps; Words and Report say them.
//   Used by CraftBuilder (ksp_build refuses a gap), PreflightApi (the launch check, also in
//   the reply of ksp_build, ksp_craft info and ksp_launch check_only), EditorApi.Launch
//   (allow_gap, offline only), Multiplayer.Refusal (no allow_gap while connected) and
//   StructureApi (the craft in flight).
//   FORK: cs68 (r4)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using Expansions.Serenity;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>cs68: parts that do not touch what they are attached to, on any ship.</summary>
    public static class AttachCheck
    {
        /// <summary>How far (metres) the point a part is attached by may be off its parent.</summary>
        public const float Tolerance = 0.05f;

        /// <summary>One part of a ship as the check sees it: where it is and what it hangs on.</summary>
        public sealed class Piece
        {
            /// <summary>How the reply names it: an id from the build with the part's title, or the title, then its place in the list (" #7").</summary>
            public string Label, Tag = "";
            public string Name => Label + Tag;
            public AvailablePart Info;
            /// <summary>The part itself, in the editor or in flight; null for a craft file or a build.</summary>
            public Part Live;
            /// <summary>Where it is and how it is turned, in the ship's frame.</summary>
            public Vector3 Pos;
            public Quaternion Rot = Quaternion.identity;
            /// <summary>Its model flipped (the craft file's "mir"), for the few parts that mirror that way.</summary>
            public Vector3 Mir = Vector3.one;
            /// <summary>The look it was saved with (a craft file's selectedVariant).</summary>
            public string Variant;
            public Piece Parent;
            public bool Surface;
            /// <summary>Stacked: its own node and the parent's node it sits on.</summary>
            public string MyNode, ParentNode;
            /// <summary>A craft file: the positions of its own nodes as the file saved them, by node id, and of its surface-attach node.</summary>
            public Dictionary<string, Vector3> SavedNodes;
            public Vector3? SavedSrf;
            /// <summary>A build: the point on the parent it was placed against (the ship's frame).</summary>
            public Vector3? Touch;
            /// <summary>Why its attachment is not measured, or null.</summary>
            public string NotMeasured;
            internal ConfigNode File;
        }

        /// <summary>A part that does not touch what it is attached to.</summary>
        public sealed class Gap
        {
            public Piece Part;
            public float Metres;
            public string How;
            public Piece Parent => Part.Parent;
        }

        // ------------------------------------------------------------------ the check

        /// <summary>Every part whose attach point is more than Tolerance off its parent.</summary>
        public static List<Gap> Find(List<Piece> pieces)
        {
            var gaps = new List<Gap>();
            if (pieces == null) return gaps;
            var shapes = new Dictionary<Piece, Shape>();
            foreach (Piece p in pieces)
            {
                if (p == null || p.Parent == null || p.Info == null || p.Info.partPrefab == null || p.Parent.Info == null || p.Parent.Info.partPrefab == null) continue;
                if (Unmeasured(p) != null) continue;
                try
                {
                    float gap = Measure(p, shapes, out string how);
                    if (gap > Tolerance && gap < float.MaxValue) gaps.Add(new Gap { Part = p, Metres = gap, How = how });
                }
                catch (Exception ex) { BridgeHost.LogWarn("attach check: " + p.Name + ": " + ex.Message); }
            }
            return gaps;
        }

        /// <summary>How far a point (in a part's own space) is from that part's shape, as the check measures it: 0 on it or inside.</summary>
        public static float Distance(AvailablePart ap, Vector3 local, Vector3 mir)
        {
            try { return ShapeDistance(new Piece { Info = ap, Mir = mir }, local, new Dictionary<Piece, Shape>()); }
            catch (Exception ex) { BridgeHost.LogWarn("attach check: " + ap.name + ": " + ex.Message); return 0f; }
        }

        static string Unmeasured(Piece p)
        {
            if (p.NotMeasured != null) return p.NotMeasured;
            if (p.Info.partPrefab is CompoundPart) return "a strut or fuel line: its far end is not an attachment";
            if (p.Info.partPrefab.FindModuleImplementing<LaunchClamp>() != null) return "a launch clamp: it stays on the ground at lift-off";
            if (p.Info.partPrefab.FindModuleImplementing<BaseServo>() != null || p.Parent.Info.partPrefab.FindModuleImplementing<BaseServo>() != null)
                return "a robotic part, or a part on one: the servo moves it";
            return null;
        }

        static float Measure(Piece p, Dictionary<Piece, Shape> shapes, out string how)
        {
            Piece q = p.Parent;
            float best = float.MaxValue;
            if (p.Surface)
            {
                how = "on its surface";
                foreach (Vector3 local in SurfacePoints(p)) best = Mathf.Min(best, ShapeDistance(q, p.Pos + p.Rot * local, shapes));
                if (p.Touch.HasValue && best > Tolerance) best = Mathf.Min(best, ShapeDistance(q, p.Touch.Value, shapes));
                return best;
            }
            how = "by its node '" + p.MyNode + "'" + (string.IsNullOrEmpty(p.ParentNode) ? "" : " on node '" + p.ParentNode + "'");
            List<Vector3> mine = NodePoints(p, p.MyNode);
            if (mine.Count == 0) return 0f;   // (no node to measure by)
            foreach (Vector3 t in NodePoints(q, p.ParentNode))
            {
                Vector3 theirs = q.Pos + q.Rot * t;
                foreach (Vector3 m in mine) best = Mathf.Min(best, (p.Pos + p.Rot * m - theirs).magnitude);
            }
            if (best <= Tolerance) return best;
            // (moved along or into the parent by the editor's offset tool: no gap while the node is still on or in the parent)
            foreach (Vector3 m in mine) best = Mathf.Min(best, ShapeDistance(q, p.Pos + p.Rot * m, shapes));
            return best;
        }

        /// <summary>The point a part is surface-attached by, in its own space (with its model flipped too, where it is).</summary>
        static List<Vector3> SurfacePoints(Piece p)
        {
            var list = new List<Vector3>();
            if (p.Live != null && p.Live.srfAttachNode != null) list.Add(p.Live.srfAttachNode.position);
            else
            {
                if (p.SavedSrf.HasValue) list.Add(p.SavedSrf.Value);
                if (p.Info.partPrefab.srfAttachNode != null) list.Add(p.Info.partPrefab.srfAttachNode.position);
                PartVariant look = Look(p.Info, p.Variant);
                if (look != null && look.SrfAttachNode != null) list.Add(look.SrfAttachNode.position);
            }
            return Mirrored(list, p.Mir);
        }

        /// <summary>Where a part's node is, in its own space: as the part has it now, else as its file saved it, the part's own, and its look's.</summary>
        static List<Vector3> NodePoints(Piece p, string id)
        {
            var list = new List<Vector3>();
            if (string.IsNullOrEmpty(id)) return list;
            if (p.Live != null)
            {
                AttachNode n = p.Live.FindAttachNode(id);
                if (n != null) list.Add(n.position);
            }
            if (list.Count == 0)
            {
                if (p.SavedNodes != null && p.SavedNodes.TryGetValue(id, out Vector3 saved)) list.Add(saved);
                AttachNode own = FindNode(p.Info.partPrefab.attachNodes, id);
                if (own != null)
                {
                    list.Add(own.position);
                    if (own.offset != Vector3.zero) list.Add(own.position + own.offset);
                }
                PartVariant look = Look(p.Info, p.Variant);
                AttachNode varied = look != null ? FindNode(look.AttachNodes, id) : null;
                if (varied != null) list.Add(varied.position);
            }
            return Mirrored(list, p.Mir);
        }

        static AttachNode FindNode(List<AttachNode> nodes, string id)
        {
            if (nodes == null) return null;
            foreach (AttachNode n in nodes) if (n != null && string.Equals(n.id, id, StringComparison.OrdinalIgnoreCase)) return n;
            return null;
        }

        static List<Vector3> Mirrored(List<Vector3> points, Vector3 mir)
        {
            if (mir == Vector3.one) return points;
            int n = points.Count;
            for (int i = 0; i < n; i++) points.Add(Vector3.Scale(points[i], mir));
            return points;
        }

        /// <summary>How far a point (the ship's frame) is from a part's shape: its colliders, else its drawn shape; 0 on it or inside.</summary>
        static float ShapeDistance(Piece q, Vector3 at, Dictionary<Piece, Shape> shapes)
        {
            Vector3 local = Quaternion.Inverse(q.Rot) * (at - q.Pos);
            if (!shapes.TryGetValue(q, out Shape shape)) shapes[q] = shape = ShapeOf(q);
            // (a part whose model is flipped: its own shape is the unflipped one, so the point is flipped into it)
            bool flipped = q.Mir != Vector3.one;
            Vector3 other = flipped ? Vector3.Scale(local, q.Mir) : local;
            float best = shape.Distance(local);
            if (flipped) best = Mathf.Min(best, shape.Distance(other));
            if (best <= Tolerance) return best;
            PartGeometry drawn = PartGeometry.For(q.Info);
            best = Mathf.Min(best, Drawn(drawn, local, shape.Empty, best));
            if (flipped) best = Mathf.Min(best, Drawn(drawn, other, shape.Empty, best));
            return best;
        }

        /// <summary>
        /// How far a point is from a part's drawn surface. From the box round it where its shape could not be read, or where the
        /// part has no colliders (a point deep inside it would be far from its surface, and is not a gap).
        /// </summary>
        static float Drawn(PartGeometry geo, Vector3 p, bool noColliders, float best)
        {
            Bounds b = geo.Bounds;
            float box = Geometry.BoxDistance(p, b.center, new Vector3(b.extents.x, 0f, 0f), new Vector3(0f, b.extents.y, 0f), new Vector3(0f, 0f, b.extents.z));
            if (noColliders || !geo.HasMesh || box >= best) return box;
            return Geometry.SurfaceDistance(p, geo.Corners, geo.Triangles, best);
        }

        // ------------------------------------------------------------------ a part's shape

        static readonly Dictionary<string, Shape> prefabShapes = new Dictionary<string, Shape>();

        /// <summary>
        /// The colliders of a part's own model in its look; for a part in the editor or in flight, with its colliders as they are now
        /// as well (either one touched is touched: one switched off for the moment does not make a gap).
        /// </summary>
        static Shape ShapeOf(Piece q)
        {
            Shape own = PrefabShape(q.Info, q.Variant);
            if (q.Live == null) return own;
            var mine = new List<Collider>();
            foreach (Collider c in q.Live.GetComponentsInChildren<Collider>(false))
                if (c != null && c.enabled && c.gameObject.activeInHierarchy && c.GetComponentInParent<Part>() == q.Live) mine.Add(c);
            return Shape.Of(q.Live.transform, mine).With(own);
        }

        static Shape PrefabShape(AvailablePart ap, string variant)
        {
            string key = ap.name + "|" + (variant ?? "");
            if (prefabShapes.TryGetValue(key, out Shape found)) return found;
            Part prefab = ap.partPrefab;
            Transform root = prefab.transform;
            // (a look switches parts of the model on and off: those switches, by the names of the objects)
            Dictionary<string, bool> switched = null;
            PartVariant look = Look(ap, variant);
            if (look != null && look.InfoGameObjects != null && look.InfoGameObjects.Count > 0)
            {
                switched = new Dictionary<string, bool>();
                foreach (PartGameObjectInfo info in look.InfoGameObjects) switched[info.Name] = info.Status;
            }
            bool Shown(Transform t)
            {
                for (; t != null && t != root; t = t.parent)
                {
                    bool on = t.gameObject.activeSelf;
                    if (switched != null && switched.TryGetValue(t.name, out bool status)) on = status;
                    if (!on) return false;
                }
                return true;
            }
            // (prefabs are inactive at the root, so each object's own flag is read; a collider switched off in the prefab still counts:
            // more shape can only make a gap smaller)
            var colliders = new List<Collider>();
            foreach (Collider c in prefab.GetComponentsInChildren<Collider>(true)) if (c != null && Shown(c.transform)) colliders.Add(c);
            found = Shape.Of(root, colliders);
            prefabShapes[key] = found;
            return found;
        }

        /// <summary>A part's look by its name, or null.</summary>
        static PartVariant Look(AvailablePart ap, string name)
        {
            if (string.IsNullOrEmpty(name) || ap == null || ap.partPrefab == null) return null;
            ModulePartVariants looks = ap.partPrefab.FindModuleImplementing<ModulePartVariants>();
            if (looks == null || looks.variantList == null) return null;
            foreach (PartVariant v in looks.variantList) if (v != null && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)) return v;
            return null;
        }

        /// <summary>A part's colliders, each turned into the part's own space: boxes, balls and capsules, and the hulls of mesh colliders.</summary>
        sealed class Shape
        {
            readonly List<Vector3[]> boxes = new List<Vector3[]>();        // centre and three half-axes
            readonly List<Vector3[]> capsules = new List<Vector3[]>();     // the two ends (the same for a ball)
            readonly List<float> radii = new List<float>();
            readonly List<Vector3[]> hulls = new List<Vector3[]>();

            public bool Empty => boxes.Count == 0 && capsules.Count == 0 && hulls.Count == 0;

            /// <summary>This shape with another's pieces too.</summary>
            public Shape With(Shape other)
            {
                boxes.AddRange(other.boxes);
                capsules.AddRange(other.capsules);
                radii.AddRange(other.radii);
                hulls.AddRange(other.hulls);
                return this;
            }

            public float Distance(Vector3 p)
            {
                float best = float.MaxValue;
                foreach (Vector3[] b in boxes) best = Mathf.Min(best, Geometry.BoxDistance(p, b[0], b[1], b[2], b[3]));
                for (int i = 0; i < capsules.Count && best > 0f; i++)
                    best = Mathf.Min(best, Mathf.Max(0f, (p - Geometry.ClosestOnSegment(p, capsules[i][0], capsules[i][1])).magnitude - radii[i]));
                for (int i = 0; i < hulls.Count && best > 0f; i++) best = Mathf.Min(best, Geometry.HullDistance(hulls[i], p));
                return best;
            }

            public static Shape Of(Transform root, List<Collider> colliders)
            {
                var s = new Shape();
                foreach (Collider c in colliders)
                {
                    // (triggers, and the layer of the part triggers, are not the part's body)
                    if (c == null || c.isTrigger || c.gameObject.layer == 21) continue;
                    Transform t = c.transform;
                    Vector3 P(Vector3 v) => root.InverseTransformPoint(t.TransformPoint(v));
                    Vector3 V(Vector3 v) => root.InverseTransformVector(t.TransformVector(v));
                    switch (c)
                    {
                        case BoxCollider box:
                            s.boxes.Add(new[] { P(box.center), V(new Vector3(box.size.x * 0.5f, 0f, 0f)), V(new Vector3(0f, box.size.y * 0.5f, 0f)), V(new Vector3(0f, 0f, box.size.z * 0.5f)) });
                            break;
                        case SphereCollider ball:
                        {
                            float scale = Mathf.Max(V(Vector3.right).magnitude, Mathf.Max(V(Vector3.up).magnitude, V(Vector3.forward).magnitude));
                            Vector3 centre = P(ball.center);
                            s.capsules.Add(new[] { centre, centre });
                            s.radii.Add(ball.radius * scale);
                            break;
                        }
                        case CapsuleCollider cap:
                        {
                            // (the game's capsule: its radius grows with the larger of the two other axes' scale, its length with its own)
                            Vector3 along = cap.direction == 0 ? Vector3.right : cap.direction == 2 ? Vector3.forward : Vector3.up;
                            Vector3 across1 = cap.direction == 0 ? Vector3.up : Vector3.right, across2 = cap.direction == 2 ? Vector3.up : Vector3.forward;
                            float r = cap.radius * Mathf.Max(V(across1).magnitude, V(across2).magnitude);
                            Vector3 axis = V(along);
                            float half = Mathf.Max(0f, cap.height * 0.5f * axis.magnitude - r);
                            Vector3 centre = P(cap.center), dir = axis.sqrMagnitude > 1e-12f ? axis.normalized : Vector3.up;
                            s.capsules.Add(new[] { centre - dir * half, centre + dir * half });
                            s.radii.Add(r);
                            break;
                        }
                        case MeshCollider mc:
                        {
                            Mesh m = mc.sharedMesh;
                            if (m == null) break;
                            // (the game's mesh colliders on parts are convex: their hull. One that is not is taken as its hull too, which can
                            // only make a gap smaller. A mesh whose points were not kept is taken as its box.)
                            Vector3[] points = m.isReadable ? m.vertices : null;
                            if (points != null && points.Length > 0)
                            {
                                var hull = new Vector3[points.Length];
                                for (int i = 0; i < points.Length; i++) hull[i] = P(points[i]);
                                s.hulls.Add(hull);
                            }
                            else
                            {
                                Bounds mb = m.bounds;
                                s.boxes.Add(new[] { P(mb.center), V(new Vector3(mb.extents.x, 0f, 0f)), V(new Vector3(0f, mb.extents.y, 0f)), V(new Vector3(0f, 0f, mb.extents.z)) });
                            }
                            break;
                        }
                    }
                }
                return s;
            }
        }

        // ------------------------------------------------------------------ the ships

        /// <summary>The craft in the editor, its parts as they are.</summary>
        public static List<Piece> Of(ShipConstruct ship) => ship == null ? new List<Piece>() : OfParts(ship.parts, false);

        /// <summary>A craft in flight, as it was launched (each part where it was put, not where its loads have bent it).</summary>
        public static List<Piece> Of(Vessel v) => v == null ? new List<Piece>() : OfParts(v.parts, true);

        static List<Piece> OfParts(List<Part> parts, bool flight)
        {
            var made = new Dictionary<Part, Piece>();
            var list = new List<Piece>();
            for (int i = 0; i < parts.Count; i++)
            {
                Part p = parts[i];
                if (p == null || p.partInfo == null) continue;
                var piece = new Piece
                {
                    Live = p, Info = p.partInfo, Label = p.partInfo.title, Tag = flight ? " [id " + p.flightID + "]" : " #" + i,
                    Pos = flight ? p.orgPos : p.transform.position, Rot = flight ? p.orgRot : p.transform.rotation, Mir = Flip(p.mirrorVector)
                };
                ModulePartVariants looks = p.FindModuleImplementing<ModulePartVariants>();
                if (looks != null && looks.SelectedVariant != null) piece.Variant = looks.SelectedVariant.Name;
                made[p] = piece;
                list.Add(piece);
            }
            foreach (Piece piece in list)
            {
                Part p = piece.Live;
                if (p.parent == null || !made.TryGetValue(p.parent, out Piece parent)) continue;
                piece.Parent = parent;
                piece.Surface = p.attachMode == AttachModes.SRF_ATTACH;
                if (!piece.Surface)
                {
                    piece.MyNode = p.FindAttachNodeByPart(p.parent)?.id;
                    piece.ParentNode = p.parent.FindAttachNodeByPart(p)?.id;
                }
                // (a docking or a grab in flight joins two craft where they met, by no node of either; a kerbal sits in a seat)
                if (flight && (Has<ModuleGrappleNode>(p) || Has<ModuleGrappleNode>(p.parent) || Has<ModuleDockingNode>(p) && Has<ModuleDockingNode>(p.parent) || Has<KerbalEVA>(p)))
                    piece.NotMeasured = "a docking, a grab or a kerbal in a seat";
            }
            return list;
        }

        static bool Has<T>(Part p) where T : class => p != null && p.FindModuleImplementing<T>() != null;

        static Vector3 Flip(Vector3 mir) => mir.x == 0f || mir.y == 0f || mir.z == 0f ? Vector3.one : new Vector3(Mathf.Sign(mir.x), Mathf.Sign(mir.y), Mathf.Sign(mir.z));

        /// <summary>
        /// A craft file: each PART's place (pos, rot, mir), its parent (the parent's "link"), how it is attached ("srfN" for a part on
        /// the surface; "attN" for its node and the parent's), the look it was saved with, and the node positions the file saved
        /// (the game writes "attN = top,partName_id_x|y|z...", the position of the node of the part that has the line).
        /// </summary>
        public static List<Piece> Of(ConfigNode craft)
        {
            var list = new List<Piece>();
            if (craft == null) return list;
            var byRef = new Dictionary<string, Piece>();
            ConfigNode[] nodes = craft.GetNodes("PART");
            for (int i = 0; i < nodes.Length; i++)
            {
                ConfigNode pn = nodes[i];
                string reference = pn.GetValue("part");
                if (string.IsNullOrEmpty(reference)) continue;
                try
                {
                    AvailablePart ap = PartLoader.getPartInfoByName(KSPUtil.GetPartName(reference));
                    if (ap == null || ap.partPrefab == null) continue;
                    var piece = new Piece { Info = ap, Label = ap.title, Tag = " #" + i, File = pn, Variant = SavedVariant(pn) };
                    if (pn.HasValue("pos")) piece.Pos = KSPUtil.ParseVector3(pn.GetValue("pos"));
                    if (pn.HasValue("rot")) piece.Rot = KSPUtil.ParseQuaternion(pn.GetValue("rot"));
                    if (pn.HasValue("mir")) piece.Mir = Flip(KSPUtil.ParseVector3(pn.GetValue("mir")));
                    byRef[reference] = piece;
                    list.Add(piece);
                }
                catch (Exception ex) { BridgeHost.LogWarn("attach check: craft file part " + reference + ": " + ex.Message); }
            }
            foreach (Piece parent in list)
                foreach (string child in parent.File.GetValues("link"))
                {
                    Piece c = Match(byRef, child);
                    if (c != null && c != parent) c.Parent = parent;
                }
            foreach (Piece p in list)
            {
                p.SavedNodes = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
                foreach (string v in p.File.GetValues("attN"))
                    if (AttN(v, out string id, out string _, out Vector3? at) && at.HasValue) p.SavedNodes[id] = at.Value;
            }
            foreach (Piece p in list)
            {
                if (p.Parent == null) continue;
                // ("srfN = srfAttach,partName_id" or, written by the game, with the collider it was put on, the part's surface-attach
                // node's position and direction after it: "...,colliderName,x|y|z,x|y|z,x|y|z")
                foreach (string v in p.File.GetValues("srfN"))
                {
                    string[] f = v.Split(',');
                    if (f.Length < 2 || Match(byRef, f[1].Trim()) != p.Parent) continue;
                    p.Surface = true;
                    if (f.Length >= 4 && Vector(f[3], out Vector3 at)) p.SavedSrf = at;
                }
                if (p.Surface) continue;
                foreach (string v in p.File.GetValues("attN"))
                    if (AttN(v, out string id, out string other, out Vector3? _) && Match(byRef, other) == p.Parent) { p.MyNode = id; break; }
                foreach (string v in p.Parent.File.GetValues("attN"))
                    if (AttN(v, out string id, out string other, out Vector3? _) && Match(byRef, other) == p) { p.ParentNode = id; break; }
                if (p.MyNode == null && p.File.GetValue("attm") == "1") p.Surface = true;
            }
            foreach (Piece p in list) p.File = null;
            return list;
        }

        /// <summary>The part a craft file names ("partName_id", or with the node data after it: "partName_id_x|y|z..."), or null.</summary>
        static Piece Match(Dictionary<string, Piece> byRef, string reference)
        {
            if (string.IsNullOrEmpty(reference)) return null;
            if (byRef.TryGetValue(reference, out Piece found)) return found;
            int bar = reference.IndexOf('|');
            string head = bar >= 0 ? reference.Substring(0, bar) : reference;
            int last = head.LastIndexOf('_');
            if (last > 0 && byRef.TryGetValue(head.Substring(0, last), out found)) return found;
            return null;
        }

        /// <summary>An "attN" line: the node's id, the part on it, and the node's position if the file saved it.</summary>
        static bool AttN(string value, out string id, out string other, out Vector3? at)
        {
            id = other = null;
            at = null;
            if (string.IsNullOrEmpty(value)) return false;
            int comma = value.IndexOf(',');
            if (comma <= 0) return false;
            id = value.Substring(0, comma).Trim();
            other = value.Substring(comma + 1).Trim();
            string[] f = other.Split('_');
            if (f.Length >= 3 && Vector(f[2], out Vector3 v)) at = v;
            return id.Length > 0;
        }

        /// <summary>"x|y|z", as a craft file writes a node's position.</summary>
        static bool Vector(string text, out Vector3 v)
        {
            v = Vector3.zero;
            string[] xyz = text.Trim().Split('|');
            if (xyz.Length != 3 || !Num(xyz[0], out float x) || !Num(xyz[1], out float y) || !Num(xyz[2], out float z)) return false;
            v = new Vector3(x, y, z);
            return true;
        }

        static bool Num(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

        static string SavedVariant(ConfigNode pn)
        {
            foreach (ConfigNode m in pn.GetNodes("MODULE"))
                if (m.GetValue("name") == "ModulePartVariants") return m.GetValue("selectedVariant");
            return null;
        }

        /// <summary>A build's parts (CraftBuilder), before the craft file is written: placed by their ids.</summary>
        public static List<Piece> Of(List<CraftBuilder.Placed> parts)
        {
            var made = new Dictionary<CraftBuilder.Placed, Piece>();
            var list = new List<Piece>();
            foreach (CraftBuilder.Placed p in parts)
            {
                var piece = new Piece
                {
                    Info = p.Info, Label = "'" + p.Id + "' (" + p.Info.title + ")", Pos = p.Pos, Rot = p.Rot, Mir = Flip(p.Mir), Surface = p.Surface,
                    Touch = p.Surface ? p.AttachPoint : (Vector3?)null, MyNode = p.Surface ? null : p.UsedNode?.id, ParentNode = p.Surface ? null : p.ParentNodeId
                };
                made[p] = piece;
                list.Add(piece);
            }
            foreach (CraftBuilder.Placed p in parts)
                if (p.Parent != null && made.TryGetValue(p.Parent, out Piece parent)) made[p].Parent = parent;
            return list;
        }

        // ------------------------------------------------------------------ saying it

        /// <summary>
        /// The gaps in words, the copies of one part on one kind of parent together: "4 copies of 'leg' (LT-1 Landing Strut) are 0.5 m
        /// off 'girder' (Modular Girder Segment) (attached on its surface)", or "LT-1 Landing Strut #7 and #8 are ...".
        /// </summary>
        public static string Words(List<Gap> gaps, int most = 6)
        {
            var groups = new List<KeyValuePair<string, List<Gap>>>();
            foreach (Gap g in gaps)
            {
                string key = g.Part.Label + "\n" + g.Parent.Label + "\n" + g.How;
                List<Gap> same = null;
                foreach (KeyValuePair<string, List<Gap>> one in groups) if (one.Key == key) same = one.Value;
                if (same == null) groups.Add(new KeyValuePair<string, List<Gap>>(key, same = new List<Gap>()));
                same.Add(g);
            }
            var said = new List<string>();
            foreach (KeyValuePair<string, List<Gap>> one in groups)
            {
                if (said.Count == most) { said.Add("and " + (groups.Count - most) + " more"); break; }
                List<Gap> them = one.Value;
                float lo = float.MaxValue, hi = 0f;
                var parts = new List<Piece>();
                var parents = new List<Piece>();
                foreach (Gap x in them)
                {
                    lo = Mathf.Min(lo, x.Metres); hi = Mathf.Max(hi, x.Metres);
                    parts.Add(x.Part);
                    if (!parents.Contains(x.Parent)) parents.Add(x.Parent);
                }
                string size = Math.Round(hi, 2) - Math.Round(lo, 2) >= 0.01 ? Round(lo) + " to " + Round(hi) : Round(hi);
                said.Add(Names(parts, true) + (them.Count > 1 ? " are " : " is ") + size + " m off " + Names(parents, false) + " (attached " + them[0].How + ")");
            }
            int count = gaps.Count;
            return (count == 1 ? "1 part does not touch the part it is attached to" : count + " parts do not touch the parts they are attached to") + " (more than " + Round(Tolerance) + " m off): "
                + string.Join("; ", said.ToArray()) + ".";
        }

        /// <summary>Pieces of one kind: "LT-1 Landing Strut #7, #8 and #9", or (copies a build named by one id) "4 copies of 'leg' (...)".</summary>
        static string Names(List<Piece> pieces, bool counted)
        {
            var tags = new List<string>();
            foreach (Piece p in pieces) if (!string.IsNullOrEmpty(p.Tag) && !tags.Contains(p.Tag.Trim())) tags.Add(p.Tag.Trim());
            if (tags.Count == 0) return (counted && pieces.Count > 1 ? pieces.Count + " copies of " : "") + pieces[0].Label;
            string last = tags[tags.Count - 1];
            return pieces[0].Label + " " + (tags.Count == 1 ? last : string.Join(", ", tags.GetRange(0, tags.Count - 1).ToArray()) + " and " + last);
        }

        /// <summary>The gaps for a reply: each part, its parent, the gap and how it is attached.</summary>
        public static List<object> Report(List<Gap> gaps)
        {
            var list = new List<object>();
            foreach (Gap g in gaps)
                list.Add(new JObj().Add("part", g.Part.Name).Add("on", g.Parent.Name).Add("gap_m", Math.Round(g.Metres, 2)).Add("attached", g.How));
            return list;
        }

        static string Round(float metres) => Math.Round(metres, 2).ToString(CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ the measuring itself

        #region Geometry
        /// <summary>Distances from a point to the shapes a part is made of, all in one space (no transforms).</summary>
        static class Geometry
        {
            /// <summary>From a box (its centre and three half-axes, at right angles to each other); 0 inside it.</summary>
            public static float BoxDistance(Vector3 p, Vector3 centre, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 d = p - centre, closest = centre;
                foreach (Vector3 half in new[] { a, b, c })
                {
                    float length = half.magnitude;
                    if (length < 1e-6f) continue;
                    Vector3 unit = half / length;
                    closest += unit * Mathf.Clamp(Vector3.Dot(d, unit), -length, length);
                }
                return (p - closest).magnitude;
            }

            public static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
            {
                Vector3 ab = b - a;
                float l = ab.sqrMagnitude;
                if (l < 1e-12f) return a;
                return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / l);
            }

            /// <summary>
            /// The point of a triangle nearest p, and which corners it needs (bits 1, 2, 4 for a, b, c): a corner, an edge or the face
            /// (Ericson, Real-Time Collision Detection, 5.1.5).
            /// </summary>
            public static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out int used)
            {
                Vector3 ab = b - a, ac = c - a, ap = p - a;
                float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
                if (d1 <= 0f && d2 <= 0f) { used = 1; return a; }
                Vector3 bp = p - b;
                float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0f && d4 <= d3) { used = 2; return b; }
                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0f && d1 >= 0f && d3 <= 0f) { used = 3; return a + ab * (d1 / (d1 - d3)); }
                Vector3 cp = p - c;
                float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
                if (d6 >= 0f && d5 <= d6) { used = 4; return c; }
                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0f && d2 >= 0f && d6 <= 0f) { used = 5; return a + ac * (d2 / (d2 - d6)); }
                float va = d3 * d6 - d5 * d4;
                if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) { used = 6; return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6))); }
                float sum = va + vb + vc;
                if (Mathf.Abs(sum) < 1e-20f) { used = 1; return a; }
                float denom = 1f / sum;
                used = 7;
                return a + ab * (vb * denom) + ac * (vc * denom);
            }

            /// <summary>From a part's drawn surface (its triangles); stops looking once nothing can be nearer than "under".</summary>
            public static float SurfaceDistance(Vector3 p, Vector3[] verts, int[] tris, float under)
            {
                float best = under < float.MaxValue ? under * under : float.MaxValue;
                for (int n = 0; n + 2 < tris.Length; n += 3)
                {
                    float d = (p - ClosestOnTriangle(p, verts[tris[n]], verts[tris[n + 1]], verts[tris[n + 2]], out int _)).sqrMagnitude;
                    if (d < best) best = d;
                }
                return Mathf.Sqrt(best);
            }

            /// <summary>
            /// From the convex hull of a set of points (a mesh collider as the game makes it); 0 inside. GJK (Gilbert, Johnson and
            /// Keerthi) with the point at the origin. Where it has not settled within its steps it gives the lower bound it has proved,
            /// so a gap is never made larger than it is.
            /// </summary>
            public static float HullDistance(Vector3[] points, Vector3 q)
            {
                if (points == null || points.Length == 0) return float.MaxValue;
                var s = new Vector3[4];
                int n = 1;
                s[0] = points[0] - q;
                Vector3 v = s[0];
                float lower = 0f;
                for (int step = 0; step < 64; step++)
                {
                    float vv = v.sqrMagnitude;
                    if (vv < 1e-12f) return 0f;
                    Vector3 w = Support(points, v) - q;
                    float vw = Vector3.Dot(v, w);
                    float length = Mathf.Sqrt(vv);
                    lower = Mathf.Max(lower, vw / length);
                    if (vv - vw <= 1e-6f * vv + 1e-10f) return length;
                    bool seen = false;
                    for (int i = 0; i < n; i++) if ((s[i] - w).sqrMagnitude < 1e-14f) seen = true;
                    if (seen) return length;
                    s[n++] = w;
                    v = Reduce(s, ref n);
                    if (n == 4) return 0f;
                }
                return Mathf.Max(0f, lower);
            }

            /// <summary>The point of the set furthest against v (least along it).</summary>
            static Vector3 Support(Vector3[] points, Vector3 v)
            {
                Vector3 best = points[0];
                float least = Vector3.Dot(best, v);
                for (int i = 1; i < points.Length; i++)
                {
                    float d = Vector3.Dot(points[i], v);
                    if (d < least) { least = d; best = points[i]; }
                }
                return best;
            }

            /// <summary>The point of the simplex nearest the origin; the simplex cut down to the corners that point needs (4: the origin is inside).</summary>
            static Vector3 Reduce(Vector3[] s, ref int n)
            {
                Vector3 o = Vector3.zero;
                if (n == 2)
                {
                    Vector3 ab = s[1] - s[0];
                    float l = ab.sqrMagnitude;
                    float t = l < 1e-20f ? 0f : Vector3.Dot(-s[0], ab) / l;
                    if (t <= 0f) { n = 1; return s[0]; }
                    if (t >= 1f) { s[0] = s[1]; n = 1; return s[0]; }
                    return s[0] + ab * t;
                }
                if (n == 3)
                {
                    Vector3 closest = ClosestOnTriangle(o, s[0], s[1], s[2], out int used);
                    Keep(s, ref n, used);
                    return closest;
                }
                // a tetrahedron: the origin inside it, or the nearest of the faces it is outside of
                Vector3 best = Vector3.zero;
                float bestSq = float.MaxValue;
                int bestUsed = 15;
                int[][] faces = { new[] { 0, 1, 2, 3 }, new[] { 0, 2, 3, 1 }, new[] { 0, 3, 1, 2 }, new[] { 1, 3, 2, 0 } };
                foreach (int[] f in faces)
                {
                    if (!Outside(s[f[0]], s[f[1]], s[f[2]], s[f[3]])) continue;
                    Vector3 c = ClosestOnTriangle(o, s[f[0]], s[f[1]], s[f[2]], out int used);
                    float d = c.sqrMagnitude;
                    if (d >= bestSq) continue;
                    bestSq = d;
                    best = c;
                    bestUsed = ((used & 1) != 0 ? 1 << f[0] : 0) | ((used & 2) != 0 ? 1 << f[1] : 0) | ((used & 4) != 0 ? 1 << f[2] : 0);
                }
                if (bestSq == float.MaxValue) return Vector3.zero;   // (inside: n stays 4)
                var kept = new Vector3[4];
                int k = 0;
                for (int i = 0; i < 4; i++) if ((bestUsed & (1 << i)) != 0) kept[k++] = s[i];
                for (int i = 0; i < k; i++) s[i] = kept[i];
                n = k;
                return best;
            }

            static void Keep(Vector3[] s, ref int n, int used)
            {
                var kept = new Vector3[3];
                int k = 0;
                for (int i = 0; i < 3; i++) if ((used & (1 << i)) != 0) kept[k++] = s[i];
                for (int i = 0; i < k; i++) s[i] = kept[i];
                n = k;
            }

            /// <summary>The origin on the other side of the face a, b, c from the fourth corner d (or the four flat).</summary>
            static bool Outside(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                float origin = Vector3.Dot(-a, normal), corner = Vector3.Dot(d - a, normal);
                if (Mathf.Abs(corner) < 1e-12f) return true;
                return origin * corner < 0f;
            }
        }
        #endregion
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-10 - 1.0.0: First version, change set cs68 (r4), R4-136: the gap test on any ship
//                     (the editor's, a craft file, CraftBuilder's parts, a craft in flight),
//                     with the reply's words and list.
//-------------------------------------------------------------------------------------/
