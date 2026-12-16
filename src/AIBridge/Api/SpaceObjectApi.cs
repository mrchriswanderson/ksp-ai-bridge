//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/SpaceObjectApi.cs
// Version: 1.0.0
// Changed: 2026-12-16 07:30:00 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   R4-366 (r4, 2026-12-16). Asteroids and comets: space_objects lists them (size class,
//   tracked or not, when an untracked one fades from the game, orbit), and
//   space_object_track tracks or stops tracking one by name, as the tracking station's
//   Track Object button does (the game's own SpaceTracking.StartTrackingObject /
//   StopTrackingObject, so what hooks the button, LunaMultiplayer's sharing of the
//   tracked object included, sees what a player's click gives). An untracked object
//   vanishes from the game once its signal fades (1 to 20 days); a tracked one stays.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using KSP.UI.Screens;

namespace AIBridge.Api
{
    /// <summary>FORK: R4-366 (r4) -- asteroids and comets: the list, and Track / Untrack by name.</summary>
    public static class SpaceObjectApi
    {
        static BridgeHost host;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Sync("space_objects", "Asteroids and comets in the game: name, guid, kind (asteroid or comet), size class (A smallest .. E, and the giant ones), tracked, for an untracked one when it fades out of the game (fades_in_s, fades_in_days), body, situation and orbit; with the tracking station's limit and how many are tracked. params: {name: only those whose name holds this, tracked: true or false to show only those}", List).AlwaysAllowed = true;
            Rpc.Sync("space_object_track", "Track an asteroid or comet (track=true, the default) or stop tracking it (track=false), as the tracking station's Track Object button does: a tracked object stays in the game, an untracked one fades out when its signal is lost. params: {name: its name (\"Ast. ABC-123\", or part of it) or guid, track}", Track);
        }

        static bool Tracked(Vessel v)
        {
            try { return v.DiscoveryInfo != null && v.DiscoveryInfo.HaveKnowledgeAbout(DiscoveryLevels.StateVectors); }
            catch (Exception) { return false; }
        }

        static string Kind(Vessel v)
        {
            try
            {
                if (v.loaded) { foreach (Part p in v.parts) if (p != null && p.partInfo != null && p.partInfo.name.IndexOf("Comet", StringComparison.OrdinalIgnoreCase) >= 0) return "comet"; }
                else if (v.protoVessel != null)
                    foreach (ProtoPartSnapshot pp in v.protoVessel.protoPartSnapshots)
                        if (pp != null && (pp.partName ?? "").IndexOf("Comet", StringComparison.OrdinalIgnoreCase) >= 0) return "comet";
            }
            catch (Exception) { }
            return "asteroid";
        }

