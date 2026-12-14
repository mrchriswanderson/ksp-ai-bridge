using System;
using System.Collections.Generic;
using KSP.Localization;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-250 (r4) -- the surface features (Breaking Ground's rocks and other objects on the ground) near the craft or kerbal
    /// flown: what each is, whether a kerbal can take it (a small one) or only study it, how far and which way, and where (lat/lon for
    /// ksp_eva walk). A contract to bring a rock home ("Bring Green Sandstone back") could not be done: no tool showed any feature.
    /// Found the way the open-source SCANsat mod finds them: the body's terrain object holds one child per kind of feature
    /// ("ROC &lt;id&gt;"), each holding the features the game has placed near the active craft ("Unassigned" holds the unplaced ones).
    /// </summary>
    public static class RockApi
    {
        public static void Register(BridgeHost h)
        {
            Rpc.Sync("rocks", "Surface features (Breaking Ground rocks and the like) near the craft or kerbal flown, nearest first: name, small (a kerbal can take it) or only to be studied, distance, bearing, lat/lon (for ksp_eva walk), altitude, studied (career: its science already has a record). params: {radius_m (default 2000), name (part of the name), limit (default 20), detail: true adds what each is made of in the game (its components)}", Rocks).AlwaysAllowed = true;
        }

        static object Rocks(Args a)
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT) throw new ApiException("rocks works in flight: the game places surface features only near the craft flown.");
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) throw new ApiException("No craft is flown.");
            CelestialBody body = v.mainBody;
            var o = new JObj().Add("body", body.bodyName).Add("from", v.vesselName);
            if (ROCManager.Instance == null || !ROCManager.Instance.RocsEnabledInCurrentGame)
                return o.Add("enabled", false).Add("note", "Surface features are off in this game (the Breaking Ground expansion is not installed, or they are switched off in the game's settings).");
            o.Add("enabled", true);
            if (body.pqsController == null || body.pqsController.transform == null)
                return o.Add("rocks", new List<object>()).Add("note", body.bodyName + " has no solid surface with features.");

            double radius = a.Num("radius_m", 2000.0);
            int limit = Math.Max(1, a.Int("limit", 20));
            string want = a.Str("name");
            bool detail = a.Bool("detail", false);
            Vector3d here = v.GetWorldPos3D();
            double hereLat = body.GetLatitude(here), hereLon = body.GetLongitude(here);
            bool career = HighLogic.CurrentGame != null && (HighLogic.CurrentGame.Mode == Game.Modes.CAREER || HighLogic.CurrentGame.Mode == Game.Modes.SCIENCE_SANDBOX);
            List<ScienceSubject> subjects = career ? ResearchAndDevelopment.GetSubjects() : null;

            var found = new List<KeyValuePair<double, JObj>>();
            int placed = 0, taken = 0;
            Transform pqs = body.pqsController.transform;
            for (int i = 0; i < pqs.childCount; i++)
            {
                Transform kind = pqs.GetChild(i);
                if (kind == null || !kind.name.StartsWith("ROC")) continue;
                int space = kind.name.IndexOf(' ');
                string id = space > 0 && space < kind.name.Length - 1 ? kind.name.Substring(space + 1) : kind.name;
                for (int j = 0; j < kind.childCount; j++)
                {
                    Transform cache = kind.GetChild(j);
                    if (cache == null || cache.name == "Unassigned") continue;
                    foreach (ROC roc in cache.GetComponentsInChildren<ROC>(false))
                    {
                        if (roc == null || roc.transform == null) continue;
                        // FORK: R4-250 (r4) -- a rock a kerbal has taken stays in the scene a while: the game's own record says it is gone
                        if (ROCManager.Instance.ROCRemoved(roc.rocID)) { taken++; continue; }
                        placed++;
                        string name = string.IsNullOrEmpty(roc.displayName) ? id : Localizer.Format(roc.displayName);
                        if (!string.IsNullOrEmpty(want) && name.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0 && id.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        Vector3d at = roc.transform.position;
                        double d = Vector3d.Distance(here, at);
                        if (d > radius) continue;
                        double lat = body.GetLatitude(at), lon = body.GetLongitude(at);
                        bool small = roc.smallROC || roc.canbetaken;
                        var r = new JObj().Add("name", name).Add("kind", id)
                            .Add("small", small).Add("how", small ? "small: a kerbal on EVA can take it" : "large: studied by a kerbal or an instrument, not taken")
                            .Add("distance_m", Math.Round(d, 1)).Add("bearing_deg", Math.Round(SurfaceApi.Bearing(hereLat, hereLon, lat, lon), 1))
                            .Add("lat", Math.Round(lat, 5)).Add("lon", Math.Round(lon, 5)).Add("altitude_m", Math.Round(body.GetAltitude(at), 1));
                        if (subjects != null)
                        {
                            bool studied = false;
                            foreach (ScienceSubject s in subjects) if (s != null && s.id != null && s.id.Contains(id)) { studied = true; break; }
                            r.Add("studied", studied);
                        }
                        if (detail)
                        {
                            var parts = new List<object>();
                            foreach (Component c in roc.GetComponents<Component>()) if (c != null && !parts.Contains(c.GetType().Name)) parts.Add(c.GetType().Name);
                            r.Add("made_of", parts);
                        }
                        found.Add(new KeyValuePair<double, JObj>(d, r));
                    }
                }
            }
            found.Sort((x, y) => x.Key.CompareTo(y.Key));
            var list = new List<object>();
            for (int n = 0; n < found.Count && n < limit; n++) list.Add(found[n].Value);
            o.Add("rocks", list).Add("within_m", radius).Add("placed_near_craft", placed);
            if (taken > 0) o.Add("taken_not_listed", taken);
            if (found.Count > limit) o.Add("more", found.Count - limit);
            if (list.Count == 0)
                o.Add("note", placed == 0
                    ? "The game has placed no surface features near " + v.vesselName + " (they appear only on some biomes of some bodies, and only within a few kilometres of the craft flown)."
                    : "None within " + radius + " m" + (string.IsNullOrEmpty(want) ? "" : " named '" + want + "'") + "; " + placed + " placed farther off: try a larger radius_m.");
            else o.Add("next", "ksp_eva walk lat=<lat> lon=<lon> radius_m=0.5 takes the kerbal there. A small one within about 0.5 m of the kerbal (the row shows only that close): the KERBAL's menu shows 'Pickup <name>' (ksp_part_action action=menu part=<kerbal>), and ksp_raw part_menu_press {\"part\": <kerbal>, \"label\": \"Pickup\"} takes it as science data on the kerbal (full value only when recovered); the data shows on the kerbal 5-8 s of game time after the press, so wait before reading it, and boarding moves it into the pod by itself, as other EVA science");   // FORK: R4-263, R4-264, R4-265 (r4)
            return o;
        }
    }
}

// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-13 - R4-250 (r4): a rock the game records as taken (ROCManager.ROCRemoved) is left out and counted (taken_not_listed);
//   "next" says how a kerbal takes a small one (the kerbal's own "Pickup <name>" row through part_menu_press).
// 2026-12-14 - R4-263, R4-264, R4-265 (r4): "next": the Pickup row shows only within about 0.5 m (walk radius_m 0.5), the data
//   5-8 s of game time after the press, and boarding moves it into the pod by itself.
// 2026-12-13 - R4-250 (r4): new file. "rocks" (through ksp_raw): the surface features placed near the craft flown, nearest
//   first, small (can be taken) or large, distance, bearing, lat/lon for ksp_eva walk, studied in a career; found as SCANsat does.
//-------------------------------------------------------------------------------------/
