using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace AIBridge.Api
{
    // FORK: cs70 (r4) phase 2 (design R13) -- safety alarms from the time keeper's game. Stock KSP has no life support: the danger in a
    // long warp is a crewed craft on rails whose path enters the air or meets the ground, which KSP destroys, crew and all, whoever owns
    // it and whether they are online or not. The keeper's game (the Master: it has every craft) looks along the present orbit of each
    // crewed craft nobody is flying every 20 s and sets a shared alarm 5 minutes before the danger, so every warp, the keeper's skip included, stops in time for
    // its player to act. The alarm moves when the path changes and goes when it is safe (or the craft is gone, landed or uncrewed).
    public static partial class Multiplayer
    {
        const float SafetyEveryS = 20f;
        const double SafetyLeadS = 300;           // the alarm this long before the air or the ground
        const double SafetyLookS = 30 * 21600;    // how far ahead a path is looked at: 30 Kerbin days (an open orbit's patch end first)
        const string SafetyPrefix = "safety: ";
        static float safetyNext;

        sealed class SafetyWatch
        {
            public string Name, Craft, Body, What;
            public int Crew;
            public double EventUT, AlarmUT;
        }
        static readonly Dictionary<string, SafetyWatch> safety = new Dictionary<string, SafetyWatch>();

        static bool ThisGameKeepsTime => !string.IsNullOrEmpty(warpKeeper) && warpKeeper == MyName();

        static void SafetyTick()
        {
            float real = Time.realtimeSinceStartup;
            if (real < safetyNext) return;
            safetyNext = real + SafetyEveryS;
            if (!gateHasAlarms || !ThisGameKeepsTime || Role() == "spectator" || FlightGlobals.Vessels == null || Planetarium.fetch == null) return;
            GameScenes scene = HighLogic.LoadedScene;
            if (scene != GameScenes.SPACECENTER && scene != GameScenes.TRACKSTATION && scene != GameScenes.FLIGHT) return;
            double now = Planetarium.GetUniversalTime();
            var found = new Dictionary<string, SafetyWatch>();
            try
            {
                foreach (Vessel v in FlightGlobals.Vessels)
                {
                    SafetyWatch w = SafetyLook(v, now);
                    if (w != null) found[w.Name] = w;
                }
            }
            catch (Exception ex) { BridgeHost.LogWarn("safety alarms: " + ex.Message); return; }

            // (gone: the path is safe, or the craft is landed, recovered, destroyed or without crew; also one left from before a restart)
            string me = MyName();
            var drop = new List<string>();
            foreach (string n in safety.Keys) if (!found.ContainsKey(n)) drop.Add(n);
            foreach (object al in gateAlarms)
                if (al is JObj j && (j["owner"] as string) == me && j["name"] is string an && an.StartsWith(SafetyPrefix, StringComparison.Ordinal) && !found.ContainsKey(an) && !drop.Contains(an))
                    drop.Add(an);
            foreach (string n in drop)
            {
                safety.Remove(n);
                if (Listed(n)) alarmOutbox.Add("/alarm off " + n);
                BridgeHost.Log("safety alarms: '" + n + "' off (its path is safe now, or the craft is gone)");
            }

            foreach (SafetyWatch w in found.Values)
            {
                // (the same danger as before, within a minute: nothing new, also once its alarm has passed)
                if (safety.TryGetValue(w.Name, out SafetyWatch had) && Math.Abs(had.EventUT - w.EventUT) < 60) continue;
                double alarm = Math.Max(w.EventUT - SafetyLeadS, now + 90);
                if (alarm >= w.EventUT - 5) { safety[w.Name] = w; w.AlarmUT = double.NaN; continue; }   // (too close for an alarm to help)
                w.AlarmUT = alarm;
                safety[w.Name] = w;
                double onServer = ListedUT(w.Name);
                if (!double.IsNaN(onServer) && Math.Abs(onServer - alarm) < 30) continue;   // (already there, from before a restart)
                alarmOutbox.Add("/alarm " + alarm.ToString("0", CultureInfo.InvariantCulture) + " " + w.Name);
                alarmOutbox.Add("Safety alarm: '" + w.Craft + "' (" + w.Crew + " crew) " + w.What + " at UT " + Math.Round(w.EventUT) + ", in "
                    + KSPUtil.PrintTimeCompact(Math.Max(0, w.EventUT - now), false) + ": every warp stops before it. Its player: change its path, or bring it down on purpose; the alarm goes once the path is safe.");
                BridgeHost.Log("safety alarms: '" + w.Name + "' at UT " + Math.Round(alarm) + ": '" + w.Craft + "' " + w.What + " at UT " + Math.Round(w.EventUT));
            }
        }

        /// <summary>The danger on a crewed craft's present path (null: none, or not a crewed craft in flight).</summary>
        static SafetyWatch SafetyLook(Vessel v, double now)
        {
            if (v == null || v.orbit == null || v.mainBody == null) return null;
            if (v.vesselType == VesselType.Debris || v.vesselType == VesselType.SpaceObject || v.vesselType == VesselType.Flag || v.vesselType == VesselType.Unknown) return null;
            if (v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH || v.situation == Vessel.Situations.LANDED || v.situation == Vessel.Situations.SPLASHED) return null;
            int crew = v.loaded ? v.GetCrewCount() : v.protoVessel != null ? v.protoVessel.GetVesselCrew().Count : 0;
            if (crew <= 0) return null;
            // (one a player is flying is theirs to watch: its own game holds the warps for the air and the ground, phase 3; a planned
            // return would otherwise pause every warp 5 min before its own entry)
            if (ControlOwner(v) != null) return null;
            Orbit o = v.orbit;
            CelestialBody b = o.referenceBody;
            // (in the air already: flown by its player, held by the flight holds; nothing an alarm adds)
            if (b.atmosphere && o.getRelativePositionAtUT(now).magnitude <= b.Radius + b.atmosphereDepth) return null;
            double to = now + Math.Min(SafetyLookS, o.eccentricity < 1 ? o.period + 1 : SafetyLookS);
            if (o.patchEndTransition != Orbit.PatchTransitionType.FINAL && o.patchEndTransition != Orbit.PatchTransitionType.INITIAL && o.EndUT > now && o.EndUT < to) to = o.EndUT;
            double when;
            string what;
            if (b.atmosphere)
            {
                when = DownTo(o, b.Radius + b.atmosphereDepth, now, to);
                what = "enters " + AIBridge.Api.Places.Name(b) + "'s air";
            }
            else
            {
                when = double.NaN;
                try { when = Pilot.WarpWatch.ImpactUT(o, now, to, out double _, out double _, out double _); }
                catch { when = double.NaN; }
                // (the terrain not readable in this scene: the highest ground of the body instead, which comes first)
                if (double.IsNaN(when) && o.PeR < b.Radius + Pilot.WarpWatch.MaxTerrain(b)) when = DownTo(o, b.Radius + Pilot.WarpWatch.MaxTerrain(b), now, to);
                what = "meets the ground on " + AIBridge.Api.Places.Name(b);
            }
            if (double.IsNaN(when) || when > to) return null;
            string craft = (v.vesselName ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (craft.Length == 0) craft = "craft";
            if (craft.Length > 50) craft = craft.Substring(0, 50);
            return new SafetyWatch { Name = SafetyPrefix + craft + " [" + v.id.ToString("N").Substring(0, 4) + "]", Craft = craft, Body = AIBridge.Api.Places.Name(b), What = what, Crew = crew, EventUT = when };
        }

        /// <summary>The first UT in [from, to] at which the orbit comes down to radius r (NaN: it does not), from the time since periapsis:
        /// the way in to the next periapsis is the only part where the radius falls, so the crossing is found by halving there.</summary>
        static double DownTo(Orbit o, double r, double from, double to)
        {
            if (o.PeR >= r) return double.NaN;
            if (o.getRelativePositionAtUT(from).magnitude <= r) return from;
            double start = from, pe;
            double obt = o.getObtAtUT(from);
            if (o.eccentricity < 1)
            {
                double p = o.period;
                obt = ((obt % p) + p) % p;
                pe = from + (p - obt);
                if (obt < p / 2) start = from + (p / 2 - obt);   // (on the way out: from the apoapsis)
            }
            else
            {
                if (obt >= 0) return double.NaN;   // (past the periapsis of an open orbit: it only climbs)
                pe = from - obt;
            }
            if (start > to) return double.NaN;
            double lo = start, hi = pe;
            if (o.getRelativePositionAtUT(lo).magnitude <= r) return lo;
            for (int n = 0; n < 60; n++)
            {
                double mid = (lo + hi) / 2.0;
                if (o.getRelativePositionAtUT(mid).magnitude > r) lo = mid; else hi = mid;
            }
            return hi <= to ? hi : double.NaN;
        }

        /// <summary>FORK: R4-314 (r4) -- DownTo for the pre-jump check (WarpCheck).</summary>
        internal static double DownToUT(Orbit o, double r, double from, double to) => DownTo(o, r, from, to);

        static bool Listed(string name) => !double.IsNaN(ListedUT(name));

        /// <summary>The UT of this game's alarm by that name in LMP's copy of the gate (NaN: none).</summary>
        static double ListedUT(string name)
        {
            string me = MyName();
            foreach (object al in gateAlarms)
                if (al is JObj j && (j["owner"] as string) == me && string.Equals(j["name"] as string, name, StringComparison.OrdinalIgnoreCase) && j["ut"] is double ut) return ut;
            return double.NaN;
        }

        /// <summary>The keeper game's safety watch for the status (null: not the keeper, or nothing watched).</summary>
        static JObj SafetyStatus()
        {
            if (!ThisGameKeepsTime || safety.Count == 0) return null;
            var list = new List<object>();
            foreach (SafetyWatch w in safety.Values)
                list.Add(new JObj().Add("craft", w.Craft).Add("crew", w.Crew).Add("danger", w.What).Add("at_ut", Math.Round(w.EventUT))
                    .Add("alarm", double.IsNaN(w.AlarmUT) ? "none (too close for one)" : (object)Math.Round(w.AlarmUT)).Add("name", w.Name));
            return new JObj().Add("watched", list).Add("note", "This game keeps the time: it sets a shared alarm " + Math.Round(SafetyLeadS / 60) + " min before the path of a crewed craft nobody is flying enters the air or meets the ground, and removes it once the path is safe or a player takes the craft.");
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - 1.0.0: cs70 (r4) phase 2 (design R13): the time keeper's safety alarms for crewed
//                     craft whose path enters the air or meets the ground.
//-------------------------------------------------------------------------------------/
