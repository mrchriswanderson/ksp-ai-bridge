using System;
using System.Collections.Generic;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-99, R4-171 (r4) -- pattern E of the real-time review: a condition that must hold for for_s game seconds before it
    /// counts. Upstream every until and abort_if counted on one reading: a single 8.28 g reading at a throttle cut (one physics frame's
    /// jolt) fired an abort_if (R4-99). "for_s" beside the conditions of an until or an abort_if (ksp_wait, a plan step, a plan) sets
    /// it; an abort_if on g_force holds 0.25 s unless for_s is given. Any of the conditions holding counts as holding.
    /// </summary>
    public sealed class Hold
    {
        /// <summary>The abort_if hold when g_force is among its conditions and for_s is not given.</summary>
        public const double GForceDefaultS = 0.25;

        public readonly double ForS;
        double since = -1;

        public Hold(double forS) { ForS = Math.Max(0, forS); }

        /// <summary>What held now (null: nothing), counted only once it has held for ForS game seconds without a break.</summary>
        public string Check(string heldNow, double ut)
        {
            if (heldNow == null) { since = -1; return null; }
            if (ForS <= 0) return heldNow;
            if (since < 0 || ut < since) since = ut;
            double held = ut - since;
            return held >= ForS ? heldNow + " (held " + Math.Round(held, 2) + " s)" : null;
        }

        /// <summary>The conditions without for_s, and for_s (fallback when not given). Null stays null.</summary>
        public static Args Split(Args u, out double forS, double fallback = 0)
        {
            forS = fallback;
            if (u == null || !u.Has("for_s")) return u;
            forS = Math.Max(0, Math.Min(3600, u.Num("for_s")));
            var m = new Dictionary<string, object>(u.Map);
            m.Remove("for_s");
            if (m.Count == 0) throw new ApiException("\"for_s\" is how long the conditions beside it must hold before they count: give it with conditions, e.g. {\"g_force_above\": 6, \"for_s\": 0.5}.");
            return new Args(m);
        }

        /// <summary>R4-99: the hold an abort_if gets when for_s is not given: 0.25 s if it is on g_force (also inside "all"), else none.</summary>
        public static double AbortDefault(Args u)
        {
            if (u == null) return 0;
            foreach (KeyValuePair<string, object> kv in u.Map)
            {
                if (kv.Key.StartsWith("g_force", StringComparison.Ordinal)) return GForceDefaultS;
                if (kv.Key == "all" && AbortDefault(new Args(kv.Value)) > 0) return GForceDefaultS;
            }
            return 0;
        }
    }
}
