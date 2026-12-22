using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: R4-336 (r4) -- a rails warp waits until every loaded craft on the ground has come to rest after its unpack. A crewed
    /// lander on Minmus, unpacked as one warp ended, still rebounded on its legs when the next warp packed it 1.7 s later; on
    /// rails its path ran through the ground and the game destroyed it with its crew. Four warps that left 3-11 s between the
    /// unpack and the next pack were fine.
    /// </summary>
    public static class GroundSettle
    {
        /// <summary>Seconds a craft on the ground is left after its unpack before a warp may pack it again.</summary>
        public const float MinSinceUnpackS = 10f;
        /// <summary>A craft unpacked this long ago and still now counts as at rest at once (no watching needed).</summary>
        public const float LongSettledS = 30f;
        /// <summary>Otherwise it must stay under StillSpeed for this long.</summary>
        public const float StillForS = 3f;
        public const double StillSpeed = 0.1;
        /// <summary>The longest a warp waits; a crewed craft still moving then refuses the warp (anyway=true warps all the same).</summary>
        // (inside one request of the MCP script: a call blocks 30 s at most, then the script asks again)
        public const float MaxWaitS = 25f;

        static readonly Dictionary<Guid, float> unpackedAt = new Dictionary<Guid, float>();
        static Listener listener;

        // KSP's GameEvents dereference the delegate's target, so handlers must be instance methods.
        sealed class Listener
        {
            public void OnOffRails(Vessel v) { if (v != null) unpackedAt[v.id] = Time.realtimeSinceStartup; }
        }

        public static void Hook()
        {
            if (listener != null) return;
            listener = new Listener();
            GameEvents.onVesselGoOffRails.Add(listener.OnOffRails);
        }

        public static void Unhook()
        {
            if (listener == null) return;
            GameEvents.onVesselGoOffRails.Remove(listener.OnOffRails);
            listener = null;
        }

#if DEV
        /// <summary>
        /// Dev probe (R4-337): for every loaded craft, how far each part's stored offset (orgPos, orgRot: what a craft on rails and
        /// LunaMultiplayer's positioner place parts by) is from where the part really is, relative to the craft's own transform.
        /// </summary>
        public static string DevOrgProbe(string _)
        {
            var sb = new System.Text.StringBuilder();
            foreach (Vessel v in FlightGlobals.Vessels)
            {
                if (v == null || !v.loaded || v.parts == null || v.parts.Count == 0) continue;
                Transform t = v.transform;
                double worstPos = 0, worstRot = 0; string worstPart = "";
                foreach (Part p in v.parts)
                {
                    Vector3 actualPos = Quaternion.Inverse(t.rotation) * (p.transform.position - t.position);
                    Quaternion actualRot = Quaternion.Inverse(t.rotation) * p.transform.rotation;
                    double dp = (actualPos - p.orgPos).magnitude, dr = Quaternion.Angle(actualRot, p.orgRot);
                    if (dp > worstPos) { worstPos = dp; worstPart = p.partInfo != null ? p.partInfo.name : p.name; }
                    if (dr > worstRot) worstRot = dr;
                }
                sb.Append(v.GetDisplayName() + ": " + v.parts.Count + " parts, packed=" + v.packed + ", root=" + (v.rootPart != null && v.rootPart.partInfo != null ? v.rootPart.partInfo.name : "?")
                    + ", root at transform=" + (v.rootPart != null && v.rootPart.transform == t) + ", worst offset error " + Math.Round(worstPos, 3) + " m (" + worstPart + "), "
                    + Math.Round(worstRot, 2) + " deg\n");
            }
            return sb.ToString();
        }
#endif

        static bool OnGround(Vessel x) => x.LandedOrSplashed || x.situation == Vessel.Situations.PRELAUNCH
            || (x.heightFromTerrain >= 0f && x.heightFromTerrain < 3f && x.srfSpeed < 3.0);

        /// <summary>
        /// Waits until every loaded, unpacked craft on the ground is at rest: unpacked at least MinSinceUnpackS ago and either
        /// unpacked over LongSettledS ago and still now, or seen still for StillForS; at most MaxWaitS. result[0]: what it waited
        /// for (null: nothing to wait for); result[1]: a refusal (a crewed craft still moving at the end, unless anyway).
        /// </summary>
        public static IEnumerator Wait(bool anyway, string[] result)
        {
            float start = Time.realtimeSinceStartup;
            var stillSince = new Dictionary<Guid, float>();
            while (true)
            {
                float now = Time.realtimeSinceStartup;
                var waiting = new List<Vessel>();
                if (FlightGlobals.Vessels != null)
                {
                    foreach (Vessel x in FlightGlobals.Vessels)
                    {
                        if (x == null || !x.loaded || x.packed || !OnGround(x)) continue;
                        bool stillNow = x.srfSpeed < StillSpeed;
                        if (stillNow) { if (!stillSince.ContainsKey(x.id)) stillSince[x.id] = now; }
                        else stillSince.Remove(x.id);
                        float since = unpackedAt.TryGetValue(x.id, out float at) ? now - at : float.MaxValue;
                        bool atRest = since >= MinSinceUnpackS && stillNow
                                      && (since >= LongSettledS || (stillSince.TryGetValue(x.id, out float s) && now - s >= StillForS));
                        if (!atRest) waiting.Add(x);
                    }
                }
                if (waiting.Count == 0)
                {
                    if (now - start > 0.6f)
                        result[0] = "waited " + Math.Round(now - start, 1) + " s for the craft on the ground to come to rest after their unpack before packing them for the warp";
                    yield break;
                }
                if (now - start >= MaxWaitS)
                {
                    string names = string.Join(", ", waiting.Select(w => w.GetDisplayName() + " (" + Math.Round(w.srfSpeed, 2) + " m/s"
                        + (w.GetCrewCount() > 0 ? ", " + w.GetCrewCount() + " aboard" : "") + ")").ToArray());
                    if (!anyway && waiting.Any(w => w.GetCrewCount() > 0))
                        result[1] = "warp refused, nothing done: a crewed craft on the ground is still moving " + MaxWaitS + " s after the warp was asked for: "
                                    + names + ". A warp would pack it with that motion, and the game can destroy a craft whose path on rails runs through the ground."
                                    + " Wait until it rests (ksp_wait seconds=30), or warp with anyway=true.";
                    else
                        result[0] = "warped after waiting " + MaxWaitS + " s with craft on the ground still moving: " + names;
                    yield break;
                }
                yield return new WaitSec(0.5f);
            }
        }
    }
}
