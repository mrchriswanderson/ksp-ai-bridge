//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/TrackingApi.cs
// Version: 1.0.2
// Changed: 2026-12-06 03:35:00 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The tracking station and the map for the player and the AI. A Map / Ship button on the
//   panel's button row in flight, the game's own map view (as its M key). Each launch's
//   date, mission time and crew in the vessels list, read from the game's own vessel
//   (launchTime, GetVesselCrew). The map's camera centred on any vessel by its name or id,
//   in the flight's map view and in the tracking station, where the vessel is also
//   selected, as the game's SpaceTracking.SetVessel does (not its list's click, which
//   flies the vessel on a double click). And show_vessel: the tracking station opened on a
//   vessel: from a flight the game's own SpaceTracking.GoToAndFocusVessel (refused while the
//   autopilot or a flight plan flies, and when the game would not let the flight be left);
//   from the space centre the game saved and the station loaded, as the bridge's goto does,
//   then the vessel selected (the game's call reads the active vessel, and there is none).
//   FORK: cs12
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using KSP.UI.Screens;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>The tracking station and the map: the panel's Map button, launches in the vessels list, the map centred on a vessel, show_vessel.</summary>
    public static class TrackingApi
    {
        public static void Register(BridgeHost host)
        {
            Rpc.Async("show_vessel", "Open the tracking station on a vessel, as the game's own \"track\" does: from the space centre or a flight (the game saves the flight first), the vessel selected and the camera on it; in the tracking station, only selected. Refused while the autopilot or a flight plan flies (the station is another scene and would end them: a screenshot or camera with view=map and focus=<the vessel's name> shows it from the flight) and when the game would not let the flight be left. params: {name: the vessel's name or its id from vessels}", Show);
        }

        // ------------------------------------------------------------------ the panel's Map button

        static bool switching;

        /// <summary>
        /// The panel's Map / Ship button, in flight: the game's own map view on and off, as its M key does. Drawn on the
        /// panel's button row (BridgeHost); the switch is made after the frame's drawing, not inside it.
        /// </summary>
        public static void MapButton()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || FlightGlobals.ActiveVessel == null || MapView.fetch == null) return;
            bool map = MapView.MapIsEnabled;
            if (!GUILayout.Button(new GUIContent(map ? "Ship" : "Map", map ? "Back to the ship (the game's M key)." : "The map: every orbit, the vessels and the bodies (the game's M key)."), GUILayout.ExpandWidth(false))) return;
            if (switching || BridgeHost.Instance == null) return;
            switching = true;
            BridgeHost.Instance.StartCoroutine(EditorApi.AfterUpdates(() =>
            {
                switching = false;
                try
                {
                    if (map) MapView.ExitMapView();
                    else MapView.EnterMapView();
                }
                catch (Exception ex) { BridgeHost.LogWarn("map button: " + ex.Message); }
            }));
        }

        // ------------------------------------------------------------------ launches

        /// <summary>
        /// A vessel's launch for the vessels list: launched (the game's date), launched_ut, mission_time and crew. Not for
        /// asteroids and comets, nor flags; a vessel still on its pad or runway is "not launched".
        /// </summary>
        public static void Launch(JObj o, Vessel v)
        {
            try
            {
                if (v.vesselType == VesselType.SpaceObject || v.vesselType == VesselType.Flag) return;
                if (v.situation == Vessel.Situations.PRELAUNCH) o.Add("launched", "not launched");
                else if (v.launchTime > 0)
                {
                    double now = Planetarium.GetUniversalTime();
                    o.Add("launched", KSPUtil.PrintDate(v.launchTime, true, false));
                    o.Add("launched_ut", Math.Round(v.launchTime, 0));
                    o.Add("mission_time", KSPUtil.PrintDateDeltaCompact(Math.Max(0, now - v.launchTime), true, false, true));
                }
                else o.Add("launched", "not recorded by the game");   // (a vessel the game made itself, such as a contract's)
                var crew = new List<object>();
                foreach (ProtoCrewMember k in v.GetVesselCrew()) if (k != null) crew.Add(k.name);
                if (crew.Count > 0) o.Add("crew", crew);
            }
            catch (Exception ex) { BridgeHost.LogWarn("vessel launch for " + v.GetDisplayName() + ": " + ex.Message); }
        }

        // ------------------------------------------------------------------ the map on a vessel

        /// <summary>
        /// Centre the map's camera on a vessel by its name or id (camera's focus, beyond a body and "vessel"). In the
        /// tracking station the vessel is selected too, as SpaceTracking.SetVessel does. False when no vessel is called that.
        /// </summary>
        public static bool FocusMap(PlanetariumCamera cam, string query)
        {
            if (string.IsNullOrEmpty(query) || query.Equals("vessel", StringComparison.OrdinalIgnoreCase) || FlightGlobals.Vessels == null) return false;
            Vessel v = NavApi.FindVessel(query);
            if (v == null) return false;
            if (HighLogic.LoadedScene == GameScenes.TRACKSTATION && SpaceTracking.Instance != null)
            {
                SpaceTracking.Instance.SetVessel(v, false);
                return true;
            }
            if (v.mapObject == null) throw new ApiException(v.GetDisplayName() + " has no mark on the map to centre on.");
            cam.SetTarget(v.mapObject);
            return true;
        }

        // ------------------------------------------------------------------ show_vessel

        // FORK: cs48 -- internal: vessel_terminate and vessel_recover open the station on the craft this way
        internal static IEnumerator Show(Call c)
        {
            string name = c.Args.Str("name");
            if (string.IsNullOrEmpty(name)) throw new ApiException("Which vessel? Give its name or its id from vessels.");
            if (!HighLogic.LoadedSceneIsGame || HighLogic.CurrentGame == null || FlightGlobals.Vessels == null) throw new ApiException("No game is loaded.");
            Vessel v = NavApi.FindVessel(name);
            if (v == null) throw new ApiException("No vessel named '" + name + "'. vessels gives the names and ids.");
            if (v.vesselType == VesselType.Flag) throw new ApiException(v.GetDisplayName() + " is a flag: the tracking station does not list flags.");

            GameScenes scene = HighLogic.LoadedScene;
            if (scene == GameScenes.TRACKSTATION)
            {
                if (SpaceTracking.Instance == null) throw new ApiException("The tracking station is not ready yet.");
                SpaceTracking.Instance.SetVessel(v, false);
                yield return null;
                c.Result = Reply(v, "selected in the tracking station");
                yield break;
            }
            if (scene == GameScenes.FLIGHT)
            {
                if (Pilot.Autopilot.Engaged || SequenceApi.Running)
                    throw new ApiException("Not while the autopilot or a flight plan flies this craft: the tracking station is another scene and would end them. To watch " + v.GetDisplayName() + " from the flight, take a screenshot (or use camera) with view=map and focus=\"" + v.GetDisplayName() + "\".");
                ClearToSaveStatus clear = FlightGlobals.ClearToSave();
                if (clear != ClearToSaveStatus.CLEAR)
                    // FORK: R4-195 (r4) -- the reason is the FLOWN craft's (a terminate of a wreck read as refused for the wreck)
                    throw new ApiException("The game will not leave the flight now: " + FlightGlobals.GetNotClearToSaveStatusReason(clear, "") + ". That is the craft being flown"
                        + (FlightGlobals.ActiveVessel != null ? " (" + FlightGlobals.ActiveVessel.GetDisplayName() + ")" : "") + ", not " + v.GetDisplayName()
                        + ": the tracking station opens once it is settled (landed and still, or in a stable orbit).");
            }
            else if (scene != GameScenes.SPACECENTER)
                throw new ApiException("The tracking station opens on a vessel from the space centre or a flight, not from " + GameApi.SceneName(scene) + ".");

            Guid id = v.id;
            string shown = v.GetDisplayName();
            bool fromFlight = scene == GameScenes.FLIGHT;
            BridgeHost.Instance?.Note("showing " + shown + " in the tracking station");
            // (from a flight, the game's own GoToAndFocusVessel: it saves and opens the station on the vessel. Not from the
            // space centre: it begins with FlightGlobals.ClearToSave, which reads the active vessel, and there is none there
            // (a NullReferenceException, seen 2026-12-02). From the space centre, the way the bridge's goto goes: the game
            // saved, the station loaded, then the vessel selected. Started once the frame's updates are over, as the bridge's
            // own scene changes are.)
            if (!fromFlight) GameApi.SaveBeforeLeaving();
            string failed = null;
            bool started = false;
            BridgeHost.Instance.StartCoroutine(EditorApi.AfterUpdates(() =>
            {
                try
                {
                    if (fromFlight) SpaceTracking.GoToAndFocusVessel(v);
                    else HighLogic.LoadScene(GameScenes.TRACKSTATION);
                    started = true;
                }
                catch (Exception ex) { failed = ex.Message; }
            }));
            float until = Time.realtimeSinceStartup + 5f;
            while (!started && failed == null && Time.realtimeSinceStartup < until) yield return null;
            if (failed != null) throw new ApiException("The tracking station did not open: " + failed);
            if (HighLogic.LoadedScene != GameScenes.TRACKSTATION && !SceneWatch.Loading)
            {
                // (the game said why on screen, if it would not go: wait a moment for the load to begin)
                yield return new WaitSec(1f);
                if (HighLogic.LoadedScene != GameScenes.TRACKSTATION && !SceneWatch.Loading)
                    throw new ApiException("The game did not open the tracking station (still " + GameApi.SceneName(HighLogic.LoadedScene) + "); the game's own reason, if any, shows on screen.");
            }
            yield return SceneWatch.WaitFor(GameScenes.TRACKSTATION, 120f);

            // (the scene's vessels are new ones: the same vessel by its id. From a flight the game selects it itself; it is
            // given 3 seconds before the bridge does. The station may still be starting up: tried again every half second.)
            Vessel there = null;
            float start = Time.realtimeSinceStartup;
            string lastError = null;
            while (Time.realtimeSinceStartup < start + 15f)
            {
                there = ById(id);
                SpaceTracking station = SpaceTracking.Instance;
                if (there != null && station != null)
                {
                    if (station.SelectedVessel == there) break;
                    if (!fromFlight || Time.realtimeSinceStartup > start + 3f)
                    {
                        try { station.SetVessel(there, false); lastError = null; }
                        catch (Exception ex) { lastError = ex.Message; }
                    }
                }
                yield return new WaitSec(0.5f);
            }
            if (there == null) throw new ApiException("The tracking station opened, but " + shown + " is not in it.");
            if (SpaceTracking.Instance == null || SpaceTracking.Instance.SelectedVessel != there)
                throw new ApiException("The tracking station opened, but " + shown + " could not be selected" + (lastError != null ? ": " + lastError : "") + ". Its name in the station's list selects it.");
            c.Result = Reply(there, "the tracking station opened on it");
        }

        static Vessel ById(Guid id)
        {
            if (FlightGlobals.Vessels == null) return null;
            foreach (Vessel v in FlightGlobals.Vessels) if (v != null && v.id == id) return v;
            return null;
        }

        static JObj Reply(Vessel v, string what)
        {
            var o = new JObj().Add("shown", v.GetDisplayName()).Add("id", v.persistentId).Add("what", what);
            o.Add("type", v.vesselType.ToString().ToLowerInvariant()).Add("situation", v.situation.ToString()).Add("body", Places.Name(v.mainBody));
            Launch(o, v);
            o.Add("note", "In the tracking station the player can Fly, Recover or Delete it with the game's own buttons; the AI recovers or terminates it with vessels' recover and terminate. Back to a flight: switch_vessel (vessels' switch).");
            return o;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs12 items 1 to 4.
// 2026-12-02 - 1.0.1: show_vessel from the space centre: the game's GoToAndFocusVessel threw
//                     there (it reads the active vessel, none at the space centre); now the
//                     game saved, the station loaded, the vessel selected. From a flight as
//                     before; a vessel not selected in 15 s is an error, not a quiet reply.
// 2026-12-06 - 1.0.2: cs48: Show internal, for vessel_terminate and vessel_recover; the
//                     reply's note names them.
//-------------------------------------------------------------------------------------/
