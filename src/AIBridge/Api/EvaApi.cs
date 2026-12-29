using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Kerbals outside their ships: going out, walking, the jetpack, ladders, flags and getting back in.</summary>
    public static class EvaApi
    {
        static BridgeHost host;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Async("eva", "Extra-vehicular activity. params: {action: status|start|walk|fly|board|parts|repair|let_go|chute|get_up|jump|jetpack|flag|inventory|take|store|place|retrieve|stop, kerbal, part, from, into, make_room, lat, lon, target, heading, distance_m, radius_m, run, on, name, speed, chute}", Eva);
#if DEV
            Rpc.Sync("eva_place_probe", "(dev) The game's placement steps one at a time. params: {step: state|can|click|mode_on|mode_off|deploy|cancel, slot}", EvaCargo.Probe);   // FORK: R4-284 (r4)
#endif
        }

        static KerbalEVA Kerbal(Vessel v) => v != null && v.isEVA ? v.rootPart.FindModuleImplementing<KerbalEVA>() : null;

        static KerbalEVA RequireKerbal()
        {
            Vessel v = FlightApi.Active();
            KerbalEVA eva = Kerbal(v);
            if (eva == null) throw new ApiException("The vessel being flown is not a kerbal on EVA. Use action start to send one out, or switch_vessel to one already outside.");
            return eva;
        }

        static JObj Status(Vessel v)
        {
            var o = new JObj();
            KerbalEVA eva = Kerbal(v);
            if (eva == null)
            {
                o.Add("on_eva", false);
                var crew = new List<object>();
                // FORK: cs40 -- sec. 3.1: who can repair, and the kits carried, before going out
                foreach (ProtoCrewMember k in v.GetVesselCrew())
                {
                    int kits = KitsIn(k.InventoryNode);
                    crew.Add(k.name + " (" + k.experienceTrait.Title + " level " + k.experienceLevel + (kits > 0 ? ", " + kits + " repair kit" + (kits == 1 ? "" : "s") : "") + ")");
                }
                o.Add("crew_aboard", crew);
                var stores = new JObj();
                foreach (Part p in v.parts)
                {
                    ModuleInventoryPart inv = p.FindModuleImplementing<ModuleInventoryPart>();
                    int kits = Kits(inv);
                    if (kits > 0) stores.Add(p.partInfo.title + " [" + p.flightID + "]", kits);
                }
                if (stores.Count > 0) o.Add("repair_kits_in_parts", stores);
                var outside = new List<object>();
                foreach (Vessel other in FlightGlobals.Vessels)
                    if (other != null && other.isEVA && other.loaded) outside.Add(new JObj().Add("name", other.GetDisplayName()).Add("id", other.persistentId).Add("distance_m", Math.Round((other.GetWorldPos3D() - v.GetWorldPos3D()).magnitude, 1)));
                if (outside.Count > 0) o.Add("kerbals_outside", outside);
                return o;
            }
            EvaControl ctl = EvaControl.For(eva);
            o.Add("on_eva", true);
            o.Add("kerbal", v.GetDisplayName());
            // FORK: cs40 -- sec. 3.1: can this kerbal repair, with what, and what is broken near by
            List<ProtoCrewMember> me = v.GetVesselCrew();
            if (me.Count > 0) o.Add("trait", me[0].experienceTrait.Title).Add("level", me[0].experienceLevel);
            o.Add("repair_skill", RepairSkill(v));
            ModuleInventoryPart carried = eva.ModuleInventoryPartReference;
            o.Add("repair_kits", Kits(carried));
            o.Add("inventory", Carried(carried));
            var brokenNear = new List<object>();
            foreach (EvaButton b in EvaButtons(v, null, 50))
                if (b.IsRepair && b.Broken) brokenNear.Add(Describe(b, v));
            if (brokenNear.Count > 0) o.Add("broken_parts_near", brokenNear);
            o.Add("doing", ctl.State);
            o.Add("body", Places.Name(v.mainBody));
            o.Add("situation", v.situation.ToString());
            o.Add("lat", Math.Round(v.latitude, 6)).Add("lon", Math.Round(v.longitude, 6));
            if (v.LandedOrSplashed || v.radarAltitude < 5000) o.Add("facing", Math.Round(Facing(v, eva)));
            if (v.radarAltitude < 5000) o.Add("height_above_ground_m", Math.Round(v.radarAltitude, 1));
            if (v.LandedOrSplashed || v.radarAltitude < 5000) o.Add("speed", Math.Round(v.srfSpeed, 2));
            o.Add("on_ladder", eva.OnALadder);
            double power = eva.linPower / Math.Max(0.01, v.totalMass), gravity = Guidance.LocalGravity(v);
            var pack = new JObj().Add("fitted", eva.HasJetpack);
            if (eva.HasJetpack)
            {
                pack.Add("on", eva.JetpackDeployed).Add("propellant", Math.Round(eva.Fuel, 2) + "/" + Math.Round(eva.FuelCapacity, 2));
                if (v.LandedOrSplashed || v.radarAltitude < 2000) pack.Add("can_lift_here", power > gravity * 1.15);
            }
            o.Add("jetpack", pack);
            // FORK: R4-259 (r4) -- the kerbal's own parachute and whether it is armed
            ModuleParachute chute = KerbalChute(eva);
            if (chute != null) o.Add("chute", ChuteState(chute));
            Part hatch = ctl.HatchInReach;
            if (hatch != null) o.Add("hatch_in_reach", hatch.partInfo.title + " of " + hatch.vessel.GetDisplayName());
            if (ctl.LadderInReach && !eva.OnALadder) o.Add("ladder_in_reach", true);

            var near = new List<object>();
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                if (other == null || other == v || !other.loaded) continue;
                if (other.vesselType == VesselType.Debris || other.vesselType == VesselType.SpaceObject) continue;
                double d = (other.GetWorldPos3D() - v.GetWorldPos3D()).magnitude;
                if (d > 2500) continue;
                var n = new JObj().Add("name", other.GetDisplayName()).Add("id", other.persistentId).Add("type", other.vesselType.ToString().ToLowerInvariant()).Add("distance_m", Math.Round(d, 1));
                if (!v.LandedOrSplashed) n.Add("relative_speed", Math.Round((v.obt_velocity - other.obt_velocity).magnitude, 2));
                if (v.LandedOrSplashed && other.LandedOrSplashed) n.Add("bearing", Math.Round(SurfaceApi.Bearing(v.latitude, v.longitude, other.latitude, other.longitude)));
                Part seat = FreeSeat(other, eva.transform.position, true);
                if (seat != null && seat.airlock != null)
                {
                    n.Add("nearest_hatch_m", Math.Round((seat.airlock.position - eva.transform.position).magnitude, 1));
                    // FORK: R4-290 (r4) -- a tipped-over craft whose free hatches all face the ground
                    string down = AgainstGround(seat);
                    if (down != null) n.Add("hatch_blocked", "tipped over: " + down + "; nobody can board it");
                }
                else if (other.GetCrewCapacity() > 0) n.Add("seats", "full");
                near.Add(n);
            }
            if (near.Count > 0) o.Add("nearby", near);
            JObj ap = Autopilot.I.Status();
            if (Autopilot.I.Program != null) o.Add("program", Autopilot.I.Program.Name + ": " + Autopilot.I.Program.Phase);
            else if (ap["last_program"] != null) o.Add("last_program", ap["last_program"]);
            return o;
        }

