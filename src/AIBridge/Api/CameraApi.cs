using System;
using System.Collections;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>Camera control, so a vision-capable AI can choose what its screenshots show.</summary>
    public static class CameraApi
    {
        public static void Register(BridgeHost h)
        {
            // FORK: R4-6 (r4) -- a craft in focus framed when no distance is given; focus in the flight view
            Rpc.Async("camera", "Move the camera. params: {view: flight|map, distance (flight view: metres; map: its own units of 6 km, Kerbin's radius 100), pitch, heading, height, focus (map and tracking station: a world, 'vessel' or any craft's name or id; flight view: 'vessel' or a craft near enough to be drawn; a craft is framed unless distance is given), fit, mode (in flight: auto|free|orbital|chase|locked, the game's own; chase turns with the way the craft goes), fov (in flight: the angle of view in degrees, 0.5 to 120, for a long lens on something far off; the game's own is 60)}", Camera);
        }

        static IEnumerator Camera(Call c)
        {
            Apply(c.Args);
            yield return Settle(12);   // FORK: R4-6 (r4) -- and the map's camera followed until it has arrived (upstream: 12 frames)
            c.Result = Describe();
        }

        /// <summary>
        /// After a move: so many frames, then, in the map and the tracking station, until the camera has arrived, 3 s at most. The
        /// map's camera glides to a new target and distance (a big change took longer than the frames given, and a picture caught it
        /// on the way); it has arrived when its place, seen from what it is on, moves by less than 0.3% of the distance in a frame.
        /// </summary>
        // FORK: R4-6 (r4) -- the screenshot and camera wait for the map's camera to arrive
        public static IEnumerator Settle(int frames)
        {
            for (int n = 0; n < frames; n++) yield return null;
            float until = Time.realtimeSinceStartup + 3f;
            Vector3 last = Vector3.zero;
            int still = 0;
            while (still < 2 && Time.realtimeSinceStartup < until)
            {
                if (!MapCameraOffset(out Vector3 offset)) yield break;
                still = (offset - last).magnitude < 0.003f * Mathf.Max(offset.magnitude, 1e-4f) ? still + 1 : 0;
                last = offset;
                if (still < 2) yield return null;
            }
        }

        static bool MapCameraOffset(out Vector3 offset)
        {
            offset = Vector3.zero;
            bool map = HighLogic.LoadedScene == GameScenes.TRACKSTATION || (HighLogic.LoadedScene == GameScenes.FLIGHT && MapView.MapIsEnabled);
            PlanetariumCamera cam = map ? PlanetariumCamera.fetch : null;
            if (cam == null || cam.target == null || cam.GetCameraTransform() == null) return false;
            offset = cam.GetCameraTransform().position - cam.target.transform.position;
            return true;
        }

        /// <summary>Apply whichever camera settings are present; unknown ones for the current scene are ignored.</summary>
        public static bool Apply(Args a)
        {
            bool any = false;
            foreach (string key in new[] { "view", "distance", "pitch", "heading", "height", "focus", "fit", "mode", "fov" }) any |= a.Has(key);
            if (!any) return false;

            if (HighLogic.LoadedScene == GameScenes.EDITOR) ApplyEditor(a);
            else if (HighLogic.LoadedScene == GameScenes.FLIGHT) ApplyFlight(a);
            else if (HighLogic.LoadedScene == GameScenes.TRACKSTATION) ApplyMap(a);
            else throw new ApiException("The camera can be moved in the editor, in flight and in the tracking station.");
            return true;
        }

        static void ApplyEditor(Args a)
        {
            ShipConstruct ship = EditorLogic.fetch != null ? EditorLogic.fetch.ship : null;
            Vector3 focus = new Vector3(0f, 9f, 0f);
            float fitDistance = 12f;
            if (ship != null && ship.parts.Count > 0)
            {
                Vector3 size = ShipConstruction.CalculateCraftSize(ship);
                focus = ShipConstruction.FindCraftCenter(ship, true);
                fitDistance = Mathf.Clamp(Mathf.Max(size.y, Mathf.Max(size.x, size.z)) * 1.25f + 3f, 4f, 60f);
            }
            float pitch = a.Has("pitch") ? (float)a.Num("pitch") * Mathf.Deg2Rad : float.NaN;
            float heading = a.Has("heading") ? (float)a.Num("heading") * Mathf.Deg2Rad : float.NaN;
            bool place = a.Bool("fit", false) || a.Has("distance") || a.Has("height");
            float distance = a.Has("distance") ? (float)a.Num("distance") : fitDistance;
            if (a.Has("height")) focus.y = (float)a.Num("height");

            VABCamera vab = UnityEngine.Object.FindObjectOfType<VABCamera>();
            if (vab != null && vab.isActiveAndEnabled)
            {
                vab.maxDistance = Mathf.Max(vab.maxDistance, distance + 1f);
                if (!float.IsNaN(pitch)) vab.camPitch = pitch;
                if (!float.IsNaN(heading)) vab.camHdg = heading;
                if (place) { vab.scrollHeight = focus.y; vab.PlaceCamera(focus, distance); }
                return;
            }
            SPHCamera sph = UnityEngine.Object.FindObjectOfType<SPHCamera>();
            if (sph != null && sph.isActiveAndEnabled)
            {
                sph.maxDistance = Mathf.Max(sph.maxDistance, distance + 1f);
                if (!float.IsNaN(pitch)) sph.camPitch = pitch;
                if (!float.IsNaN(heading)) sph.camHdg = heading;
                if (place) { sph.scrollHeight = focus.y; sph.PlaceCamera(focus, distance); }
            }
        }

        static void ApplyFlight(Args a)
        {
            string view = (a.Str("view") ?? "").ToLowerInvariant();
            if (view == "map" && !MapView.MapIsEnabled) MapView.EnterMapView();
            else if ((view == "flight" || view == "vessel") && MapView.MapIsEnabled) MapView.ExitMapView();

            if (MapView.MapIsEnabled) { ApplyMap(a); return; }
            FlightCamera cam = FlightCamera.fetch;
            if (cam == null) return;
            // FORK: R4-6 (r4) -- focus in the flight view: the camera on that craft, framed by its size below (upstream: focus only in the map)
            Vessel framed = FlightFocus(cam, a.Str("focus"));
            // (the game's own camera modes, first: a heading is reckoned from the mode's own way round)
            string mode = a.Str("mode");
            if (!string.IsNullOrEmpty(mode))
            {
                FlightCamera.Modes m;
                try { m = (FlightCamera.Modes)Enum.Parse(typeof(FlightCamera.Modes), mode, true); }
                catch (ArgumentException) { throw new ApiException("The camera's mode is one of auto, free, orbital, chase and locked."); }
                FlightCamera.SetModeImmediate(m);
            }
            if (a.Has("pitch")) cam.camPitch = Mathf.Clamp((float)a.Num("pitch") * Mathf.Deg2Rad, cam.minPitch, cam.maxPitch);
            if (a.Has("heading")) cam.camHdg = (float)a.Num("heading") * Mathf.Deg2Rad;
            if (a.Has("distance")) cam.SetDistanceImmediate(Mathf.Clamp((float)a.Num("distance"), cam.minDistance, cam.maxDistance));
            // FORK: R4-6 (r4) -- the craft in focus framed as fit frames the active one (upstream: fit only, from vesselSize)
            else if (framed != null) cam.SetDistanceImmediate(FitDistance(cam, framed));
            else if (a.Bool("fit", false) && FlightGlobals.ActiveVessel != null) cam.SetDistanceImmediate(FitDistance(cam, FlightGlobals.ActiveVessel));
            // (the angle of view, for a long lens on something far off, as a photograph of a re-entry from miles away is taken:
            // the game's narrowest let down to it, if it is narrower)
            if (a.Has("fov"))
            {
                float fov = Mathf.Clamp((float)a.Num("fov"), 0.5f, 120f);
                if (fov < cam.fovMin) cam.fovMin = fov;
                cam.SetFoV(fov);
            }
        }

        static void ApplyMap(Args a)
        {
            PlanetariumCamera cam = PlanetariumCamera.fetch;
            if (cam == null) return;
            string focus = a.Str("focus");
            Vessel framed = null;   // FORK: R4-6 (r4) -- the craft the camera is put on, framed below when no distance is given
            if (!string.IsNullOrEmpty(focus))
            {
                CelestialBody body = Places.Body(focus);
                if (body != null) cam.SetTarget(body);
                else if (focus.Equals("vessel", StringComparison.OrdinalIgnoreCase) && FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.mapObject != null)
                {
                    cam.SetTarget(FlightGlobals.ActiveVessel.mapObject);
                    framed = FlightGlobals.ActiveVessel;
                }
                // FORK: cs12 -- CustomCodeDoc/change-sets/cs12-tracking-station-and-map.md (any vessel by its name or id; in the tracking station also selected; upstream: "Map focus must be a body name or 'vessel'.")
                else if (TrackingApi.FocusMap(cam, focus)) framed = NavApi.FindVessel(focus);
                else throw new ApiException("Map focus must be a body name, 'vessel', or a vessel's name or id from vessels.");
            }
            else if (a.Bool("fit", false) && cam.target != null) framed = cam.target.vessel;   // FORK: R4-6 (r4) -- fit in the map: the craft it is on
            if (a.Has("distance")) cam.SetDistance(Mathf.Clamp((float)a.Num("distance"), cam.minDistance, cam.maxDistance));
            else if (framed != null) Frame(cam, framed, !a.Has("pitch") && !a.Has("heading"));
            if (a.Has("pitch")) cam.camPitch = Mathf.Clamp((float)a.Num("pitch") * Mathf.Deg2Rad, cam.minPitch, cam.maxPitch);
            if (a.Has("heading")) cam.camHdg = (float)a.Num("heading") * Mathf.Deg2Rad;
        }

        /// <summary>
        /// A craft in the map or the tracking station framed: the camera on it, close enough that the craft and the world below it fill
        /// the view, not the whole planet. The distance is three times its height (in the map's units, 6 km each), and never under 0.3
        /// of the world's radius: 30 on Kerbin's pad, 40 in an 80 km orbit, a keosynchronous craft with Kerbin in the corner. Unless
        /// a pitch or heading is given, it is seen from off its orbit's plane on the north side, 20 degrees out from the world, so the
        /// orbit's line runs through it and the camera is never inside the world (upstream: the game keeps any distance above half
        /// the orbit's size, and in the tracking station that was all of Kerbin, the craft only a marker).
        /// </summary>
        // FORK: R4-6 (r4) -- the default distance and direction for a craft in focus
        static void Frame(PlanetariumCamera cam, Vessel v, bool aim)
        {
            if (v == null) return;
            MapObject target = cam.target;
            if (target == null || target.vessel != v)
            {
                // (in the tracking station a craft already selected is not put under the camera again: its mark is found)
                MapObject mark = null;
                if (cam.targets != null) foreach (MapObject t in cam.targets) if (t != null && t.vessel == v) { mark = t; break; }
                if (mark == null) mark = v.mapObject;
                if (mark == null) return;
                cam.SetTarget(mark);
                target = cam.target;
                if (target == null || target.vessel != v) return;
            }
            CelestialBody body = v.mainBody;
            if (body == null || body.scaledBody == null) return;
            Vector3 at = target.transform.position, up = at - body.scaledBody.transform.position;
            float radius = (float)body.Radius * ScaledSpace.InverseScaleFactor;
            float height = Mathf.Max(0f, up.magnitude - radius);
            if (aim && up.sqrMagnitude > 1e-8f)
            {
                up.Normalize();
                Vector3 side = Vector3.zero;
                try { if (v.orbit != null) side = ((Vector3)v.orbit.GetOrbitNormal().xzy).normalized; } catch (Exception) { }
                side -= Vector3.Dot(side, up) * up;
                if (side.sqrMagnitude < 0.01f) side = Vector3.up - Vector3.Dot(Vector3.up, up) * up;   // (no orbit to speak of: from the north)
                if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(up, Vector3.right);                 // (at a pole)
                side.Normalize();
                if (side.y < 0f) side = -side;
                Vector3 from = side * Mathf.Cos(20f * Mathf.Deg2Rad) + up * Mathf.Sin(20f * Mathf.Deg2Rad);
                Vector3 coords = KSPCameraUtil.GetCamCoordsFromPosition(at + from, at, Planetarium.Rotation);
                cam.camPitch = Mathf.Clamp(coords.x, cam.minPitch, cam.maxPitch);
                cam.camHdg = coords.y;
            }
            cam.SetDistance(Mathf.Max(3f * height, 0.3f * radius));
        }

        /// <summary>
        /// focus in the flight view: 'vessel' (the one flown) or a craft near enough to be drawn, the camera put on it as the game's
        /// own does on a switch. Null for no focus, or a world (shown in the map). A craft too far off to be drawn is refused, saying
        /// how far it is and that the map shows it.
        /// </summary>
        // FORK: R4-6 (r4) -- focus in the flight view
        static Vessel FlightFocus(FlightCamera cam, string focus)
        {
            if (string.IsNullOrEmpty(focus) || Places.Body(focus) != null) return null;
            Vessel active = FlightGlobals.ActiveVessel;
            Vessel v = focus.Equals("vessel", StringComparison.OrdinalIgnoreCase) ? active : NavApi.FindVessel(focus);
            if (v == null) throw new ApiException("No craft named '" + focus + "': vessels gives the names and ids (a world is shown in the map: view=map).");
            if (!v.loaded || v.parts == null || v.parts.Count == 0)
            {
                string away = active != null ? " (" + Math.Round(Vector3d.Distance(v.GetWorldPos3D(), active.GetWorldPos3D()) / 1000.0, 1) + " km off)" : "";
                throw new ApiException(v.GetDisplayName() + " is too far off to be drawn in the flight view" + away + ": view=map with this focus shows it.");
            }
            if (cam.vesselTarget != v || cam.targetMode != FlightCamera.TargetMode.Vessel)
            {
                if (v == active) cam.TargetActiveVessel();
                else cam.SetTargetVessel(v);
            }
            return v;
        }

        /// <summary>The flight camera's distance to see a whole craft (fit's): from its size as the game measures it on a switch.</summary>
        // FORK: R4-6 (r4) -- one fit for the active craft and a craft in focus (upstream: the active craft's vesselSize, which the game
        // updates only when the part count changes)
        static float FitDistance(FlightCamera cam, Vessel v)
        {
            Vector3 size = v.vesselSize;
            try { if (v.loaded && v.rootPart != null && v.parts != null && v.parts.Count > 0) size = ShipConstruction.CalculateCraftSize(v.parts, v.rootPart); }
            catch (Exception) { }
            return Mathf.Clamp(Mathf.Max(size.x, Mathf.Max(size.y, size.z)) * 1.6f + 6f, cam.minDistance, 500f);
        }

        static JObj Describe()
        {
            var o = new JObj().Add("scene", GameApi.SceneName(HighLogic.LoadedScene));
            if (HighLogic.LoadedScene == GameScenes.FLIGHT)
            {
                o.Add("view", MapView.MapIsEnabled ? "map" : "flight");
                if (MapView.MapIsEnabled && PlanetariumCamera.fetch != null) o.Add("distance", Math.Round(PlanetariumCamera.fetch.Distance, 1));
                else if (FlightCamera.fetch != null) o.Add("distance", Math.Round(FlightCamera.fetch.Distance, 1));
            }
            // FORK: R4-6 (r4) -- the tracking station's distance, and what the camera is on
            else if (HighLogic.LoadedScene == GameScenes.TRACKSTATION && PlanetariumCamera.fetch != null) o.Add("distance", Math.Round(PlanetariumCamera.fetch.Distance, 1));
            string on = null;
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && !MapView.MapIsEnabled)
            {
                if (FlightCamera.fetch != null && FlightCamera.fetch.vesselTarget != null) on = FlightCamera.fetch.vesselTarget.GetDisplayName();
            }
            else if ((HighLogic.LoadedScene == GameScenes.FLIGHT || HighLogic.LoadedScene == GameScenes.TRACKSTATION) && PlanetariumCamera.fetch != null && PlanetariumCamera.fetch.target != null)
            {
                MapObject t = PlanetariumCamera.fetch.target;
                on = t.vessel != null ? t.vessel.GetDisplayName() : t.celestialBody != null ? Places.Name(t.celestialBody) : null;
            }
            if (!string.IsNullOrEmpty(on)) o.Add("on", on);
            return o;
        }
    }
}
