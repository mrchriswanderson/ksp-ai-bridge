using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using AIBridge.Pilot;
using Expansions.Serenity.DeployedScience.Runtime;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>FORK: R4-284 (r4) -- cargo parts kept in inventories (Breaking Ground deployed science above all): put in a part's
    /// inventory at the build, taken out of a container by a kerbal on EVA, set down and deployed with the game's own Deploy,
    /// picked up again, and the deployed experiments read (power, the control station, science made and sent).</summary>
    internal static class EvaCargo
    {
        // ------------------------------------------------------------------------------------------- what an inventory holds

        static AvailablePart Info(string partName) => string.IsNullOrEmpty(partName) ? null : PartLoader.getPartInfoByName(partName);

        /// <summary>What a deployable part does, from its modules ("experiment ...", "power", "control station", "antenna"), or null.</summary>
        internal static string Kind(AvailablePart ap)
        {
            Part prefab = ap != null ? ap.partPrefab : null;
            if (prefab == null || prefab.FindModuleImplementing<ModuleGroundPart>() == null) return null;
            ModuleGroundExperiment exp = prefab.FindModuleImplementing<ModuleGroundExperiment>();
            if (exp != null) return "experiment (" + exp.experimentId + ")";
            if (prefab.FindModuleImplementing<ModuleGroundExpControl>() != null) return "control station";
            if (prefab.FindModuleImplementing<ModuleGroundCommsPart>() != null) return "antenna";
            ModuleGroundSciencePart sci = prefab.FindModuleImplementing<ModuleGroundSciencePart>();
            if (sci != null && sci.PowerUnitsProduced > 0) return "power (" + sci.PowerUnitsProduced + " unit" + (sci.PowerUnitsProduced == 1 ? "" : "s") + ")";
            return "ground part";
        }

        static List<StoredPart> Stored(ModuleInventoryPart inv)
        {
            var list = new List<StoredPart>();
            if (inv == null || inv.storedParts == null) return list;
            for (int i = 0; i < inv.storedParts.Count; i++)
            {
                StoredPart s = inv.storedParts.At(i);
                if (s != null && !s.IsEmpty && !string.IsNullOrEmpty(s.partName)) list.Add(s);
            }
            return list;
        }

        internal static List<object> Slots(ModuleInventoryPart inv)
        {
            var list = new List<object>();
            foreach (StoredPart s in Stored(inv))
            {
                AvailablePart ap = Info(s.partName);
                var o = new JObj().Add("slot", s.slotIndex).Add("part", s.partName).Add("title", ap != null ? ap.title : s.partName);
                if (s.quantity > 1) o.Add("quantity", s.quantity);
                string kind = Kind(ap);
                if (kind != null) o.Add("deployable", kind);
                list.Add(o);
            }
            return list;
        }

        internal static JObj Room(ModuleInventoryPart inv)
        {
            var o = new JObj().Add("slots", inv.InventorySlots).Add("slots_free", inv.TotalEmptySlots());
            if (inv.HasPackedVolumeLimit) o.Add("volume_l", Math.Round(inv.volumeCapacity, 1) + " of " + Math.Round(inv.packedVolumeLimit, 1));
            if (inv.HasMassLimit) o.Add("mass_t", Math.Round(inv.massCapacity, 3) + " of " + Math.Round(inv.massLimit, 3));
            return o;
        }

        static bool Matches(StoredPart s, string want)
        {
            if (s == null || string.IsNullOrEmpty(want)) return false;
            string w = want.Trim();
            if (s.partName.Equals(w, StringComparison.OrdinalIgnoreCase) || s.partName.Replace('.', '_').Equals(w.Replace('.', '_'), StringComparison.OrdinalIgnoreCase)) return true;
            AvailablePart ap = Info(s.partName);
            return ap != null && ap.title.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ------------------------------------------------------------------------------------------- containers near a kerbal

        internal sealed class Box
        {
            public Part Part;
            public ModuleInventoryPart Inv;
            public double Distance;
            public double Reach;
            public bool InReach => Distance <= Reach;
        }

        /// <summary>How far from a container a kerbal may use it: the part's own allowance, else the game's EVA inventory range.</summary>
        static double ReachOf(ModuleInventoryPart inv)
        {
            double own = inv.allowedKerbalEvaDistance;
            return own > 0 ? own : GameSettings.EVA_INVENTORY_RANGE;
        }

        /// <summary>Distance from the kerbal to the nearest point of the part's colliders (the part's middle when it has none).</summary>
        static double DistanceTo(Part p, Vector3 from)
        {
            double best = double.MaxValue;
            try
            {
                foreach (Collider col in p.GetComponentsInChildren<Collider>())
                {
                    if (col == null || !col.enabled || col.isTrigger || col is WheelCollider) continue;
                    // Collider.ClosestPoint works only on box, sphere, capsule and convex mesh colliders: on any other it gives the
                    // point back (0 m away: an LT-1 leg 14 m off read as in the way), so those are measured by their bounds
                    Vector3 near = col is MeshCollider mc && !mc.convex ? col.bounds.ClosestPoint(from) : col.ClosestPoint(from);
                    best = Math.Min(best, (near - from).magnitude);
                }
            }
            catch (Exception) { }
            return best < double.MaxValue ? best : (p.transform.position - from).magnitude;
        }

        internal static List<Box> Boxes(Vessel kerbal, KerbalEVA eva, double radius, bool emptyToo)
        {
            var list = new List<Box>();
            Vector3 at = eva.transform.position;
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                if (other == null || other == kerbal || !other.loaded || other.isEVA) continue;
                if ((other.GetWorldPos3D() - kerbal.GetWorldPos3D()).magnitude > radius + 50) continue;
                foreach (Part p in other.parts)
                {
                    ModuleInventoryPart inv = p.FindModuleImplementing<ModuleInventoryPart>();
                    if (inv == null || (!emptyToo && Stored(inv).Count == 0)) continue;
                    double d = DistanceTo(p, at);
                    if (d > radius) continue;
                    list.Add(new Box { Part = p, Inv = inv, Distance = d, Reach = ReachOf(inv) });
                }
            }
            list.Sort((x, y) => x.Distance.CompareTo(y.Distance));
            return list;
        }

        static JObj Describe(Box b) => new JObj().Add("craft", b.Part.vessel.GetDisplayName()).Add("part", b.Part.partInfo.title).Add("id", b.Part.flightID)
            .Add("distance_m", Math.Round(b.Distance, 1)).Add("reach_m", Math.Round(b.Reach, 1)).Add("in_reach", b.InReach).Add("holds", Slots(b.Inv));

        /// <summary>ksp_eva inventory: the kerbal's slots, and the containers near by with what they hold.</summary>
        internal static JObj Inventory(Vessel v, KerbalEVA eva, double radius)
        {
            ModuleInventoryPart mine = eva.ModuleInventoryPartReference;
            var o = new JObj().Add("kerbal", v.GetDisplayName());
            List<ProtoCrewMember> me = v.GetVesselCrew();
            if (me.Count > 0) o.Add("trait", me[0].experienceTrait.Title).Add("level", me[0].experienceLevel);
            if (mine == null) o.Add("inventory", "none (this kerbal has no inventory)");
            else o.Add("inventory", Slots(mine)).Add("room", Room(mine));
            var boxes = new List<object>();
            foreach (Box b in Boxes(v, eva, radius, false)) boxes.Add(Describe(b));
            o.Add("containers_near", boxes);
            o.Add("standing", v.LandedOrSplashed);
            return o;
        }

        // ------------------------------------------------------------------------------------------- take: container -> kerbal

        /// <summary>Move one of a stored part from a container in reach into the kerbal's inventory. Returns what was done.</summary>
        internal static JObj TakeOne(Vessel v, KerbalEVA eva, string want, string fromSelector, bool makeRoom = false)
        {
            ModuleInventoryPart mine = eva.ModuleInventoryPartReference;
            if (mine == null) throw new ApiException("This kerbal has no inventory to put it in.");
            var holding = new List<Box>();
            foreach (Box b in Boxes(v, eva, 50, false))
            {
                if (!string.IsNullOrEmpty(fromSelector) && b.Part.flightID.ToString() != fromSelector.Trim()
                    && b.Part.partInfo.title.IndexOf(fromSelector.Trim(), StringComparison.OrdinalIgnoreCase) < 0
                    && b.Part.vessel.GetDisplayName().IndexOf(fromSelector.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (Stored(b.Inv).Exists(s => Matches(s, want))) holding.Add(b);
            }
            if (holding.Count == 0)
                throw new ApiException("No container within 50 m holds '" + want + "'" + (string.IsNullOrEmpty(fromSelector) ? "" : " (from '" + fromSelector + "')") + ". ksp_eva inventory lists what is near.");
            Box box = holding.Find(b => b.InReach) ?? holding[0];
            if (!box.InReach)
                throw new ApiException(box.Part.partInfo.title + " [" + box.Part.flightID + "] of " + box.Part.vessel.GetDisplayName() + " is " + Math.Round(box.Distance, 1)
                    + " m away; a kerbal reaches a container from " + Math.Round(box.Reach, 1) + " m. Walk to it first: ksp_eva walk target=\"" + box.Part.vessel.GetDisplayName() + "\" radius_m=" + Math.Round(Math.Max(0.5, box.Reach * 0.6), 1) + ".");
            StoredPart from = Stored(box.Inv).Find(s => Matches(s, want));
            AvailablePart ap = Info(from.partName);
            string variant = from.variantName ?? "";

            // room in the kerbal's inventory: a stack of the same part with space, else an empty slot
            int dest = -1;
            for (int i = 0; i < mine.InventorySlots && dest < 0; i++)
                if (!mine.IsSlotEmpty(i) && mine.CanStackInSlot(ap, variant, i) && mine.HasStackingSpace(i)) dest = i;
            bool stacking = dest >= 0;
            if (!stacking) dest = mine.FirstEmptySlot();
            // FORK: R4-305 (r4) -- make_room also when every slot is taken: a kerbal's jetpack and parachute fill its two slots, and a take
            // with make_room=true was refused "inventory is full" before any room was made
            List<object> madeRoom = null;
            if (dest < 0 && makeRoom) { madeRoom = MakeRoom(v, eva, ap); dest = mine.FirstEmptySlot(); }
            if (dest < 0) throw new ApiException(v.GetDisplayName() + "'s inventory is full (" + mine.InventorySlots + " slots): set something down first (ksp_eva place)"
                + (makeRoom ? "; nothing more could be put away into a container in reach." : ", or make_room=true puts the jetpack (then the parachute) into a container in reach first."));
            // FORK: R4-305 (r4) -- the kerbal's carry limits, as the game's own pick-up keeps them (a take put 0.09 t into a kerbal
            // that carries 0.065 t; retrieve then refused "would exceed Kerbal carry capacity")
            string heavy = TooBig(mine, ap);
            if (heavy != null && makeRoom) { List<object> more = MakeRoom(v, eva, ap); if (madeRoom == null) madeRoom = more; else madeRoom.AddRange(more); heavy = TooBig(mine, ap); }
            if (heavy != null)
                throw new ApiException(v.GetDisplayName() + " cannot carry " + (ap != null ? ap.title : from.partName) + " as well (" + heavy + "; carries " + Json.Write(Slots(mine)) + ")."
                    + (makeRoom ? " The jetpack and parachute are put away already: set something down first (ksp_eva place)." : " make_room=true puts the jetpack (then the parachute) into a container in reach first; take them back after with ksp_eva take part=evaJetpack."));
            JObj roomBefore = Room(mine);
            int countBefore = mine.TotalAmountOfPartStored(from.partName);
            bool ok;
            if (stacking) ok = mine.UpdateStackAmountAtSlot(dest, mine.GetStackAmountAtSlot(dest) + 1, variant);
            else ok = from.snapshot != null ? mine.StoreCargoPartAtSlot(from.snapshot, dest) : mine.StoreCargoPartAtSlot(from.partName, dest);
            if (!ok || mine.TotalAmountOfPartStored(from.partName) <= countBefore)
                throw new ApiException("The game did not let " + v.GetDisplayName() + " carry " + (ap != null ? ap.title : from.partName) + " (room before: " + Json.Write(roomBefore) + "). Nothing was moved.");
            // only now out of the container, so a refusal above loses nothing
            if (from.quantity > 1) box.Inv.UpdateStackAmountAtSlot(from.slotIndex, from.quantity - 1, variant);
            else box.Inv.ClearPartAtSlot(from.slotIndex);
            var done = new JObj().Add("taken", ap != null ? ap.title : from.partName).Add("part", from.partName)
                .Add("from", box.Part.partInfo.title + " [" + box.Part.flightID + "] of " + box.Part.vessel.GetDisplayName()).Add("into_slot", dest);
            if (madeRoom != null && madeRoom.Count > 0) done.Add("made_room", madeRoom);
            return done;
        }

        internal static IEnumerator Take(Call c, Args a, Vessel v, KerbalEVA eva)
        {
            string want = a.Str("part");
            if (string.IsNullOrEmpty(want)) throw new ApiException("Say which cargo part: part=<its name or title, from ksp_eva inventory>.");
            JObj done = TakeOne(v, eva, want, a.Str("from"), a.Bool("make_room", false));
            yield return null;
            done.Add("inventory", Slots(eva.ModuleInventoryPartReference)).Add("room", Room(eva.ModuleInventoryPartReference));
            c.Result = done;
        }

        // ------------------------------------------------------------------------------------------- store: kerbal -> container

        /// <summary>Put one of a carried part (the jetpack, the parachute, a kit ...) into a container in reach, to make room.</summary>
        internal static JObj StoreOne(Vessel v, KerbalEVA eva, string want, string intoSelector)
        {
            ModuleInventoryPart mine = eva.ModuleInventoryPartReference;
            StoredPart it = Stored(mine).Find(s => Matches(s, want));
            if (it == null) throw new ApiException(v.GetDisplayName() + " carries no '" + want + "' (ksp_eva inventory lists what it carries).");
            AvailablePart ap = Info(it.partName);
            string variant = it.variantName ?? "";
            Box farWithRoom = null;   // FORK: R4-288 (r4) -- a container with room that is too far: said so, not "no room"
            int inReach = 0;
            foreach (Box b in Boxes(v, eva, 50, true))
            {
                if (!string.IsNullOrEmpty(intoSelector) && b.Part.flightID.ToString() != intoSelector.Trim() && b.Part.partInfo.title.IndexOf(intoSelector.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!b.InReach)
                {
                    if (farWithRoom == null && NoRoom(b.Inv, ap) == null) farWithRoom = b;
                    continue;
                }
                inReach++;
                int had = b.Inv.TotalAmountOfPartStored(it.partName), dest = -1;
                for (int i = 0; i < b.Inv.InventorySlots && dest < 0; i++)
                    if (!b.Inv.IsSlotEmpty(i) && b.Inv.CanStackInSlot(ap, variant, i) && b.Inv.HasStackingSpace(i)) dest = i;
                bool ok;
                if (dest >= 0) ok = b.Inv.UpdateStackAmountAtSlot(dest, b.Inv.GetStackAmountAtSlot(dest) + 1, variant);
                else
                {
                    dest = b.Inv.FirstEmptySlot();
                    if (dest < 0) continue;
                    ok = it.snapshot != null ? b.Inv.StoreCargoPartAtSlot(it.snapshot, dest) : b.Inv.StoreCargoPartAtSlot(it.partName, dest);
                }
                if (!ok || b.Inv.TotalAmountOfPartStored(it.partName) <= had) continue;   // no room there: the next container
                if (it.quantity > 1) mine.UpdateStackAmountAtSlot(it.slotIndex, it.quantity - 1, variant); else mine.ClearPartAtSlot(it.slotIndex);
                return new JObj().Add("stored", ap != null ? ap.title : it.partName).Add("part", it.partName).Add("into", b.Part.partInfo.title + " [" + b.Part.flightID + "] of " + b.Part.vessel.GetDisplayName());
            }
            string what = ap != null ? ap.title : it.partName;
            if (farWithRoom != null)
                throw new ApiException((inReach > 0 ? "No container within reach has room for " + what + "; " : "No container is within reach; ")
                    + farWithRoom.Part.partInfo.title + " [" + farWithRoom.Part.flightID + "] of " + farWithRoom.Part.vessel.GetDisplayName() + " has room but is " + Math.Round(farWithRoom.Distance, 1)
                    + " m away (a kerbal reaches a container from " + Math.Round(farWithRoom.Reach, 1) + " m). Walk to it first: ksp_eva walk target=\"" + farWithRoom.Part.vessel.GetDisplayName()
                    + "\" radius_m=" + Math.Round(Math.Max(0.5, farWithRoom.Reach * 0.6), 1) + ".");
            throw new ApiException((inReach > 0 ? "No container within reach has room for " + what : "No container with room for " + what + " is within 50 m")
                + ". ksp_eva inventory lists the containers near and their room.");
        }

        internal static IEnumerator Store(Call c, Args a, Vessel v, KerbalEVA eva)
        {
            string want = a.Str("part");
            if (string.IsNullOrEmpty(want)) throw new ApiException("Say what to put away: part=<a carried part's name or title, e.g. evaJetpack>.");
            JObj done = StoreOne(v, eva, want, a.Str("into") ?? a.Str("from"));
            yield return null;
            done.Add("inventory", Slots(eva.ModuleInventoryPartReference)).Add("room", Room(eva.ModuleInventoryPartReference));
            c.Result = done;
        }

        /// <summary>Volume (L) and mass (t) one of this part takes in an inventory.</summary>
        static void Needs(AvailablePart ap, out double litres, out double tonnes)
        {
            ModuleCargoPart cargo = ap != null && ap.partPrefab != null ? ap.partPrefab.FindModuleImplementing<ModuleCargoPart>() : null;
            litres = cargo != null ? cargo.packedVolume : 0;
            tonnes = ap != null && ap.partPrefab != null ? ap.partPrefab.mass + ap.partPrefab.GetResourceMass() : 0;
        }

        /// <summary>Whether the kerbal has a free slot and the volume and mass for one more of this part; why not, else null.</summary>
        static string NoRoom(ModuleInventoryPart mine, AvailablePart ap)
        {
            if (mine.TotalEmptySlots() == 0) return "no free slot";
            return TooBig(mine, ap);
        }

        /// <summary>FORK: R4-305 (r4) -- whether one more of this part goes over the inventory's volume or mass limit; why, else null.</summary>
        static string TooBig(ModuleInventoryPart mine, AvailablePart ap)
        {
            Needs(ap, out double l, out double t);
            if (mine.HasPackedVolumeLimit && mine.volumeCapacity + l > mine.packedVolumeLimit + 1e-6) return Math.Round(l) + " L needed, " + Math.Round(mine.packedVolumeLimit - mine.volumeCapacity, 1) + " L free";
            if (mine.HasMassLimit && mine.massCapacity + t > mine.massLimit + 1e-6) return Math.Round(t, 3) + " t needed, " + Math.Round(mine.massLimit - mine.massCapacity, 3) + " t free";
            return null;
        }

        /// <summary>make_room: the kerbal's jetpack, then its parachute, put into a container in reach until the part fits.</summary>
        static List<object> MakeRoom(Vessel v, KerbalEVA eva, AvailablePart ap)
        {
            var moved = new List<object>();
            foreach (string gear in new[] { "evaJetpack", "evaChute", "evaRepairKit", "evaScienceKit" })
            {
                if (NoRoom(eva.ModuleInventoryPartReference, ap) == null) break;
                while (Stored(eva.ModuleInventoryPartReference).Exists(s => s.partName == gear) && NoRoom(eva.ModuleInventoryPartReference, ap) != null)
                    moved.Add(StoreOne(v, eva, gear, null));
            }
            return moved;
        }

        // ------------------------------------------------------------------------------------------- place: the game's own Deploy

        /// <summary>The button inside an inventory slot of an open part menu (ButtonPlacePart: the slot's Deploy arrow), or null.</summary>
        static UnityEngine.UI.Button SlotButton(ModuleInventoryPart inv, int slot, string name)
        {
            foreach (UIPartActionInventory ui in UnityEngine.Object.FindObjectsOfType<UIPartActionInventory>())
                if (ui.inventoryPartModule == inv)
                    foreach (UIPartActionInventorySlot s in ui.GetComponentsInChildren<UIPartActionInventorySlot>(true))
                        if (s.slotIndex == slot)
                            foreach (UnityEngine.UI.Button b in s.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                                if (b.gameObject.name == name) return b;
            return null;
        }

        /// <summary>Nothing may stand closer than this (m) to where a part is set down.</summary>
        const double ClearM = 0.4;

        static readonly string[] GroundModules = { "ModuleGroundPart", "ModuleGroundSciencePart", "ModuleGroundExperiment", "ModuleGroundExpControl", "ModuleGroundCommsPart" };

        /// <summary>The stored part made a craft of its own, standing deployed where the game's placement put its preview: the state the
        /// game leaves after a kerbal's [Space] (a landed craft of type DeployedScienceController, deployedOnGround and the animation
        /// group deployed; seen in a save written just after one).</summary>
        static Vessel SpawnDeployed(StoredPart sp, AvailablePart ap, Vessel kerbal, Vector3d at, Quaternion facing, out string failed)
        {
            failed = null;
            CelestialBody body = kerbal.mainBody;
            var part = new ConfigNode("PART");
            if (sp.snapshot != null) sp.snapshot.Save(part);
            else { failed = "the stored part has no snapshot"; return null; }
            uint fid = ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState);
            part.SetValue("uid", fid.ToString(System.Globalization.CultureInfo.InvariantCulture), true);
            part.SetValue("mid", fid.ToString(System.Globalization.CultureInfo.InvariantCulture), true);
            part.SetValue("persistentId", FlightGlobals.GetUniquepersistentId().ToString(System.Globalization.CultureInfo.InvariantCulture), true);
            part.SetValue("parent", "0", true);
            part.SetValue("position", "0,0,0", true);
            part.SetValue("rotation", "0,0,0,1", true);
            bool science = false, control = false;
            foreach (ConfigNode m in part.GetNodes("MODULE"))
            {
                string name = m.GetValue("name");
                if (Array.IndexOf(GroundModules, name) >= 0)
                {
                    if (m.HasValue("deployedOnGround")) m.SetValue("deployedOnGround", "True");
                    else m.AddValue("deployedOnGround", "True");
                    if (m.HasValue("beingDeployed")) m.SetValue("beingDeployed", "False");
                    if (name != "ModuleGroundPart") science = true;
                    if (name == "ModuleGroundExpControl") control = true;
                }
                else if (name == "ModuleAnimationGroup") { if (m.HasValue("isDeployed")) m.SetValue("isDeployed", "True"); else m.AddValue("isDeployed", "True"); }
            }
            // FORK: R4-307 (r4) -- the game's own placing makes the control station a DeployedScienceController and an experiment, a
            // solar panel or an RTG a DeployedSciencePart (a save after stock placements); every science part was made a controller
            VesselType type = control ? VesselType.DeployedScienceController : science ? VesselType.DeployedSciencePart : VesselType.DeployedGroundPart;
            ConfigNode discovery = ProtoVessel.CreateDiscoveryNode(DiscoveryLevels.Owned, UntrackedObjectClass.A, 1e20, 1e20);
            var orbit = new Orbit(kerbal.orbit);
            ConfigNode vn = ProtoVessel.CreateVesselNode(ap.title, type, orbit, 0, new[] { part }, new[] { discovery });
            double lat = body.GetLatitude(at), lon = body.GetLongitude(at), alt = body.GetAltitude(at);
            double ground = body.TerrainAltitude(lat, lon, true);
            Quaternion srf = Quaternion.Inverse(body.bodyTransform.rotation) * facing;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            vn.SetValue("sit", "LANDED", true);
            vn.SetValue("landed", "True", true);
            vn.SetValue("splashed", "False", true);
            vn.SetValue("landedAt", body.bodyName, true);
            vn.SetValue("displaylandedAt", body.bodyName, true);
            vn.SetValue("lat", lat.ToString("R", inv), true);
            vn.SetValue("lon", lon.ToString("R", inv), true);
            vn.SetValue("alt", alt.ToString("R", inv), true);
            vn.SetValue("hgt", Math.Max(0.01, alt - ground).ToString("R", inv), true);
            vn.SetValue("nrm", "0,1,0", true);
            vn.SetValue("rot", srf.x.ToString("R", inv) + "," + srf.y.ToString("R", inv) + "," + srf.z.ToString("R", inv) + "," + srf.w.ToString("R", inv), true);
            ProtoVessel pv = null;
            try { pv = HighLogic.CurrentGame.AddVessel(vn); }
            catch (Exception ex) { failed = ex.Message; }
            if (pv == null || pv.vesselRef == null) { failed = failed ?? "the game made no craft of it"; return null; }
            return pv.vesselRef;
        }

        /// <summary>FORK: R4-307 (r4) -- the game's [Space] gives a placed experiment the placing scientist's skill: the part's
        /// ModuleGroundExperiment keeps it in ScienceModifierRate, a percent (5 with no scientist, the trait's DeployedScienceExpSkill
        /// x 100 with one: level 5 = 100), and writes it into the station's record of the experiment, which the save keeps
        /// (ScienceModifierRate, and ScienceValue = base x world x rate / 100: after a stock placement by a level 5 scientist 100 and
        /// 1.40625; ours 5 and 0.0703125). Our placement is not the game's, so every experiment ran at 5 %: the module and the
        /// record are set from the placer here (the record alone was written back to 5 by the module within seconds).</summary>
        static IEnumerator PlacerSkill(Vessel kerbal, Part p, JObj r)
        {
            ModuleGroundExperiment ge = p.FindModuleImplementing<ModuleGroundExperiment>();
            List<ProtoCrewMember> crew = kerbal.GetVesselCrew();
            ProtoCrewMember who = crew.Count > 0 ? crew[0] : null;
            float skill = ExpSkill(who, out string whoSaid);
            var o = new JObj().Add("placer", whoSaid);
            double partBefore = ge.ScienceModifierRate;
            double rate = skill > 0f ? Math.Round(skill * 100.0, 3) : partBefore;
            if (skill > 0f) ge.ScienceModifierRate = (float)rate;
            DeployedScienceExperiment ex = null;
            float until = Time.realtimeSinceStartup + 10f;
            while ((ex = PlacedExperiment(p.persistentId)) == null && Time.realtimeSinceStartup < until) yield return new WaitSec(0.5f);
            if (ex == null)
            {
                r.Add("science_rate", o.Add("rate_pct", Math.Round(rate, 1)).Add("joined_station", false).Add("note", "the experiment has not joined a science station within 10 s (none in reach, or it is "
                    + "not on and powered). The rate is set on the part only: whether it is kept when the part joins a station later is not known (after a reload the game gives an "
                    + "experiment the rate with no scientist, 5 %, unless its station had recorded more). Place the control station first, then the experiments; ksp_science action=deployed shows each rate_pct"));
                yield break;
            }
            double before = ex.ScienceModifierRate, valueBefore = ex.ScienceValue;
            o.Add("joined_station", true).Add("rate_pct_game", Math.Round(before, 1));
            if (Math.Abs(rate - before) > 0.001 && before > 0)
            {
                double value = valueBefore * rate / before;
                ge.ScienceModifierRate = (float)rate;
                ge.ScienceValue = (float)value;
                // the record's two are read-only properties: written through its own save and load, as a save load would
                var n = new ConfigNode("EXPERIMENT");
                ex.Save(n);
                var inv = CultureInfo.InvariantCulture;
                n.SetValue("ScienceValue", value.ToString("R", inv), true);
                n.SetValue("ScienceModifierRate", rate.ToString("R", inv), true);
                ex.Load(n);
            }
            r.Add("science_rate", o.Add("rate_pct", Math.Round(ex.ScienceModifierRate, 1)).Add("science_value", Math.Round(ex.ScienceValue, 5)));
        }

        /// <summary>FORK: R4-307 (r4) -- the station's record of the experiment placed as this part; null until it joins a station.</summary>
        static DeployedScienceExperiment PlacedExperiment(uint persistentId)
        {
            DeployedScience ds = DeployedScience.Instance;
            if (ds == null || ds.DeployedScienceClusters == null) return null;
            for (int i = 0; i < ds.DeployedScienceClusters.Count; i++)
            {
                DeployedScienceCluster cl = ds.DeployedScienceClusters.At(i);
                if (cl == null || cl.DeployedScienceParts == null) continue;
                foreach (DeployedSciencePart dp in cl.DeployedScienceParts)
                    if (dp != null && dp.PartId == persistentId && dp.Experiment != null) return dp.Experiment;
            }
            return null;
        }

        /// <summary>FORK: R4-307 (r4) -- a kerbal's DeployedScienceExpSkill (a fraction: 1 = 100 %) from its trait's EFFECT modifiers in the
        /// game's EXPERIENCE_TRAIT config, one per level 1..5 (stock Scientist 0.35, 0.45, 0.60, 0.80, 1); 0 when its trait has none.
        /// With Kerbal Experience off every kerbal counts as level 5. Level 0 is NOT KNOWN in stock: 0 (the game's rate is kept).</summary>
        static float ExpSkill(ProtoCrewMember who, out string said)
        {
            said = null;
            if (who == null) { said = "no kerbal"; return 0f; }
            string trait = who.experienceTrait != null ? who.experienceTrait.TypeName : who.trait;
            int level = who.experienceLevel;
            bool expOn = true;
            try { expOn = HighLogic.CurrentGame.Parameters.CustomParams<GameParameters.AdvancedParams>().KerbalExperienceEnabled(HighLogic.CurrentGame.Mode); } catch (Exception) { }
            if (!expOn) level = 5;
            said = who.name + " (" + trait + ", level " + level + (expOn ? "" : ": Kerbal Experience is off, every kerbal counts as level 5") + ")";
            float[] mods = null;
            foreach (ConfigNode t in GameDatabase.Instance.GetConfigNodes("EXPERIENCE_TRAIT"))
            {
                if (t.GetValue("name") != trait) continue;
                foreach (ConfigNode e in t.GetNodes("EFFECT"))
                {
                    if (e.GetValue("name") != "DeployedScienceExpSkill" || !e.HasValue("modifiers")) continue;
                    string[] parts = e.GetValue("modifiers").Split(',');
                    mods = new float[parts.Length];
                    for (int i = 0; i < parts.Length; i++) float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out mods[i]);
                }
            }
            if (mods == null || mods.Length == 0) return 0f;
            if (level <= 0) { said += "; level 0: the game's own rate for level 0 is not known, kept"; return 0f; }
            return mods[Math.Min(level, mods.Length) - 1];
        }

        internal static IEnumerator Place(Call c, Args a, Vessel v, KerbalEVA eva, EvaControl ctl, BridgeHost host)
        {
            string want = a.Str("part");
            if (string.IsNullOrEmpty(want)) throw new ApiException("Say which part to set down: part=<its name or title, from ksp_eva inventory>.");
            ModuleInventoryPart mine = eva.ModuleInventoryPartReference;
            if (mine == null) throw new ApiException("This kerbal has no inventory.");
            if (!v.LandedOrSplashed || !ctl.In(eva.st_idle_gr, eva.st_idle_b_gr)) throw new ApiException("A part is set down only by a kerbal standing still on the ground (" + ctl.State + ").");
            if (eva.PartPlacementMode) { try { mine.CancelPartPlacementMode(); } catch (Exception) { } yield return null; }
            string bubble = InBubble(v, (Vector3d)eva.transform.position, 3.0, null);   // FORK: R4-300 (r4)
            if (bubble != null) throw new ApiException(bubble);
            var r = new JObj();
            StoredPart slot = Stored(mine).Find(s => Matches(s, want));
            if (slot == null)
            {
                // not carried: from a container in reach, making room first if asked
                StoredPart there = null;
                foreach (Box b in Boxes(v, eva, 50, false)) { there = Stored(b.Inv).Find(s => Matches(s, want)); if (there != null) break; }
                if (there == null) throw new ApiException("Neither " + v.GetDisplayName() + " nor a container within 50 m holds '" + want + "'. ksp_eva inventory lists what is near.");
                AvailablePart need = Info(there.partName);
                string full = NoRoom(mine, need);
                if (full != null)
                {
                    if (!a.Bool("make_room", false))
                        throw new ApiException(v.GetDisplayName() + " has no room to carry " + (need != null ? need.title : there.partName) + " (" + full + "; carries " + Json.Write(Slots(mine))
                            + "). make_room=true puts the jetpack (then the parachute) into the container first; take them back after with ksp_eva take part=evaJetpack.");
                    r.Add("made_room", MakeRoom(v, eva, need));
                }
                r.Add("taken_first", TakeOne(v, eva, want, a.Str("from")));
                yield return null;
                slot = Stored(mine).Find(s => Matches(s, want));
                if (slot == null) throw new ApiException("Taken, but not found in the kerbal's inventory afterwards: " + Json.Write(r));
            }
            AvailablePart ap = Info(slot.partName);
            string title = ap != null ? ap.title : slot.partName;
            if (Kind(ap) == null) throw new ApiException(title + " is not a deployable part (only Breaking Ground deployed science parts are set down and deployed).");
            int index = slot.slotIndex;
            HashSet<ScreenMessage> shown = PartApi.ShownMessages();
            if (!mine.InventoryItemCanBeDeployed(index))
            {
                List<string> said = PartApi.NewMessages(shown);
                throw new ApiException("The game will not deploy " + title + " here" + (said.Count > 0 ? ": " + string.Join(" / ", said.ToArray()) : " (only on the surface of a body).") + (r.Count > 0 ? " Done so far: " + Json.Write(r) : ""));
            }
            // the game's own Deploy: the kerbal's menu, the slot's Deploy arrow, and the game's placement preview in front of the kerbal
            host.Note(v.GetDisplayName() + " is setting down " + title);
            if (UIPartActionController.Instance != null) UIPartActionController.Instance.SpawnPartActionWindow(eva.part);
            UnityEngine.UI.Button deploy = null;
            for (int i = 0; i < 30 && deploy == null; i++) { yield return null; deploy = SlotButton(mine, index, "ButtonPlacePart"); }
            if (deploy == null || !deploy.interactable) throw new ApiException("The game shows no Deploy for " + title + " in " + v.GetDisplayName() + "'s inventory." + (r.Count > 0 ? " Done so far: " + Json.Write(r) : ""));
            deploy.onClick.Invoke();
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until && !(eva.PartPlacementMode && mine.SelectedPart != null)) yield return null;
            if (!eva.PartPlacementMode || mine.SelectedPart == null)
            {
                List<string> said = PartApi.NewMessages(shown);
                throw new ApiException("The game did not start placing " + title + (said.Count > 0 ? ": " + string.Join(" / ", said.ToArray()) : "") + (r.Count > 0 ? " Done so far: " + Json.Write(r) : ""));
            }
            yield return new WaitSec(0.6f);   // the preview settles on the ground in front of the kerbal
            Part preview = mine.SelectedPart;
            Vector3d at = preview != null ? (Vector3d)preview.transform.position : (Vector3d)eva.transform.position;
            Quaternion facing = preview != null ? preview.transform.rotation : eva.transform.rotation;
            // something already standing there (another part, the craft): the game would not place it into it either
            string inTheWay = null; double nearest = double.MaxValue;
            foreach (Vessel x in FlightGlobals.Vessels)
            {
                if (x == null || x == v || !x.loaded || (x.GetWorldPos3D() - at).magnitude > 30) continue;
                foreach (Part q in x.parts)
                {
                    if (q == null || q == preview) continue;
                    double d = DistanceTo(q, at);
                    if (d < nearest) { nearest = d; inTheWay = q.partInfo.title + " of " + x.GetDisplayName(); }
                }
            }
#if DEV
            // (development: leave the game's placement on, for a real [Space] key press, to compare the game's own placing with ours)
            if (a.Bool("dev_stock", false)) { c.Result = r.Add("dev_stock", "the game's placement is on: press [Space]").Add("at_distance_m", Math.Round((at - (Vector3d)eva.transform.position).magnitude, 1)).Add("nearest_m", Math.Round(nearest, 2)); yield break; }
#endif
            // the game's [Space] would place it here; the bridge cannot press a key, so it makes the same placed part itself
            try { mine.CancelPartPlacementMode(); } catch (Exception) { }
            try { UIPartActionController.Instance.Deselect(true); } catch (Exception) { }
            yield return null;
            if (nearest < ClearM)
                throw new ApiException("Not set down: " + inTheWay + " is " + Math.Round(nearest, 2) + " m from where " + title + " would go (" + Math.Round((at - (Vector3d)eva.transform.position).magnitude, 1)
                    + " m in front of " + v.GetDisplayName() + "). Face open ground first (ksp_eva walk heading=<a clear way> distance_m=2), then place again. " + title + " is in the kerbal's inventory."
                    + (r.Count > 0 ? " Done so far: " + Json.Write(r) : ""));
            bubble = InBubble(v, at, 0.0, r);   // FORK: R4-300 (r4) -- where the preview put it
            if (bubble != null) throw new ApiException(bubble);
            StoredPart sp = Stored(mine).Find(s => s.slotIndex == index && s.partName == slot.partName);
            if (sp == null) throw new ApiException(title + " left the inventory while it was being placed: nothing was set down.");
            Vessel placed = SpawnDeployed(sp, ap, v, at, facing, out string failed);
            if (placed == null) throw new ApiException("The game could not make the placed " + title + ": " + failed + ". It is still in the inventory.");
            if (sp.quantity > 1) mine.UpdateStackAmountAtSlot(index, sp.quantity - 1, sp.variantName ?? ""); else mine.ClearPartAtSlot(index);
            // wait for it to load and stand
            float load = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < load && (placed == null || !placed.loaded || placed.packed)) { yield return new WaitSec(0.25f); placed = FlightGlobals.FindVessel(placed.id); }
            yield return new WaitSec(1.5f);
            Part p = placed != null && placed.parts.Count > 0 ? placed.parts[0] : null;
            r.Add("placed", p != null).Add("part", title).Add("craft", placed != null ? placed.GetDisplayName() : null);
            if (p != null)
            {
                r.Add("id", p.flightID).Add("ground_part", GroundPart(p))
                    .Add("lat", Math.Round(placed.latitude, 6)).Add("lon", Math.Round(placed.longitude, 6))
                    .Add("from_kerbal", Math.Round((p.transform.position - eva.transform.position).magnitude, 1) + " m, bearing " + Math.Round(SurfaceApi.Bearing(v.latitude, v.longitude, placed.latitude, placed.longitude)))
                    .Add("situation", placed.situation.ToString());
                // FORK: R4-307 (r4) -- the placing scientist's skill
                if (p.FindModuleImplementing<ModuleGroundExperiment>() != null) yield return PlacerSkill(v, p, r);
            }
            List<string> messages = PartApi.NewMessages(shown);
            messages.RemoveAll(m => m.StartsWith("[Space]") || m.StartsWith("[Escape]") || m.StartsWith("[J,L]"));
            if (messages.Count > 0) r.Add("game_said", messages);
            r.Add("inventory", Slots(mine));
            // FORK: R4-288 (r4) -- where each went (the jetpack can go into the pod, not the cargo container)
            if (r["made_room"] is List<object> moved && moved.Count > 0)
            {
                var put = new List<string>();
                foreach (object m in moved)
                    if (m is JObj j) put.Add(j["stored"] + " into " + j["into"]);
                r.Add("next", "put away to make room: " + string.Join("; ", put.ToArray()) + ". Take them back (ksp_eva take part=evaJetpack, part=evaChute) before flying off");
            }
            c.Result = r;
        }

        // ------------------------------------------------------------------------------------------- retrieve: the game's own Pick Up

        internal static IEnumerator Retrieve(Call c, Args a, Vessel v, KerbalEVA eva)
        {
            string selector = a.Str("part");
            if (string.IsNullOrEmpty(selector)) throw new ApiException("Say which deployed part: part=<its id or title> (ksp_science action=deployed lists them).");
            var pool = new List<Part>();
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                if (other == null || other == v || !other.loaded || other.isEVA) continue;
                foreach (Part p in other.parts) if (p.FindModuleImplementing<ModuleGroundPart>() != null && DistanceTo(p, eva.transform.position) < 30) pool.Add(p);
            }
            if (pool.Count == 0)
            {
                // FORK: R4-300 (r4) -- a deployed craft that is there but not loaded (LunaMultiplayer's safety bubble) said, not "none"
                foreach (Vessel other in FlightGlobals.Vessels)
                {
                    if (other == null || other == v || other.loaded || !IsDeployed(other) || other.mainBody != v.mainBody) continue;
                    double d = (other.mainBody.GetWorldSurfacePosition(other.latitude, other.longitude, other.altitude) - (Vector3d)eva.transform.position).magnitude;
                    if (d >= 30) continue;
                    throw new ApiException("'" + other.GetDisplayName() + "' (id " + other.persistentId + ") stands " + Math.Round(d, 1) + " m away, but the game has not loaded it, so it cannot be picked up: "
                        + (NotLoadedWhy(other) ?? "not loaded") + ". Recover it from the space centre instead (ksp_vessels action=recover name=" + other.persistentId + ").");
                }
            }
            // FORK: R4-304 (r4) -- the part's craft by its id or name too (ksp_science deployed and ksp_vessels give the craft's id); nothing
            // in reach matching says where the named part is, not the editor's "No part matches ... vessel_parts" (a kerbal beside its own
            // new station, 180 m from the one asked for, got only that)
            List<Part> found = MatchDeployed(pool, selector);
            if (found.Count == 0) throw new ApiException(NotInReach(v, eva, selector, pool));
            if (found.Count != 1) throw new ApiException(found.Count + " deployed parts match '" + selector + "': give its id.");
            Part part = found[0];
            ModuleGroundPart g = part.FindModuleImplementing<ModuleGroundPart>();
            string name = part.partInfo.name, title = part.partInfo.title;
            ModuleInventoryPart mine = eva.ModuleInventoryPartReference;
            int countBefore = mine != null ? mine.TotalAmountOfPartStored(name) : 0;
            HashSet<ScreenMessage> shown = PartApi.ShownMessages();
            g.RetrievePart();
            yield return new WaitSec(1.0f);
            int countAfter = mine != null ? mine.TotalAmountOfPartStored(name) : 0;
            var r = new JObj().Add("retrieved", countAfter > countBefore).Add("part", title);
            List<string> said = PartApi.NewMessages(shown);
            if (said.Count > 0) r.Add("game_said", said);
            if (mine != null) r.Add("inventory", Slots(mine));
            c.Result = r;
        }

        /// <summary>FORK: R4-304 (r4) -- a part id (flight or persistent), its craft's id or name, else the part's name or title; empty when none.</summary>
        static List<Part> MatchDeployed(List<Part> pool, string selector)
        {
            string s = selector.Trim();
            var r = new List<Part>();
            bool isId = uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id);
            foreach (Part p in pool)
                if ((isId && (p.flightID == id || p.persistentId == id || (p.vessel != null && p.vessel.persistentId == id)))
                    || (p.vessel != null && p.vessel.GetDisplayName().Equals(s, StringComparison.OrdinalIgnoreCase))) r.Add(p);
            if (r.Count > 0 || pool.Count == 0) return r;
            try { return PartApi.Select(pool, s); }
            catch (ApiException) { return r; }
        }

        /// <summary>FORK: R4-304 (r4) -- a deployed craft matches by its id or name, a part's id, or a part's name or title (loaded or not).</summary>
        static bool CraftMatches(Vessel x, string s, bool isId, uint id)
        {
            if (isId && x.persistentId == id) return true;
            if (x.GetDisplayName().Equals(s, StringComparison.OrdinalIgnoreCase)) return true;
            if (x.loaded)
            {
                foreach (Part p in x.parts)
                    if (isId ? (p.flightID == id || p.persistentId == id)
                             : (p.partInfo.title.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 || p.partInfo.name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            }
            else if (x.protoVessel != null)
            {
                foreach (ProtoPartSnapshot pp in x.protoVessel.protoPartSnapshots)
                {
                    if (isId) { if (pp.flightID == id || pp.persistentId == id) return true; continue; }
                    string title = pp.partInfo != null ? pp.partInfo.title : "", name = pp.partInfo != null ? pp.partInfo.name : pp.partName ?? "";
                    if (title.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            return false;
        }

        /// <summary>FORK: R4-304 (r4) -- why nothing within reach matched: where the named deployed craft is (nearest of those that match), loaded or not
        /// and why, and what to do; or what is in reach.</summary>
        static string NotInReach(Vessel kerbal, KerbalEVA eva, string selector, List<Part> pool)
        {
            string s = selector.Trim();
            bool isId = uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id);
            var inPool = new HashSet<Vessel>();
            foreach (Part p in pool) if (p.vessel != null) inPool.Add(p.vessel);
            Vector3d at = eva.transform.position;
            Vessel best = null; double bestD = double.MaxValue; int matches = 0;
            foreach (Vessel x in FlightGlobals.Vessels)
            {
                if (x == null || x == kerbal || x.isEVA || inPool.Contains(x) || x.mainBody != kerbal.mainBody) continue;
                if (!IsDeployed(x) || !CraftMatches(x, s, isId, id)) continue;
                matches++;
                double d = (x.mainBody.GetWorldSurfacePosition(x.latitude, x.longitude, x.altitude) - at).magnitude;
                if (d < bestD) { bestD = d; best = x; }
            }
            string inReach = "";
            if (pool.Count > 0)
            {
                var names = new List<string>();
                foreach (Part p in pool)
                {
                    if (names.Count == 6) { names.Add("..."); break; }
                    names.Add(p.partInfo.title + " [" + p.flightID + "] on '" + (p.vessel != null ? p.vessel.GetDisplayName() + "' (id " + p.vessel.persistentId + ")" : "?'"));
                }
                inReach = "Within 30 m: " + string.Join("; ", names.ToArray()) + ". ";
            }
            if (best == null)
                return (pool.Count > 0 ? "None of the deployed parts within 30 m matches '" + s + "'. " + inReach : "No deployed ground part within 30 m. ")
                    + "No other deployed craft on " + kerbal.mainBody.bodyName + " matches '" + s + "' either (ksp_science action=deployed lists them with their ids).";
            double bearing = SurfaceApi.Bearing(kerbal.latitude, kerbal.longitude, best.latitude, best.longitude);
            string where = "'" + best.GetDisplayName() + "' (id " + best.persistentId + ")" + (matches > 1 ? ", the nearest of " + matches + " deployed craft that match '" + s + "'," : "")
                + " stands " + Math.Round(bestD) + " m away on bearing " + Math.Round(bearing) + "; a deployed part is picked up from within 30 m. ";
            string what;
            if (best.loaded)
                what = "Walk there first (about " + Math.Ceiling(Math.Max(1.0, bestD - 20.0)) + " m on bearing " + Math.Round(bearing) + "), then retrieve again.";
            else
            {
                string why = NotLoadedWhy(best);
                what = why != null
                    ? "The game has not loaded it: " + why + ". Recover it from the space centre instead (ksp_vessels action=recover name=" + best.persistentId + ")."
                    : "The game has not loaded it (it loads craft near the one flown, about 2.5 km on the ground); walk to within 30 m (about "
                      + Math.Ceiling(Math.Max(1.0, bestD - 20.0)) + " m on bearing " + Math.Round(bearing) + "), then retrieve again, or recover it from the space centre (ksp_vessels action=recover name=" + best.persistentId + ").";
            }
            return where + what + (inReach.Length > 0 ? " " + inReach.TrimEnd() : "");
        }

        // ------------------------------------------------------------------------------------------- deployed science

        static JObj GroundPart(Part p)
        {
            var o = new JObj();
            ModuleGroundSciencePart g = p.FindModuleImplementing<ModuleGroundSciencePart>();
            if (g == null) return o;
            o.Add("role", Kind(p.partInfo)).Add("enabled", g.Enabled).Add("deployed", g.DeployedOnGround);
            if (!string.IsNullOrEmpty(g.PowerState)) o.Add("power_state", g.PowerState);
            if (!string.IsNullOrEmpty(g.ConnectionState)) o.Add("connection_state", g.ConnectionState);
            if (g.ControlUnitId != 0) { o.Add("control_station", Named(g.ControlUnitId)); if (g.DistanceToController < 1e9) o.Add("distance_to_station_m", Math.Round(g.DistanceToController, 1)); }
            if (g is ModuleGroundExperiment e)
                o.Add("science_done_pct", Math.Round(e.ScienceCompletedPercentage, 1)).Add("science_sent_pct", Math.Round(e.ScienceTransmittedPercentage, 1));
            if (g is ModuleGroundExpControl ctl)
                o.Add("range_m", ctl.controlUnitRange).Add("experiments_connected", ctl.experimentsConnected);
            return o;
        }

        /// <summary>A part's title, craft and flight id by its persistent id (the id the deployed-science clusters keep), loaded or not.</summary>
        static string PartName(uint persistentId, out string craft, out uint flightId)
        {
            craft = null; flightId = 0;
            foreach (Vessel x in FlightGlobals.Vessels)
            {
                if (x == null) continue;
                if (x.loaded) { foreach (Part p in x.parts) if (p.persistentId == persistentId) { craft = x.GetDisplayName(); flightId = p.flightID; return p.partInfo.title; } }
                else if (x.protoVessel != null) foreach (ProtoPartSnapshot pp in x.protoVessel.protoPartSnapshots) if (pp.persistentId == persistentId) { craft = x.GetDisplayName(); flightId = pp.flightID; return pp.partInfo != null ? pp.partInfo.title : pp.partName; }
            }
            return null;
        }

        static string Named(uint persistentId)
        {
            string t = PartName(persistentId, out string _, out uint fid);
            return (t ?? "(not found)") + " [" + (fid != 0 ? fid : persistentId) + "]";
        }

        /// <summary>ksp_science action=deployed: every deployed science station (the game keeps them loaded or not), its power,
        /// its parts and what each experiment has made and sent; and deployed parts with no station.</summary>
        /// <summary>FORK: R4-300 (r4) -- a craft of deployed parts (a station, an experiment, a ground part).</summary>
        static bool IsDeployed(Vessel x) => x.vesselType == VesselType.DeployedScienceController || x.vesselType == VesselType.DeployedSciencePart || x.vesselType == VesselType.DeployedGroundPart;

        /// <summary>FORK: R4-300 (r4) -- why an unloaded deployed craft is not loaded, when it is LunaMultiplayer's safety bubble; else null.</summary>
        static string NotLoadedWhy(Vessel x)
        {
            Vector3d at = x.mainBody.GetWorldSurfacePosition(x.latitude, x.longitude, x.altitude);
            string words = Multiplayer.SafetyBubbleAt(x.mainBody, at, out double _, out double _, out double _, out double _);
            return words == null ? null : "it stands " + words + " (in every player's game), so it never loads while another craft is flown and no station reads it";
        }

        /// <summary>
        /// FORK: R4-300 (r4) -- a part set down at this place (with margin m more) would be inside a LunaMultiplayer server's safety bubble:
        /// the refusal, with the way out; null when clear or not on a server. A station set down 100 m from the runway's spawn point was
        /// never loaded: the place reply said placed false, and neither the deployed read nor retrieve saw it.
        /// </summary>
        static string InBubble(Vessel kerbal, Vector3d at, double margin, JObj doneSoFar)
        {
            CelestialBody body = kerbal.mainBody;
            if (Multiplayer.SafetyBubbleAt(body, at, out double bubbleM, out double fromM, out double spLat, out double spLon) == null)
            {
                if (!(margin > 0) || double.IsNaN(bubbleM) || !(fromM < bubbleM + margin)) return null;
            }
            if (double.IsNaN(fromM)) return null;
            double lat = body.GetLatitude(at), lon = body.GetLongitude(at);
            double away = SurfaceApi.Bearing(spLat, spLon, lat, lon);
            return "Not set down: that spot is " + Math.Round(fromM) + " m from a launch site's spawn point, and this LunaMultiplayer server's safety bubble reaches " + Math.Round(bubbleM)
                + " m: inside it the game loads no craft but the one flown, so a deployed part there would never load (no science, no pick-up) in anyone's game. Walk out first: about "
                + Math.Ceiling(bubbleM - fromM + margin + 5.0) + " m on bearing " + Math.Round(away) + " (away from the spawn point), then place again."
                + (doneSoFar != null && doneSoFar.Count > 0 ? " Done so far: " + Json.Write(doneSoFar) : "");
        }

#if DEV
        /// <summary>Dev probe (R4-300): "lat,lon" on Kerbin: the nearest launch-site spawn point and the distance, as the safety bubble measures it.</summary>
        public static string DevBubble(string latlon)
        {
            string[] f = (latlon ?? "").Split(',');
            CelestialBody k = FlightGlobals.GetHomeBody();
            double lat = double.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture), lon = double.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture);
            Vector3d at = k.GetWorldSurfacePosition(lat, lon, k.TerrainAltitude(lat, lon, true));
            string site = Places.NearestSpawnPoint(k, at, out double d, out double spLat, out double spLon);
            return site + " " + Math.Round(d, 1) + " m (spawn point " + Math.Round(spLat, 5) + ", " + Math.Round(spLon, 5) + "), walk bearing " + Math.Round(SurfaceApi.Bearing(spLat, spLon, lat, lon));
        }
#endif

#if DEV
        /// <summary>Dev probe (R4-307): the PUBLIC fields and properties of a deployed part's ground modules and of the station's
        /// record of its experiment (by the part's persistent id), to compare a stock placement with ours.</summary>
        public static string DevGround(string id)
        {
            var sb = new System.Text.StringBuilder();
            const System.Reflection.BindingFlags pub = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            Action<string, object> dump = (title, o) =>
            {
                sb.Append("== " + title + " (" + o.GetType().FullName + ")\n");
                foreach (System.Reflection.FieldInfo f in o.GetType().GetFields(pub))
                {
                    if (f.DeclaringType == typeof(PartModule) || f.DeclaringType == typeof(MonoBehaviour) || f.DeclaringType == typeof(Behaviour) || f.DeclaringType == typeof(Component) || f.DeclaringType == typeof(UnityEngine.Object)) continue;
                    object x; try { x = f.GetValue(o); } catch (Exception e) { x = "!" + e.GetType().Name; }
                    sb.Append("  f " + f.Name + " = " + x + "\n");
                }
                foreach (System.Reflection.PropertyInfo p in o.GetType().GetProperties(pub))
                {
                    if (p.DeclaringType == typeof(PartModule) || p.DeclaringType == typeof(MonoBehaviour) || p.DeclaringType == typeof(Behaviour) || p.DeclaringType == typeof(Component) || p.DeclaringType == typeof(UnityEngine.Object)) continue;
                    if (p.GetIndexParameters().Length > 0 || !p.CanRead) continue;
                    object x; try { x = p.GetValue(o, null); } catch (Exception e) { x = "!" + e.GetType().Name; }
                    sb.Append("  p " + p.Name + " = " + x + (p.CanWrite && p.GetSetMethod() != null ? "  (settable)" : "") + "\n");
                }
            };
            uint pid = uint.Parse(id);
            foreach (Vessel v in FlightGlobals.Vessels)
                if (v != null && v.loaded)
                    foreach (Part p in v.parts)
                        if (p.persistentId == pid || p.flightID == pid)
                        {
                            sb.Append(v.GetDisplayName() + " type " + v.vesselType + " part pid " + p.persistentId + "\n");
                            foreach (PartModule m in p.Modules) if (Array.IndexOf(GroundModules, m.moduleName) >= 0) dump(m.moduleName, m);
                            DeployedScienceExperiment ex = PlacedExperiment(p.persistentId);
                            if (ex != null) dump("experiment record", ex);
                        }
            return sb.Length > 0 ? sb.ToString() : "no loaded part " + id;
        }
#endif

        internal static object Deployed(Args a)
        {
            // FORK: R4-308 (r4) -- the world by its shown name too ("The Mun" read "Nothing deployed": only "Mun" matched)
            string bodyArg = a.Str("body");
            CelestialBody wanted = Places.Body(bodyArg);
            if (!string.IsNullOrEmpty(bodyArg) && wanted == null) throw new ApiException("No world named '" + bodyArg + "'. The worlds: " + Places.AllNames() + ".");
            string bodyName = wanted != null ? wanted.bodyName : null;
            var o = new JObj();
            DeployedScience ds = DeployedScience.Instance;
            var stations = new List<object>();
            var inStation = new HashSet<uint>();   // parts and stations that are in a cluster
            var experimentsIn = new HashSet<string>();
            if (ds != null && ds.DeployedScienceClusters != null)
            {
                for (int i = 0; i < ds.DeployedScienceClusters.Count; i++)
                {
                    DeployedScienceCluster cl = ds.DeployedScienceClusters.At(i);
                    if (cl == null) continue;
                    string body = cl.DeployedBody != null ? cl.DeployedBody.bodyName : "?";
                    if (!string.IsNullOrEmpty(bodyName) && !body.Equals(bodyName, StringComparison.OrdinalIgnoreCase)) continue;
                    inStation.Add(cl.ControlModulePartId);
                    var s = new JObj().Add("body", body).Add("control_station", Named(cl.ControlModulePartId));
                    // FORK: R4-303 (r4) -- the game's station data keeps a recovered or destroyed part (and counts its power) until the save
                    // is loaded again: such parts are marked gone and the power is also given without them
                    if (PartName(cl.ControlModulePartId, out string _, out uint _) == null)
                        s.Add("station_gone", "the control station's craft is no longer in the game (recovered or destroyed); the game keeps this station's data until the save is loaded again");
                    s
                        .Add("station_on", cl.ControllerPartEnabled).Add("powered", cl.IsPowered).Add("power_units", cl.PowerAvailable + " of " + cl.PowerRequired + " needed");
                    if (cl.PartialPower) s.Add("partial_power", Math.Round(cl.PartialPowerMultiplier, 2));
                    if (cl.DataSendFailed) s.Add("data_send_failed", true);
                    double now = Planetarium.GetUniversalTime();
                    if (cl.LastScienceGeneratedUT > 0) s.Add("last_science_s_ago", Math.Round(now - cl.LastScienceGeneratedUT));
                    if (cl.LastScienceTransmittedUT > 0) s.Add("last_sent_s_ago", Math.Round(now - cl.LastScienceTransmittedUT));
                    var parts = new List<object>();
                    double goneMade = 0, goneNeed = 0, partsMade = 0; int goneCount = 0;
                    if (cl.DeployedScienceParts != null)
                        foreach (DeployedSciencePart dp in cl.DeployedScienceParts)
                        {
                            if (dp == null) continue;
                            inStation.Add(dp.PartId);
                            var p = new JObj().Add("part", Named(dp.PartId)).Add("enabled", dp.Enabled);
                            if (dp.PartId != cl.ControlModulePartId && PartName(dp.PartId, out string _, out uint _) == null)
                            {
                                p.Add("gone", "its craft is no longer in the game (recovered or destroyed); the game still counts it in this station until the station is loaded again (a craft flown within about 2.5 km of it)");
                                goneCount++; goneMade += dp.ActualPowerUnitsProduced; goneNeed += dp.PowerUnitsRequired;
                            }
                            else partsMade += dp.ActualPowerUnitsProduced;
                            if (dp.PowerUnitsProduced > 0) p.Add("power_made", dp.ActualPowerUnitsProduced + " of " + dp.PowerUnitsProduced);
                            if (dp.PowerUnitsRequired > 0) p.Add("power_needed", dp.PowerUnitsRequired);
                            if (dp.IsAntenna && dp.PartId != cl.ControlModulePartId) p.Add("antenna", true);
                            DeployedScienceExperiment ex = dp.Experiment;
                            if (ex != null)
                            {
                                experimentsIn.Add(ex.ExperimentId);
                                var e = new JObj().Add("experiment", ex.Experiment != null && !string.IsNullOrEmpty(ex.Experiment.experimentTitle) ? KSP.Localization.Localizer.Format(ex.Experiment.experimentTitle) : ex.ExperimentId).Add("id", ex.ExperimentId).Add("situation_ok", ex.ExperimentSituationValid)
                                    .Add("science_limit", Math.Round(ex.ScienceLimit, 2)).Add("made", Math.Round(ex.TotalScienceGenerated, 2)).Add("sent", Math.Round(ex.TransmittedScienceData, 2))
                                    .Add("stored", Math.Round(ex.StoredScienceData, 2))
                                    // FORK: R4-307 (r4) -- the rate the placer's skill gave it: 5 % with no scientist, up to 100 % (a level 5 scientist)
                                    .Add("rate_pct", Math.Round(ex.ScienceModifierRate, 1));
                                if (ex.ScienceLimit > 0) e.Add("made_pct", Math.Round(100.0 * ex.TotalScienceGenerated / ex.ScienceLimit, 1)).Add("sent_pct", Math.Round(100.0 * ex.TransmittedScienceData / ex.ScienceLimit, 1));
                                p.Add("experiment", e);
                            }
                            parts.Add(p);
                        }
                    s.Add("parts", parts);
                    if (goneCount > 0)
                    {
                        double made = cl.PowerAvailable - goneMade, need = cl.PowerRequired - goneNeed;
                        s.Add("power_units_without_gone", made + " of " + need + " needed").Add("powered_without_gone", made >= need)
                         .Add("gone_note", goneCount + " part" + (goneCount == 1 ? " is" : "s are") + " no longer in the game but still counted in the game's station data until the station is loaded again (a craft flown within about 2.5 km of it; loading the save alone drops the row but keeps the count); power_units_without_gone is the count without "
                              + (goneCount == 1 ? "it" : "them") + ", what the station reads once loaded");
                    }
                    // (after a save load the gone part is no longer listed, but the station keeps the old power count until it is loaded:
                    // the listed parts make less than it counts)
                    else if (partsMade < cl.PowerAvailable - 0.5)
                        s.Add("power_units_by_parts", partsMade + " of " + cl.PowerRequired + " needed").Add("powered_by_parts", partsMade >= cl.PowerRequired)
                         .Add("stale_note", "the station counts more power (power_units) than its listed parts make: a part was recovered or destroyed and the save loaded since; the game keeps the old count until the station is loaded again (a craft flown within about 2.5 km of it). power_units_by_parts counts the parts listed, what it reads once loaded");
                    stations.Add(s);
                }
            }
            o.Add("stations", stations);
            // deployed parts on loaded craft that are in no station (none in range, or no station at all)
            var loose = new List<object>();
            foreach (Vessel x in FlightGlobals.Vessels)
            {
                if (x == null || !x.loaded) continue;
                if (!string.IsNullOrEmpty(bodyName) && !x.mainBody.bodyName.Equals(bodyName, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (Part p in x.parts)
                {
                    ModuleGroundSciencePart g = p.FindModuleImplementing<ModuleGroundSciencePart>();
                    if (g == null || inStation.Contains(p.persistentId)) continue;
                    var l = new JObj().Add("part", p.partInfo.title + " [" + p.flightID + "]").Add("craft", x.GetDisplayName()).Add("state", GroundPart(p));
                    if (g is ModuleGroundExperiment ge && experimentsIn.Contains(ge.experimentId))
                        l.Add("why", "a station here already has a " + ge.experimentId + ": the game connects one of each experiment to a station (its log: 'already has this Experiment Connected')");
                    else if (g.ControlUnitId == 0) l.Add("why", "no Experiment Control Station within its range (20 m for the Probodobodyne station)");
                    loose.Add(l);
                }
            }
            if (loose.Count > 0) o.Add("not_in_a_station", loose);
            // FORK: R4-300 (r4) -- deployed craft the game has not loaded and no station knows: on a LunaMultiplayer server one set down
            // in the safety bubble (100 m round a launch site's spawn point) is never loaded, so it showed as "Nothing deployed"
            var unloaded = new List<object>();
            foreach (Vessel x in FlightGlobals.Vessels)
            {
                if (x == null || x.loaded || !IsDeployed(x) || x.protoVessel == null) continue;
                if (!string.IsNullOrEmpty(bodyName) && !x.mainBody.bodyName.Equals(bodyName, StringComparison.OrdinalIgnoreCase)) continue;
                bool known = false;
                foreach (ProtoPartSnapshot pp in x.protoVessel.protoPartSnapshots) if (pp != null && inStation.Contains(pp.persistentId)) known = true;
                if (known || unloaded.Count >= 10) continue;
                unloaded.Add(new JObj().Add("craft", x.GetDisplayName()).Add("id", x.persistentId).Add("body", x.mainBody.bodyName)
                    .Add("lat", Math.Round(x.latitude, 5)).Add("lon", Math.Round(x.longitude, 5)).Add("why", NotLoadedWhy(x) ?? "not loaded: the game loads craft near the one flown (about 2.5 km on the ground)"));
            }
            if (unloaded.Count > 0) o.Add("not_loaded", unloaded);
            if (stations.Count == 0 && loose.Count == 0 && unloaded.Count == 0)
                o.Add("note", ds == null ? "No deployed science in this game (Breaking Ground is not running, or nothing has been deployed)." : "Nothing deployed" + (string.IsNullOrEmpty(bodyName) ? "" : " on " + bodyName) + ".");
            return o;
        }

        // ------------------------------------------------------------------------------------------- at the build

        /// <summary>ksp_build's per-part "inventory": cargo parts put into the part's own inventory, as dragging them in does in
        /// the editor. Entries: a part name or title ("DeployedGoExOb"), "name x3", or {"part": name, "qty": n}.</summary>
        internal static void Fill(Part part, string id, List<object> entries, List<string> warnings, List<string> notes)
        {
            ModuleInventoryPart inv = part.FindModuleImplementing<ModuleInventoryPart>();
            if (inv == null) { warnings.Add("'" + id + "' (" + part.partInfo.title + ") has no inventory: its \"inventory\" was ignored. Cargo containers and crew pods have one."); return; }
            var put = new List<string>();
            foreach (object entry in entries)
            {
                string name; int qty = 1;
                if (entry is Dictionary<string, object> d) { var e = new Args(d); name = e.Str("part"); qty = Math.Max(1, e.Int("qty", e.Int("quantity", 1))); }
                else
                {
                    name = Convert.ToString(entry)?.Trim();
                    int x = name != null ? name.LastIndexOf(" x", StringComparison.OrdinalIgnoreCase) : -1;
                    if (x > 0 && int.TryParse(name.Substring(x + 2), out int n)) { qty = Math.Max(1, n); name = name.Substring(0, x).Trim(); }
                }
                if (string.IsNullOrEmpty(name)) { warnings.Add("'" + id + "' inventory: an entry with no part name was skipped."); continue; }
                AvailablePart ap;
                try { ap = PartCatalog.Find(name); }
                catch (ApiException ex) { warnings.Add("'" + id + "' inventory: " + ex.Message); continue; }
                if (!PartCatalog.IsUnlocked(ap)) { warnings.Add("'" + id + "' inventory: '" + ap.title + "' is not researched in this save (needs " + ap.TechRequired + ")."); continue; }
                if (ap.partPrefab == null || ap.partPrefab.FindModuleImplementing<ModuleCargoPart>() == null) { warnings.Add("'" + id + "' inventory: '" + ap.title + "' is not a cargo part (it cannot be stored)."); continue; }
                int stored = 0;
                for (int k = 0; k < qty; k++)
                {
                    int slot = -1;
                    for (int i = 0; i < inv.InventorySlots && slot < 0; i++)
                        if (!inv.IsSlotEmpty(i) && inv.CanStackInSlot(ap, "", i) && inv.HasStackingSpace(i)) slot = i;
                    bool ok;
                    int had = inv.TotalAmountOfPartStored(ap.name);
                    if (slot >= 0) ok = inv.UpdateStackAmountAtSlot(slot, inv.GetStackAmountAtSlot(slot) + 1, "");
                    else
                    {
                        slot = inv.FirstEmptySlot();
                        if (slot < 0) { warnings.Add("'" + id + "' inventory is full (" + inv.InventorySlots + " slots): " + (qty - k) + " x '" + ap.title + "' left out."); break; }
                        ok = inv.StoreCargoPartAtSlot(ap.name, slot);
                    }
                    if (!ok || inv.TotalAmountOfPartStored(ap.name) <= had) { warnings.Add("'" + id + "' inventory: the game refused '" + ap.title + "' (" + Json.Write(Room(inv)) + "): " + (qty - k) + " left out."); break; }
                    stored++;
                }
                if (stored > 0) put.Add(ap.title + (stored > 1 ? " x" + stored : ""));
            }
            if (put.Count > 0) notes.Add("'" + id + "' holds " + string.Join(", ", put.ToArray()) + " (" + Json.Write(Room(inv)) + ")");
        }

#if DEV
        // ------------------------------------------------------------------------------------------- the placement, step by step

        /// <summary>(Development: the game's placement steps one at a time, to learn what Deploy does. step: state, can, click,
        /// mode_on, mode_off, deploy, cancel; slot.)</summary>
        internal static object Probe(Args a)
        {
            Vessel v = FlightApi.Active();
            KerbalEVA eva = v != null && v.isEVA ? v.rootPart.FindModuleImplementing<KerbalEVA>() : null;
            if (eva == null) throw new ApiException("Not a kerbal on EVA.");
            ModuleInventoryPart inv = eva.ModuleInventoryPartReference;
            if (a.Has("container"))   // a container's inventory (part id) instead of the kerbal's
            {
                Part box = null;
                foreach (Vessel x in FlightGlobals.Vessels) if (x != null && x.loaded) foreach (Part p in x.parts) if (p.flightID.ToString() == a.Str("container")) box = p;
                if (box == null) throw new ApiException("No loaded part " + a.Str("container"));
                inv = box.FindModuleImplementing<ModuleInventoryPart>();
            }
            int slot = a.Int("slot", 0);
            var o = new JObj();
            string step = a.Str("step") ?? "state";
            try
            {
                switch (step)
                {
                    case "can": o.Add("can_deploy", inv.InventoryItemCanBeDeployed(slot)); break;
                    case "click": inv.SlotClickedFirst(slot); break;
                    case "mode_on": o.Add("returned", eva.SetPartPlacementMode(true, inv)); break;
                    case "mode_off": o.Add("returned", eva.SetPartPlacementMode(false, inv)); break;
                    case "deploy": inv.DeployInventoryItem(slot); break;
                    case "cancel": inv.CancelPartPlacementMode(); break;
                    case "add": o.Add("returned", inv.StoreCargoPartAtSlot(a.Str("part"), inv.FirstEmptySlot())); break;   // a part put straight into the inventory
                    case "return_held": if (UIPartActionControllerInventory.Instance != null) UIPartActionControllerInventory.Instance.ReturnHeldPart(); break;
                    case "clear": o.Add("returned", inv.ClearPartAtSlot(slot)); break;
                    case "paw": UIPartActionController.Instance.SpawnPartActionWindow(inv.part); break;
                    case "slot_buttons": case "slot_button":   // the buttons inside the slot (the Deploy arrow), listed or one pressed by name
                    {
                        var names = new List<object>();
                        foreach (UIPartActionInventory ui0 in UnityEngine.Object.FindObjectsOfType<UIPartActionInventory>())
                            if (ui0.inventoryPartModule == inv)
                                foreach (UIPartActionInventorySlot s in ui0.GetComponentsInChildren<UIPartActionInventorySlot>(true))
                                    if (s.slotIndex == slot)
                                        foreach (UnityEngine.UI.Button b in s.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                                        {
                                            names.Add(b.gameObject.name + (b.gameObject.activeInHierarchy ? "" : " (hidden)") + (b.interactable ? "" : " (off)"));
                                            if (step == "slot_button" && b.gameObject.name == a.Str("name")) { b.onClick.Invoke(); o.Add("pressed", b.gameObject.name); }
                                        }
                        o.Add("slot_buttons", names);
                        break;
                    }
                    case "slot_click":   // a player's click on the slot in the open part menu (button: left|right)
                    {
                        UIPartActionInventorySlot hit = null;
                        foreach (UIPartActionInventory ui0 in UnityEngine.Object.FindObjectsOfType<UIPartActionInventory>())
                            if (ui0.inventoryPartModule == inv)
                                foreach (UIPartActionInventorySlot s in ui0.GetComponentsInChildren<UIPartActionInventorySlot>(true))
                                    if (s.slotIndex == slot) hit = s;
                        if (hit == null) { o.Add("slot_ui", "not found (is the part's menu open?)"); break; }
                        var ev = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                        { button = a.Str("button") == "right" ? UnityEngine.EventSystems.PointerEventData.InputButton.Right : UnityEngine.EventSystems.PointerEventData.InputButton.Left, clickCount = 1 };
                        hit.OnPointerClick(ev);
                        o.Add("slot_ui", "clicked");
                        break;
                    }
                }
            }
            catch (Exception ex) { o.Add("threw", ex.GetType().Name + ": " + ex.Message).Add("stack", (ex.StackTrace ?? "").Split('\n')); }
            o.Add("step", step).Add("placement_mode", eva.PartPlacementMode).Add("construction_mode", eva.InConstructionMode).Add("able_to_place", inv.AbleToPlaceParts)
                .Add("kerbal_mode", inv.kerbalMode).Add("on_eva", inv.IsKerbalOnEVA).Add("fsm", eva.fsm != null && eva.fsm.CurrentState != null ? eva.fsm.CurrentState.name : "?");
            Part sel = inv.SelectedPart;
            if (sel != null) o.Add("selected_part", sel.partInfo.title + " vessel=" + (sel.vessel != null ? sel.vessel.GetDisplayName() : "none") + " from_kerbal_m=" + Math.Round((sel.transform.position - eva.transform.position).magnitude, 2));
            UIPartActionControllerInventory ui = UIPartActionControllerInventory.Instance;
            if (ui != null)
            {
                o.Add("ui_cargo_part", ui.CurrentCargoPart != null ? ui.CurrentCargoPart.partInfo.title : null).Add("ui_inventory", ui.CurrentInventory != null ? ui.CurrentInventory.part.partInfo.title : null)
                    .Add("ui_kerbal_in_range", ui.IsKerbalWithinRange(inv)).Add("ui_slot_clicked", ui.CurrentInventorySlotClicked != null ? ui.CurrentInventorySlotClicked.slotIndex.ToString() : null)
                    .Add("ui_held_out_of_windows", ui.isHeldPartOutOfActionWindows).Add("ui_module_cargo", ui.CurrentModuleCargoPart != null ? ui.CurrentModuleCargoPart.part.partInfo.title : null);
            }
            o.Add("slots", Slots(inv)).Add("room", Room(inv));
            var near = new List<object>();
            foreach (Vessel x in FlightGlobals.Vessels)
                if (x != null && x != v && x.loaded && (x.GetWorldPos3D() - v.GetWorldPos3D()).magnitude < 40)
                    near.Add(x.GetDisplayName() + " (" + x.vesselType + ", " + x.parts.Count + " parts, " + Math.Round((x.GetWorldPos3D() - v.GetWorldPos3D()).magnitude, 1) + " m)");
            o.Add("vessels_near", near);
            var said = new List<object>();
            try { if (ScreenMessages.Instance != null && ScreenMessages.Instance.ActiveMessages != null) foreach (ScreenMessage m in ScreenMessages.Instance.ActiveMessages) if (m != null) said.Add(m.message); } catch (Exception) { }
            o.Add("screen", said);
            return o;
        }
#endif
    }
}
