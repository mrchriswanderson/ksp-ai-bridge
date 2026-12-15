using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-325 (r4) -- a game was killed by the system for memory (its container's 6 GiB) with 224 craft in the scene, many of
    /// them placed by ksp_sim; nothing had said it was getting close. The game's own memory against the limit it runs under, for
    /// ksp_status, and a warning from three quarters of it on, for the replies of the calls that add craft. The limit is the
    /// container's (cgroup v2 memory.max, or v1 memory.limit_in_bytes) where there is one, else the machine's memory.
    /// </summary>
    public static class MemoryWatch
    {
        static double WarnShare = 0.75;
#if DEV
        /// <summary>Dev probe: set the warning share (0..1) to see the warning; returns the status.</summary>
        public static string DevShare(string arg)
        {
            if (double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out double s)) WarnShare = s;
            return Json.Write(Status());
        }
#endif
        static long limit = -1;
        static float limitReadAt = -1000f;

        /// <summary>The game's own memory in bytes: on Linux its anonymous resident memory (/proc/self/status RssAnon: what the
        /// system counts when it kills for memory; VmRSS where that is missing), else the process's working set; 0 if unknown.</summary>
        public static long UsedBytes() => Read(out long _);

        static long Read(out long swapped)
        {
            swapped = 0;
            try
            {
                if (File.Exists("/proc/self/status"))
                {
                    long anon = -1, rss = -1;
                    foreach (string line in File.ReadAllLines("/proc/self/status"))
                    {
                        if (line.StartsWith("RssAnon:", StringComparison.Ordinal)) anon = Kb(line, 8);
                        else if (line.StartsWith("VmRSS:", StringComparison.Ordinal)) rss = Kb(line, 6);
                        else if (line.StartsWith("VmSwap:", StringComparison.Ordinal)) swapped = Math.Max(0, Kb(line, 7));
                    }
                    if (anon > 0) return anon;
                    if (rss > 0) return rss;
                }
                return System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;
            }
            catch (Exception) { return 0; }
        }

        static long Kb(string line, int skip)
        {
            string[] p = line.Substring(skip).Trim().Split(' ');
            return long.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long kb) ? kb * 1024 : -1;
        }

        /// <summary>The memory the game may use in bytes: its container's limit, else the machine's memory; 0 if unknown. Read once a minute.</summary>
        public static long LimitBytes(out string what)
        {
            what = limitWhat;
            if (limit >= 0 && Time.realtimeSinceStartup - limitReadAt < 60f) return limit;
            limitReadAt = Time.realtimeSinceStartup;
            limit = 0;
            limitWhat = "the machine's memory";
            foreach (string f in new[] { "/sys/fs/cgroup/memory.max", "/sys/fs/cgroup/memory/memory.limit_in_bytes" })
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    string s = File.ReadAllText(f).Trim();
                    // v1 says "no limit" with a huge number; v2 with "max"
                    if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long b) && b > 0 && b < (1L << 50)) { limit = b; limitWhat = "the container's limit"; break; }
                }
                catch (Exception) { }
            }
            if (limit == 0 && SystemInfo.systemMemorySize > 0) limit = (long)SystemInfo.systemMemorySize * 1024 * 1024;
            what = limitWhat;
            return limit;
        }
        static string limitWhat = "the machine's memory";

        /// <summary>For ksp_status: used and limit in GiB, the share, the craft in the game and in the scene; a warning from 75 % on.</summary>
        public static JObj Status()
        {
            long used = Read(out long swapped);
            if (used <= 0) return null;
            long lim = LimitBytes(out string what);
            var o = new JObj().Add("used_gib", Gib(used));
            if (swapped > 0) o.Add("swapped_out_gib", Gib(swapped));  // more than the limit, pushed to disk: slow
            if (lim > 0) o.Add("limit_gib", Gib(lim)).Add("limit_is", what).Add("used_pct", Math.Round(100.0 * used / lim));
            if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ready) o.Add("craft_in_game", FlightGlobals.Vessels.Count).Add("craft_loaded", FlightGlobals.VesselsLoaded.Count);
            string w = Warning(used, lim, what);
            if (w != null) o.Add("warning", w);
            return o;
        }

        /// <summary>A warning when the game uses 75 % or more of what it may, else null.</summary>
        public static string Warning()
        {
            long used = UsedBytes();
            long lim = LimitBytes(out string what);
            return Warning(used, lim, what);
        }

        static string Warning(long used, long lim, string what)
        {
            if (used <= 0 || lim <= 0 || used < lim * WarnShare) return null;
            int craft = HighLogic.LoadedSceneIsGame && FlightGlobals.Vessels != null ? FlightGlobals.Vessels.Count : 0;
            return "the game uses " + Gib(used) + " GiB of " + Gib(lim) + " GiB (" + what + ", " + Math.Round(100.0 * used / lim) + " %): at the limit the system kills it, unsaved work lost"
                + (craft > 0 ? "; " + craft + " craft in the game" : "") + ". Remove craft no longer needed (ksp_vessels action=terminate: placed and spawned test craft, debris), "
                + "then save and load the game again to give the memory back";
        }

        static double Gib(long b) => Math.Round(b / 1073741824.0, 2);
    }
}
