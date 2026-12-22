using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-213 (r4) -- parts in front of a crew hatch, said when the craft is built, not when a kerbal is refused at the hatch. A
    /// capsule with a drogue at its hatch's angle landed and then could not let its pilot out ("The hatch is blocked"); a barometer
    /// 30 deg off the hatch angle with ladders at the hatch's height did the same.
    ///
    /// Two tests for each part with crew seats and a hatch: the game's own (FlightEVA.HatchIsObstructed, the one that refuses an EVA;
    /// in the editor it may not answer, and then it is left out), and the bridge's, which names the parts: points straight out from
    /// the hatch at 0.25 to 1 m, each with a kerbal's half width round it (0.3 m), against every other part's shape as the attach test
    /// measures it (its colliders, else its drawn shape).
    /// </summary>
    public static class HatchCheck
    {
        const float Radius = 0.3f;
        static readonly float[] Out = { 0.25f, 0.5f, 0.75f, 1.0f };

        public sealed class Hatch
        {
            public Part Pod;
            public readonly List<Part> By = new List<Part>();
            public bool? GameSaysBlocked;
            public double Angle, Height;
        }

        /// <summary>Which way is out of a hatch: the end of the hatch marker's axis that points away from the middle of the part
        /// (as the boarding program finds it).</summary>
        public static Vector3 Outward(Part pod)
        {
            Vector3 axis = pod.airlock.forward.normalized;
            Vector3 fromCentre = pod.airlock.position - pod.transform.TransformPoint(pod.CoMOffset);
            Vector3 outward = Vector3.Dot(axis, fromCentre) >= 0 ? axis : -axis;
            if (fromCentre.magnitude > 0.2f && Mathf.Abs(Vector3.Dot(axis, fromCentre.normalized)) < 0.3f) outward = fromCentre.normalized;
            return outward;
        }

        /// <summary>Every crew hatch of these parts that the game or the bridge finds blocked.</summary>
        public static List<Hatch> Blocked(IList<Part> parts, Part only = null)
        {
            var list = new List<Hatch>();
            if (parts == null) return list;
            foreach (Part pod in parts)
            {
                if (pod == null || pod.CrewCapacity <= 0 || pod.airlock == null || (only != null && pod != only)) continue;
                var h = new Hatch { Pod = pod };
                Vector3 hatch = pod.transform.InverseTransformPoint(pod.airlock.position);
                h.Angle = Math.Round(Mathf.Atan2(hatch.z, hatch.x) * Mathf.Rad2Deg);
                h.Height = Math.Round(hatch.y, 2);
                try { h.GameSaysBlocked = FlightEVA.HatchIsObstructed(pod, pod.airlock); } catch (Exception) { h.GameSaysBlocked = null; }
                Vector3 at = pod.airlock.position, outward = Outward(pod);
                foreach (Part q in parts)
                {
                    if (q == null || q == pod || q.partInfo == null) continue;
                    // (a quick look first: nothing whose middle is more than 12 m away can reach the hatch)
                    if ((q.transform.position - at).sqrMagnitude > 144f) continue;
                    foreach (float d in Out)
                    {
                        Vector3 point = at + outward * d;
                        Vector3 local = Quaternion.Inverse(q.transform.rotation) * (point - q.transform.position);
                        if (AttachCheck.Distance(q.partInfo, local, Vector3.one) <= Radius) { h.By.Add(q); break; }
                    }
                }
                if (h.By.Count > 0 || h.GameSaysBlocked == true) list.Add(h);
            }
            return list;
        }

        /// <summary>The angle of a part round the pod's axis, as ksp_build's radial angle and the hatch angle count it.</summary>
        static double AngleRound(Part pod, Part q)
        {
            Vector3 p = pod.transform.InverseTransformPoint(q.transform.position);
            return Math.Round(Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg);
        }

        /// <summary>One warning per blocked hatch, the parts named by idOf (a build's ids) or by title.</summary>
        public static List<string> Warnings(IList<Part> parts, Func<Part, string> idOf = null)
        {
            var w = new List<string>();
            foreach (Hatch h in Blocked(parts))
            {
                string Name(Part p) { string id = idOf != null ? idOf(p) : null; return id != null ? "'" + id + "' (" + p.partInfo.title + ")" : p.partInfo.title; }
                string pod = Name(h.Pod) + "'s hatch (angle " + h.Angle + ", height " + h.Height + " m on it)";
                if (h.By.Count > 0)
                {
                    var names = new List<string>();
                    foreach (Part q in h.By) names.Add(Name(q) + " at angle " + AngleRound(h.Pod, q));
                    w.Add(string.Join(", ", names.ToArray()) + (h.By.Count == 1 ? " is" : " are") + " in front of " + pod + ": a kerbal cannot get out there (\"The hatch is blocked\")"
                        + (h.GameSaysBlocked == true ? "; the game's own hatch test agrees" : h.GameSaysBlocked == false ? "; the game's own hatch test passes here, so it may be only close" : "")
                        + ". Mount " + (h.By.Count == 1 ? "it" : "them") + " at least 60 deg round from the hatch angle (" + (h.Angle + 180) % 360 + " is opposite it), or ladders in a column below the hatch, clear of it.");
                }
                else w.Add("The game's own hatch test finds " + pod + " blocked, though no part was found within 1 m in front of it (a fairing round it, or a part farther out): a kerbal cannot get out there.");
            }
            return w;
        }

#if DEV
        /// <summary>Dev probe (R4-290): each crew hatch of a craft (by persistent id): the game's test, where it faces, the ground in front.</summary>
        public static string DevProbe(string id)
        {
            Vessel v = null;
            foreach (Vessel x in FlightGlobals.Vessels) if (x != null && x.persistentId.ToString() == id) v = x;
            if (v == null) return "no craft " + id;
            Vector3 up = (Vector3)Pilot.Guidance.Up(v);
            var sb = new System.Text.StringBuilder();
            sb.Append(v.GetDisplayName() + " loaded=" + v.loaded + " packed=" + v.packed + " root up-axis tilt " + Math.Round(Vector3.Angle(v.rootPart.transform.up, up)) + " deg\n");
            foreach (Part pod in v.parts)
            {
                if (pod == null || pod.CrewCapacity <= 0 || pod.airlock == null) continue;
                bool? game; try { game = FlightEVA.HatchIsObstructed(pod, pod.airlock); } catch (Exception) { game = null; }
                Vector3 o = Outward(pod);
                double h = Physics.Raycast(pod.airlock.position, -up, out RaycastHit g, 60f, 1 << 15, QueryTriggerInteraction.Ignore) ? g.distance : double.NaN;
                string ahead = "none";
                foreach (RaycastHit hit in Physics.RaycastAll(pod.airlock.position, o, 3f, ~0, QueryTriggerInteraction.Ignore))
                {
                    Part q = FlightGlobals.GetPartUpwardsCached(hit.collider.gameObject);
                    if (q != null && q.vessel == v) continue;
                    ahead = Math.Round(hit.distance, 2) + " m: " + hit.collider.name + " layer " + hit.collider.gameObject.layer + (q != null ? " part " + q.partInfo.name : "");
                    break;
                }
                sb.Append(pod.partInfo.name + " game_blocked=" + game + " outward_up=" + Math.Round(Vector3.Dot(o, up), 2) + " hatch_over_ground=" + Math.Round(h, 2) + " first_hit_along_outward=" + ahead + "\n");
            }
            return sb.ToString();
        }
#endif

        /// <summary>For an EVA refused at the hatch: what is in front of it, or null.</summary>
        public static string Why(Part pod)
        {
            if (pod == null || pod.vessel == null) return null;
            List<Hatch> blocked = Blocked(pod.vessel.parts, pod);
            if (blocked.Count == 0 || blocked[0].By.Count == 0) return null;
            var names = new List<string>();
            foreach (Part q in blocked[0].By) names.Add(q.partInfo.title + " (at angle " + AngleRound(pod, q) + ")");
            return "in front of it: " + string.Join(", ", names.ToArray()) + "; the hatch is at angle " + blocked[0].Angle;
        }
    }
}
