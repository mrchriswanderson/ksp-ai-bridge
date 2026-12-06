//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/UniverseApi.cs
// Version: 1.4.0
// Changed: 2026-12-06 01:50:00 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs42 (CustomCodeDoc/change-sets/cs42-universe-inventory.md; the owner: "the AI can ask for
//   an inventory of all the parts ... the list of all the debris and everything that's in
//   space and its current status"; "clarity about location, direction, and also altitude,
//   velocity"; "what's changed"). ksp_universe, any scene, reads only, never switches craft
//   (so the master may call it: cs36 sec. 4.1):
//     list      every object: where it is, where it is going, how fast, owner under LMP;
//               short rows with the same keys for every object, so logs diff cleanly;
//               asteroids and flags hidden unless kinds asks for them (a test player).
//     snapshot  the inventory kept in the save (saves/<save>/AIBridge/universe/), the
//               last 50; cs41 takes one before and after a forced sync.
//     delta     two snapshots (or one and now): appeared, removed, docked, undocked,
//               orbit_changed, situation_changed, renamed, owner_changed, parts_changed,
//               and moved_only, the count of objects that only moved along their orbits.
//     history   the snapshots kept.
//     parts     (1.1.0, r2, a test player's request) one craft's parts with each part's resources
//               (amount, max, flow on or locked), live when loaded, else from its saved
//               snapshot; never switches (T13's tank check, Lifeboat 2's charge, the master).
//   fields=full (1.2.0, r2, a test player's request for T4): nodes, each maneuver node's UT,
//   seconds to go and delta-v (prograde, normal, radial, total), from the saved flight plan.
//   sum (1.3.0, r2, a test player's A1 finding): counts each resource's flow-locked tanks when
//   there are any, so a lock that did not reach another game shows as a different sum.
//   universe_server (1.4.0, r2 A19): the LMP server's own record (lmp-cs24), by
//   MultiplayerUniverse.cs; ksp_universe source=server.
//   Rows are keyed on the vessel's GUID (Vessel.id: the id LunaMultiplayer and the server's
//   Universe/Vessels file use; the persistent id changes when a game reloads a craft under
//   LMP: a test player's review, F44). Each row has "sum", a short hash of what should agree
//   between copies (orbit rounded, parts, crew, resource amounts), for four-copy checks.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using AIBridge.Pilot;

namespace AIBridge.Api
{
    /// <summary>cs42: the inventory of everything in the game, snapshots of it, and what changed between them.</summary>
    public static class UniverseApi
    {
        static BridgeHost host;
        const int KeepSnapshots = 50;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Sync("universe", "Everything in the game, snapshots and what changed. params: {action: list|snapshot|delta|history|parts, craft, part, resource, kinds, body, near, within_m, owner, fields: short|full, resources: amounts, limit, label, from, to, format: table}", Universe).AlwaysAllowed = true;
            // FORK: r2 A19 -- the LMP server's record (lmp-cs24), whatever this game's time; waits up to timeout_s
            Rpc.Async("universe_server", "The LunaMultiplayer server's own record of the universe (lmp-cs24): subspaces, players, vessels, kerbals, locks. params: {sections: comma list (default all), timeout_s (default 10)}", ServerRecord).AlwaysAllowed = true;
        }

        static object Universe(Args a)
        {
            if (FlightGlobals.Vessels == null || HighLogic.CurrentGame == null) throw new ApiException("No game is loaded.");
            string action = (a.Str("action") ?? "list").Trim().ToLowerInvariant();
            switch (action)
            {
                case "list": return List(a);
                case "snapshot": return Snapshot(a.Str("label") ?? "asked", "agent");
                case "delta": return Delta(a.Str("from"), a.Str("to"));
                case "history": return History();
                case "parts": return PartsOf(a);
            }
            throw new ApiException("action must be one of: list, snapshot, delta, history, parts.");
        }

