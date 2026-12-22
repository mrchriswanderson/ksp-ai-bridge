//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/VesselLosses.cs
// Version: 1.0.0
// Changed: 2026-12-08 06:15:36 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   R4-37 (r4): the craft destroyed lately, for ksp_vessels include_debris=true. A destroyed
//   craft is gone from the game's list, and the flight log tells only the craft flown, so a
//   spent stage that fell on the pad left no trace an AI could read. The game destroys a
//   craft through Vessel.Die, which fires onVesselWillDestroy: when its root part dies (a
//   crash, overheating, an explosion), or when it is left on rails in the air above 1 kPa
//   out of physics range, or under the ground (Vessel.CheckKill). Die is also how a kerbal
//   boarding, a recovery, a flag or a ground experiment picked up, or an asteroid expiring
//   leave the game; those are not counted (a kerbal or a ground part only with a cause or a
//   dead crew; a recovery or a termination, told by its own events, before or after the
//   Die). Why comes from the crash and overheat events of the seconds before (their origin
//   part's craft), or the craft's state at the Die. The last 10, in memory for this run of
//   the game, left out after a revert or quickload took the clock back before them, and
//   cleared when another save is loaded. A component on the bridge's object
//   (NavApi.Register), so a hot-swap's teardown unhooks it.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>R4-37: the craft destroyed lately (name, id, game time, why), for the vessels list.</summary>
    public sealed class VesselLosses : MonoBehaviour
    {
        const int Keep = 10;
        const float CauseForS = 5f;   // (real seconds a crash or overheat stays the likely cause of a Die)

        sealed class Loss { public Guid Id; public uint PersistentId; public string Name, Why; public double UT; }
        sealed class Cause { public string Why; public float At; }

        static readonly List<Loss> losses = new List<Loss>();
        static string lossesSave;
        readonly Dictionary<Guid, Cause> causes = new Dictionary<Guid, Cause>();
        readonly Dictionary<Guid, float> leaving = new Dictionary<Guid, float>();   // (recovered or terminated: real time)

        void Awake()
        {
            GameEvents.onVesselWillDestroy.Add(OnWillDestroy);
            GameEvents.onCrash.Add(OnCrash);
            GameEvents.onCrashSplashdown.Add(OnCrash);
            GameEvents.onOverheat.Add(OnOverheat);
            GameEvents.onVesselRecovered.Add(OnRecovered);
            GameEvents.OnVesselRecoveryRequested.Add(OnRecoveryRequested);
            GameEvents.onVesselTerminated.Add(OnTerminated);
        }

        void OnDestroy()
        {
            GameEvents.onVesselWillDestroy.Remove(OnWillDestroy);
            GameEvents.onCrash.Remove(OnCrash);
            GameEvents.onCrashSplashdown.Remove(OnCrash);
            GameEvents.onOverheat.Remove(OnOverheat);
            GameEvents.onVesselRecovered.Remove(OnRecovered);
            GameEvents.OnVesselRecoveryRequested.Remove(OnRecoveryRequested);
            GameEvents.onVesselTerminated.Remove(OnTerminated);
        }

        static double Now => Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0;

        void Remember(Part p, string why)
        {
            if (p == null || p.vessel == null) return;
            causes[p.vessel.id] = new Cause { Why = why, At = Time.realtimeSinceStartup };
        }

        void OnCrash(EventReport r)
        {
            if (r?.origin == null) return;
            // (bodies' names come with a grammar tag, "Kerbin^N", as in the flight log)
            string other = string.IsNullOrEmpty(r.other) ? "something" : r.other.Split('^')[0];
            Remember(r.origin, "crashed: " + (r.origin.partInfo != null ? r.origin.partInfo.title : r.origin.name) + " hit " + other);
        }

        void OnOverheat(EventReport r)
        {
            if (r?.origin == null) return;
            Remember(r.origin, "overheated: " + (r.origin.partInfo != null ? r.origin.partInfo.title : r.origin.name));
        }

        void OnRecovered(ProtoVessel pv, bool quick) { if (pv != null) Leaving(pv.vesselID); }
        void OnRecoveryRequested(Vessel v) { if (v != null) Leaving(v.id); }
        void OnTerminated(ProtoVessel pv) { if (pv != null) Leaving(pv.vesselID); }

        /// <summary>A craft recovered or terminated: no loss, whether its Die comes before the event or after it.</summary>
        void Leaving(Guid id)
        {
            float now = Time.realtimeSinceStartup;
            if (leaving.Count > 50)
                foreach (Guid old in new List<Guid>(leaving.Keys)) if (now - leaving[old] > 60f) leaving.Remove(old);
            leaving[id] = now;
            losses.RemoveAll(l => l.Id == id);
            causes.Remove(id);
        }

        void OnWillDestroy(Vessel v)
        {
            try
            {
                // (not skipped while a scene loads: a scene's teardown destroys craft without Die, and a stage left in the air
                // is removed by CheckKill as the next scene starts)
                if (v == null || !HighLogic.LoadedSceneIsGame || HighLogic.CurrentGame == null) return;
                if (leaving.TryGetValue(v.id, out float left) && Time.realtimeSinceStartup - left < 30f) return;
                Cause cause = causes.TryGetValue(v.id, out Cause c) && Time.realtimeSinceStartup - c.At <= CauseForS ? c : null;
                causes.Remove(v.id);
                bool crewLost = false;
                foreach (ProtoCrewMember k in v.GetVesselCrew())
                    if (k != null && (k.rosterStatus == ProtoCrewMember.RosterStatus.Dead || k.rosterStatus == ProtoCrewMember.RosterStatus.Missing)) crewLost = true;
                // (a kerbal boarding, a flag or a ground part picked up, an asteroid expiring: Die without a loss)
                bool quiet = v.isEVA || v.vesselType == VesselType.Flag || v.vesselType == VesselType.SpaceObject
                    || v.vesselType == VesselType.DeployedSciencePart || v.vesselType == VesselType.DeployedScienceController
                    || v.vesselType == VesselType.DeployedGroundPart || v.vesselType == VesselType.DroppedPart;
                if (quiet && cause == null && !crewLost) return;
                string why = cause?.Why;
                if (why == null && v.packed && !v.LandedOrSplashed && v.mainBody != null && v != FlightGlobals.ActiveVessel)
                {
                    double kPa = v.mainBody.GetPressure(v.altitude);
                    if (kPa > 1) why = "on rails in the air (" + Math.Round(kPa, 1) + " kPa), out of physics range: the game removes such a craft";
                }
                if (why == null && crewLost) why = "its crew was lost";
                Note(new Loss { Id = v.id, PersistentId = v.persistentId, Name = v.GetDisplayName(), Why = why, UT = Now });
            }
            catch (Exception ex) { BridgeHost.LogWarn("vessel losses: " + ex.Message); }
        }

        static void Note(Loss loss)
        {
            Forget();
            if (losses.Exists(l => l.Id == loss.Id)) return;
            losses.Add(loss);
            if (losses.Count > Keep) losses.RemoveRange(0, losses.Count - Keep);
        }

        /// <summary>Another save loaded: its losses are not this one's. A revert or a quickload: the losses after the clock now are undone.</summary>
        static void Forget()
        {
            string save = HighLogic.SaveFolder;
            if (save != lossesSave) { losses.Clear(); lossesSave = save; return; }
            double now = Now;
            if (now > 0) losses.RemoveAll(l => l.UT > now + 1);
        }

        /// <summary>The craft destroyed lately, oldest first: name, id, ut and why (where known).</summary>
        public static List<object> List()
        {
            Forget();
            var list = new List<object>();
            foreach (Loss l in losses)
            {
                var o = new JObj().Add("name", l.Name).Add("id", l.PersistentId).Add("ut", Math.Round(l.UT));
                if (!string.IsNullOrEmpty(l.Why)) o.Add("why", l.Why);
                list.Add(o);
            }
            return list;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-08 - 1.0.0: R4-37 (r4), first version: the last 10 craft destroyed, with why where
//                     known, for ksp_vessels include_debris=true.
//-------------------------------------------------------------------------------------/
