//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/SimulationSpawn.cs
// Version: 1.0.0
// Changed: 2026-12-10 05:09:36 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs67 Release 2 (r4): Simulation mode (SimulationApi, a partial class): craft from
//   elsewhere, added to the game as new craft.
//     spawn       a craft saved in the VAB or SPH, added as a NEW craft, the craft flown left
//                 as it is (unless switch=true). Built as other mods spawn craft: the craft
//                 file loaded (ShipConstruct.LoadShip), each part given a new flight id and
//                 the new mission and launch ids (as ShipConstruction.AssembleForLaunch gives
//                 them), the crew put in by the launch's own rule (VesselCrewManifest
//                 .AssignCrewToVessel), each part written as a craft in flight stores it
//                 (ProtoPartSnapshot on a stand-in ProtoVessel and Vessel, storePartRefs,
//                 Save), the stand-in parts destroyed; then ProtoVessel.CreateVesselNode with
//                 the orbit wanted and Game.AddVessel (a ProtoVessel loaded into the game).
//                 In an orbit (the arguments of place where=orbit) or near another craft
//                 (place where=near); landed or in flight it is parked in a high orbit of
//                 that body, made the craft flown and placed as the craft flown is
//                 (PlaceLanded, PlaceInFlight). drop_stages_to leaves the dropped parts out
//                 of the new craft; activate_engines once it is flown.
//   FORK: cs67 (r4)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AIBridge.Pilot;
using KSP.Localization;
using UnityEngine;

namespace AIBridge.Api
{
    public static partial class SimulationApi
    {
        // ------------------------------------------------------------------ spawn

