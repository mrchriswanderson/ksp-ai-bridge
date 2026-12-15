//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/SimulationSpawn.cs
// Version: 1.0.1
// Changed: 2026-12-10 09:55:45 PM PST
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
//     copy_from_server  a craft from a LunaMultiplayer server's store (its VESSEL node as text,
//                 or a file the game can read; the MCP tool finds it by name or id and sends
//                 it) added as it is there: parts, resources, crew seats, orbit or landing
//                 spot. New ids so nothing clashes (pid, persistentId; each part's uid,
//                 persistentId, mission id and launch number; the values holding an old
//                 flight id pointed at the new one), its crew made available first (from the
//                 server's kerbal files when given; a stand-in for one aboard another craft
//                 here), a DISCOVERY node with finite times, then Game.AddVessel, as
//                 LunaMultiplayer loads a craft (ProtoVessel from the node, Load into the
//                 flight state; a half-made craft taken out again; seats with no kerbal
//                 emptied with their names).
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
            // FORK: R4-302 (r4) -- the reach measured as the placement measures it, on the parts built from the craft file (drop_stages_to's
            // left out), not half the craft file's box: that read 12.1 m for a craft whose own reach, made, was 23.2, and a spot passed
            // here was refused after the craft was made (a test hopper: box 11.9, made 3.9 with its launch stages left out). The box's
            // whole diagonal if the parts cannot be built. A quarter more: the colliders' boxes are measured along the world's axes, and the
            // same hopper read 4.8 m made and turned in orbit against 3.9 m built upright here.
            double reach = MadeReach(craftNode, dropTo) * 1.25;
            if (double.IsNaN(reach)) reach = size.magnitude;
            reach = Math.Max(1.0, reach);
#if DEV
            if (a.Has("dev_reach")) reach = a.Num("dev_reach");   // dev probe (R4-302): a too-small first reach, to reach the late check
