//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/ResourceApi.cs
// Version: 1.1.1
// Changed: 2026-12-06 01:05:00 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs34 (CustomCodeDoc/change-sets/cs34-resource-transfer.md; the owner: "So can we create a
//   new cs for refueling in KSP AI Bridge?", then "Please code now and deploy"). Moving a
//   resource between the tanks of the craft flown, as the game's own In/Out buttons do,
//   read in the game's code (UIPartActionResourceTransfer.UpdateItem): each frame each
//   receiving tank takes at most a twentieth of its capacity per game second, limited by
//   what the givers have and by its room; Part.TransferResource puts it into the receiver
//   and drains it from the giver. The buttons' rules (UIPartActionController.ShowTransfers,
//   UIPartActionWindow.SetupResourceControls): a resource whose transfer mode is not NONE;
//   in a career the R&D building upgraded once (GameVariables.UnlockedFuelTransfer); with
//   the save's "Resource transfer obeys crossfeed rules" on, only between parts that can
//   crossfeed (Part.CanCrossfeed).
//     resources           the craft's resources: totals; by the craft each part came from
//                         before a dock (the docking ports' and Klaws' DockedVesselInfo);
//                         with resource, each tank.
//     resource_transfer   starts a transfer of one or more resources, run each frame by
//                         Tick (from RealtimeAi.Tick); a flight event at its end. leave keeps
//                         a reserve in the givers (a test player's note for the station's rules).
//     resource_stop       ends it.
//   A tank whose flow the player switched off in its window neither gives nor takes.
//   Under LunaMultiplayer the game flying the craft sends its resources every 2.5 s
//   (VesselResourceSystem); resource_transfer is refused while spectating (Multiplayer's
//   FliesTheShip).
// 2026-12-05 - 1.0.1: The LunaMultiplayer note corrected (lmp-time-and-subspaces.md, read in LMP's
//                     code): the server keeps at most one resource update per craft every 2.5 s, so
//                     stay docked about 6 s; a player behind in time sees the amounts only later.
// 2026-12-05 - 1.0.2: The "transfer done" line printed once in the panel, not twice (a test player,
//                     flight 008): the flight log's line is shown there already; the note kept
//                     in the bridge's activity record only.
// 2026-12-06 - 1.1.0: resource_flow, the flow lock (r2 plan A1, cs39 #13; the owner's rule: no kerbal
//                     dies, so a docked lifeboat's batteries are kept full): a resource's flow switched
//                     off or on in parts or a whole craft, as the green toggle in the part's window;
//                     LunaMultiplayer sends the flow state with the craft's resources.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using AIBridge.Pilot;

namespace AIBridge.Api
{
    /// <summary>A craft's resources, and moving them between its tanks as the game's transfer buttons do.</summary>
    public static class ResourceApi
    {
        /// <summary>The share of a receiving tank's capacity it takes per game second (the game's buttons: maxAmount / 20).</summary>
        const double PerSecond = 1.0 / 20.0;
        const double Tiny = 1e-6;

        public static void Register(BridgeHost h)
        {
            Rpc.Sync("resources", "The flown craft's resources: totals, by the craft each part came from before a dock, and with resource each tank. params: {resource}", List);
            Rpc.Sync("resource_transfer", "Move a resource between the flown craft's tanks as the game's In/Out buttons do, at their rate. params: {resource (one or a list), from, to (part ids, names or titles, or lists of them), from_craft, to_craft (a craft the parts came from, as resources names it), amount (units; default as much as fits), leave (units, or a percentage such as \"50%\", kept in the givers)}", Transfer);
            Rpc.Sync("resource_stop", "End a running resource transfer. params: {}", Stop).AlwaysAllowed = true;
            Rpc.Sync("resource_flow", "Lock (on=false) or unlock (on=true) a resource's flow in parts of the flown craft, as the green toggle in the part's window: a locked tank neither gives nor takes (no engine, light or transfer drains it; it does not charge or fill either). params: {resource (one or a list), parts (ids, names or titles), craft (a craft the parts came from, as resources names it), on (true or false)}", FlowCmd);
        }