        static IEnumerator SpawnCmd(Call c)
        {
            Args a = c.Args;
            RequireOn("Spawning a craft");
            Vessel active = FlightApi.Active();
            RequireIdle();
            if (FlightDriver.Pause) throw new ApiException(Paused);
            string craft = a.Str("craft");
            if (string.IsNullOrEmpty(craft)) throw new ApiException("Give craft: a craft saved in the VAB or SPH, by name (ksp_craft list).");
            string path = EditorApi.CraftFile(craft, out EditorFacility _);
            ConfigNode craftNode = ConfigNode.Load(path);
            if (craftNode == null) throw new ApiException("Could not read the craft file '" + Path.GetFileName(path) + "'.");
            string problem = "";
            if (!ShipConstruction.AllPartsFound(craftNode, ref problem)) throw new ApiException("The craft uses parts that are not installed: " + problem);
            string where = (a.Str("where") ?? (a.Has("near") ? "near" : "orbit")).Trim().ToLowerInvariant();
            if (where != "orbit" && where != "near" && where != "landed" && where != "flight") throw new ApiException("where is orbit (default), near, landed or flight.");
            Vessel target = where == "near" ? NearTarget(a, null) : null;
            bool besideOnGround = target != null && (target.LandedOrSplashed || target.situation == Vessel.Situations.PRELAUNCH);
            // (the game's Set Position moves the craft flown: on the ground or in flight the new craft has to be flown)
            bool placeFlown = where == "landed" || where == "flight" || besideOnGround;
            bool flyIt = a.Bool("switch") || placeFlown;
            bool light = a.Bool("activate_engines");
            if (light && !flyIt) throw new ApiException("activate_engines lights the engines of the craft you fly: give switch=true with it, or light them once you fly it (ksp_sim action=stages activate_engines=true).");
            int dropTo = a.Has("drop_stages_to") ? a.Int("drop_stages_to", -1) : -1;
            if (a.Has("drop_stages_to") && dropTo < 0) throw new ApiException("drop_stages_to is a stage number, 0 or more (stages count down: the highest fires first).");
            Vector3 size = ShipConstruction.CalculateCraftSize(ShipConstruction.LoadTemplate(path));
            double reach = Math.Max(1.0, 0.5 * size.magnitude);
            VesselCrewManifest manifest = EditorApi.LaunchCrew(a.Raw("crew"), craftNode, out List<object> aboard, out string hired);
            string shipName = a.Has("name") ? a.Str("name").Trim() : Localizer.Format(craftNode.GetValue("ship") ?? Path.GetFileNameWithoutExtension(path));
            if (shipName.Length == 0) shipName = Path.GetFileNameWithoutExtension(path);

            yield return StopWarp();
            double ut = Planetarium.GetUniversalTime();
            Orbit orbit;
            CelestialBody body;
            string placeWords;
            JObj asked = null, beside = null;
            if (where == "orbit")
            {
                OrbitAsked(a, active, null, ut, out body, out double sma, out double ecc, out double inc, out double lan, out double argPe, out double mean, out string like);
                orbit = new Orbit(inc, ecc, sma, lan, argPe, mean, ut, body);
                placeWords = "in " + OrbitWords(body, sma, ecc) + (like != null ? ", the orbit of '" + like + "'" : "");
            }
            else if (target != null && !besideOnGround)
            {
                NearCheck(a, reach, target);
                NearState(a, target, ut, out Vector3d r, out Vector3d vel, out asked, out string near);
                body = target.orbit.referenceBody;
                orbit = new Orbit();
                orbit.UpdateFromStateVectors(r, vel, body, ut);
                if (!(orbit.eccentricity < 1.0)) throw new ApiException("That relative speed would put the craft on an escape path: give a smaller rel_speed.");
                placeWords = near + " '" + target.GetDisplayName() + "'";
            }
            else
            {
                if (besideOnGround) beside = NearGround(a, reach, target);
                body = besideOnGround ? target.mainBody : BodyArg(a, active);
                if (where != "flight" && (!body.hasSolidSurface || body.pqsController == null)) throw new ApiException(Places.Name(body) + " has no ground to stand on.");
                if (!besideOnGround && (!a.Has("lat") || !a.Has("lon"))) throw new ApiException("Give lat and lon (degrees) for where=" + where + ".");
                orbit = Parking(body, active, ut);
                placeWords = "parked in " + OrbitWords(body, orbit.semiMajorAxis, 0.0) + ", to be placed " + (where == "flight" ? "in flight" : "landed") + " once it is flown";
            }
            // (nothing loaded may stand where it appears)
            Vector3d at = body.position + orbit.getRelativePositionAtUT(ut).xzy;
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
                if (o != null && o != target && (o.CoMD - at).magnitude < Reach(o) + reach + 2.0)
                    throw new ApiException("The new craft would appear against '" + o.GetDisplayName() + "' (" + F((o.CoMD - at).magnitude, 0) + " m from it): choose another place.");
            bool nearFlown = (active.CoMD - at).magnitude < 2000.0;
            if (flyIt && !nearFlown)
            {
                // (flying a craft out of reach means saving and loading the flight on it: the game must be willing to save now)
                yield return GameApi.WaitClearToSave();
                ClearToSaveStatus clear = FlightGlobals.ClearToSave();
                if (clear != ClearToSaveStatus.CLEAR)
                    throw new ApiException("The new craft has to be flown, and the game will not save and switch craft right now (" + clear + "): be landed or in a steady orbit with the engines off, or spawn it without switch, where=orbit or near.");
            }

            // ---- the new craft, built from the craft file
            var ship = new ShipConstruct();
            if (!ship.LoadShip(craftNode))
            {
                foreach (Part p in ship.parts) if (p != null) UnityEngine.Object.Destroy(p.gameObject);
                throw new ApiException("The game could not load the craft file '" + Path.GetFileName(path) + "'.");
            }
            var crewAboard = new List<ProtoCrewMember>();
            var crewParts = new List<Part>();
            ConfigNode[] partNodes = null;
            uint missionId = 0;
            int stageNow = 0, left = 0;
            string leftWords = null;
            VesselType type = VesselType.Ship;
            try
            {
                Part root = ship.parts[0].localRoot;
                missionId = (uint)Guid.NewGuid().GetHashCode();
                if (missionId == 0) missionId = 1;
                uint launchId = HighLogic.CurrentGame.launchID++;
                string flag = string.IsNullOrEmpty(HighLogic.CurrentGame.flagURL) ? "Squad/Flags/default" : HighLogic.CurrentGame.flagURL;
                // (the ids a launch gives, ShipConstruction.AssembleForLaunch)
                foreach (Part p in ship.parts)
                {
                    p.flightID = ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState);
                    p.missionID = missionId;
                    p.launchID = launchId;
                    p.flagURL = flag;
                    if (!(p.temperature > 4.0)) p.temperature = 290.0;
                }
                if (aboard.Count > 0) manifest.AssignCrewToVessel(ship);
                foreach (Part p in ship.parts) foreach (ProtoCrewMember k in p.protoModuleCrew) { crewAboard.Add(k); crewParts.Add(p); }
                var keep = new List<Part>(ship.parts);
                if (dropTo >= 0)
                {
                    Dictionary<Part, int> drop = DropStageOf(ship.parts, root);
                    List<Part> gone = keep.FindAll(p => drop[p] >= dropTo);
                    foreach (Part p in gone)
                        if (p.protoModuleCrew.Count > 0) throw new ApiException("Kerbals would sit in a part drop_stages_to leaves out (the " + p.partInfo.title + "): crew other seats, or drop fewer stages.");
                    var goneSet = new HashSet<Part>(gone);
                    // (a decoupler kept that lets go of a part left out counts as fired)
                    foreach (Part p in keep)
                    {
                        if (goneSet.Contains(p) || p.inverseStage < dropTo) continue;
                        foreach (PartModule m in p.Modules)
                        {
                            if (!(m is ModuleDecouplerBase dec) || dec.isDecoupled || !dec.StagingEnabled()) continue;
                            AttachNode node = dec.explosiveNodeID == "srf" ? p.srfAttachNode : p.FindAttachNode(dec.explosiveNodeID);
                            if (dec.isOmniDecoupler || (node != null && node.attachedPart != null && goneSet.Contains(node.attachedPart))) dec.isDecoupled = true;
                        }
                    }
                    keep.RemoveAll(p => goneSet.Contains(p));
                    left = gone.Count;
                    if (left > 0) leftWords = Counted(gone);
                }
                keep.Remove(root);
                keep.Insert(0, root);
                int highest = -1;
                foreach (Part p in keep) highest = Math.Max(highest, p.inverseStage);
                stageNow = dropTo >= 0 ? dropTo : highest + 1;
                type = root.vesselType == VesselType.Debris || root.vesselType == VesselType.Unknown || root.vesselType == VesselType.SpaceObject ? VesselType.Ship : root.vesselType;
                // (each part written as a craft in flight stores it; the snapshots look up their neighbours in a stand-in craft)
                var holder = new ProtoVessel(new ConfigNode(), null);
                var standIn = new Vessel();
                standIn.parts = keep;
                holder.vesselRef = standIn;
                foreach (Part p in keep) holder.protoPartSnapshots.Add(new ProtoPartSnapshot(p, holder));
                foreach (ProtoPartSnapshot snap in holder.protoPartSnapshots) snap.storePartRefs();
                partNodes = new ConfigNode[keep.Count];
                var used = new HashSet<uint>();
                for (int i = 0; i < keep.Count; i++)
                {
                    var node = new ConfigNode("PART");
                    holder.protoPartSnapshots[i].Save(node);
                    uint pid;
                    do { pid = FlightGlobals.GetUniquepersistentId(); } while (!used.Add(pid));
                    node.SetValue("persistentId", pid.ToString(CultureInfo.InvariantCulture), true);
                    partNodes[i] = node;
                }
            }
            finally
            {
                for (int i = 0; i < crewAboard.Count; i++)
                {
                    try { crewAboard[i].UnregisterExperienceTraits(crewParts[i]); } catch (Exception) { }
                    if (partNodes == null) crewAboard[i].rosterStatus = ProtoCrewMember.RosterStatus.Available;
                }
                foreach (Part p in ship.parts) if (p != null) UnityEngine.Object.Destroy(p.gameObject);
            }