#endif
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
                // FORK: cs67 (r4) R2 review -- the spot checked in full now (the whole craft's size): a refused spot makes no craft
                if (where == "flight") FlightAsked(a, active, reach); else LandedAsked(a, active, reach);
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

            // FORK: cs67 (r4) R2 review -- the crew chosen (and hired, outside a career) only once every refusal above has passed
            VesselCrewManifest manifest = EditorApi.LaunchCrew(a.Raw("crew"), craftNode, out List<object> aboard, out string hired);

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
            bool built = false;  // FORK: cs67 (r4) R2 review -- partNodes is made before its loop: it did not mean "built"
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
                // FORK: cs67 (r4) R2 review -- as place: a stage the craft does not have is refused (it fires stages top down from highest + 1)
                int top = -1;
                foreach (Part p in ship.parts) top = Math.Max(top, p.inverseStage);
                if (dropTo > top + 1) throw new ApiException("The craft's stages are " + (top + 1) + " down to 0: drop_stages_to is " + (top + 1) + " or less (" + (top + 1) + ": nothing dropped).");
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
                built = true;
            }
            finally
            {
                for (int i = 0; i < crewAboard.Count; i++)
                {
                    try { crewAboard[i].UnregisterExperienceTraits(crewParts[i]); } catch (Exception) { }
                    if (!built) crewAboard[i].rosterStatus = ProtoCrewMember.RosterStatus.Available;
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
                if (MemoryWatch.Warning() is string mw1) o.Add("memory_warning", mw1);  // FORK: R4-325 (r4)
                c.Result = o.Add("flown", "'" + active.GetDisplayName() + "', as before (switch=true flies the new craft)")
                    .Add("last_event_id", Autopilot.I.Log.LastId);
                yield break;
            }

            // ---- flown: at once when it is loaded, else by saving and loading the flight on it; then placed, if asked
            string switchFailed = null;
            Guid targetId = target != null ? target.id : Guid.Empty;
            Guid activeId = active.id;                      // FORK: R4-302 (r4) -- flown again when a late refusal removes the new craft
            string activeName = active.GetDisplayName();
            yield return FlyIt(newId, e => switchFailed = e);
            // FORK: cs67 (r4) R2 review -- flying a craft far off loads the flight again: the other craft is found anew, not the old scene's
            if (targetId != Guid.Empty) target = FlightGlobals.FindVessel(targetId);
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
                // FORK: R4-302 (r4) -- the spot checked again with the made craft's own reach (its parts about their centre of mass), as
                // the placement does, before it is placed: refused now, the new craft is removed and the craft flown before is flown
                // again. (The check before the craft was made used the craft file's box, which can be half the made craft's reach: a
                // spot passed, the placement then refused, and the new craft was left parked in orbit, flown.)
                string late = null;
                double madeReach = Reach(flown);
                try { if (where == "flight") FlightAsked(a, flown, madeReach); else LandedAsked(a, flown, madeReach, flown); }
                catch (ApiException ex) { late = ex.Message; }
                if (late != null)
                {
                    string undone = null;
                    yield return Unmake(newId, activeId, activeName, s => undone = s);
                    throw new ApiException(late + " (Found once the craft was made: its reach is " + F(madeReach, 1) + " m, the check before it was made used "
                        + F(reach, 1) + " m; " + undone + ")");
                }
                if (where == "flight") yield return PlaceInFlight(c, flown);
                else yield return PlaceLanded(c, flown);
            }
            else c.Result = new JObj().Add("done", words).Add("orbit", OrbitNow(flown)).AddIf(target != null, "near", target != null ? NearNow(flown, target) : null).AddIf(asked != null, "asked", asked);
            if (c.Result is JObj res)
            {
                res.Add("spawned", made).AddIf(beside != null, "near", beside).Add("flown", "the new craft '" + flown.GetDisplayName() + "' ('" + active.GetDisplayName() + "' is left where it was)");
                if (light) res.Add("engines_lit", ActivateEngines(FlightApi.Active()));
                if (!res.Contains("memory_warning") && MemoryWatch.Warning() is string mw2) res.Add("memory_warning", mw2);  // FORK: R4-325 (r4)
                res.Remove("last_event_id");
                res.Add("last_event_id", Autopilot.I.Log.LastId);
            }
        }

        // ------------------------------------------------------------------ copy_from_server

        // (values in a stored craft that hold another part's flight id: a science container, a docked port, a docked craft's root)
        static readonly string[] FlightIdRefs = { "container", "dockUId", "rootUId" };

        static IEnumerator CopyCmd(Call c)
        {
            Args a = c.Args;
            RequireOn("Copying a craft");
            // FORK: R4-179 (r4) -- the copy is made in the flight scene: outside it the refusal names the step (was the general "Not in flight")
            if (HighLogic.LoadedScene != GameScenes.FLIGHT)
                throw new ApiException("copy_from_server works in flight: switch to any craft first (ksp_vessels switch, in the "
                    + GameApi.SceneName(HighLogic.LoadedScene) + " now), then copy; the copy goes where the server has the craft and the game flies it if switch=true.");
            Vessel active = FlightApi.Active();
            RequireIdle();
            if (FlightDriver.Pause) throw new ApiException(Paused);
            string text = a.Str("vessel_node"), from = a.Str("source");
            if (string.IsNullOrEmpty(text))
            {
                string file = a.Str("file");
                if (string.IsNullOrEmpty(file))
                    throw new ApiException("Give vessel_node (a craft's VESSEL node as a LunaMultiplayer server stores it) or file (the path of such a file that the game can read); with ksp_sim, server_vessel=<name or id> finds one among the server's stored craft and sends it.");
                if (!File.Exists(file)) throw new ApiException("The game finds no file at '" + file + "'.");
                text = File.ReadAllText(file);
                if (from == null) from = "the file " + Path.GetFileName(file);
            }
            ConfigNode node = VesselNodeIn(text);
            string serverName = node.GetValue("name") ?? "?";
            string kind = node.GetValue("type") ?? "";
            if (kind == "Flag" || kind == "SpaceObject") throw new ApiException("'" + serverName + "' is a " + (kind == "Flag" ? "flag" : "space object") + ": copy_from_server copies craft.");
            ConfigNode[] parts = node.GetNodes("PART");
            if (parts.Length == 0) throw new ApiException("That node has no PART: not a stored craft.");
            var missing = new List<string>();
            foreach (ConfigNode pn in parts)
            {
                string partName = pn.GetValue("name");
                if ((partName == null || PartLoader.getPartInfoByName(partName) == null) && !missing.Contains(partName ?? "?")) missing.Add(partName ?? "?");
            }
            if (missing.Count > 0) throw new ApiException("This game lacks parts the craft is made of: " + string.Join(", ", missing.ToArray()) + " (a mod the server has and this game has not?).");
            ConfigNode orbitNode = node.GetNode("ORBIT");
            if (orbitNode == null || !int.TryParse(orbitNode.GetValue("REF"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int refBody) || refBody < 0 || refBody >= FlightGlobals.Bodies.Count)
                throw new ApiException("The craft's ORBIT node is missing or names no body of this game.");
            CelestialBody body = FlightGlobals.Bodies[refBody];
            string sit = (node.GetValue("sit") ?? "").Trim().ToUpperInvariant();
            bool onGround = sit == "LANDED" || sit == "SPLASHED" || sit == "PRELAUNCH";
            double now = Planetarium.GetUniversalTime();
            Vector3d at;
            if (onGround) at = body.GetWorldSurfacePosition(Value(node, "lat"), Value(node, "lon"), Value(node, "alt"));
            else
            {
                var stored = new Orbit(Value(orbitNode, "INC"), Value(orbitNode, "ECC"), Value(orbitNode, "SMA"), Value(orbitNode, "LAN"), Value(orbitNode, "LPE"), Value(orbitNode, "MNA"), Value(orbitNode, "EPH"), body);
                at = body.position + stored.getRelativePositionAtUT(now).xzy;
            }
            if (double.IsNaN(at.x)) throw new ApiException("The craft's position or orbit in that node is not a number.");
            // (nothing loaded may stand where the copy appears: a craft on the server's pad, copied while one stands on this game's)
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
                if (o != null && (o.CoMD - at).magnitude < Reach(o) + 30.0)
                    throw new ApiException("The copy would appear " + F((o.CoMD - at).magnitude, 0) + " m from '" + o.GetDisplayName() + "', which stands there in this game: move that craft first (ksp_sim place), then copy.");
            bool flyIt = a.Bool("switch");
            bool nearFlown = (active.CoMD - at).magnitude < 2000.0;
            if (flyIt && !nearFlown)
            {
                yield return GameApi.WaitClearToSave();
                ClearToSaveStatus clear = FlightGlobals.ClearToSave();
                if (clear != ClearToSaveStatus.CLEAR)
                    throw new ApiException("switch=true flies the copy, and the game will not save and switch craft right now (" + clear + "): be landed or in a steady orbit with the engines off, or copy without switch.");
            }
            string fileUt = node.GetValue("lastUT");
            // (its crew made available here first: a name the roster cannot find would leave a broken seat)
            var crewNotes = new List<object>();
            var crewNames = new List<string>();
            var made = new List<ProtoCrewMember>();
            var revived = new Dictionary<ProtoCrewMember, ProtoCrewMember.RosterStatus>();
            CrewForCopy(node, a.List("kerbal_nodes"), crewNotes, crewNames, made, revived);
            uint mission = NewIds(node, a.Has("name") ? a.Str("name").Trim() : null, now);
            string newName = node.GetValue("name") ?? serverName;
            ProtoVessel pv = AddToGame(node, out string failed);
            if (pv == null)
            {
                foreach (ProtoCrewMember k in made) HighLogic.CurrentGame.CrewRoster.Remove(k);
                foreach (KeyValuePair<ProtoCrewMember, ProtoCrewMember.RosterStatus> kv in revived) kv.Key.rosterStatus = kv.Value;
                throw new ApiException("The game could not load the copy: " + failed);
            }
            int scrubbed = ScrubNullCrew(pv);
            foreach (string n in crewNames)
            {
                ProtoCrewMember k = HighLogic.CurrentGame.CrewRoster[n];
                if (k != null) k.rosterStatus = ProtoCrewMember.RosterStatus.Assigned;
            }
            Vessel nv = pv.vesselRef;
            Guid newId = nv.id;
            FlightRecorder.MarkSimulated(mission);
            RememberAsFlown(nv, pv);
            string words = "copied '" + serverName + "' from " + (from ?? "a server's stored craft") + (newName != serverName ? " as '" + newName + "'" : "") + ": " + parts.Length + " parts, "
                + (onGround ? sit.ToLowerInvariant() + " on " + Places.Spoken(body) : "in an orbit of " + Places.Spoken(body))
                + (crewNames.Count > 0 ? ", crew " + string.Join(", ", crewNames.ToArray()) : ", no crew");
            Mark(null, words);
            yield return new WaitSec(0.5f);
            nv = FlightGlobals.FindVessel(newId);
            var copy = new JObj().Add("name", newName).Add("id", nv != null ? (object)nv.persistentId : null).Add("from", from ?? "the node given").Add("server_name", serverName)
                .Add("parts", parts.Length).Add("situation", sit).Add("body", Places.Name(body)).Add("crew", crewNames)
                .AddIf(crewNotes.Count > 0, "crew_notes", crewNotes).AddIf(scrubbed > 0, "seats_emptied", scrubbed + " seats named kerbals the game could not find, left empty")
                .Add("resources", ProtoTotals(pv));
            if (onGround) copy.Add("position", new JObj().Add("lat", Round(Value(node, "lat"), 5)).Add("lon", Round(Value(node, "lon"), 5)).Add("altitude_m", Round(Value(node, "alt"), 1)));
            else if (nv != null) copy.Add("orbit", OrbitNow(nv));
            var o2 = new JObj().Add("done", words).Add("copy", copy)
                .AddIf(fileUt != null, "stored_at_ut", fileUt).Add("game_ut", Round(now, 1))
                .Add("time_note", "The copy keeps the stored orbit (or spot); where it is on that orbit follows this game's clock. ksp_sim action=time ut=<stored_at_ut> puts it, and the planets and moons, where they stood when the server stored it.");
            if (!flyIt)
            {
                c.Result = o2.Add("flown", "'" + active.GetDisplayName() + "', as before (switch=true flies the copy)").Add("last_event_id", Autopilot.I.Log.LastId);
                yield break;
            }
            string switchFailed = null;
            yield return FlyIt(newId, e => switchFailed = e);
            Vessel flown = FlightGlobals.ActiveVessel;
            if (switchFailed != null || flown == null || flown.id != newId)
                o2.Add("switch_failed", switchFailed ?? "the game flies '" + (flown != null ? flown.GetDisplayName() : "?") + "', not the copy");
            else o2.Add("flown", "the copy '" + flown.GetDisplayName() + "' ('" + active.GetDisplayName() + "' is left where it was)");
            if (MemoryWatch.Warning() is string mw3) o2.Add("memory_warning", mw3);  // FORK: R4-325 (r4)
            c.Result = o2.Add("last_event_id", Autopilot.I.Log.LastId);
        }

        /// <summary>The VESSEL node in a text: the text itself when its values are a craft's (a server's stored craft), else a VESSEL node in it.</summary>
        static ConfigNode VesselNodeIn(string text)
        {
            ConfigNode root;
            try { root = ConfigNode.Parse(text); }
            catch (Exception ex) { throw new ApiException("That text is not a KSP ConfigNode: " + ex.Message); }
            if (root == null) throw new ApiException("That text is not a KSP ConfigNode.");
            if (root.HasValue("pid") || root.HasNode("PART")) return root;
            ConfigNode inner = root.GetNode("VESSEL");
            if (inner != null) return inner;
            throw new ApiException("No craft in that text: a stored craft (a VESSEL node) has a pid and PART nodes.");
        }

        static double Value(ConfigNode n, string key) =>
            double.TryParse(n.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : double.NaN;

        /// <summary>
        /// The copy given new ids, so it clashes with nothing in this game nor with another copy of it: a new craft id (pid) and
        /// persistent id; for each part a new flight id (uid) and persistent id, a new mission id for each mission id it had and a new
        /// launch number for each launch number; the values that held an old flight id (the craft's control point "ref", a science
        /// container, a docked port, a docked craft's root) pointed at the new one. The mission clock kept (lct = now - met), the craft's
        /// last update now, a DISCOVERY node with finite times (an "Infinity" there fails to load on some systems). The root part's new
        /// mission id is returned.
        /// </summary>
        static uint NewIds(ConfigNode node, string name, double now)
        {
            node.SetValue("pid", Guid.NewGuid().ToString("N"), true);
            node.SetValue("persistentId", FlightGlobals.GetUniquepersistentId().ToString(CultureInfo.InvariantCulture), true);
            if (!string.IsNullOrEmpty(name)) node.SetValue("name", name, true);
            int rootIndex = int.TryParse(node.GetValue("root"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ri) ? ri : 0;
            var uids = new Dictionary<string, string>(StringComparer.Ordinal);
            var mids = new Dictionary<string, uint>(StringComparer.Ordinal);
            var launches = new Dictionary<string, uint>(StringComparer.Ordinal);
            var usedUid = new HashSet<uint>();
            var usedPid = new HashSet<uint>();
            uint rootMission = 0;
            ConfigNode[] parts = node.GetNodes("PART");
            for (int i = 0; i < parts.Length; i++)
            {
                ConfigNode pn = parts[i];
                uint uid;
                do { uid = ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState); } while (!usedUid.Add(uid));
                string oldUid = pn.GetValue("uid");
                if (oldUid != null) uids[oldUid.Trim()] = uid.ToString(CultureInfo.InvariantCulture);
                pn.SetValue("uid", uid.ToString(CultureInfo.InvariantCulture), true);
                uint pid;
                do { pid = FlightGlobals.GetUniquepersistentId(); } while (!usedPid.Add(pid));
                pn.SetValue("persistentId", pid.ToString(CultureInfo.InvariantCulture), true);
                string oldMid = (pn.GetValue("mid") ?? "").Trim();
                if (!mids.TryGetValue(oldMid, out uint mid))
                {
                    mid = (uint)Guid.NewGuid().GetHashCode();
                    if (mid == 0) mid = 1;
                    mids[oldMid] = mid;
                }
                pn.SetValue("mid", mid.ToString(CultureInfo.InvariantCulture), true);
                if (i == rootIndex) rootMission = mid;
                string oldLaunch = (pn.GetValue("launchID") ?? "").Trim();
                if (!launches.TryGetValue(oldLaunch, out uint launch)) launches[oldLaunch] = launch = HighLogic.CurrentGame.launchID++;
                pn.SetValue("launchID", launch.ToString(CultureInfo.InvariantCulture), true);
            }
            string control = node.GetValue("ref");
            if (control != null && uids.TryGetValue(control.Trim(), out string newControl)) node.SetValue("ref", newControl, true);
            foreach (ConfigNode pn in parts) RemapFlightIds(pn, uids);
            double met = Value(node, "met");
            if (!double.IsNaN(met)) node.SetValue("lct", (now - met).ToString("R", CultureInfo.InvariantCulture), true);
            node.SetValue("lastUT", now.ToString("R", CultureInfo.InvariantCulture), true);
            ConfigNode found = node.GetNode("DISCOVERY") ?? node.AddNode("DISCOVERY");
            Finite(found, "lifetime", "1E+20");
            Finite(found, "refTime", "1E+20");
            Finite(found, "lastObservedTime", "0");
            if (!found.HasValue("state")) found.AddValue("state", "-1");
            if (!found.HasValue("size")) found.AddValue("size", "0");
            return rootMission != 0 ? rootMission : (mids.Count > 0 ? new List<uint>(mids.Values)[0] : 0u);
        }

        static void RemapFlightIds(ConfigNode n, Dictionary<string, string> uids)
        {
            foreach (ConfigNode.Value v in n.values)
                if (v.value != null && Array.IndexOf(FlightIdRefs, v.name) >= 0 && uids.TryGetValue(v.value.Trim(), out string now)) v.value = now;
            foreach (ConfigNode sub in n.nodes) RemapFlightIds(sub, uids);
        }

        static void Finite(ConfigNode n, string key, string fallback)
        {
            double x = Value(n, key);
            if (double.IsNaN(x) || double.IsInfinity(x)) n.SetValue(key, fallback, true);
        }

        /// <summary>
        /// The copy's crew made available in this game before it is loaded (a name the roster cannot find leaves a broken seat, as
        /// LunaMultiplayer found): a kerbal missing here made from the server's kerbal node when given (its trait, level, looks), else
        /// a new kerbal of that name; one lost here (dead, missing) back; one aboard another craft here replaced in the seat by a
        /// stand-in of the same trait and level. An empty or repeated name leaves its seat empty.
        /// </summary>
        static void CrewForCopy(ConfigNode node, List<object> kerbalTexts, List<object> notes, List<string> names, List<ProtoCrewMember> made,
            Dictionary<ProtoCrewMember, ProtoCrewMember.RosterStatus> revived)
        {
            KerbalRoster roster = HighLogic.CurrentGame.CrewRoster;
            var given = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
            if (kerbalTexts != null)
                foreach (object o in kerbalTexts)
                {
                    if (!(o is string t)) continue;
                    ConfigNode k = null;
                    try { k = ConfigNode.Parse(t); } catch (Exception) { }
                    if (k != null && !k.HasValue("name") && k.HasNode("KERBAL")) k = k.GetNode("KERBAL");
                    string kn = k != null ? k.GetValue("name") : null;
                    if (!string.IsNullOrEmpty(kn)) given[kn.Trim()] = k;
                }
            var seated = new HashSet<string>();
            foreach (ConfigNode pn in node.GetNodes("PART"))
            {
                string[] asked = pn.GetValues("crew");
                if (asked.Length == 0) continue;
                var final = new List<string>();
                foreach (string raw in asked)
                {
                    string name = (raw ?? "").Trim();
                    if (name.Length == 0 || seated.Contains(name)) { notes.Add("a seat named " + (name.Length == 0 ? "no kerbal" : name + " twice") + ": left empty"); continue; }
                    ProtoCrewMember k = roster.Exists(name) ? roster[name] : null;
                    if (k == null)
                    {
                        if (given.TryGetValue(name, out ConfigNode kn))
                        {
                            k = new ProtoCrewMember(HighLogic.CurrentGame.Mode, kn, KerbalTypeOf(kn));
                            k.rosterStatus = ProtoCrewMember.RosterStatus.Available;
                            roster.AddCrewMember(k);
                            notes.Add(name + ": made here from the server's kerbal file (" + k.trait + ", level " + k.experienceLevel + ")");
                        }
                        else
                        {
                            k = roster.GetNewKerbal(ProtoCrewMember.KerbalType.Crew);
                            if (!k.ChangeName(name)) notes.Add(name + ": the name could not be given here; " + k.name + " takes the seat");
                            else notes.Add(name + ": made here as a " + k.trait + " (no kerbal file from the server: trait and level are the game's choice)");
                            k.rosterStatus = ProtoCrewMember.RosterStatus.Available;
                        }
                        made.Add(k);
                    }
                    else if (k.rosterStatus == ProtoCrewMember.RosterStatus.Assigned)
                    {
                        ProtoCrewMember stand = roster.GetNewKerbal(k.type);
                        KerbalRoster.SetExperienceTrait(stand, k.trait);
                        KerbalRoster.SetExperienceLevel(stand, k.experienceLevel);
                        stand.rosterStatus = ProtoCrewMember.RosterStatus.Available;
                        notes.Add(name + " is aboard another craft in this game: a stand-in, " + stand.name + " (" + stand.trait + ", level " + stand.experienceLevel + "), takes the seat");
                        made.Add(stand);
                        k = stand;
                    }
                    else if (k.rosterStatus != ProtoCrewMember.RosterStatus.Available)
                    {
                        revived[k] = k.rosterStatus;
                        notes.Add(name + " was " + k.rosterStatus.ToString().ToLowerInvariant() + " in this game: back, and aboard");
                        k.rosterStatus = ProtoCrewMember.RosterStatus.Available;
                    }
                    seated.Add(k.name);
                    names.Add(k.name);
                    final.Add(k.name);
                }
                // (the seats written again with the names this game has, in their order)
                pn.RemoveValues(new[] { "crew" });
                foreach (string n in final) pn.AddValue("crew", n);
            }
        }

        static ProtoCrewMember.KerbalType KerbalTypeOf(ConfigNode kerbal)
        {
            string t = kerbal.GetValue("type");
            if (t == null) return ProtoCrewMember.KerbalType.Crew;
            try { return (ProtoCrewMember.KerbalType)Enum.Parse(typeof(ProtoCrewMember.KerbalType), t.Trim(), true); }
            catch (Exception) { return ProtoCrewMember.KerbalType.Crew; }
        }

        /// <summary>Seats the game left with no kerbal in them (a name it could not find) taken out, each with its name, as LunaMultiplayer does.</summary>
        static int ScrubNullCrew(ProtoVessel pv)
        {
            int n = 0;
            foreach (ProtoPartSnapshot s in pv.protoPartSnapshots)
            {
                if (s.protoModuleCrew == null) continue;
                for (int i = s.protoModuleCrew.Count - 1; i >= 0; i--)
                {
                    if (s.protoModuleCrew[i] != null) continue;
                    s.protoModuleCrew.RemoveAt(i);
                    if (s.protoCrewNames != null && i < s.protoCrewNames.Count) s.protoCrewNames.RemoveAt(i);
                    n++;
                }
            }
            return n;
        }

        /// <summary>Each resource's amount and room over a craft's stored parts.</summary>
        static JObj ProtoTotals(ProtoVessel pv)
        {
            var amounts = new Dictionary<string, double[]>();
            var order = new List<string>();
            foreach (ProtoPartSnapshot s in pv.protoPartSnapshots)
                foreach (ProtoPartResourceSnapshot r in s.resources)
                {
                    if (!amounts.TryGetValue(r.resourceName, out double[] pair)) { amounts[r.resourceName] = pair = new double[2]; order.Add(r.resourceName); }
                    pair[0] += r.amount;
                    pair[1] += r.maxAmount;
                }
            var o = new JObj();
            foreach (string name in order) o.Add(name, F(amounts[name][0], 1) + "/" + F(amounts[name][1], 1));
            return o;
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
        /// <summary>
        /// FORK: R4-302 (r4) -- how far the craft will reach from its centre of mass, measured as the placement measures it (Reach: its
        /// parts' colliders about their centre of mass), on the parts built from the craft file in this frame and taken away again,
        /// drop_stages_to's parts left out. NaN when the game could not build them.
        /// </summary>
        static double MadeReach(ConfigNode craftNode, int dropTo)
        {
            var ship = new ShipConstruct();
            try
            {
                if (!ship.LoadShip(craftNode) || ship.parts.Count == 0) return double.NaN;
                var keep = new List<Part>(ship.parts);
                if (dropTo >= 0)
                {
                    Dictionary<Part, int> drop = DropStageOf(ship.parts, ship.parts[0].localRoot);
                    keep.RemoveAll(p => drop[p] >= dropTo);
                    if (keep.Count == 0) return double.NaN;
                }
                // (the colliders' bounds follow the parts' new places only once physics has taken them in)
                Physics.SyncTransforms();
                return Reach(keep);
            }
            finally
            {
                foreach (Part p in ship.parts) if (p != null) UnityEngine.Object.Destroy(p.gameObject);
            }
        }
#if DEV
        /// <summary>Dev probe (R4-302): "craft[|drop]": the craft file's box (half and whole diagonal) against MadeReach.</summary>
        public static string DevMadeReach(string arg)
        {
            string[] bits = (arg ?? "").Split('|');
            string path = EditorApi.CraftFile(bits[0], out EditorFacility _);
            ConfigNode node = ConfigNode.Load(path);
            Vector3 size = ShipConstruction.CalculateCraftSize(ShipConstruction.LoadTemplate(path));
            int drop = bits.Length > 1 ? int.Parse(bits[1]) : -1;
            return "box half " + F(0.5 * size.magnitude, 2) + " whole " + F(size.magnitude, 2) + "; made reach all " + F(MadeReach(node, -1), 2)
                + (drop >= 0 ? ", drop_stages_to " + drop + ": " + F(MadeReach(node, drop), 2) : "");
        }
#endif

        /// <summary>
        /// FORK: R4-302 (r4) -- a craft just made taken out again (its spot refused once it was made): the craft flown before is flown
        /// again, the new one's crew go back to the roster and the craft dies. Says what was done, or why not (then nothing is removed).
        /// </summary>
        static IEnumerator Unmake(Guid newId, Guid backId, string backName, Action<string> said)
        {
            string failed = null;
            yield return FlyIt(backId, e => failed = e);
            Vessel back = FlightGlobals.ActiveVessel;
            if (failed != null || back == null || back.id != backId)
            {
                said("the new craft is left as it is (flying '" + backName + "' again failed: " + (failed ?? "the game flies another craft") + ")");
                yield break;
            }
            Vessel made = FlightGlobals.FindVessel(newId);
            if (made == null) { said("'" + backName + "' is flown again"); yield break; }
            string name = made.GetDisplayName();
            var crew = new List<ProtoCrewMember>();
            if (made.loaded)
            {
                foreach (Part p in made.parts)
                    foreach (ProtoCrewMember k in new List<ProtoCrewMember>(p.protoModuleCrew)) { p.RemoveCrewmember(k); crew.Add(k); }
            }
            else if (made.protoVessel != null)
            {
                foreach (ProtoPartSnapshot s in made.protoVessel.protoPartSnapshots)
                    foreach (ProtoCrewMember k in new List<ProtoCrewMember>(s.protoModuleCrew)) { s.RemoveCrew(k); crew.Add(k); }
            }
            made.Die();
            foreach (ProtoCrewMember k in crew) k.rosterStatus = ProtoCrewMember.RosterStatus.Available;
            said("the new craft '" + name + "' was removed" + (crew.Count > 0 ? " (its crew back in the roster)" : "") + " and '" + backName + "' is flown again");
        }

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
//                     flight) and copy_from_server (a server's stored craft, as it is there).
// 2026-12-10 - 1.0.1: Review fixes (r4): a landed or in-flight spot checked before the craft
//                     is made; crew chosen after the refusals; crew freed when building the
//                     parts fails; drop_stages_to above the craft's stages refused; the other
//                     craft found again after a switch that loads the flight.
// 2026-12-14 - 1.0.2: R4-302 (r4): the spot is checked with the reach the placement measures
//                     (the craft's parts, built from the craft file, about their centre of
//                     mass, a quarter more), not half the craft file's box; checked again on
//                     the made craft before it is placed, and if refused then the new craft is
//                     removed and the craft flown before is flown again.
//-------------------------------------------------------------------------------------/