        static float TrackingLevel()
        {
            try { return ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.TrackingStation); } catch (Exception) { return 1f; }
        }

        static int TrackedLimit()
        {
            try { return GameVariables.Instance.GetTrackedObjectLimit(TrackingLevel()); } catch (Exception) { return int.MaxValue; }
        }

        static bool FindsObjects()
        {
            try { return GameVariables.Instance.UnlockedSpaceObjectDiscovery(TrackingLevel()); } catch (Exception) { return true; }
        }

        static List<Vessel> All()
        {
            var list = new List<Vessel>();
            if (FlightGlobals.Vessels != null)
                foreach (Vessel v in FlightGlobals.Vessels)
                    if (v != null && v.vesselType == VesselType.SpaceObject) list.Add(v);
            return list;
        }

        static JObj Row(Vessel v, double ut)
        {
            var o = new JObj().Add("name", v.GetDisplayName()).Add("guid", v.id.ToString("N").Substring(0, 8)).Add("kind", Kind(v));
            DiscoveryInfo d = v.DiscoveryInfo;
            bool tracked = Tracked(v);
            if (d != null)
            {
                o.Add("class", d.objectSize.ToString());
                try { o.Add("size", DiscoveryInfo.GetSizeClassSizes(d.objectSize)); } catch (Exception) { }
            }
            o.Add("tracked", tracked);
            if (!tracked && d != null && d.fadeUT > 0)
            {
                double left = Math.Max(0, d.fadeUT - ut);
                int day = 21600;
                try { day = KSPUtil.dateTimeFormatter.Day; } catch (Exception) { }
                o.Add("fades_in_s", Math.Round(left, 0)).Add("fades_in_days", Math.Round(left / day, 1)).Add("fades_at_ut", Math.Round(d.fadeUT, 0));
            }
            if (d != null) o.Add("knowledge", d.Level.ToString());
            if (v.mainBody != null) o.Add("body", v.mainBody.bodyName);
            o.Add("situation", v.situation.ToString());
            Orbit orb = v.orbit;
            if (orb != null && v.situation != Vessel.Situations.LANDED && v.situation != Vessel.Situations.SPLASHED)
                o.Add("orbit", new JObj().Add("pe_m", Math.Round(orb.PeA, 0)).Add("ap_m", orb.eccentricity < 1 ? (object)Math.Round(orb.ApA, 0) : "escaping")
                    .Add("inc_deg", Math.Round(orb.inclination, 2)).Add("period_s", orb.eccentricity < 1 ? (object)Math.Round(orb.period, 0) : null));
            try
            {
                ITargetable t = FlightGlobals.fetch != null ? FlightGlobals.fetch.VesselTarget : null;
                if (t != null && t.GetVessel() == v) o.Add("is_target", true);
            }
            catch (Exception) { }
            return o;
        }

        static object List(Args a)
        {
            if (!HighLogic.LoadedSceneIsGame || HighLogic.CurrentGame == null) throw new ApiException("No game is loaded.");
            double ut = Planetarium.GetUniversalTime();
            string only = a.Str("name");
            bool filter = a.Has("tracked");
            bool want = a.Bool("tracked", false);
            var rows = new List<JObj>();
            int tracked = 0;
            foreach (Vessel v in All())
            {
                bool t = Tracked(v);
                if (t) tracked++;
                if (!string.IsNullOrEmpty(only) && v.GetDisplayName().IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (filter && t != want) continue;
                rows.Add(Row(v, ut));
            }
            // tracked first, then the untracked by how soon they fade
            rows.Sort((x, y) =>
            {
                bool tx = (bool)x["tracked"], ty = (bool)y["tracked"];
                if (tx != ty) return tx ? -1 : 1;
                double fx = x.Contains("fades_in_s") ? Convert.ToDouble(x["fades_in_s"]) : double.MaxValue;
                double fy = y.Contains("fades_in_s") ? Convert.ToDouble(y["fades_in_s"]) : double.MaxValue;
                int c = fx.CompareTo(fy);
                return c != 0 ? c : string.Compare((string)x["name"], (string)y["name"], StringComparison.OrdinalIgnoreCase);
            });
            int limit = TrackedLimit();
            var o = new JObj().Add("ut", Math.Round(ut, 1)).Add("count", rows.Count).Add("tracked", tracked)
                .Add("tracked_limit", limit >= 1000000 ? null : (object)limit);
            if (!FindsObjects()) o.Add("note", "The tracking station at its level does not find asteroids or comets: upgrade it to see and track them.");
            var list = new List<object>();
            foreach (JObj r in rows) list.Add(r);
            o.Add("objects", list);
            return o;
        }

        static object Track(Args a)
        {
            if (!HighLogic.LoadedSceneIsGame || HighLogic.CurrentGame == null || FlightGlobals.Vessels == null) throw new ApiException("No game is loaded.");
            string name = (a.Str("name") ?? "").Trim();
            if (name.Length == 0) throw new ApiException("Which asteroid or comet? Give its name (\"Ast. ABC-123\" or part of it) or guid from space_objects.");
            bool track = a.Bool("track", true);
            Vessel v = null;
            // the space objects first, so that "ABC-123" finds "Ast. ABC-123" even when a craft's name holds it too
            var hits = new List<Vessel>();
            string hex = name.Replace("-", "").ToLowerInvariant();
            bool isGuid = hex.Length >= 8 && hex.Length <= 32 && System.Text.RegularExpressions.Regex.IsMatch(hex, "^[0-9a-f]+$");
            foreach (Vessel s in All())
            {
                string shown = s.GetDisplayName();
                if (shown.Equals(name, StringComparison.OrdinalIgnoreCase) || (isGuid && s.id.ToString("N").StartsWith(hex, StringComparison.Ordinal))) { v = s; hits.Clear(); break; }
                if (shown.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) hits.Add(s);
            }
            if (v == null && hits.Count == 1) v = hits[0];
            if (v == null && hits.Count > 1)
            {
                var names = new List<string>();
                foreach (Vessel s in hits) names.Add(s.GetDisplayName());
                throw new ApiException("'" + name + "' fits " + hits.Count + " asteroids or comets: " + string.Join(", ", names.ToArray()) + ". Give the whole name.");
            }
            if (v == null)
            {
                Vessel other = NavApi.FindVessel(name);
                if (other != null) throw new ApiException(other.GetDisplayName() + " is not an asteroid or comet (" + other.vesselType + "): only those are tracked.");
                throw new ApiException("No asteroid or comet is called '" + name + "'. space_objects lists them; an untracked one may have faded out of the game already.");
            }

            string shownName = v.GetDisplayName();
            bool was = Tracked(v);
            if (track == was)
                return new JObj().Add("done", true).Add("name", shownName).Add("tracked", was)
                    .Add("note", was ? "It was tracked already." : "It was not tracked.");
            if (track)
            {
                if (!FindsObjects()) throw new ApiException("The tracking station at its level does not find asteroids or comets, so it cannot track " + shownName + ": upgrade it first.");
                int limit = TrackedLimit(), now = 0;
                var tracked = new List<string>();
                foreach (Vessel s in All()) if (Tracked(s)) { now++; tracked.Add(s.GetDisplayName()); }
                if (now >= limit)
                    throw new ApiException("The tracking station tracks at most " + limit + " objects and tracks " + now + " (" + string.Join(", ", tracked.ToArray()) + "). Stop tracking one first (track=false), or upgrade the tracking station.");
                SpaceTracking.StartTrackingObject(v);
            }
            else SpaceTracking.StopTrackingObject(v);

            bool after = Tracked(v);
            var o = Row(v, Planetarium.GetUniversalTime());
            o.Add("done", after == track);
            if (after != track) o.Add("note", "The game did not change it: it is " + (after ? "still tracked" : "still untracked") + ".");
            else
            {
                o.Add("note", track ? "Tracked: it stays in the game and the map shows its orbit." + (Multiplayer.Connected ? " LunaMultiplayer sends it to the server, so every player sees it tracked." : "")
                                    : "No longer tracked: it fades out of the game when its signal is lost (fades_in_s).");
                if (host != null) host.Note((track ? "tracking " : "stopped tracking ") + shownName);
            }
            return o;
        }
    }
}