#if DEV
        /// <summary>A kerbal turned on the spot to a compass bearing. The kerbal's own body is turned, and with it the way the
        /// kerbal last meant to go, which the game turns it back towards as soon as it moves.</summary>
        static void Turn(KerbalEVA eva, Vessel v, double degrees)
        {
            double heading = degrees * Math.PI / 180.0;
            Vector3d up = FlightGlobals.getUpAxis(v.mainBody, v.CoMD);
            Vector3d east = Vector3d.Cross(up, v.mainBody.transform.up).normalized, north = Vector3d.Cross(east, up);
            Vector3 ahead = (Vector3)(north * Math.Cos(heading) + east * Math.Sin(heading));
            Quaternion to = Quaternion.LookRotation(ahead, (Vector3)up);
            Rigidbody body = eva.part != null ? eva.part.rb : null;
            Unpin(eva);
            eva.transform.rotation = to;
            if (body != null) { body.rotation = to; body.angularVelocity = Vector3.zero; }
            FieldInfo meant = typeof(KerbalEVA).GetField("tgtFwd", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (meant != null) meant.SetValue(eva, ahead);
        }

        /// <summary>A kerbal that has stood still for a moment is pinned to the spot by the game (a fixed joint to the world, so
        /// that it does not creep down a slope), facing as it stands: moved or turned, it is pulled back. The pin is taken off;
        /// the game puts a new one on where the kerbal comes to stand. (The same pins are why every kerbal near by is found a
        /// metre or two off after the game's own set-position has been used on one of them: the world is shifted to keep the
        /// flown vessel near its middle, and the pins are not shifted with it.)</summary>
        static void Unpin(KerbalEVA eva)
        {
            BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            MethodInfo off = typeof(KerbalEVA).GetMethod("RemoveRBAnchor", hidden, null, Type.EmptyTypes, null);
            FieldInfo count = typeof(KerbalEVA).GetField("kerbalAnchorTimeCounter", hidden);
            try
            {
                if (off != null) off.Invoke(eva, null);
                if (count != null) count.SetValue(eva, 0f);
            }
            catch (Exception) { }
        }
#endif

        // ---------------------------------------------------------------- cs40: buttons on other craft, and repair
        // FORK: cs40 -- secs. 2, 3.2, 3.3: the game's EventRepairExternal on
        // ModuleDeployablePart and ModuleWheelDamage wants a repair skill above 0 (with kerbal experience on or off), a kerbal
        // on EVA, and the module's repairKitsNecessary evaRepairKits, which it uses up. It does not check the range: only the
        // right-click menu does, by the event's unfocusedRange from the flown kerbal to the part. The bridge checks all four
        // before pressing, so that a refusal says why and nothing is used up.

        const string RepairEvent = "EventRepairExternal", RepairKit = "evaRepairKit";
        static readonly FieldInfo kitsNeededDeploy = typeof(ModuleDeployablePart).GetField("repairKitsNecessary", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo kitsNeededWheel = typeof(ModuleWheels.ModuleWheelDamage).GetField("repairKitsNecessary", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        /// <summary>An EVA-only button on a part of another craft, and how far the flown kerbal is from that part.</summary>
        sealed class EvaButton
        {
            public Part Part; public PartModule Module; public BaseEvent Event; public double Distance;
            public bool IsRepair => Event.name == RepairEvent;
            public bool Broken => EvaApi.Broken(Module);
        }

        static int RepairSkill(Vessel v)
        {
            try { return v.VesselValues.RepairSkill.value; } catch (Exception) { return 0; }
        }

        static int Kits(ModuleInventoryPart inv)
        {
            try { return inv != null ? inv.TotalAmountOfPartStored(RepairKit) : 0; } catch (Exception) { return 0; }
        }

        /// <summary>Repair kits in a kerbal's saved inventory (a kerbal aboard has no inventory module, only this node).</summary>
        static int KitsIn(ConfigNode node)
        {
            if (node == null) return 0;
            int n = 0;
            if (node.GetValue("partName") == RepairKit) n += int.TryParse(node.GetValue("quantity"), out int q) ? Math.Max(1, q) : 1;
            foreach (ConfigNode child in node.GetNodes()) n += KitsIn(child);
            return n;
        }

        static List<object> Carried(ModuleInventoryPart inv)
        {
            var list = new List<object>();
            if (inv == null || inv.storedParts == null) return list;
            for (int i = 0; i < inv.storedParts.Count; i++)
            {
                StoredPart s = inv.storedParts.At(i);
                if (s == null || s.IsEmpty || string.IsNullOrEmpty(s.partName)) continue;
                AvailablePart ap = PartLoader.getPartInfoByName(s.partName);
                list.Add((ap != null ? ap.title : s.partName) + (s.quantity > 1 ? " x" + s.quantity : ""));
            }
            return list;
        }

        static bool Broken(PartModule m)
        {
            switch (m)
            {
                case ModuleDeployablePart dp: return dp.deployState == ModuleDeployablePart.DeployState.BROKEN;
                case ModuleWheels.ModuleWheelDamage wd: return wd.isDamaged && wd.isRepairable;
            }
            return false;
        }

        static int KitsNeeded(PartModule m)
        {
            object n = null;
            try
            {
                if (m is ModuleDeployablePart && kitsNeededDeploy != null) n = kitsNeededDeploy.GetValue(m);
                else if (m is ModuleWheels.ModuleWheelDamage && kitsNeededWheel != null) n = kitsNeededWheel.GetValue(m);
            }
            catch (Exception) { }
            return n is int i ? i : 1;
        }

        static string StateOf(PartModule m)
        {
            switch (m)
            {
                case ModuleDeployablePart dp: return dp.deployState.ToString().ToLowerInvariant();
                case ModuleWheels.ModuleWheelDamage wd: return wd.isDamaged ? "damaged" : "working";
            }
            return "";
        }

        /// <summary>The EVA-only buttons (guiActiveUnfocused and externalToEVAOnly) on parts of other craft within a distance
        /// of the flown kerbal, nearest first; a broken part's repair is listed even where the game has not switched it on yet.</summary>
        static List<EvaButton> EvaButtons(Vessel kerbal, Vessel only, double within)
        {
            var list = new List<EvaButton>();
            Vector3d here = kerbal.transform.position;
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                if (other == null || other == kerbal || !other.loaded || other.isEVA || other.vesselType == VesselType.Flag) continue;
                if (only != null && other != only) continue;
                foreach (Part p in other.parts)
                {
                    double d = ((Vector3d)p.transform.position - here).magnitude;
                    if (d > within) continue;
                    foreach (PartModule m in p.Modules)
                        foreach (BaseEvent e in m.Events)
                        {
                            if (!e.guiActiveUnfocused || !e.externalToEVAOnly) continue;
                            if (!e.active && !(e.name == RepairEvent && Broken(m))) continue;
                            list.Add(new EvaButton { Part = p, Module = m, Event = e, Distance = d });
                        }
                }
            }
            list.Sort((x, y) => x.Distance.CompareTo(y.Distance));
            return list;
        }

        /// <summary>What stops the flown kerbal pressing a button now, or "ready".</summary>
        static string Missing(EvaButton b, Vessel kerbal)
        {
            var why = new List<string>();
            if (b.Distance > b.Event.unfocusedRange) why.Add("too far: " + Math.Round(b.Distance, 1) + " m of " + Math.Round(b.Event.unfocusedRange, 1));
            if (b.IsRepair)
            {
                if (!b.Broken) why.Add("not broken (" + StateOf(b.Module) + ")");
                int skill = RepairSkill(kerbal), kits = Kits(Kerbal(kerbal) != null ? Kerbal(kerbal).ModuleInventoryPartReference : null), need = KitsNeeded(b.Module);
                if (skill < 1) why.Add("needs an engineer (repair skill " + skill + ")");
                if (kits < need) why.Add("needs " + need + " repair kit" + (need == 1 ? "" : "s") + ", has " + kits);
            }
            string owner = Multiplayer.ControlHeldByOther(b.Part.vessel);
            if (owner != null) why.Add(owner + " is flying " + b.Part.vessel.GetDisplayName());
            return why.Count == 0 ? "ready" : string.Join("; ", why.ToArray());
        }

        static JObj Describe(EvaButton b, Vessel kerbal)
        {
            var o = new JObj().Add("part", b.Part.partInfo.title).Add("id", b.Part.flightID).Add("craft", b.Part.vessel.GetDisplayName());
            string state = StateOf(b.Module);
            if (state.Length > 0) o.Add("state", state);
            o.Add("button", Loc(b.Event.guiName)).Add("event", b.Event.name).Add("module", b.Module.moduleName);
            o.Add("distance_m", Math.Round(b.Distance, 1)).Add("range_m", Math.Round(b.Event.unfocusedRange, 1));
            if (b.IsRepair) o.Add("kits_needed", KitsNeeded(b.Module));
            o.Add("ready", Missing(b, kerbal));
            return o;
        }

        static string Loc(string s) => string.IsNullOrEmpty(s) ? "" : KSP.Localization.Localizer.Format(s);

        static IEnumerator Repair(Call c, Args a, Vessel v, KerbalEVA eva)
        {
            string selector = a.Str("part");
            if (string.IsNullOrEmpty(selector)) throw new ApiException("Say which part: part=<its id from ksp_eva parts>. One part per call.");
            if (selector.Trim().Equals("all", StringComparison.OrdinalIgnoreCase) || selector.Trim() == "*") throw new ApiException("One part per call: give the id of the part to repair (ksp_eva parts lists them).");
            Vessel only = a.Has("target") ? ResolveShip(a, v, false) : null;
            var pool = new List<Part>();
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                if (other == null || other == v || !other.loaded || other.isEVA) continue;
                if (only != null ? other != only : (other.GetWorldPos3D() - v.GetWorldPos3D()).magnitude > 500) continue;
                pool.AddRange(other.parts);
            }
            if (pool.Count == 0) throw new ApiException(only != null ? "'" + only.GetDisplayName() + "' is not loaded." : "No craft is near enough to repair.");
            List<Part> found = PartApi.Select(pool, selector);
            var repairable = new List<EvaButton>();
            foreach (Part p in found)
                foreach (PartModule m in p.Modules)
                    if (m.Events[RepairEvent] != null && (m is ModuleDeployablePart || m is ModuleWheels.ModuleWheelDamage))
                        repairable.Add(new EvaButton { Part = p, Module = m, Event = m.Events[RepairEvent], Distance = ((Vector3d)p.transform.position - (Vector3d)eva.transform.position).magnitude });
            if (repairable.Count == 0) throw new ApiException(found[0].partInfo.title + " has no repair (only solar panels, antennas, radiators and wheels do).");
            List<EvaButton> broken = repairable.FindAll(b => b.Broken);
            if (broken.Count == 0) throw new ApiException(found[0].partInfo.title + " [" + found[0].flightID + "] is not broken (" + StateOf(repairable[0].Module) + "): nothing to repair.");
            if (broken.Count > 1)
            {
                var ids = new List<string>();
                foreach (EvaButton b in broken) ids.Add(b.Part.flightID + " (" + b.Part.vessel.GetDisplayName() + ", " + Math.Round(b.Distance, 1) + " m)");
                throw new ApiException(broken.Count + " broken parts match '" + selector + "': " + string.Join(", ", ids.ToArray()) + ". One part per call: give its id.");
            }
            EvaButton it = broken[0];
            string missing = Missing(it, v);
            if (missing != "ready")
            {
                string hint = it.Distance > it.Event.unfocusedRange ? " Get closer: ksp_eva fly part=" + it.Part.flightID + " target=\"" + it.Part.vessel.GetDisplayName() + "\"." : "";
                throw new ApiException("Not repaired, nothing used: " + missing + "." + hint);
            }

            string before = StateOf(it.Module);
            int kitsBefore = Kits(eva.ModuleInventoryPartReference);
            host.Note(v.GetDisplayName() + " is repairing " + it.Part.partInfo.title + " of " + it.Part.vessel.GetDisplayName());
            // FORK: cs27 -- under LunaMultiplayer the press reaches the other players, as a click does
            Multiplayer.PartButton(it.Module, RepairEvent);
            it.Event.Invoke();
            yield return new WaitSec(1.0f);
            // The hold, if the kerbal flew here to repair, is done with: it burns the jetpack's propellant.
            if (Autopilot.I.Program is EvaProgram) Autopilot.I.Release("the repair is done", false);
            int kitsAfter = Kits(eva.ModuleInventoryPartReference);
            bool fixedNow = !it.Broken;
            JObj r = new JObj().Add("repaired", fixedNow).Add("part", it.Part.partInfo.title).Add("id", it.Part.flightID).Add("craft", it.Part.vessel.GetDisplayName())
                .Add("state_before", before).Add("state_after", StateOf(it.Module)).Add("kits_before", kitsBefore).Add("kits_after", kitsAfter);
            if (fixedNow && it.Module is ModuleDeployablePart) r.Add("next", "the part is retracted: extend it from its own craft (ksp_part_action) or an action group");
            if (!fixedNow) r.Add("note", "the game did not repair it; its screen message, if any, says why");
            c.Result = r;
        }

        /// <summary>The compass bearing a kerbal faces (0 north, 90 east).</summary>
        static double Facing(Vessel v, KerbalEVA eva)
        {
            Vector3d up = FlightGlobals.getUpAxis(v.mainBody, v.CoMD);
            Vector3d east = Vector3d.Cross(up, v.mainBody.transform.up).normalized, north = Vector3d.Cross(east, up);
            Vector3d ahead = eva.transform.forward;
            double bearing = Math.Atan2(Vector3d.Dot(ahead, east), Vector3d.Dot(ahead, north)) * 180.0 / Math.PI;
            return bearing < 0 ? bearing + 360.0 : bearing;
        }

        /// <summary>The closest part of a vessel that has a hatch and an empty seat.</summary>
        // FORK: R4-212 (r4) -- what a kerbal on the ground reaches: a hatch up to about 1.4 m over the ground under it, else a ladder of the
        // craft that comes down to within 1.3 m of the ground, else the jetpack where it can lift the kerbal (Kerbin's gravity it cannot):
        // a Mk1 pod's hatch 1.5 m over the pad, no ladder, sent a kerbal walking until "stuck 3.1 m from the pod" (twice)
        const double ReachM = 1.4, LadderFootM = 1.3;

        static double OverGround(Vector3 at, Vector3 up)
        {
            if (Physics.Raycast(at, -up, out RaycastHit hit, 60f, 1 << 15, QueryTriggerInteraction.Ignore)) return hit.distance;
            return double.NaN;
        }

        static string OutOfReach(KerbalEVA eva, Part seat, Vessel ship)
        {
            Vessel k = eva.vessel;
            if (k == null || !k.LandedOrSplashed || seat.airlock == null || k.Splashed) return null;
            Vector3 up = (Vector3)Pilot.Guidance.Up(k);
            double hatch = OverGround(seat.airlock.position, up);
            if (double.IsNaN(hatch) || hatch <= ReachM) return null;
            // (a ladder down to the ground: any collider of the craft the game calls a ladder)
            foreach (Part p in ship.parts)
            {
                if (p == null) continue;
                foreach (Collider c in p.GetComponentsInChildren<Collider>())
                {
                    bool ladder;
                    try { ladder = c != null && c.enabled && c.CompareTag("Ladder"); } catch (Exception) { ladder = false; }
                    if (!ladder) continue;
                    Bounds b = c.bounds;
                    Vector3 low = b.center - up * Vector3.Dot(b.extents, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)));
                    double foot = OverGround(low + up * 0.05f, up);
                    if (!double.IsNaN(foot) && foot <= LadderFootM) return null;
                }
            }
            // (the jetpack: as the boarding flight tests it, its push against the kerbal's weight with a margin)
            double g = Pilot.Guidance.LocalGravity(k), power = eva.linPower / Math.Max(0.01, k.totalMass);
            string pack = !eva.HasJetpack ? "this kerbal has no jetpack" : eva.Fuel <= 0.0001 ? "the jetpack is out of propellant"
                : power < g * 1.15 ? "the jetpack cannot lift a kerbal in " + Places.Name(k.mainBody) + "'s gravity (" + Math.Round(power, 1) + " against " + Math.Round(g, 1) + " m/s2)" : null;
            if (pack == null) return null;
            return "Not boarding: the hatch of " + seat.partInfo.title + " on '" + ship.GetDisplayName() + "' is " + Math.Round(hatch, 1) + " m above the ground under it, higher than a kerbal reaches from the ground (about "
                + ReachM + " m), no ladder of the craft comes down to the ground, and " + pack + ". What would make it possible: a ladder in a column under the hatch down to the ground (ksp_build ladder1 at the hatch angle, ksp_part_info gives it), "
                + "a craft that stands lower, or a world where the jetpack lifts. anyway=true walks to it all the same.";
        }

        // FORK: R4-290 (r4) -- preferOpen: the nearest free seat whose hatch does not face into the ground, when there is one
        static Part FreeSeat(Vessel ship, Vector3 from, bool preferOpen = false)
        {
            Part best = null, open = null;
            float bestDistance = float.MaxValue, openDistance = float.MaxValue;
            foreach (Part p in ship.parts)
            {
                if (p.CrewCapacity <= 0 || p.protoModuleCrew.Count >= p.CrewCapacity || p.airlock == null) continue;
                float d = (p.airlock.position - from).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = p; }
                if (preferOpen && d < openDistance && AgainstGround(p) == null) { openDistance = d; open = p; }
            }
            return open ?? best;
        }

        // FORK: R4-290 (r4) -- a landed craft that has tipped over with its hatch against the ground: no kerbal gets in there (the
        // game's own hatch test agrees), and the boarding flight pushed into the ground for two minutes a try before "not getting
        // closer". Said before the walk instead.
        /// <summary>For a hatch facing into the ground on a landed craft: how the part lies, else null.</summary>
        static string AgainstGround(Part seat)
        {
            Vessel ship = seat != null ? seat.vessel : null;
            if (ship == null || seat.airlock == null || !ship.Landed || !ship.loaded) return null;
            Vector3 up = (Vector3)Pilot.Guidance.Up(ship);
            Vector3 outward = HatchCheck.Outward(seat), at = seat.airlock.position;
            bool groundAhead = Physics.Raycast(at, outward, 0.6f, 1 << 15, QueryTriggerInteraction.Ignore);
            // (from 2 m above, so that a hatch sunk a little into the ground still finds the ground over it: negative then)
            double over = Physics.Raycast(at + up * 2f, -up, out RaycastHit g, 62f, 1 << 15, QueryTriggerInteraction.Ignore) ? g.distance - 2.0 : double.NaN;
            if (!groundAhead && !(Vector3.Dot(outward, up) < -0.5f && !double.IsNaN(over) && over < 0.5)) return null;
            bool? game;
            try { game = FlightEVA.HatchIsObstructed(seat, seat.airlock); } catch (Exception) { game = null; }
            return "its " + seat.partInfo.title + " lies tipped " + Math.Round(Vector3.Angle(seat.transform.up, up)) + " deg from upright with the hatch facing the ground"
                + (double.IsNaN(over) ? "" : ", " + Math.Round(Math.Max(0, over), 1) + " m above it") + (game == true ? " (the game's own hatch test finds it blocked too)" : "");
        }

        static IEnumerator Eva(Call c)
        {
            Args a = c.Args;
            Vessel v = FlightApi.Active();
            string action = (a.Str("action") ?? "status").Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
            switch (action)
            {
                case "status":
                    c.Result = Status(v);
                    yield break;

                case "start": case "exit": case "go_out": case "go_eva":
                {
                    if (v.isEVA) throw new ApiException(v.GetDisplayName() + " is already outside.");
                    if (FlightEVA.fetch == null) throw new ApiException("EVA is not available right now.");
                    if (HighLogic.CurrentGame != null && !HighLogic.CurrentGame.Parameters.Flight.CanEVA) throw new ApiException("This save does not allow EVA.");
                    string wanted = a.Str("kerbal");
                    ProtoCrewMember who = null;
                    Part from = null;
                    foreach (Part p in v.parts)
                    {
                        foreach (ProtoCrewMember k in p.protoModuleCrew)
                        {
                            if (!string.IsNullOrEmpty(wanted) && k.name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            if (who == null || (from != null && from.airlock == null && p.airlock != null)) { who = k; from = p; }
                        }
                    }
                    if (who == null) throw new ApiException(string.IsNullOrEmpty(wanted) ? "Nobody is aboard this vessel." : "No kerbal named '" + wanted + "' is aboard.");
                    if (from.airlock == null) throw new ApiException(who.name + " is in " + from.partInfo.title + ", which has no hatch.");
                    Autopilot.I.Release("a kerbal is going outside", false);
                    host.Note(who.name + " is going on EVA");
                    string ship = v.GetDisplayName();
                    KerbalEVA spawned = FlightEVA.fetch.spawnEVA(who, from, from.airlock, true);
                    // FORK: R4-213 (r4) -- what is in front of it, named
                    if (spawned == null) { string why = HatchCheck.Why(from); throw new ApiException("The hatch is blocked, so " + who.name + " cannot get out" + (why != null ? ": " + why : "") + "."); }
                    float deadline = Time.realtimeSinceStartup + 8f;
                    while (Time.realtimeSinceStartup < deadline && (FlightGlobals.ActiveVessel == null || !FlightGlobals.ActiveVessel.isEVA || FlightGlobals.ActiveVessel.packed)) yield return null;
                    yield return new WaitSec(1.0f);
                    Vessel now = FlightGlobals.ActiveVessel;
                    JObj status = Status(now);
                    status.Add("left", ship);
                    c.Result = status;
                    yield break;
                }

                case "stop":
                    Autopilot.I.Release("EVA movement stopped", false);
                    EvaControl.ReleaseAll();
                    c.Result = Status(v);
                    yield break;
            }

            KerbalEVA eva = RequireKerbal();
            EvaControl ctl = EvaControl.For(eva);
            string chuteSaid = null;
            ModuleParachute toArm = null;
            switch (action)
            {
                // FORK: R4-284 (r4) -- cargo parts: what is carried and near, take from a container, set down and deploy, pick up
                case "inventory": case "cargo":
                    c.Result = EvaCargo.Inventory(v, eva, OrbitMath.Clamp(a.Num("radius_m", 50), 1, 500));
                    yield break;
                case "take":
                    yield return EvaCargo.Take(c, a, v, eva);
                    yield break;
                case "place": case "deploy": case "set_down":
                    yield return EvaCargo.Place(c, a, v, eva, ctl, host);
                    yield break;
                case "store": case "put_away":
                    yield return EvaCargo.Store(c, a, v, eva);
                    yield break;
                case "retrieve": case "pick_up": case "pickup":
                    yield return EvaCargo.Retrieve(c, a, v, eva);
                    yield break;

                case "let_go": case "letgo": case "release_ladder":
                {
                    if (!eva.OnALadder) throw new ApiException("The kerbal is not holding a ladder (" + ctl.State + ").");
                    // FORK: R4-259 (r4) -- chute=true arms the parachute as the kerbal lets go (a bail-out); checked before letting go
                    bool arm = a.Bool("chute", a.Bool("deploy_chute", false));
                    ModuleParachute chute = arm ? KerbalChute(eva) : null;
                    if (arm && chute == null) throw new ApiException("This kerbal carries no parachute; nothing was done.");
                    Autopilot.I.Release("letting go of the ladder", false);
                    eva.fsm.RunEvent(eva.On_ladderLetGo);
                    yield return new WaitSec(0.8f);
                    // (armed below, once the kerbal is clear of the craft)
                    toArm = chute;
                    break;
                }

                // FORK: R4-259 (r4) -- the kerbal's own parachute armed, as its "Deploy Chute" button does (a bail-out in the air: the game
                // did not open it by itself at 3.2 km, 194 m/s; the kerbal hit the ground at 136 m/s)
                case "chute": case "parachute": case "deploy_chute":
                {
                    ModuleParachute chute = KerbalChute(eva);
                    if (chute == null) throw new ApiException("This kerbal carries no parachute.");
                    if (v.LandedOrSplashed) throw new ApiException("The kerbal is on the ground (" + ctl.State + ").");
                    if (eva.OnALadder) throw new ApiException("The kerbal is holding a ladder: let_go first (let_go chute=true does both).");
                    toArm = chute;
                    break;
                }

                case "get_up": case "stand": case "recover":
                {
                    if (!eva.isRagdoll && !ctl.In(eva.st_ragdoll)) break;
                    // The game stands a fallen kerbal up only on a movement key; press one for a moment.
                    float until = Time.realtimeSinceStartup + 6f;
                    while (Time.realtimeSinceStartup < until && (eva.isRagdoll || ctl.In(eva.st_ragdoll, eva.st_recover)))
                    {
                        ctl.WalkTarget = (Vector3d)eva.transform.position + (Vector3d)eva.transform.forward * 3.0;
                        yield return null;
                    }
                    ctl.Stop();
                    yield return new WaitSec(0.5f);
                    break;
                }

                case "jump":
                    if (!ctl.In(eva.st_idle_gr, eva.st_idle_b_gr, eva.st_walk_acd, eva.st_walk_fps, eva.st_run_acd, eva.st_run_fps, eva.st_bound_gr_acd, eva.st_bound_gr_fps))
                        throw new ApiException("The kerbal can only jump while standing or walking on the ground (" + ctl.State + ").");
                    eva.fsm.RunEvent(eva.On_jump_start);
                    yield return new WaitSec(0.8f);
                    break;

                case "jetpack": case "pack":
                {
                    if (!eva.HasJetpack) throw new ApiException("This kerbal has no jetpack.");
                    bool on = a.Bool("on", !eva.JetpackDeployed);
                    if (on != eva.JetpackDeployed)
                    {
                        if (!ctl.In(eva.st_idle_gr, eva.st_idle_b_gr, eva.st_idle_fl)) throw new ApiException("The jetpack can only be switched while standing still or floating free (" + ctl.State + ").");
                        eva.ToggleJetpack();
                        yield return new WaitSec(1.0f);
                    }
                    break;
                }

                case "walk": case "move": case "run": case "go":
                {
                    if (!v.LandedOrSplashed && !ctl.OnGroundAndReady) throw new ApiException("The kerbal is not on the ground (" + ctl.State + "). In space use action fly.");
                    if (eva.OnALadder) throw new ApiException("The kerbal is holding a ladder; use action let_go first.");
                    SurfaceApi.Spot spot = ResolveSpot(a, v);
                    // FORK: R4-288 (r4) -- a short step (heading + distance_m under ~1.5 m) said "arrived" without a move: the usual 1.5 m radius
                    // already held the kerbal. A step's radius now scales with its length (0.4 of it, 0.5 to 1.5 m); still inside it: a note says so.
                    double away = SurfaceApi.GroundDistance(v.mainBody, v.latitude, v.longitude, spot.Lat, spot.Lon);
                    bool step = !a.Has("target") && a.Has("distance_m");
                    double radius = OrbitMath.Clamp(a.Num("radius_m", a.Has("target") ? 4 : step ? Math.Min(1.5, Math.Max(0.5, away * 0.4)) : 1.5), 0.5, 200);
                    var p = new EvaProgram { Mode = EvaProgram.Kind.Walk, Eva = eva, Lat = spot.Lat, Lon = spot.Lon, Label = spot.Label, Radius = radius, Run = a.Bool("run", action != "walk") };
                    Autopilot.I.Start(p);
                    JObj s = Status(v);
                    s.Add("distance_m", Math.Round(away, 1));
                    if (away <= radius) s.Add("note", "the kerbal already stands within " + Math.Round(radius, 1) + " m of that spot (" + Math.Round(away, 1) + " m), so it does not move: the shortest walk is about 1 m (radius_m 0.5)");
                    c.Result = s;
                    yield break;
                }

                case "fly": case "jet":
                {
                    Vessel ship = ResolveShip(a, v, false);
                    Part goal = PickPart(ship, a.Str("part"), eva.transform.position);
                    // FORK: cs40 -- sec. 3.4, F67: to a named part that has no hatch,
                    // stop within reach of its EVA buttons and hold there, reporting the distance to that part
                    bool toPart = !string.IsNullOrEmpty(a.Str("part")) && goal.airlock == null;
                    double reach = toPart ? EvaReach(goal) : 0;
                    double standOff = a.Has("distance_m") ? a.Num("distance_m") : reach > 0 ? Math.Min(1.5, reach * 0.5) : 1.5;
                    double radius = a.Has("radius_m") ? a.Num("radius_m") : reach > 0 ? Math.Min(1.0, reach * 0.3) : 1.0;
                    // FORK: R4-425 (r5) -- a named part that has a hatch: that hatch, not the nearest hatch of the craft (on two docked
                    // craft the nearest was the one the kerbal had come out of, and the flight ended there at once)
                    bool namedHatch = !string.IsNullOrEmpty(a.Str("part")) && goal.airlock != null;
                    string label = toPart ? goal.partInfo.title + " of " + ship.GetDisplayName()
                        : namedHatch ? "the hatch of " + goal.partInfo.title + " on " + ship.GetDisplayName() : (goal.airlock != null ? "the hatch of " : "") + ship.GetDisplayName();
                    var p = new EvaProgram { Mode = EvaProgram.Kind.Fly, Eva = eva, Goal = goal, Label = label, Radius = OrbitMath.Clamp(radius, 0.3, 50),
                                             StandOff = OrbitMath.Clamp(standOff, 0.3, 200), MaxSpeed = OrbitMath.Clamp(a.Num("speed", 1.5), 0.2, 6), Hold = toPart, Exact = namedHatch };
                    Autopilot.I.Start(p);
                    JObj s = Status(v);
                    if (toPart) s.Add("to_part", new JObj().Add("part", goal.partInfo.title).Add("id", goal.flightID).Add("distance_m", Math.Round(((Vector3d)goal.transform.position - (Vector3d)eva.transform.position).magnitude, 1)).Add("button_range_m", Math.Round(reach, 1)));
                    c.Result = s;
                    yield break;
                }

                // FORK: cs40 -- sec. 3.2: the EVA-only buttons within reach, and whether each is ready
                case "parts": case "buttons":
                {
                    Vessel only = a.Has("target") ? ResolveShip(a, v, false) : null;
                    var list = new List<object>();
                    foreach (EvaButton b in EvaButtons(v, only, OrbitMath.Clamp(a.Num("radius_m", 50), 1, 2500))) list.Add(Describe(b, v));
                    c.Result = new JObj().Add("kerbal", v.GetDisplayName()).Add("repair_skill", RepairSkill(v)).Add("repair_kits", Kits(eva.ModuleInventoryPartReference)).Add("buttons", list);
                    yield break;
                }

                // FORK: cs40 -- sec. 3.3: one part per call, the game's own repair
                case "repair": case "fix":
                    yield return Repair(c, a, v, eva);
                    yield break;

                case "board": case "enter": case "get_in":
                {
                    // FORK: R4-425 (r5) -- into (or part): the part to board, and no other. Before, the name was not read and the
                    // kerbal boarded the nearest free hatch: on a ferry docked to a station, the ferry's own pod every time.
                    string into = a.Str("into") ?? a.Str("part");
                    bool named = !string.IsNullOrEmpty(into);
                    Vessel ship = ResolveShip(a, v, !named);
                    Part seat = named ? NamedSeat(ship, into, eva.transform.position) : FreeSeat(ship, eva.transform.position, true);
                    if (seat == null) throw new ApiException("'" + ship.GetDisplayName() + "' has no free seat behind a hatch.");
                    // FORK: R4-212 (r4) -- a hatch out of reach said before the walk, not as "stuck 3.1 m from the pod" a minute later
                    if (!a.Bool("anyway", false))
                    {
                        // FORK: R4-290 (r4) -- a craft lying on its side with every free hatch against the ground
                        string down = AgainstGround(seat);
                        if (down != null) throw new ApiException("Not boarding: '" + ship.GetDisplayName() + "' has tipped over: " + down + ". No kerbal can get in through a hatch against the ground, "
                            + "and nothing a kerbal does on foot or by jetpack sets the craft upright again. Board another craft, or recover this one. anyway=true walks to it all the same.");
                        string beyond = OutOfReach(eva, seat, ship);
                        if (beyond != null) throw new ApiException(beyond);
                    }
                    var p = new EvaProgram { Mode = EvaProgram.Kind.Board, Eva = eva, Goal = seat, Label = named ? seat.partInfo.title + " of " + ship.GetDisplayName() : ship.GetDisplayName(),
                                             MaxSpeed = OrbitMath.Clamp(a.Num("speed", 1.5), 0.2, 6), Exact = named };
                    Autopilot.I.Start(p);
                    c.Result = Status(v);
                    yield break;
                }

                case "flag": case "plant_flag":
                {
                    if (!ctl.In(eva.st_idle_gr, eva.st_idle_b_gr)) throw new ApiException("A flag can only be planted while standing still on the ground (" + ctl.State + ").");
                    if (eva.flagItems <= 0) throw new ApiException("This kerbal has no flag left to plant.");
                    Autopilot.I.Release("planting a flag", false);
                    int flagsBefore = CountFlags();
                    eva.PlantFlag();
                    host.Note(v.GetDisplayName() + " is planting a flag");
                    // The game asks for a name for the site once the flag is in; fill it in and confirm.
                    float deadline = Time.realtimeSinceStartup + 25f;
                    string siteName = a.Str("name"), plaque = a.Str("plaque");
                    bool named = false;
                    while (Time.realtimeSinceStartup < deadline && !named)
                    {
                        yield return new WaitSec(0.5f);
                        if (CountFlags() <= flagsBefore || DialogApi.Titles().Count == 0) continue;
                        yield return new WaitSec(0.5f);
                        DialogApi.FillText(null, new List<string> { string.IsNullOrEmpty(siteName) ? null : siteName, string.IsNullOrEmpty(plaque) ? null : plaque });
                        yield return null;
                        try { DialogApi.Press(null, "OK"); named = true; } catch (ApiException) { }
                    }
                    yield return new WaitSec(1.0f);
                    JObj s = Status(FlightGlobals.ActiveVessel);
                    s.Add("flag_planted", CountFlags() > flagsBefore);
                    string open = DialogApi.Summary();
                    if (open.Length > 0) s.Add("dialog_open", open);
                    c.Result = s;
                    yield break;
                }

#if DEV
                // (Development build, for setting kerbals out for a picture: the helmet and its ring off or on, as the kerbal's own
                // menu does it; the kerbal turned on the spot to a compass heading; the kerbal moved a few metres as it stands.)
                case "helmet":
                {
                    bool on = a.Bool("on", false);
                    eva.ToggleHelmetAndNeckRing(on, on);
                    yield return new WaitSec(0.3f);
                    break;
                }

                case "face":
                    Turn(eva, v, a.RequireNum("heading"));
                    yield return new WaitSec(0.3f);
                    break;

                // (The kerbal moved, as it stands, to a place a few metres off, and turned. The game's own way of putting a vessel
                // somewhere (dev_set_position) is no way to set kerbals out side by side: a moment after it has been used on one,
                // every other kerbal near by is a metre or two from where it stood. See Unpin.)
                case "put":
                {
                    Vector3d up = FlightGlobals.getUpAxis(v.mainBody, v.CoMD);
                    Vector3d east = Vector3d.Cross(up, v.mainBody.transform.up).normalized, north = Vector3d.Cross(east, up);
                    double metres = Math.PI / 180.0 * v.mainBody.Radius, across = a.RequireNum("lon") - v.longitude;
                    across -= 360.0 * Math.Round(across / 360.0);
                    Vector3d by = north * ((a.RequireNum("lat") - v.latitude) * metres) + east * (across * metres * Math.Cos(v.latitude * Math.PI / 180.0));
                    if (by.magnitude > 60) throw new ApiException("That is " + Math.Round(by.magnitude) + " m off: put moves a kerbal a few metres. Use dev_set_position to get near first.");
                    Rigidbody body = eva.part != null ? eva.part.rb : null;
                    Vector3 to = eva.transform.position + (Vector3)by;
                    Unpin(eva);
                    eva.transform.position = to;
                    if (body != null) { body.position = to; body.velocity = Vector3.zero; }
                    if (a.Has("heading")) Turn(eva, v, a.Num("heading"));
                    yield return new WaitSec(0.5f);
                    break;
                }
#endif

                default:
                    throw new ApiException("action must be one of: status, start, walk, fly, board, parts, repair, let_go, chute, get_up, jump, jetpack, flag, inventory, take, store, place, retrieve, stop.");
            }
            // FORK: R4-259 (r4) -- the parachute armed once the kerbal is clear of every craft and not tumbling (ChuteClearM), then
            // watched for a cut while the call lasts
            if (toArm != null)
            {
                if (toArm.deploymentState != ModuleParachute.deploymentStates.STOWED) chuteSaid = ArmChute(toArm);
                else
                {
                    float t0 = Time.realtimeSinceStartup, until = t0 + ChuteWaitS;
                    string hold = ChuteHold(eva, ctl, v), first = hold;
                    while (hold != null && Time.realtimeSinceStartup < until && eva != null && eva.vessel == v && !v.LandedOrSplashed && v.radarAltitude > ChuteFloorM)
                    {
                        yield return null;
                        hold = eva != null && eva.vessel == v ? ChuteHold(eva, ctl, v) : null;
                    }
                    if (eva == null || eva.vessel != v || toArm.part == null) throw new ApiException("The kerbal was lost before the parachute could be armed.");
                    float waited = Time.realtimeSinceStartup - t0;
                    string when;
                    if (first == null) when = "clear of every craft at once";
                    else if (hold == null) when = "waited " + Math.Round(waited, 1) + " s until clear (it was " + first + ")";
                    else when = "armed after " + Math.Round(waited, 1) + " s although still " + hold
                        + (v.LandedOrSplashed ? " (on the ground)" : v.radarAltitude <= ChuteFloorM ? " (only " + Math.Round(v.radarAltitude) + " m above the ground: no time to wait)" : " (the longest wait)")
                        + ": the game cuts a canopy that meets a craft or opens on a tumbling kerbal";
                    chuteSaid = ArmChute(toArm) + "; " + when;
                }
                host.Note(v.GetDisplayName() + "'s parachute: " + chuteSaid);
                float armedAt = Time.realtimeSinceStartup, watch = armedAt + 1.5f;
                while (Time.realtimeSinceStartup < watch && toArm.part != null && toArm.deploymentState != ModuleParachute.deploymentStates.CUT) yield return null;
                if (toArm.part != null && toArm.deploymentState == ModuleParachute.deploymentStates.CUT && eva != null && eva.vessel != null)
                {
                    double d = NearestCraft(eva.vessel, out Vessel o);
                    chuteSaid += "; CUT by the game " + Math.Round(Time.realtimeSinceStartup - armedAt, 1) + " s later (kerbal " + ctl.State
                        + (o != null && d < 200 ? ", " + Math.Round(d, 1) + " m from " + o.GetDisplayName() : "") + "): the kerbal has NO parachute now";
                }
            }
            JObj done = Status(FlightGlobals.ActiveVessel);
            if (chuteSaid != null) done.Add("chute_pressed", chuteSaid);
            c.Result = done;
        }

        /// <summary>FORK: R4-259 (r4) -- the parachute a kerbal carries (the game puts one on its part), or null.</summary>
        static ModuleParachute KerbalChute(KerbalEVA eva) => eva != null && eva.part != null ? eva.part.FindModuleImplementing<ModuleParachute>() : null;

        // FORK: R4-259 (r4) -- a bail-out test armed the parachute 0.8 s after letting go, 3.6 m from the pod with the pod falling
        // 5.5 m/s faster than the slowing kerbal; 0.7 s later the game cut the parachute and the kerbal was tumbling (most likely
        // the pod ran into him): he fell at 120 m/s. Armed 7.7 m off at 2.8 m/s, and 36 m off, it opened. So a kerbal's parachute is
        // armed once he is ChuteClearM from every craft and not tumbling, waiting for that up to ChuteWaitS and never below
        // ChuteFloorM above the ground (falling apart, kerbal and pod were 36 m apart 2 s after letting go).
        const double ChuteClearM = 20.0;
        const float ChuteWaitS = 6f;
        const double ChuteFloorM = 1500.0;

        /// <summary>Why the kerbal's parachute should not be armed yet (tumbling, or a craft too near), or null when it can.</summary>
        static string ChuteHold(KerbalEVA eva, EvaControl ctl, Vessel v)
        {
            if (eva.isRagdoll || ctl.In(eva.st_ragdoll, eva.st_recover)) return "tumbling (" + ctl.State + ")";
            double d = NearestCraft(v, out Vessel o);
            return d < ChuteClearM && o != null ? Math.Round(d, 1) + " m from " + o.GetDisplayName() : null;
        }

        /// <summary>FORK: R4-259 (r4) -- metres from this kerbal to the nearest part (its collider's box) of any other loaded
        /// craft within 500 m, and that craft; +infinity and null when there is none.</summary>
        internal static double NearestCraft(Vessel v, out Vessel which)
        {
            which = null;
            double best = double.PositiveInfinity;
            if (v == null) return best;
            Vector3 me = v.transform.position;
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                if (other == null || other == v || !other.loaded || other.parts == null) continue;
                if ((other.transform.position - me).sqrMagnitude > 500f * 500f) continue;
                foreach (Part p in other.parts)
                {
                    if (p == null) continue;
                    Vector3 q = p.collider != null && p.collider.enabled ? p.collider.ClosestPointOnBounds(me) : p.transform.position;
                    double d = (q - me).magnitude;
                    if (d < best) { best = d; which = other; }
                }
            }
            return best;
        }

        static string ChuteState(ModuleParachute chute)
        {
            ModuleParachute.deploymentStates st = chute.deploymentState;
            string s = st.ToString().ToLowerInvariant();
            if (st == ModuleParachute.deploymentStates.STOWED) s += " (not armed; deploy now would be " + chute.deploymentSafeState.ToString().ToLowerInvariant() + ")";
            else if (st == ModuleParachute.deploymentStates.ACTIVE) s += " (armed: opens by itself as the air thickens)";
            return s;
        }

        /// <summary>Arms a stowed parachute by its own "Deploy" button (the one a player presses), else its Deploy method; says what it is now.</summary>
        static string ArmChute(ModuleParachute chute)
        {
            ModuleParachute.deploymentStates before = chute.deploymentState;
            if (before != ModuleParachute.deploymentStates.STOWED) return "already " + ChuteState(chute) + "; nothing pressed";
            string safe = chute.deploymentSafeState.ToString().ToLowerInvariant();
            BaseEvent press = null;
            foreach (BaseEvent e in chute.Events)
                if (e.active && e.guiActive && !string.IsNullOrEmpty(e.guiName) && e.guiName.IndexOf("Deploy", StringComparison.OrdinalIgnoreCase) >= 0) { press = e; break; }
            if (press != null) press.Invoke(); else chute.Deploy();
            return "armed (" + (press != null ? "'" + press.guiName + "'" : "Deploy") + ", deploying was " + safe + "): now " + ChuteState(chute);
        }

        /// <summary>The range of a part's EVA-only buttons (the shortest of them), or 0 where it has none.</summary>
        static double EvaReach(Part p)
        {
            double best = 0;
            foreach (PartModule m in p.Modules)
                foreach (BaseEvent e in m.Events)
                    if (e.guiActiveUnfocused && e.externalToEVAOnly && e.unfocusedRange > 0 && (e.active || (e.name == RepairEvent && Broken(m))))
                        best = best == 0 ? e.unfocusedRange : Math.Min(best, e.unfocusedRange);
            return best;
        }

        static int CountFlags()
        {
            int n = 0;
            foreach (Vessel v in FlightGlobals.Vessels) if (v != null && v.vesselType == VesselType.Flag) n++;
            return n;
        }

        static SurfaceApi.Spot ResolveSpot(Args a, Vessel v)
        {
            if (a.Has("target"))
            {
                Vessel other = NavApi.FindVessel(a.Str("target"));
                if (other == null) throw new ApiException("No vessel named '" + a.Str("target") + "'.");
                if (other.mainBody != v.mainBody) throw new ApiException("'" + other.GetDisplayName() + "' is not on " + Places.Name(v.mainBody) + ".");
                return new SurfaceApi.Spot { Lat = other.latitude, Lon = SurfaceApi.NormLon(other.longitude), Label = other.GetDisplayName() };
            }
            return SurfaceApi.Resolve(a, v);
        }

        static Vessel ResolveShip(Args a, Vessel v, bool needsSeat)
        {
            string name = a.Str("target");
            if (!string.IsNullOrEmpty(name))
            {
                Vessel named = NavApi.FindVessel(name);
                if (named == null) throw new ApiException("No vessel named '" + name + "'.");
                if (named == v) throw new ApiException("That is the kerbal.");
                if (!named.loaded) throw new ApiException("'" + named.GetDisplayName() + "' is too far away.");
                return named;
            }
            Vessel best = null;
            double bestDistance = double.MaxValue;
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                if (other == null || other == v || !other.loaded || other.isEVA || other.vesselType == VesselType.Flag || other.vesselType == VesselType.Debris) continue;
                if (needsSeat && FreeSeat(other, v.rootPart.transform.position) == null) continue;
                double d = (other.GetWorldPos3D() - v.GetWorldPos3D()).magnitude;
                if (d < bestDistance) { bestDistance = d; best = other; }
            }
            if (best == null) throw new ApiException(needsSeat ? "No vessel with a free seat is nearby." : "No other vessel is nearby; give target.");
            return best;
        }

        // FORK: R4-425 (r5)
        /// <summary>The named part to board: it must have a free seat and a hatch of its own; why not, said plainly.</summary>
        static Part NamedSeat(Vessel ship, string selector, Vector3 from)
        {
            List<Part> found = PartApi.Select(ship.parts, selector);
            Part best = null, noSeats = null, noHatch = null, full = null;
            float bestDistance = float.MaxValue;
            foreach (Part p in found)
            {
                if (p.CrewCapacity <= 0) { noSeats = p; continue; }
                if (p.airlock == null) { noHatch = p; continue; }
                if (p.protoModuleCrew.Count >= p.CrewCapacity) { full = p; continue; }
                float d = (p.airlock.position - from).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = p; }
            }
            if (best != null) return best;
            string craft = "'" + ship.GetDisplayName() + "'";
            if (noHatch != null)
                throw new ApiException("Not boarding: " + noHatch.partInfo.title + " on " + craft + " has seats but no hatch a kerbal can use from outside. Board a part of the craft that has a hatch (ksp_eva board with no into, or into=<that part>), "
                    + "then move inside with ksp_crew transfer kerbal=<name> to=" + PartApi.IdOf(noHatch) + ".");
            if (full != null) throw new ApiException("Not boarding: " + full.partInfo.title + " on " + craft + " has no free seat (" + full.CrewCapacity + " of " + full.CrewCapacity + " taken). ksp_crew seats lists who sits where.");
            throw new ApiException("Not boarding: " + (noSeats ?? found[0]).partInfo.title + " on " + craft + " has no seats. ksp_crew seats lists the parts that have.");
        }

        static Part PickPart(Vessel ship, string selector, Vector3 from)
        {
            if (!string.IsNullOrEmpty(selector))
            {
                List<Part> found = PartApi.Select(ship.parts, selector);
                // FORK: cs40 -- F67: of several that match, the nearest
                Part nearest = found[0];
                foreach (Part p in found) if ((p.transform.position - from).sqrMagnitude < (nearest.transform.position - from).sqrMagnitude) nearest = p;
                return nearest;
            }
            Part seat = FreeSeat(ship, from);
            return seat ?? ship.rootPart;
        }
    }
}