        // FORK: r2 (a test player's request) -- one craft's parts and their resources without switching to it: the live
        // parts when the craft is loaded, otherwise its saved snapshot (protoPartSnapshots)
        static object PartsOf(Args a)
        {
            string name = a.Str("craft");
            if (string.IsNullOrEmpty(name)) throw new ApiException("Say which craft: craft (its name or guid, as action=list gives them).");
            Vessel v = FindByGuid(name) ?? NavApi.FindVessel(name);
            if (v == null) throw new ApiException("No craft named '" + name + "': see ksp_universe action=list.");
            List<string> wanted = a.Strings("resource");
            string part = a.Str("part");
            var rows = new List<object>();
            if (v.loaded)
            {
                foreach (Part p in v.parts)
                {
                    if (!PartMatches(part, p.flightID.ToString(), p.partInfo?.name, p.partInfo?.title)) continue;
                    var res = new List<object>();
                    foreach (PartResource r in p.Resources)
                        if (Wanted(wanted, r.resourceName))
                            res.Add(new JObj().Add("resource", r.resourceName).Add("amount", R(r.amount, 3)).Add("max", R(r.maxAmount, 3)).Add("flow", r.flowState ? "on" : "locked"));
                    if (res.Count > 0 || wanted.Count == 0)
                        rows.Add(new JObj().Add("id", p.flightID).Add("part", p.partInfo?.title).Add("resources", res));
                }
            }
            else if (v.protoVessel != null)
            {
                foreach (ProtoPartSnapshot p in v.protoVessel.protoPartSnapshots)
                {
                    if (!PartMatches(part, p.flightID.ToString(), p.partName, p.partInfo?.title)) continue;
                    var res = new List<object>();
                    foreach (ProtoPartResourceSnapshot r in p.resources)
                        if (Wanted(wanted, r.resourceName))
                            res.Add(new JObj().Add("resource", r.resourceName).Add("amount", R(r.amount, 3)).Add("max", R(r.maxAmount, 3)).Add("flow", r.flowState ? "on" : "locked"));
                    if (res.Count > 0 || wanted.Count == 0)
                        rows.Add(new JObj().Add("id", p.flightID).Add("part", p.partInfo?.title ?? p.partName).Add("resources", res));
                }
            }
            int limit = Math.Max(1, Math.Min(500, a.Int("limit", 200)));
            int matched = rows.Count;
            if (rows.Count > limit) rows.RemoveRange(limit, rows.Count - limit);
            return new JObj().Add("craft", v.vesselName).Add("guid", v.id.ToString()).Add("from", v.loaded ? "live parts" : "the saved snapshot")
                .Add("matched", matched).Add("parts", rows);
        }

