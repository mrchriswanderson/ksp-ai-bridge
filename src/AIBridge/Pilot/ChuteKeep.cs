using System.Collections.Generic;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: R4-437 (r5) -- the parachutes a landing leaves packed (ksp_land keep_chutes). The landing program opened every packed
    /// parachute on the craft whatever its stage: a return pod that rode docked on a lander through a landing on another world had
    /// its own parachutes opened and cut there, and none left for home. The parts named here are left out wherever the landing
    /// and its predictions look for parachutes: they are not opened, not set to open in thin air, not waited for, and not counted
    /// as drag. The list is set by a landing command (cleared by one that names none) and by a prediction that names it; it holds
    /// flight ids, so it means nothing on another craft.
    /// </summary>
    public static class ChuteKeep
    {
        static readonly HashSet<uint> ids = new HashSet<uint>();

        public static int Count => ids.Count;

        public static void Clear() => ids.Clear();

        public static void Set(IEnumerable<Part> parts)
        {
            ids.Clear();
            foreach (Part p in parts) if (p != null) ids.Add(p.flightID);
        }

        /// <summary>Whether this part's parachute stays packed in a landing.</summary>
        public static bool Is(Part p) => p != null && ids.Count > 0 && ids.Contains(p.flightID);

        /// <summary>A parachute the landing may use: the part has one and is not kept packed.</summary>
        public static bool Usable(Part p) => p != null && p.FindModuleImplementing<ModuleParachute>() != null && !Is(p);

        /// <summary>The kept parachutes on this craft that are still packed.</summary>
        public static List<Part> PackedOn(Vessel v)
        {
            var list = new List<Part>();
            if (v == null || ids.Count == 0) return list;
            foreach (Part p in v.parts)
            {
                if (!Is(p)) continue;
                ModuleParachute c = p.FindModuleImplementing<ModuleParachute>();
                if (c != null && c.deploymentState == ModuleParachute.deploymentStates.STOWED) list.Add(p);
            }
            return list;
        }
    }
}