            ConfigNode discovery = ProtoVessel.CreateDiscoveryNode(DiscoveryLevels.Owned, UntrackedObjectClass.A, 1e20, 1e20);
            ConfigNode vesselNode = ProtoVessel.CreateVesselNode(shipName, type, orbit, 0, partNodes, new[] { discovery });
            vesselNode.SetValue("stg", stageNow.ToString(CultureInfo.InvariantCulture), true);
            ProtoVessel pv = AddToGame(vesselNode, out string failed);
            if (pv == null)
            {
                foreach (ProtoCrewMember k in crewAboard) k.rosterStatus = ProtoCrewMember.RosterStatus.Available;
                throw new ApiException("The game could not add the craft: " + failed);
            }
            foreach (ProtoCrewMember k in crewAboard) k.rosterStatus = ProtoCrewMember.RosterStatus.Assigned;
            Vessel nv = pv.vesselRef;
            Guid newId = nv.id;
            uint newPid = nv.persistentId;
            FlightRecorder.MarkSimulated(missionId);
            RememberAsFlown(nv, pv);
            string words = "spawned '" + shipName + "' (the craft file '" + Path.GetFileNameWithoutExtension(path) + "', " + partNodes.Length + " parts) " + placeWords
                + (left > 0 ? ", " + left + " parts of its stages above " + dropTo + " left out" : "") + (aboard.Count > 0 ? ", crew " + string.Join(", ", aboard.ConvertAll(x => Convert.ToString(x)).ToArray()) : "");
            Mark(null, words);
            yield return new WaitSec(0.5f);

