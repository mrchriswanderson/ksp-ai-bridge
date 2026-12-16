using System;
using System.Collections.Generic;
using System.Globalization;
using Expansions.Serenity;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-375 (r4) -- robotic parts (hinges, rotation servos, pistons) in the editor, posed where their target puts them.
    /// The editor moves a robotic part's joint, and the parts on it, when its target is set through the field (as the part's
    /// menu sets it): it turns the joint by the difference from the part's previous target. The builder used to write the target
    /// without that move, so the file said "target 88, previous 0" with the parts on the joint at 0: launched from the build the
    /// joint turned in flight, but once the editor had opened that file (a load, a revert to the editor) it took the previous
    /// target to be 88, turned the joint alone, and the parts on it flew where they were built. A player's craft is always posed,
    /// and so now is the builder's. Mismatch() finds a part on a joint that does not sit on the joint's node (a file an older
    /// builder wrote and the editor saved again).
    /// </summary>
    public static class ServoPose
    {
        static readonly string[] TargetFields = { "targetAngle", "targetExtension" };

        /// <summary>Each robotic part set to its own target through the field, as its menu does: the editor moves its joint and
        /// what is on it. Returns how many were set.</summary>
        public static int Apply(IEnumerable<Part> parts)
        {
            int n = 0;
            foreach (Part p in parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is BaseServo)) continue;
                    foreach (string name in TargetFields)
                    {
                        BaseField f = m.Fields[name];
                        if (f == null) continue;
                        try { f.SetValue(f.GetValue(m), m); n++; }
                        catch (Exception e) { BridgeHost.LogWarn("servo pose " + p.name + ": " + e.Message); }
                        break;
                    }
                }
            return n;
        }

        /// <summary>
        /// Warnings for robotic parts whose joint and the part on it disagree (the part on the joint is turned or moved away from
        /// the joint's node): such a craft flies with those parts where they are now, and the joint holds them there.
        /// </summary>
        public static List<string> Mismatch(IEnumerable<Part> parts, Func<Part, string> idOf = null)
        {
            var w = new List<string>();
            var count = new Dictionary<string, int>();   // (symmetric parts give the same text: said once, with how many)
            foreach (Part p in parts)
            {
                BaseServo servo = p.FindModuleImplementing<BaseServo>();
                if (servo == null) continue;
                foreach (Part c in p.children)
                {
                    AttachNode hn = p.FindAttachNodeByPart(c), cn = c.FindAttachNodeByPart(p);
                    if (hn == null || cn == null || hn.nodeTransform == null) continue;   // (surface-attached, or a node that does not move)
                    Vector3 cPos = c.transform.TransformPoint(cn.position), cDir = c.transform.TransformDirection(cn.orientation);
                    float angle = Vector3.Angle(hn.nodeTransform.forward, -cDir);
                    float gap = (hn.nodeTransform.position - cPos).magnitude;
                    if (angle < 2f && gap < 0.05f) continue;
                    string me = Name(p, idOf), it = Name(c, idOf);
                    string text = "'" + me + "' (" + p.partInfo.title + ") holds '" + it + "' " + angle.ToString("0", CultureInfo.InvariantCulture) + " degrees and "
                        + gap.ToString("0.00", CultureInfo.InvariantCulture) + " m away from its joint";
                    if (count.ContainsKey(text)) count[text]++; else { count[text] = 1; w.Add(text); }
                    break;
                }
            }
            for (int i = 0; i < w.Count; i++)
                w[i] = w[i] + (count[w[i]] > 1 ? " (so do " + (count[w[i]] - 1) + " more like it)" : "")
                    + ": the joint's angle and the parts on it disagree (a craft file written by an older ksp_build and saved again by the editor). "
                    + "It would fly with those parts where they are now, and the joint would not move them to its target. Build the craft again "
                    + "with ksp_build and launch that.";
            return w;
        }

        static string Name(Part p, Func<Part, string> idOf)
        {
            string id = idOf != null ? idOf(p) : null;
            return !string.IsNullOrEmpty(id) ? id : p.partInfo != null ? p.partInfo.name : p.name;
        }
    }
}
