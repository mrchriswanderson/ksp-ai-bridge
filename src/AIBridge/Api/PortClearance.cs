//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/PortClearance.cs
// Version: 1.0.0
// Changed: 2026-12-29 02:51:40 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   A craft's own part standing in front of its docking port, said at the build. A module
//   reached its station and could not dock: a dish on its side stood past the face of its
//   own port and met a part of the station beside the other port before the two ports
//   touched; nothing had warned, and the docking program only saw the craft stop short.
//   For every free docking port of the craft: the parts that reach past the plane of the
//   port's face within a few metres of its axis, with how far past and how near the axis.
//   Measured on the parts' colliders' boxes, so "about". Launch clamps and fairings are
//   left out (they are gone before a docking); a part in a stage that is dropped earlier
//   is still listed, the check cannot know when it goes.
//   FORK: R4-422 (r5)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Parts of the craft that stand in front of one of its own docking ports.</summary>
    public static class PortClearance
    {
        /// <summary>How near the port's axis a part past the face is still told (m).</summary>
        const float NearM = 2.5f;
        /// <summary>How far past the face counts (m): less is the port's own collar and rounding.</summary>
        const float PastM = 0.10f;

        public static List<string> Warnings(IList<Part> parts, Func<Part, string> idOf = null)
        {
            var w = new List<string>();
            if (parts == null) return w;
            string Name(Part p) { string id = idOf != null ? idOf(p) : null; return id != null ? "'" + id + "' (" + p.partInfo.title + ")" : p.partInfo.title; }
            foreach (Part port in parts)
            {
                if (port == null) continue;
                ModuleDockingNode node = port.FindModuleImplementing<ModuleDockingNode>();
                if (node == null) continue;
                Transform face = node.nodeTransform != null ? node.nodeTransform : port.FindModelTransform(node.nodeTransformName);
                if (face == null) continue;
                // (a port with a part on its docking face is not a port to dock with as built)
                AttachNode own = !string.IsNullOrEmpty(node.referenceAttachNode) ? port.FindAttachNode(node.referenceAttachNode) : null;
                if (own != null && own.attachedPart != null) continue;
                Vector3 at = face.position, axis = face.forward.normalized;
                var found = new List<string>();
                foreach (Part q in parts)
                {
                    if (q == null || q == port || q.partInfo == null) continue;
                    if (q.FindModuleImplementing<LaunchClamp>() != null || q.FindModuleImplementing<ModuleProceduralFairing>() != null) continue;
                    float past = 0f, near = float.MaxValue;
                    foreach (Collider c in q.GetComponentsInChildren<Collider>())
                    {
                        if (c == null || !c.enabled || c.isTrigger) continue;
                        // (a part on the side of another hangs under it in the scene: only the colliders that are this part's own)
                        if (c.GetComponentInParent<Part>() != q) continue;
                        Bounds b = c.bounds;
                        for (int i = 0; i < 8; i++)
                        {
                            Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                            Vector3 rel = corner - at;
                            float along = Vector3.Dot(rel, axis);
                            if (along < PastM) continue;
                            float off = (rel - axis * along).magnitude;
                            if (off > NearM) continue;
                            if (along > past) past = along;
                            if (off < near) near = off;
                        }
                    }
                    if (past > 0f) found.Add(Name(q) + " about " + Math.Round(past, 1) + " m past it, as near as " + Math.Round(near, 1) + " m to its axis");
                }
                if (found.Count == 0) continue;
                if (found.Count > 4) { int more = found.Count - 4; found.RemoveRange(4, more); found.Add(more + " more"); }
                w.Add("In front of the docking port " + Name(port) + ": parts of this craft reach past the plane of its face (" + string.Join("; ", found.ToArray())
                    + "). A craft that is wider than that beside the port it offers will meet them before the two ports touch, and the docking stops short with nothing to say why. "
                    + "Move them back behind the port's face, further out from its axis, or put the port on a neck that stands clear of them. (Measured on the parts' boxes: about. A part that is staged away before the docking does not count.)");
            }
            return w;
        }
    }
}
// Change log:
// 2026-12-29 - 1.0.0: R4-422 (r5): new.
//-------------------------------------------------------------------------------------/
