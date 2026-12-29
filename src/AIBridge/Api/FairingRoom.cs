//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/FairingRoom.cs
// Version: 1.0.0
// Changed: 2026-12-29 03:24:46 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   A solar panel, antenna or radiator that sits LOW inside a fairing, said at the build.
//   A rule of thumb from flights, not from the game's code: folded large solar panels
//   0.81 m above a fairing's base were found broken after the shell was let go in most
//   climbs (under a narrow shell and under a wide one, with the fairing in a stage of its
//   own, in vacuum); the same panels 1.41 m above the base came through three climbs of
//   three whole, and panels 5.6 to 6.0 m above the base in four other designs never broke.
//   The distance to the shell's wall did not tell the two apart (the whole ones sat nearer
//   the wall). So: a deployable part inside a fairing's shell less than LowM above the
//   fairing's base gets a warning, with its height. Why the low ones break is not known.
//   FORK: R4-423 (r5)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Deployable parts that sit low inside a fairing's shell.</summary>
    public static class FairingRoom
    {
        /// <summary>Under this height above the fairing's base (m) a deployable part is told: 1.41 m held, 0.81 m broke.</summary>
        const float LowM = 1.4f;

        public static List<string> Warnings(IList<Part> parts, Func<Part, string> idOf = null)
        {
            var w = new List<string>();
            if (parts == null) return w;
            string Name(Part p) { string id = idOf != null ? idOf(p) : null; return id != null ? "'" + id + "' (" + p.partInfo.title + ")" : p.partInfo.title; }
            foreach (Part f in parts)
            {
                if (f == null) continue;
                ModuleProceduralFairing shell = f.FindModuleImplementing<ModuleProceduralFairing>();
                if (shell == null || shell.xSections == null || shell.xSections.Count < 2) continue;
                float top = 0f;
                foreach (ProceduralFairings.FairingXSection x in shell.xSections) if (x.h > top) top = x.h;
                // (heights are told from the fairing part's own position, as the tested figures were read from the craft files; the
                // shell's cross-sections are measured from its pivot, a little above that)
                Vector3 up = f.transform.up, at = f.transform.position;
                float pivotUp = Vector3.Dot(f.transform.TransformPoint(shell.pivot) - at, up);
                var low = new List<string>();
                foreach (Part q in parts)
                {
                    if (q == null || q == f || q.partInfo == null || q.FindModuleImplementing<ModuleDeployablePart>() == null) continue;
                    Vector3 rel = q.transform.position - at;
                    float h = Vector3.Dot(rel, up), r = (rel - up * h).magnitude;
                    if (h <= 0f || h - pivotUp >= top || h >= LowM) continue;
                    if (r > RadiusAt(shell, Mathf.Max(0f, h - pivotUp))) continue;   // outside the shell
                    low.Add(Name(q) + " " + Math.Round(h, 2) + " m above its base");
                }
                if (low.Count == 0) continue;
                w.Add("Low inside the fairing " + Name(f) + ": " + string.Join("; ", low.ToArray()) + ". A rule of thumb from flights, not a certainty: folded panels this low (0.81 m) were found broken after the shell was let go "
                    + "in most climbs, and the same panels 1.41 m above the base were whole in three of three; panels well up in the shell (5 m and more) never broke. Move them to " + LowM
                    + " m or more above the fairing's base, or outside the shell, and read each one right after the fairing goes.");
            }
            return w;
        }

        /// <summary>The shell's radius at a height above its base, between the cross-sections.</summary>
        static float RadiusAt(ModuleProceduralFairing shell, float h)
        {
            ProceduralFairings.FairingXSection below = null, above = null;
            foreach (ProceduralFairings.FairingXSection x in shell.xSections)
            {
                if (x.h <= h && (below == null || x.h > below.h)) below = x;
                if (x.h >= h && (above == null || x.h < above.h)) above = x;
            }
            if (below == null) return above != null ? above.r : 0f;
            if (above == null || above.h <= below.h) return below.r;
            return below.r + (above.r - below.r) * (h - below.h) / (above.h - below.h);
        }
    }
}
// Change log:
// 2026-12-29 - 1.0.0: R4-423 (r5): new.
//-------------------------------------------------------------------------------------/