        static bool PartMatches(string want, string id, string name, string title)
        {
            if (string.IsNullOrEmpty(want)) return true;
            return want == id
                || (name != null && name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0)
                || (title != null && title.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // FORK: r2 (a test player's request, T4) -- a craft's maneuver nodes without switching to it: from its patched-conic
        // solver when it has one (the flown craft), else from its saved flight plan (which LMP keeps current: lmp-cs22).
        // KSP's node delta-v is (radial, normal, prograde)
        static List<object> Nodes(Vessel v)
        {
            var list = new List<object>();
            try
            {
                if (v.patchedConicSolver != null && v.patchedConicSolver.maneuverNodes != null && v.patchedConicSolver.maneuverNodes.Count > 0)
                {
                    foreach (ManeuverNode n in v.patchedConicSolver.maneuverNodes) list.Add(NodeRow(n.UT, n.DeltaV));
                    return list;
                }
                ConfigNode plan = v.protoVessel?.flightPlan;
                if (plan == null) return list;
                foreach (ConfigNode m in plan.GetNodes("MANEUVER"))
                {
                    if (!double.TryParse(m.GetValue("UT"), NumberStyles.Float, CultureInfo.InvariantCulture, out double ut)) continue;
                    string[] d = (m.GetValue("dV") ?? "").Split(',');
                    if (d.Length != 3) continue;
                    double.TryParse(d[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x);
                    double.TryParse(d[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y);
                    double.TryParse(d[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double z);
                    list.Add(NodeRow(ut, new Vector3d(x, y, z)));
                }
            }
            catch (Exception) { }
            return list;
        }

        static JObj NodeRow(double ut, Vector3d dv)
        {
            return new JObj().Add("ut", R(ut, 1)).Add("in_s", R(ut - Planetarium.GetUniversalTime(), 0))
                .Add("prograde", R(dv.z, 1)).Add("normal", R(dv.y, 1)).Add("radial", R(dv.x, 1)).Add("total", R(dv.magnitude, 1));
        }

        static bool Wanted(List<string> wanted, string resource)
        {
            if (wanted == null || wanted.Count == 0) return true;
            foreach (string w in wanted) if (string.Equals(w, resource, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // FORK: r2 A19 -- asks LMP's server for its record and waits for the reply (not on the game's frame: a coroutine)
        static System.Collections.IEnumerator ServerRecord(Call c)
        {
            int id = Multiplayer.UniverseRequest(c.Args.Str("sections"), out string why);
            if (id == 0) { c.Fail(why ?? "The server's record could not be asked for."); yield break; }
            float until = UnityEngine.Time.realtimeSinceStartup + UnityEngine.Mathf.Clamp((float)c.Args.Num("timeout_s", 10), 1f, 60f);
            string json = null;
            while (!c.Abandoned && UnityEngine.Time.realtimeSinceStartup < until && !Multiplayer.UniverseTake(id, out json)) yield return null;
            if (c.Abandoned) yield break;
            if (json == null) { c.Fail("The server did not answer within the time given (timeout_s)."); yield break; }
            c.Result = new RawJson(json);
        }

        // ---------------------------------------------------------------- rows

        static string Kind(Vessel v)
        {
            switch (v.vesselType)
            {
                case VesselType.SpaceObject: return "asteroid";
                case VesselType.EVA: return "eva";
                case VesselType.DroppedPart: return "debris";
                case VesselType.Unknown: return "unknown";
            }
            return v.vesselType.ToString().ToLowerInvariant();
        }

        static bool KindWanted(string kind, HashSet<string> kinds)
        {
            if (kinds == null) return kind != "asteroid" && kind != "flag";
            if (kinds.Contains("all") || kinds.Contains(kind)) return true;
            bool craft = kind != "debris" && kind != "asteroid" && kind != "flag" && kind != "eva" && kind != "unknown";
            return craft && kinds.Contains("craft");
        }

        static double R(double v, int digits) => Math.Round(v, digits);
        static double Metres(double m) => Math.Abs(m) >= 1000 ? Math.Round(m) : Math.Round(m, 1);

        static int PartCount(Vessel v) => v.loaded ? v.parts.Count : v.protoVessel != null ? v.protoVessel.protoPartSnapshots.Count : 0;

        /// <summary>Main resources over the whole craft: amount and capacity.</summary>
        static SortedDictionary<string, double[]> Resources(Vessel v)
        {
            var r = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
            // x[2]: tanks whose flow is switched off (FORK: r2, a test player's A1 finding; counted in the sum when not 0)
            void Add(string name, double amount, double max, bool flow)
            {
                if (max <= 0) return;
                if (!r.TryGetValue(name, out double[] x)) r[name] = x = new double[3];
                x[0] += amount; x[1] += max;
                if (!flow) x[2] += 1;
            }
            if (v.loaded)
                foreach (Part p in v.parts) foreach (PartResource res in p.Resources) Add(res.resourceName, res.amount, res.maxAmount, res.flowState);
            else if (v.protoVessel != null)
                foreach (ProtoPartSnapshot pp in v.protoVessel.protoPartSnapshots) foreach (ProtoPartResourceSnapshot res in pp.resources) Add(res.resourceName, res.amount, res.maxAmount, res.flowState);
            return r;
        }

        static readonly string[] MainResources = { "LiquidFuel", "Oxidizer", "MonoPropellant", "ElectricCharge", "XenonGas", "SolidFuel", "Ore" };

        static bool Flying(Vessel v) => !v.LandedOrSplashed && v.situation != Vessel.Situations.PRELAUNCH && v.orbit != null;

        /// <summary>One object as a row. me: the craft flown (for from_you), or null.</summary>
        static JObj Row(Vessel v, Vessel me, bool full, bool amounts, double now)
        {
            string kind = Kind(v);
            var o = new JObj();
            o.Add("guid", v.id.ToString()).Add("id", v.persistentId).Add("name", v.GetDisplayName()).Add("kind", kind);
            o.Add("body", Places.Name(v.mainBody)).Add("situation", v.situation.ToString());
            string owner = Multiplayer.ControlOwner(v);
            if (owner != null) o.Add("owner", owner);
            if (v == me) o.Add("flown", true);
            int parts = PartCount(v);
            o.Add("parts", parts).Add("crew", v.GetCrewCount()).Add("loaded", v.loaded);

            double ap = double.NaN, pe = double.NaN, inc = double.NaN;
            if (Flying(v))
            {
                Orbit orb = v.orbit;
                double radius = orb.getRelativePositionAtUT(now).magnitude;
                o.Add("altitude_m", Metres(radius - v.mainBody.Radius));
                o.Add("speed_ms", R(orb.getOrbitalVelocityAtUT(now).magnitude, 1));
                ap = orb.eccentricity < 1 ? orb.ApA : double.NaN; pe = orb.PeA; inc = orb.inclination;
                var oo = new JObj();
                if (!double.IsNaN(ap)) oo.Add("ap_m", Metres(ap));
                oo.Add("pe_m", Metres(pe)).Add("inc_deg", R(inc, 2));
                if (orb.eccentricity < 1) oo.Add("period_s", R(orb.period, 0));
                oo.Add("next", Next(v, orb, now));
                if (full)
                {
                    oo.Add("ecc", R(orb.eccentricity, 5)).Add("lan_deg", R(orb.LAN, 2)).Add("arg_pe_deg", R(orb.argumentOfPeriapsis, 2))
                      .Add("true_anomaly_deg", R(orb.trueAnomaly * 180.0 / Math.PI, 1)).Add("epoch_ut", R(orb.epoch, 0));
                    if (orb.patchEndTransition == Orbit.PatchTransitionType.ESCAPE || orb.patchEndTransition == Orbit.PatchTransitionType.ENCOUNTER)
                        oo.Add("soi_change", (orb.nextPatch != null && orb.nextPatch.referenceBody != null ? Places.Name(orb.nextPatch.referenceBody) : "?") + " in " + R(orb.EndUT - now, 0) + " s");
                }
                o.Add("orbit", oo);
            }
            else
            {
                o.Add("lat", R(v.latitude, 4)).Add("lon", R(v.longitude, 4));
                o.Add("altitude_m", Metres(v.altitude));
                if (full) o.Add("biome", Biome(v));
            }

            if (me != null && v != me && v.mainBody == me.mainBody) From(o, v, me, now);

            SortedDictionary<string, double[]> res = Resources(v);
            if (amounts || kind == "station" || kind == "base")
            {
                var ro = new JObj();
                foreach (string name in MainResources)
                    if (res.TryGetValue(name, out double[] x)) ro.Add(name, R(x[0], 1) + "/" + R(x[1], 0));
                if (ro.Count > 0) o.Add("resources", ro);
            }
            else if (full)
            {
                var ro = new JObj();
                foreach (string name in MainResources)
                    if (res.TryGetValue(name, out double[] x)) ro.Add(name, R(x[1] > 0 ? x[0] / x[1] : 0, 2));
                if (ro.Count > 0) o.Add("resources_fraction", ro);
            }
            if (full)
            {
                var crew = new List<object>();
                foreach (ProtoCrewMember k in v.GetVesselCrew()) if (k != null) crew.Add(k.name);
                if (crew.Count > 0) o.Add("crew_names", crew);
                if (v.situation == Vessel.Situations.PRELAUNCH) o.Add("flags", "not launched");
                List<object> nodes = Nodes(v);
                if (nodes.Count > 0) o.Add("nodes", nodes);
            }
            o.Add("sum", Sum(parts, v.GetCrewCount(), ap, pe, inc, v.LandedOrSplashed ? v.latitude : double.NaN, v.LandedOrSplashed ? v.longitude : double.NaN, res));
            return o;
        }

        static string Next(Vessel v, Orbit orb, double now)
        {
            if (v.situation == Vessel.Situations.SUB_ORBITAL || (orb.PeA < 0 && orb.eccentricity < 1))
            {
                // Coming down: the time to the surface (sea level), searched along the orbit.
                double t = now, step = Math.Max(1, Math.Min(60, (orb.eccentricity < 1 ? orb.period : 3600) / 400));
                for (int i = 0; i < 4000; i++, t += step)
                    if (orb.getRelativePositionAtUT(t).magnitude <= v.mainBody.Radius) return "reaches the surface in about " + R(t - now, 0) + " s";
            }
            if (orb.eccentricity >= 1) return "escaping " + Places.Name(v.mainBody);
            double toAp = orb.GetNextApoapsisTime(now) - now, toPe = orb.GetNextPeriapsisTime(now) - now;
            return toAp < toPe ? "apoapsis in " + R(toAp, 0) + " s" : "periapsis in " + R(toPe, 0) + " s";
        }

        static string Biome(Vessel v)
        {
            try { return ScienceUtil.GetExperimentBiome(v.mainBody, v.latitude, v.longitude); } catch (Exception) { return ""; }
        }

        /// <summary>Where the object is from the craft flown: distance, a plain bearing, and closing speed (negative: closing).</summary>
        static void From(JObj o, Vessel v, Vessel me, double now)
        {
            Vector3d rel, relVel;
            if (Flying(v) && Flying(me))
            {
                rel = v.orbit.getRelativePositionAtUT(now) - me.orbit.getRelativePositionAtUT(now);
                relVel = v.orbit.getOrbitalVelocityAtUT(now) - me.orbit.getOrbitalVelocityAtUT(now);
            }
            else
            {
                rel = v.GetWorldPos3D() - me.GetWorldPos3D();
                relVel = v.srf_velocity - me.srf_velocity;
            }
            double d = rel.magnitude;
            var f = new JObj().Add("distance_m", Metres(d));
            if (d > 0.1)
            {
                f.Add("closing_ms", R(Vector3d.Dot(relVel, rel / d), 2));
                if (Flying(me))
                {
                    Vector3d pos = me.orbit.getRelativePositionAtUT(now), vel = me.orbit.getOrbitalVelocityAtUT(now);
                    double along = Vector3d.Dot(rel, vel.normalized), up = Vector3d.Dot(rel, pos.normalized);
                    double elev = Math.Asin(OrbitMath.Clamp(up / d, -1, 1)) * 180.0 / Math.PI;
                    f.Add("bearing", (along >= 0 ? "ahead" : "behind") + ", " + Math.Abs(R(elev, 0)) + "° " + (elev >= 0 ? "above" : "below"));
                }
            }
            o.Add("from_you", f);
        }

        /// <summary>A short hash of what should agree between two games' copies of an object.</summary>
        static string Sum(int parts, int crew, double ap, double pe, double inc, double lat, double lon, SortedDictionary<string, double[]> res)
        {
            var sb = new StringBuilder();
            string F(double x, double unit) => double.IsNaN(x) ? "-" : Math.Round(x / unit).ToString(CultureInfo.InvariantCulture);
            sb.Append(parts).Append('|').Append(crew).Append('|').Append(F(ap, 1000)).Append('|').Append(F(pe, 1000)).Append('|').Append(F(inc, 0.1))
              .Append('|').Append(F(lat, 0.01)).Append('|').Append(F(lon, 0.01));
            foreach (KeyValuePair<string, double[]> kv in res)
            {
                sb.Append('|').Append(kv.Key).Append('=').Append(F(kv.Value[0], 1));
                if (kv.Value.Length > 2 && kv.Value[2] > 0) sb.Append('~').Append(kv.Value[2]);  // locked tanks: two copies differ if a lock did not sync
            }
            uint h = 2166136261;
            foreach (char ch in sb.ToString()) { h ^= ch; h *= 16777619; }
            return (h & 0xFFFF).ToString("x4");
        }

        static Vessel Flown() => HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;

        static List<JObj> Rows(HashSet<string> kinds, bool full, bool amounts, double now)
        {
            var rows = new List<JObj>();
            Vessel me = Flown();
            foreach (Vessel v in FlightGlobals.Vessels)
            {
                if (v == null || !KindWanted(Kind(v), kinds)) continue;
                try { rows.Add(Row(v, me, full, amounts, now)); }
                catch (Exception e) { BridgeHost.LogWarn("universe row " + v.GetDisplayName() + ": " + e.Message); }
            }
            return rows;
        }

        static object List(Args a)
        {
            double now = Planetarium.GetUniversalTime();
            HashSet<string> kinds = null;
            List<string> asked = a.Strings("kinds");
            if (asked != null && asked.Count > 0) { kinds = new HashSet<string>(); foreach (string k in asked) kinds.Add(k.Trim().ToLowerInvariant()); }
            bool full = (a.Str("fields") ?? "short").Equals("full", StringComparison.OrdinalIgnoreCase);
            bool amounts = (a.Str("resources") ?? "").Equals("amounts", StringComparison.OrdinalIgnoreCase);
            List<JObj> rows = Rows(kinds, full, amounts, now);
            string body = a.Str("body"), owner = a.Str("owner");
            Vessel near = a.Has("near") ? NavApi.FindVessel(a.Str("near")) : null;
            if (a.Has("near") && near == null) throw new ApiException("No vessel named '" + a.Str("near") + "'.");
            double within = a.Num("within_m", 2500);
            var keep = new List<JObj>();
            foreach (JObj r in rows)
            {
                if (!string.IsNullOrEmpty(body) && !string.Equals(r["body"] as string, body, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(owner) && !string.Equals(r["owner"] as string, owner, StringComparison.OrdinalIgnoreCase)) continue;
                if (near != null)
                {
                    Vessel v = FindByGuid(r["guid"] as string);
                    if (v == null || v == near || v.mainBody != near.mainBody || (v.GetWorldPos3D() - near.GetWorldPos3D()).magnitude > within) continue;
                }
                keep.Add(r);
            }
            keep.Sort((x, y) =>
            {
                int b = string.CompareOrdinal(x["body"] as string, y["body"] as string);
                if (b != 0) return b;
                double dx = x["from_you"] is JObj fx && fx["distance_m"] is double ddx ? ddx : double.MaxValue;
                double dy = y["from_you"] is JObj fy && fy["distance_m"] is double ddy ? ddy : double.MaxValue;
                return dx != dy ? dx.CompareTo(dy) : string.CompareOrdinal(x["name"] as string, y["name"] as string);
            });
            int limit = Math.Max(1, Math.Min(500, a.Int("limit", 200)));
            if (keep.Count > limit) keep.RemoveRange(limit, keep.Count - limit);
            var o = new JObj().Add("ut", R(now, 1)).Add("count", keep.Count);
            if ((a.Str("format") ?? "").Equals("table", StringComparison.OrdinalIgnoreCase)) o.Add("table", Table(keep));
            else o.Add("objects", new List<object>(keep));
            return o;
        }

        static string Table(List<JObj> rows)
        {
            var sb = new StringBuilder("| Name | Kind | Body | Situation | Altitude | Speed | Parts | Owner | Sum |\n| --- | --- | --- | --- | --- | --- | --- | --- | --- |\n");
            foreach (JObj r in rows)
                sb.Append("| ").Append(r["name"]).Append(" | ").Append(r["kind"]).Append(" | ").Append(r["body"]).Append(" | ").Append(r["situation"])
                  .Append(" | ").Append(r["altitude_m"]).Append(" m | ").Append(r["speed_ms"] ?? "-").Append(" | ").Append(r["parts"])
                  .Append(" | ").Append(r["owner"] ?? "").Append(" | ").Append(r["sum"]).Append(" |\n");
            return sb.ToString();
        }

        static Vessel FindByGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            foreach (Vessel v in FlightGlobals.Vessels) if (v != null && v.id.ToString() == guid) return v;
            return null;
        }

        // ---------------------------------------------------------------- snapshots

        static string Folder()
        {
            string dir = SaveData.Dir;
            if (dir == null) return null;
            dir += "universe/";
            try { Directory.CreateDirectory(dir); return dir; } catch (Exception) { return null; }
        }

        static string Clean(string label)
        {
            var sb = new StringBuilder();
            foreach (char ch in label ?? "") sb.Append(char.IsLetterOrDigit(ch) || ch == '-' ? char.ToLowerInvariant(ch) : '-');
            string s = sb.ToString().Trim('-');
            return s.Length == 0 ? "snapshot" : s.Length > 40 ? s.Substring(0, 40) : s;
        }

        /// <summary>Keep the inventory now in the save; by: who asked (agent, forced-sync, ...). Also called by cs41.</summary>
        public static JObj Snapshot(string label, string by)
        {
            string dir = Folder();
            if (dir == null) throw new ApiException("No game is loaded, so there is nowhere to keep a snapshot.");
            double now = Planetarium.GetUniversalTime();
            List<JObj> rows = Rows(new HashSet<string> { "all" }, false, true, now);
            string id = Math.Floor(now).ToString(CultureInfo.InvariantCulture) + "-" + Clean(label);
            var snap = new JObj().Add("id", id).Add("ut", R(now, 1)).Add("label", label).Add("by", by)
                .Add("taken", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Add("objects", new List<object>(rows));
            File.WriteAllText(dir + id + ".json", Json.Write(snap));
            Prune(dir);
            return new JObj().Add("snapshot", id).Add("ut", R(now, 1)).Add("objects", rows.Count).Add("file", SaveData.Shown(dir + id + ".json"));
        }

        /// <summary>A snapshot taken by the bridge itself (cs41): never throws.</summary>
        public static string SnapshotQuietly(string label, string by)
        {
            try { return Snapshot(label, by)["snapshot"] as string; }
            catch (Exception e) { BridgeHost.LogWarn("universe snapshot: " + e.Message); return null; }
        }

        /// <summary>A snapshot no longer wanted (cs41: the "before" of a jump too small to report).</summary>
        public static void Forget(string id)
        {
            string dir = Folder();
            if (dir == null || string.IsNullOrEmpty(id)) return;
            try { File.Delete(dir + Clean(id) + ".json"); } catch (Exception) { }
        }

        static List<string> Files(string dir)
        {
            var files = new List<string>(Directory.GetFiles(dir, "*.json"));
            files.Sort((x, y) => SnapshotUT(x).CompareTo(SnapshotUT(y)));
            return files;
        }

        static double SnapshotUT(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            int dash = name.IndexOf('-');
            return double.TryParse(dash > 0 ? name.Substring(0, dash) : name, NumberStyles.Float, CultureInfo.InvariantCulture, out double ut) ? ut : 0;
        }

        static void Prune(string dir)
        {
            List<string> files = Files(dir);
            for (int i = 0; i < files.Count - KeepSnapshots; i++) { try { File.Delete(files[i]); } catch (Exception) { } }
        }

        static object History()
        {
            string dir = Folder();
            var list = new List<object>();
            if (dir != null)
                foreach (string f in Files(dir))
                {
                    try
                    {
                        var s = new Args(Json.Parse(File.ReadAllText(f)));
                        List<object> objs = s.List("objects");
                        list.Add(new JObj().Add("id", s.Str("id")).Add("ut", s.Num("ut")).Add("label", s.Str("label")).Add("by", s.Str("by")).Add("taken", s.Str("taken")).Add("objects", objs != null ? objs.Count : 0));
                    }
                    catch (Exception) { }
                }
            return new JObj().Add("snapshots", list).Add("kept_at_most", KeepSnapshots);
        }

        static Args Load(string which, string dir)
        {
            List<string> files = Files(dir);
            if (files.Count == 0) throw new ApiException("No snapshot has been taken in this game yet: ksp_universe snapshot first.");
            string path = null;
            if (string.IsNullOrEmpty(which) || which == "last") path = files[files.Count - 1];
            else foreach (string f in files) if (Path.GetFileNameWithoutExtension(f) == which || Path.GetFileNameWithoutExtension(f).EndsWith("-" + Clean(which), StringComparison.Ordinal)) path = f;
            if (path == null) throw new ApiException("No snapshot '" + which + "'. ksp_universe history lists them.");
            return new Args(Json.Parse(File.ReadAllText(path)));
        }

        // ---------------------------------------------------------------- the delta

        static Dictionary<string, Args> ByKey(List<object> objects)
        {
            var d = new Dictionary<string, Args>();
            if (objects == null) return d;
            foreach (object o in objects) { var r = new Args(o is JObj j ? ToDict(j) : o); string k = r.Str("guid"); if (k != null) d[k] = r; }
            return d;
        }

        static Dictionary<string, object> ToDict(JObj j) => Json.Parse(Json.Write(j)) as Dictionary<string, object>;

        static double OrbitNum(Args r, string key) => r.Obj("orbit") != null && r.Obj("orbit").Has(key) ? r.Obj("orbit").Num(key) : double.NaN;

        static object Delta(string from, string to)
        {
            string dir = Folder();
            if (dir == null) throw new ApiException("No game is loaded.");
            Args a = Load(from, dir);
            Args b;
            if (string.IsNullOrEmpty(to) || to == "now")
            {
                double now = Planetarium.GetUniversalTime();
                var rows = Rows(new HashSet<string> { "all" }, false, true, now);
                var list = new List<object>();
                foreach (JObj r in rows) list.Add(ToDict(r));
                b = new Args(new Dictionary<string, object> { { "id", "now" }, { "ut", now }, { "objects", list } });
            }
            else b = Load(to, dir);

            Dictionary<string, Args> was = ByKey(a.List("objects")), now2 = ByKey(b.List("objects"));
            var appeared = new List<object>(); var removed = new List<object>(); var docked = new List<object>(); var undocked = new List<object>();
            var orbit = new List<object>(); var situation = new List<object>(); var renamed = new List<object>(); var owner = new List<object>(); var partsChanged = new List<object>();
            var gone = new List<Args>(); var added = new List<Args>();
            foreach (KeyValuePair<string, Args> kv in was) if (!now2.ContainsKey(kv.Key)) gone.Add(kv.Value);
            foreach (KeyValuePair<string, Args> kv in now2) if (!was.ContainsKey(kv.Key)) added.Add(kv.Value);
            var explained = new HashSet<string>();
            int movedOnly = 0;

            foreach (KeyValuePair<string, Args> kv in now2)
            {
                if (!was.TryGetValue(kv.Key, out Args x)) continue;
                Args y = kv.Value;
                string name = y.Str("name");
                int dp = y.Int("parts") - x.Int("parts");
                bool changed = false;
                if (dp > 0)
                {
                    // Grew: a craft that vanished with about that many parts docked into it.
                    Args into = gone.Find(g => !explained.Contains(g.Str("guid")) && Math.Abs(g.Int("parts") - dp) <= 2);
                    if (into != null) { explained.Add(into.Str("guid")); docked.Add(new JObj().Add("into", name).Add("was", into.Str("name")).Add("parts_now", y.Int("parts"))); changed = true; }
                }
                else if (dp < 0)
                {
                    Args split = added.Find(n => !explained.Contains(n.Str("guid")) && Math.Abs(n.Int("parts") + dp) <= 2);
                    if (split != null) { explained.Add(split.Str("guid")); undocked.Add(new JObj().Add("from", name).Add("now", split.Str("name")).Add("parts_now", y.Int("parts"))); changed = true; }
                }
                if (dp != 0 && !changed) { partsChanged.Add(new JObj().Add("name", name).Add("parts", new List<object> { x.Int("parts"), y.Int("parts") })); changed = true; }
                if (x.Str("name") != name) { renamed.Add(new JObj().Add("was", x.Str("name")).Add("now", name)); changed = true; }
                if (x.Str("situation") != y.Str("situation")) { situation.Add(new JObj().Add("name", name).Add("situation", new List<object> { x.Str("situation"), y.Str("situation") })); changed = true; }
                if (x.Str("owner") != y.Str("owner")) { owner.Add(new JObj().Add("name", name).Add("owner", new List<object> { x.Str("owner"), y.Str("owner") })); changed = true; }
                double ap0 = OrbitNum(x, "ap_m"), ap1 = OrbitNum(y, "ap_m"), pe0 = OrbitNum(x, "pe_m"), pe1 = OrbitNum(y, "pe_m"), i0 = OrbitNum(x, "inc_deg"), i1 = OrbitNum(y, "inc_deg");
                if (!double.IsNaN(pe0) && !double.IsNaN(pe1) && (Math.Abs(pe1 - pe0) > 1000 || (!double.IsNaN(ap0) && !double.IsNaN(ap1) && Math.Abs(ap1 - ap0) > 1000) || Math.Abs(i1 - i0) > 0.05))
                {
                    var c = new JObj().Add("name", name).Add("pe_m", new List<object> { pe0, pe1 });
                    if (!double.IsNaN(ap0) || !double.IsNaN(ap1)) c.Add("ap_m", new List<object> { ap0, ap1 });
                    if (Math.Abs(i1 - i0) > 0.05) c.Add("inc_deg", new List<object> { i0, i1 });
                    orbit.Add(c); changed = true;
                }
                if (!changed) movedOnly++;
            }
            foreach (Args n in added) if (!explained.Contains(n.Str("guid"))) appeared.Add(new JObj().Add("name", n.Str("name")).Add("kind", n.Str("kind")).Add("owner", n.Str("owner")).Add("situation", n.Str("situation")));
            foreach (Args g in gone) if (!explained.Contains(g.Str("guid"))) removed.Add(new JObj().Add("name", g.Str("name")).Add("kind", g.Str("kind")).Add("last_seen", g.Str("situation") + (OrbitNum(g, "pe_m") is double pe && !double.IsNaN(pe) ? ", pe " + Math.Round(pe / 1000.0, 1) + " km" : "")));

            var o = new JObj().Add("from", a.Str("id")).Add("to", b.Str("id")).Add("game_seconds", Math.Round(b.Num("ut") - a.Num("ut"), 1));
            o.Add("appeared", appeared).Add("removed", removed).Add("docked", docked).Add("undocked", undocked).Add("orbit_changed", orbit)
             .Add("situation_changed", situation).Add("renamed", renamed).Add("owner_changed", owner).Add("parts_changed", partsChanged).Add("moved_only", movedOnly);
            return o;
        }
    }
}