            var made = new JObj().Add("name", shipName).Add("id", newPid).Add("parts", partNodes.Length).Add("stage_now", stageNow)
                .Add("from_craft_file", Path.GetFileNameWithoutExtension(path)).Add("crew_aboard", aboard).AddIf(hired != null, "hired", hired)
                .AddIf(left > 0, "left_out", leftWords);
            if (!flyIt)
            {
                nv = FlightGlobals.FindVessel(newId);
                var o = new JObj().Add("done", words).Add("spawned", made);
                if (nv != null)
                {
                    o.Add("orbit", OrbitNow(nv));
                    if (target != null) o.Add("near", NearNow(nv, target)).Add("asked", asked);
                }
                c.Result = o.Add("flown", "'" + active.GetDisplayName() + "', as before (switch=true flies the new craft)")
                    .Add("last_event_id", Autopilot.I.Log.LastId);
                yield break;
            }

            // ---- flown: at once when it is loaded, else by saving and loading the flight on it; then placed, if asked
            string switchFailed = null;
            yield return FlyIt(newId, e => switchFailed = e);
            Vessel flown = FlightGlobals.ActiveVessel;
            if (switchFailed != null || flown == null || flown.id != newId)
            {
                c.Result = new JObj().Add("done", words).Add("spawned", made)
                    .Add("switch_failed", switchFailed ?? "the game flies '" + (flown != null ? flown.GetDisplayName() : "?") + "', not the new craft")
                    .Add("last_event_id", Autopilot.I.Log.LastId);
                yield break;
            }
            if (placeFlown)
            {
                if (where == "flight") yield return PlaceInFlight(c, flown);
                else yield return PlaceLanded(c, flown);
            }
            else c.Result = new JObj().Add("done", words).Add("orbit", OrbitNow(flown)).AddIf(target != null, "near", target != null ? NearNow(flown, target) : null).AddIf(asked != null, "asked", asked);
            if (c.Result is JObj res)
            {
                res.Add("spawned", made).AddIf(beside != null, "near", beside).Add("flown", "the new craft '" + flown.GetDisplayName() + "' ('" + active.GetDisplayName() + "' is left where it was)");
                if (light) res.Add("engines_lit", ActivateEngines(FlightApi.Active()));
                res.Remove("last_event_id");
                res.Add("last_event_id", Autopilot.I.Log.LastId);
            }
        }

