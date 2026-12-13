using System;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-225 (r4) -- where a part sits on its craft, measured from the root part (usually the pod): its height along the
    /// root's axis, how far off that axis, and the angle round it. A craft that lost one of six landing legs at a staging
    /// had five left, all named alike, and nothing said which of the six was gone; the angles of the five that are left
    /// show the one missing. The angle is counted as ksp_build counts a radial part's "angle" (atan2 of the root's local z
    /// and x, 0 to 360), so on a part lined up with the root a bot reads back the angle it built with.
    /// </summary>
    public static class PartPlace
    {
        public struct Place
        {
            public double Height, OffAxis, Angle;
            public bool HasAngle;
        }

        /// <summary>The root this part is measured from: the craft open in the editor, or its vessel's root in flight.</summary>
        public static Part RootOf(Part p)
        {
            if (p == null) return null;
            if (HighLogic.LoadedSceneIsEditor) return EditorLogic.RootPart != null ? EditorLogic.RootPart : p.localRoot;
            return p.vessel != null && p.vessel.rootPart != null ? p.vessel.rootPart : p.localRoot;
        }

        /// <summary>False for the root itself (or a part with no root).</summary>
        public static bool Of(Part p, out Place place)
        {
            place = default;
            Part root = RootOf(p);
            if (root == null || root == p) return false;
            Vector3 d = Quaternion.Inverse(root.transform.rotation) * (p.transform.position - root.transform.position);
            place.Height = d.y;
            place.OffAxis = Math.Sqrt((double)d.x * d.x + (double)d.z * d.z);
            // closer than 5 cm to the axis the angle means nothing (a stack part)
            place.HasAngle = place.OffAxis >= 0.05;
            if (place.HasAngle)
            {
                double a = Math.Atan2(d.z, d.x) * 180.0 / Math.PI;
                place.Angle = a < 0 ? a + 360.0 : a;
            }
            return true;
        }

        /// <summary>{height, off_axis, angle} for vessel_parts; "root" for the root part itself.</summary>
        public static object Json(Part p)
        {
            if (!Of(p, out Place w)) return RootOf(p) == p ? "root" : null;
            var o = new JObj().Add("height", Math.Round(w.Height, 2)).Add("off_axis", Math.Round(w.OffAxis, 2));
            if (w.HasAngle) o.Add("angle", Math.Round(w.Angle) % 360);
            return o;
        }
    }
}