        // ------------------------------------------------------------------ the craft each part came from

        sealed class Group
        {
            public string Name, Type;
            public readonly List<Part> Parts = new List<Part>();
        }

        /// <summary>The craft 'side' came from, where side and other are joined by a docking port pair or a Klaw; null where they are not.</summary>
        static DockedVesselInfo InfoFor(Part side, Part other)
        {
            foreach (PartModule m in side.Modules)
            {
                if (m is ModuleDockingNode dn && dn.dockedPartUId == other.flightID && dn.vesselInfo != null) return dn.vesselInfo;
                if (m is ModuleGrappleNode g && g.dockedPartUId == other.flightID && g.vesselInfo != null) return g.vesselInfo;
            }
            foreach (PartModule m in other.Modules)
                if (m is ModuleGrappleNode g && g.dockedPartUId == side.flightID && g.otherVesselInfo != null) return g.otherVesselInfo;
            return null;
        }

        static Part StartOf(Part p, Dictionary<Part, DockedVesselInfo> starts)
        {
            Part q = p;
            while (!starts.ContainsKey(q) && q.parent != null) q = q.parent;
            return q;
        }

        /// <summary>The craft's parts by the craft each came from: a part joined to its parent by a dock (or a Klaw) begins one.</summary>
        static List<Group> Groups(Vessel v)
        {
            var starts = new Dictionary<Part, DockedVesselInfo>();
            var above = new List<KeyValuePair<Part, DockedVesselInfo>>();
            foreach (Part p in v.parts)
            {
                if (p.parent == null) continue;
                DockedVesselInfo mine = InfoFor(p, p.parent);
                if (mine == null) continue;
                starts[p] = mine;
                DockedVesselInfo theirs = InfoFor(p.parent, p);
                if (theirs != null) above.Add(new KeyValuePair<Part, DockedVesselInfo>(p.parent, theirs));
            }
            var byStart = new Dictionary<Part, Group>();
            var groups = new List<Group>();
            foreach (Part p in v.parts)
            {
                Part start = StartOf(p, starts);
                if (!byStart.TryGetValue(start, out Group g))
                {
                    g = new Group();
                    if (starts.TryGetValue(start, out DockedVesselInfo di)) { g.Name = Shown(di.name); g.Type = TypeName(di.vesselType); }
                    byStart[start] = g;
                    groups.Add(g);
                }
                g.Parts.Add(p);
            }
            // (the far side of a dock names the craft above it, the station's core among them)
            foreach (KeyValuePair<Part, DockedVesselInfo> kv in above)
                if (byStart.TryGetValue(StartOf(kv.Key, starts), out Group g) && g.Name == null) { g.Name = Shown(kv.Value.name); g.Type = TypeName(kv.Value.vesselType); }
            foreach (Group g in groups)
                if (g.Name == null) { g.Name = v.GetDisplayName(); g.Type = TypeName(v.vesselType); }
            // (two craft of one name, two tankers alike: numbered)
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Group g in groups)
            {
                seen.TryGetValue(g.Name, out int n);
                seen[g.Name] = n + 1;
                if (n > 0) g.Name += " (" + (n + 1) + ")";
            }
            return groups;
        }

        static Group FindGroup(List<Group> groups, string name)
        {
            string s = name.Trim();
            foreach (Group g in groups) if (g.Name.Equals(s, StringComparison.OrdinalIgnoreCase)) return g;
            var like = new List<Group>();
            foreach (Group g in groups) if (g.Name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) like.Add(g);
            if (like.Count == 1) return like[0];
            var names = new List<string>();
            foreach (Group g in groups) names.Add("'" + g.Name + "'");
            throw new ApiException((like.Count == 0 ? "No craft called '" : "More than one craft matches '") + name + "' among those this craft is made of: " + string.Join(", ", names.ToArray()) + ".");
        }

        static string Shown(string name) => string.IsNullOrEmpty(name) ? "?" : KSP.Localization.Localizer.Format(name);
        static string TypeName(VesselType t) => t.ToString().ToLowerInvariant();
        static double R(double x) => Math.Round(x, 1);