        /// <summary>A parking orbit for a new craft that is placed on the ground or in flight once flown: high, circular, and as far from the craft flown as four points on it allow.</summary>
        static Orbit Parking(CelestialBody body, Vessel active, double ut)
        {
            double air = body.atmosphere ? body.atmosphereDepth : 0.0;
            double alt = Math.Max(body.Radius * 0.5, Math.Max(air + 30000.0, 15000.0));
            alt = Math.Min(alt, body.sphereOfInfluence * 0.5 - body.Radius);
            Orbit best = null;
            double farthest = -1.0;
            for (int k = 0; k < 4; k++)
            {
                var o = new Orbit(0.0, 0.0, body.Radius + alt, 0.0, 0.0, k * Math.PI / 2.0, ut, body);
                double d = (body.position + o.getRelativePositionAtUT(ut).xzy - active.CoMD).magnitude;
                if (d > farthest) { farthest = d; best = o; }
            }
            return best;
        }

        /// <summary>
        /// A craft's VESSEL node added to the game (Game.AddVessel: a ProtoVessel, loaded); null with why when the game could not, any
        /// half-made craft taken out again (as LunaMultiplayer does after a failed load).
        /// </summary>
        static ProtoVessel AddToGame(ConfigNode vesselNode, out string failed)
        {
            failed = null;
            ProtoVessel pv = null;
            try { pv = HighLogic.CurrentGame.AddVessel(vesselNode); }
            catch (Exception ex) { failed = ex.Message; }
            if (pv != null && pv.vesselRef != null && failed == null)
            {
                Vessel v = pv.vesselRef;
                if (v.situation > Vessel.Situations.PRELAUNCH && v.orbitDriver != null) v.orbitDriver.updateFromParameters();
                if (v.orbitDriver == null || !double.IsNaN(v.orbitDriver.pos.x)) return pv;
                failed = "its orbit came out as no number (NaN)";
            }
            if (failed == null) failed = "no craft was made";
            Guid id = Guid.Empty;
            try { id = new Guid(vesselNode.GetValue("pid")); } catch (Exception) { }
            if (id != Guid.Empty)
            {
                try
                {
                    Vessel half = FlightGlobals.FindVessel(id);
                    if (half != null)
                    {
                        FlightGlobals.RemoveVessel(half);
                        foreach (Part p in half.parts) if (p != null) UnityEngine.Object.Destroy(p.gameObject);
                        UnityEngine.Object.Destroy(half.gameObject);
                    }
                }
                catch (Exception ex) { BridgeHost.LogWarn("simulation: removing a half-made craft: " + ex.Message); }
                try { HighLogic.CurrentGame.flightState.protoVessels.RemoveAll(p => p == null || p.vesselID == id); } catch (Exception) { }
            }
            return null;
        }

        /// <summary>The craft with this id made the one flown: at once when it is loaded, else by saving and loading the flight on it (as ksp_vessels switch does).</summary>
        static IEnumerator FlyIt(Guid id, Action<string> fail)
        {
            Vessel v = FlightGlobals.FindVessel(id);
            if (v == null) { fail("the new craft is gone from the game"); yield break; }
            Autopilot.I.Release("switching to the new craft", true);
            if (v.loaded)
            {
                FlightGlobals.ForceSetActiveVessel(v);
                yield return new WaitSec(1.0f);
            }
            else
            {
                yield return GameApi.WaitClearToSave();
                string refused = null;
                try { GameApi.SaveBeforeLeaving(); }
                catch (ApiException ex) { refused = ex.Message; }
                if (refused != null) { fail(refused); yield break; }
                // (the craft's place in the save just written, which the game loads the flight on)
                int index = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p != null && p.vesselID == id);
                if (index < 0) index = FlightGlobals.Vessels.IndexOf(v);
                FlightDriver.StartAndFocusVessel("persistent", index);
                yield return SceneWatch.WaitFor(GameScenes.FLIGHT, 180f);
            }
            yield return FlightApi.Settle();
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-10 - 1.0.0: First version, change set cs67 Release 2 (r4): spawn (a craft from the
//                     VAB or SPH as a new craft, in an orbit, near a craft, landed or in
//                     flight).
//-------------------------------------------------------------------------------------/