        // ------------------------------------------------------------------ resources and the game's rules

        static PartResourceDefinition Definition(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Trim().Length == 0)
                throw new ApiException("Say which resource (LiquidFuel, Oxidizer, MonoPropellant, XenonGas, ElectricCharge, Ore ...).");
            string s = name.Trim(), squeezed = s.Replace(" ", "");
            PartResourceDefinition exact = PartResourceLibrary.Instance.GetDefinition(s);
            if (exact != null) return exact;
            foreach (PartResourceDefinition d in PartResourceLibrary.Instance.resourceDefinitions)
                if (d.name.Equals(s, StringComparison.OrdinalIgnoreCase) || d.name.Equals(squeezed, StringComparison.OrdinalIgnoreCase)
                    || Shown(d.displayName).Equals(s, StringComparison.OrdinalIgnoreCase))
                    return d;
            throw new ApiException("No resource called '" + name + "'. ksp_resources list shows the craft's.");
        }

        static bool CanMove(PartResourceDefinition d) => d.resourceTransferMode != ResourceTransferMode.NONE;

        /// <summary>Whether this game lets resources be moved (a career: the R&D building upgraded once, as the game's buttons).</summary>
        static bool Unlocked()
        {
            try { return GameVariables.Instance.UnlockedFuelTransfer(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.ResearchAndDevelopment)); }
            catch (Exception) { return true; }
        }

        /// <summary>The save's "Resource transfer obeys crossfeed rules" (under LunaMultiplayer, the server's ObeyCrossfeedRules).</summary>
        static bool ObeysCrossfeed()
        {
            try { return HighLogic.CurrentGame.Parameters.CustomParams<GameParameters.AdvancedParams>().ResourceTransferObeyCrossfeed; }
            catch (Exception) { return false; }
        }

        static bool OnRails() => TimeWarp.CurrentRateIndex > 0 && TimeWarp.WarpMode == TimeWarp.Modes.HIGH;

        // ------------------------------------------------------------------ list

        static object List(Args a)
        {
            Vessel v = FlightApi.Active();
            List<Group> groups = Groups(v);
            var order = new List<int>();
            var amount = new Dictionary<int, double>();
            var max = new Dictionary<int, double>();
            foreach (Part p in v.parts)
                foreach (PartResource r in p.Resources)
                {
                    if (!amount.ContainsKey(r.info.id)) { order.Add(r.info.id); amount[r.info.id] = 0; max[r.info.id] = 0; }
                    amount[r.info.id] += r.amount;
                    max[r.info.id] += r.maxAmount;
                }
            var o = new JObj().Add("craft", v.GetDisplayName());
            var totals = new List<object>();
            foreach (int id in order)
            {
                PartResourceDefinition d = PartResourceLibrary.Instance.GetDefinition(id);
                totals.Add(new JObj().Add("resource", d.name).Add("amount", R(amount[id])).Add("max", R(max[id])).Add("room", R(max[id] - amount[id])).Add("can_move", CanMove(d)));
            }
            o.Add("resources", totals);
            var crafts = new List<object>();
            foreach (Group g in groups)
            {
                var held = new JObj();
                var gAmount = new Dictionary<int, double>();
                var gMax = new Dictionary<int, double>();
                foreach (Part p in g.Parts)
                    foreach (PartResource r in p.Resources)
                    {
                        if (!gAmount.ContainsKey(r.info.id)) { gAmount[r.info.id] = 0; gMax[r.info.id] = 0; }
                        gAmount[r.info.id] += r.amount;
                        gMax[r.info.id] += r.maxAmount;
                    }
                foreach (int id in order)
                    if (gAmount.ContainsKey(id)) held.Add(PartResourceLibrary.Instance.GetDefinition(id).name, R(gAmount[id]) + "/" + R(gMax[id]));
                crafts.Add(new JObj().Add("name", g.Name).Add("type", g.Type).Add("parts", g.Parts.Count).Add("resources", held));
            }
            o.Add("crafts", crafts);
            if (groups.Count > 1) o.Add("crafts_note", "the craft each part came from before it was docked (or grabbed by a Klaw): give one as from_craft or to_craft to a transfer");
            o.Add("crossfeed_rule", ObeysCrossfeed() ? "obeyed: a transfer only between parts that can crossfeed (this save's advanced settings; under LunaMultiplayer the server's)"
                                                      : "ignored: any two tanks of the craft can trade");
            if (!Unlocked()) o.Add("transfer_locked", "in this career, moving resources between tanks needs the Research and Development building upgraded once, as the game's own transfer buttons do");

            string want = a.Str("resource");
            if (!string.IsNullOrEmpty(want))
            {
                PartResourceDefinition d = Definition(want);
                var tanks = new List<object>();
                foreach (Group g in groups)
                    foreach (Part p in g.Parts)
                    {
                        PartResource r = p.Resources.Get(d.id);
                        if (r == null) continue;
                        var t = new JObj().Add("id", p.flightID).Add("part", p.partInfo.title).Add("craft", g.Name).Add("amount", R(r.amount)).Add("max", R(r.maxAmount));
                        if (!r.flowState) t.Add("flow", "off: neither gives nor takes in a transfer (switched off in the part's window)");
                        tanks.Add(t);
                    }
                o.Add("tanks", tanks);
                if (tanks.Count == 0) o.Add("note", "no part of this craft holds " + d.name);
            }
            Job j = job;
            if (j != null) o.Add("transfer", j.Status());
            return o;
        }

        // ------------------------------------------------------------------ the transfer

        sealed class Flow
        {
            public PartResourceDefinition Def;
            public readonly List<PartResource> From = new List<PartResource>(), To = new List<PartResource>();
            public double Asked = double.PositiveInfinity, Floor, Moved;
            public string Ended;
        }

        sealed class Job
        {
            public Vessel Vessel;
            public readonly List<Flow> Flows = new List<Flow>();
            public double StartUT, LastUT;
            public string FromName, ToName;

            public JObj Status()
            {
                var flows = new List<object>();
                foreach (Flow f in Flows)
                {
                    var o = new JObj().Add("resource", f.Def.name).Add("moved", R(f.Moved));
                    if (!double.IsInfinity(f.Asked)) o.Add("asked", R(f.Asked));
                    o.Add("state", f.Ended ?? "moving");
                    flows.Add(o);
                }
                double ut = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : StartUT;
                return new JObj().Add("from", FromName).Add("to", ToName).Add("running_s", Math.Round(ut - StartUT, 1)).Add("resources", flows);
            }
        }

        static Job job;

        static List<Part> Side(Vessel v, List<Group> groups, Args a, string partsKey, string craftKey, List<string> named)
        {
            var result = new List<Part>();
            foreach (string s in a.Strings(partsKey))
                foreach (Part p in PartApi.Select(v.parts, s))
                    if (!result.Contains(p)) result.Add(p);
            string craft = a.Str(craftKey);
            if (!string.IsNullOrEmpty(craft))
            {
                Group g = FindGroup(groups, craft);
                named.Add(g.Name);
                foreach (Part p in g.Parts) if (!result.Contains(p)) result.Add(p);
            }
            if (result.Count == 0)
                throw new ApiException("Say where " + partsKey + ": " + partsKey + " (part ids, names or titles, as ksp_vessel_parts or ksp_resources list give them) or " + craftKey + " (a craft the parts came from, as ksp_resources list names it).");
            return result;
        }

        static string Describe(List<PartResource> tanks, List<string> crafts)
        {
            if (crafts.Count > 0) return string.Join(" and ", crafts.ToArray());
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (PartResource r in tanks)
            {
                string t = r.part.partInfo.title;
                if (!counts.ContainsKey(t)) { counts[t] = 0; order.Add(t); }
                counts[t]++;
            }
            var bits = new List<string>();
            foreach (string t in order) bits.Add(counts[t] > 1 ? counts[t] + " x " + t : t);
            return string.Join(", ", bits.ToArray());
        }

        static double Reserve(string leave, double capacity)
        {
            if (string.IsNullOrEmpty(leave) || leave.Trim().Length == 0) return 0;
            string s = leave.Trim();
            bool percent = s.EndsWith("%");
            if (percent) s = s.Substring(0, s.Length - 1).Trim();
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) || n < 0 || (percent && n > 100))
                throw new ApiException("leave is units kept in the givers (a number) or a share of their capacity (\"50%\"), not '" + leave + "'.");
            return percent ? capacity * n / 100.0 : n;
        }

        static object Transfer(Args a)
        {
            Vessel v = FlightApi.Active();
            Job running = job;
            if (running != null) throw new ApiException("A transfer is running (from " + running.FromName + " to " + running.ToName + "). Stop it first (ksp_resources stop) or wait for its end.");
            if (!Unlocked()) throw new ApiException("In this career, moving resources between tanks needs the Research and Development building upgraded once, as the game's own transfer buttons do.");
            if (OnRails()) throw new ApiException("Not during a time warp on rails: the game moves resources between tanks at 1x or in physics warp. End the warp first.");
            List<string> names = a.Strings("resource");
            if (names.Count == 0) throw new ApiException("Say which resource: resource (LiquidFuel, Oxidizer, MonoPropellant ..., or a list of them).");
            double asked = double.PositiveInfinity;
            if (a.Has("amount"))
            {
                asked = a.Num("amount", double.NaN);
                if (double.IsNaN(asked) || asked <= 0) throw new ApiException("amount is the units to move, more than 0 (leave it out for as much as fits).");
            }
            List<Group> groups = Groups(v);
            var fromCrafts = new List<string>();
            var toCrafts = new List<string>();
            List<Part> fromParts = Side(v, groups, a, "from", "from_craft", fromCrafts);
            List<Part> toParts = Side(v, groups, a, "to", "to_craft", toCrafts);
            fromParts.RemoveAll(p => toParts.Contains(p));   // (a part on both sides only takes)
            if (fromParts.Count == 0) throw new ApiException("Every giving part is also among the receiving ones: say different parts or crafts.");
            bool obey = ObeysCrossfeed();

            var j = new Job { Vessel = v };
            var plans = new List<object>();
            var notes = new List<string>();
            var allFrom = new List<PartResource>();
            var allTo = new List<PartResource>();
            foreach (string name in names)
            {
                PartResourceDefinition d = Definition(name);
                if (!CanMove(d)) throw new ApiException("The game does not let " + d.name + " be moved between tanks (its tanks have no transfer buttons).");
                var f = new Flow { Def = d, Asked = asked };
                var off = new List<string>();
                foreach (Part p in fromParts)
                {
                    PartResource r = p.Resources.Get(d.id);
                    if (r == null) continue;
                    if (!r.flowState) { off.Add(p.partInfo.title); continue; }
                    f.From.Add(r);
                }
                foreach (Part p in toParts)
                {
                    PartResource r = p.Resources.Get(d.id);
                    if (r == null) continue;
                    if (!r.flowState) { off.Add(p.partInfo.title); continue; }
                    f.To.Add(r);
                }
                if (off.Count > 0) notes.Add(d.name + ": left out, their flow switched off in the part's window: " + string.Join(", ", off.ToArray()));
                if (f.From.Count == 0) throw new ApiException("None of the giving parts holds " + d.name + (off.Count > 0 ? " with its flow on" : "") + ".");
                if (f.To.Count == 0) throw new ApiException("None of the receiving parts holds " + d.name + (off.Count > 0 ? " with its flow on" : "") + ".");
                if (obey)
                    foreach (PartResource g in f.From)
                        foreach (PartResource r in f.To)
                            if (!g.part.CanCrossfeed(r.part, d.id))
                                throw new ApiException("This save obeys the crossfeed rules for transfers (its advanced settings; under LunaMultiplayer the server's ObeyCrossfeedRules), and " + g.part.partInfo.title + " cannot feed " + r.part.partInfo.title + " " + d.name + ".");
                double have = 0, capacity = 0, room = 0, rate = 0;
                foreach (PartResource g in f.From) { have += g.amount; capacity += g.maxAmount; }
                foreach (PartResource r in f.To) { room += r.maxAmount - r.amount; rate += r.maxAmount * PerSecond; }
                f.Floor = Reserve(a.Str("leave"), capacity);
                double can = Math.Min(Math.Min(asked, Math.Max(0, have - f.Floor)), room);
                if (can <= Tiny)
                {
                    notes.Add(d.name + ": nothing to move (" + (room <= Tiny ? "the receiving tanks are full" : have <= Tiny ? "the giving tanks are empty" : "the givers hold no more than the reserve kept") + ")");
                    continue;
                }
                j.Flows.Add(f);
                allFrom.AddRange(f.From);
                allTo.AddRange(f.To);
                plans.Add(new JObj().Add("resource", d.name).Add("will_move", R(can)).Add("givers", f.From.Count).Add("receivers", f.To.Count)
                                    .Add("reserve_kept", R(f.Floor)).Add("about_s", Math.Round(can / Math.Max(rate, Tiny))));
            }
            if (j.Flows.Count == 0) throw new ApiException("Nothing to move: " + string.Join("; ", notes.ToArray()) + ".");
            j.FromName = Describe(allFrom, fromCrafts);
            j.ToName = Describe(allTo, toCrafts);
            j.StartUT = j.LastUT = Planetarium.GetUniversalTime();
            job = j;
            BridgeHost.Instance?.Note("moving resources from " + j.FromName + " to " + j.ToName);

            var o = new JObj().Add("started", true).Add("from", j.FromName).Add("to", j.ToName).Add("resources", plans);
            if (notes.Count > 0) o.Add("notes", notes);
            o.Add("note", "It runs in the game by itself, at the game's own rate (each receiving tank takes at most a twentieth of its capacity per game second; about_s is game seconds, at 1x). A flight event says when it is done, which ends a ksp_wait; ksp_resources stop ends it early. A time warp on rails or switching craft stops it." +
                          (Multiplayer.Connected ? " The other players at your time (or ahead of it) see the new amounts within a few seconds (LunaMultiplayer sends the flown craft's resources every 2.5 s, and the server keeps at most one every 2.5 s): stay docked about 6 s after the transfer ends. A player behind you in time sees them only once their clock passes this moment." : ""));
            return o;
        }

        static object Stop(Args a)
        {
            Job j = job;
            if (j == null) return new JObj().Add("stopped", false).Add("note", "No transfer is running.");
            foreach (Flow f in j.Flows) if (f.Ended == null) f.Ended = "stopped";
            End(j, "stopped by the AI");
            return new JObj().Add("stopped", true).Add("transfer", j.Status());
        }

        /// <summary>Every frame (RealtimeAi.Tick): a running transfer moves on, as the game's buttons move theirs.</summary>
        public static void Tick()
        {
            Job j = job;
            if (j == null) return;
            try { Step(j); }
            catch (Exception ex) { End(j, "stopped (" + ex.Message + ")"); }
        }

        static void Step(Job j)
        {
            BridgeHost h = BridgeHost.Instance;
            if (h != null && !h.AiEnabled) { End(j, "stopped: the player paused AI control"); return; }
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || !FlightGlobals.ready || FlightGlobals.ActiveVessel != j.Vessel) { End(j, "stopped: that craft is no longer the one flown"); return; }
            if (OnRails()) { End(j, "stopped: a time warp on rails (the game moves resources between tanks at 1x or in physics warp)"); return; }
            double ut = Planetarium.GetUniversalTime();
            double dt = ut - j.LastUT;
            j.LastUT = ut;
            if (dt <= 0) return;
            if (dt > 1) dt = 1;   // (a long frame: never a tank's worth at once)
            bool moving = false;
            foreach (Flow f in j.Flows)
            {
                if (f.Ended != null) continue;
                Move(f, dt, j.Vessel);
                if (f.Ended == null) moving = true;
            }
            if (!moving) End(j, null);
        }

        /// <summary>One frame of one resource: as UIPartActionResourceTransfer.UpdateItem, each receiver at most a twentieth of its capacity per game second, the givers in step.</summary>
        static void Move(Flow f, double dt, Vessel v)
        {
            f.From.RemoveAll(r => r == null || r.part == null || r.part.vessel != v || !r.flowState);
            f.To.RemoveAll(r => r == null || r.part == null || r.part.vessel != v || !r.flowState);
            if (f.From.Count == 0 || f.To.Count == 0) { f.Ended = "its tanks left the craft or were switched off"; return; }
            double have = 0, room = 0;
            foreach (PartResource g in f.From) have += g.amount;
            foreach (PartResource r in f.To) room += r.maxAmount - r.amount;
            if (room <= Tiny) { f.Ended = "the receiving tanks are full"; return; }
            if (have <= Tiny) { f.Ended = "the giving tanks are empty"; return; }
            if (have - f.Floor <= Tiny) { f.Ended = "the givers are down to the reserve kept"; return; }
            if (f.Asked - f.Moved <= Tiny) { f.Ended = "the amount asked for has moved"; return; }

            double avail = Math.Min(have - f.Floor, f.Asked - f.Moved);
            double want = 0;
            foreach (PartResource r in f.To) want += Math.Max(0, Math.Min(r.maxAmount * PerSecond * dt, r.maxAmount - r.amount));
            if (want <= 0) return;
            double share = Math.Min(1.0, avail / want);
            PartResource biggestGiver = f.From[0], biggestTaker = f.To[0];
            foreach (PartResource g in f.From) if (g.amount > biggestGiver.amount) biggestGiver = g;
            foreach (PartResource r in f.To) if (r.maxAmount - r.amount > biggestTaker.maxAmount - biggestTaker.amount) biggestTaker = r;

            double put = 0;
            foreach (PartResource r in f.To)
            {
                double x = Math.Max(0, Math.Min(r.maxAmount * PerSecond * dt, r.maxAmount - r.amount)) * share;
                if (x <= 0) continue;
                double before = r.amount;
                r.part.TransferResource(r, x, biggestGiver.part);
                put += r.amount - before;
            }
            if (put <= 0) return;
            // (the givers in step: each gives its share of what they hold, so none runs dry before the others)
            var amounts = new double[f.From.Count];
            for (int i = 0; i < f.From.Count; i++) amounts[i] = f.From[i].amount;
            double taken = 0;
            for (int i = 0; i < f.From.Count; i++)
            {
                PartResource g = f.From[i];
                double y = Math.Min(amounts[i], put * amounts[i] / have);
                if (y <= 0) continue;
                double before = g.amount;
                g.part.TransferResource(g, -y, biggestTaker.part);
                taken += before - g.amount;
            }
            f.Moved += taken;
        }

        // ------------------------------------------------------------------ the flow lock (1.1.0)

        /// <summary>Lock or unlock a resource's flow in the named parts or a whole craft (PartResource.flowState).</summary>
        static object FlowCmd(Args a)
        {
            Vessel v = FlightApi.Active();
            List<string> names = a.Strings("resource");
            if (names.Count == 0) throw new ApiException("Say which resource: resource (ElectricCharge, LiquidFuel, MonoPropellant ..., or a list of them).");
            if (!a.Has("on")) throw new ApiException("Say on=false to lock the flow (the tanks neither give nor take) or on=true to let it flow again.");
            bool on = a.Bool("on", true);
            List<Group> groups = Groups(v);
            var crafts = new List<string>();
            // neither parts nor craft: the whole craft
            List<Part> parts = a.Strings("parts").Count == 0 && string.IsNullOrEmpty(a.Str("craft"))
                ? new List<Part>(v.parts) : Side(v, groups, a, "parts", "craft", crafts);

            // FORK: r2 (a test player's A1 finding) -- locking every ElectricCharge tank leaves the probe cores and SAS without
            // power (the craft not controllable, no signal); refuse it unless force=true
            if (!on && !a.Bool("force", false))
                foreach (string name in names)
                {
                    PartResourceDefinition d = Definition(name);
                    if (d.name != "ElectricCharge") continue;
                    bool left = false;
                    foreach (Part p in v.parts)
                    {
                        PartResource r = p.Resources.Get(d.id);
                        if (r != null && r.flowState && r.amount > 0.01 && !parts.Contains(p)) { left = true; break; }
                    }
                    if (!left)
                        throw new ApiException("That would lock every charged ElectricCharge tank on " + v.vesselName + ": its probe cores, SAS and antennas would have no power (not controllable, no signal). Leave one battery unlocked (parts=...), or say force=true.");
                }

            var tanks = new List<object>();
            int changed = 0;
            foreach (string name in names)
            {
                PartResourceDefinition d = Definition(name);
                foreach (Part p in parts)
                {
                    PartResource r = p.Resources.Get(d.id);
                    if (r == null) continue;
                    bool was = r.flowState;
                    r.flowState = on;
                    if (was != on) changed++;
                    string craft = null;
                    foreach (Group g in groups) if (g.Parts.Contains(p)) { craft = g.Name; break; }
                    var t = new JObj().Add("id", p.flightID).Add("part", p.partInfo.title).Add("resource", d.name)
                        .Add("amount", R(r.amount)).Add("max", R(r.maxAmount)).Add("flow", on ? "on" : "locked")
                        .Add("changed", was != on);
                    if (craft != null) t.Add("craft", craft);
                    tanks.Add(t);
                }
            }
            if (tanks.Count == 0)
                throw new ApiException("None of those parts holds " + string.Join(" or ", names.ToArray()) + ": see ksp_resources list with resource for the tanks.");

            string what = (on ? "flow on" : "flow locked") + " in " + tanks.Count + " tank(s)" + (changed < tanks.Count ? " (" + (tanks.Count - changed) + " already so)" : "");
            var o = new JObj().Add("result", what).Add("tanks", tanks);
            o.Add("note", on
                ? "These tanks give and take again (engines, lights, transfers, charging)."
                : "A locked tank neither gives nor takes: nothing drains it, and it does not charge or fill either. Unlock it (on=true) to use it.");
            if (Multiplayer.Connected)
                o.Add("multiplayer", "LunaMultiplayer sends the flow state with this craft's resources (every 2.5 s); it stays with the craft through the other games' reloads, an undock and a redock, as part of each tank's saved state.");
            BridgeHost.Instance?.Note(what + " (" + string.Join(", ", names.ToArray()) + ")", false);
            return o;
        }

        static void End(Job j, string why)
        {
            if (job == j) job = null;
            var bits = new List<string>();
            foreach (Flow f in j.Flows) bits.Add(f.Def.name + " " + R(f.Moved).ToString("0.#", CultureInfo.InvariantCulture) + (f.Ended != null && f.Ended != "stopped" ? " (" + f.Ended + ")" : ""));
            string text = (why == null ? "transfer done: " : "transfer " + why + ": ") + string.Join(", ", bits.ToArray()) + " from " + j.FromName + " to " + j.ToName;
            if (Multiplayer.Connected) text += "; the other players at your time see the new amounts within a few seconds: stay docked about 6 s";
            // (the flight log's line is the panel's: it shows every flight-log line as the game's news, so a panel note too
            // printed it twice, a test player's flight 008. Kept in the bridge's activity record only.)
            try { Autopilot.I.Log.Add(text); } catch (Exception) { }
            BridgeHost.Instance?.Note(text, false);
        }
    }
}

// 2026-12-05 - 1.0.0: First version, change set cs34 (the owner: "Please code now and deploy";
//                     leave from a test player's note for the station's reserve rules).
// 2026-12-06 - 1.1.0: resource_flow, the flow lock (r2 plan A1, cs39 #13).
// 2026-12-06 - 1.1.1: flow refuses to lock the last charged ElectricCharge tank without
//                     force=true (a test player's A1 test: the depot lost control and signal).
