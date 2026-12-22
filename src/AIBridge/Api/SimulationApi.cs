//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/SimulationApi.cs
// Version: 2.0.3
// Changed: 2026-12-11 12:51:27 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs67 Release 1 (r4): Simulation mode, for tests in a game of one's own. Getting a craft
//   into the state a test needs (an orbit, a spot on the Mun, the top of a hop) took most of
//   a test's time: here the AI puts it there in a second.
//     The switch  "Simulation" on the panel, below AI Update and Realtime AI; off by default
//                 and never kept on disk: off at each game start, at the main menu, when
//                 another game is loaded, and when the game joins a LunaMultiplayer server
//                 (SimulationWatch, and Multiplayer.Tick). While on: an orange SIMULATION
//                 tag in the panel's title bar (where the build's time goes) and
//                 "simulation": true in the status and in every reply that is an object
//                 (Tag, from BridgeHost). Only
//                 offline (Multiplayer.Refusal refuses it while connected), in a sandbox or
//                 science game, or a career game whose save folder begins with "sim-". The
//                 player switches it in the panel; the AI may switch it on (sim action=on)
//                 only where GameData/AIBridge/PluginData/simulation.txt has the line
//                 simulation_allowed = true (that copy of the game's own setting), and is
//                 otherwise told to ask the player.
//     place       the craft flown: in an orbit (the game's Set Orbit cheat,
//                 FlightGlobals.SetShipOrbit), landed at a latitude and longitude (its Set
//                 Position cheat, FlightGlobals.SetVesselPosition, eased onto the ground),
//                 or in flight (Set Position, then the velocity: Orbit.UpdateFromStateVectors
//                 in the same frame, before the craft leaves the rails). The reply reads the
//                 result back. After a landed placement the program "simulation settle"
//                 watches the craft (it flies nothing): settle_s game seconds after
//                 touchdown, its result (a flight event) says how the craft stood.
//     time        the game's clock set to a UT or moved by seconds, either way, at once: the
//                 craft held on rails for the moment of it, as a warp holds them (as
//                 NavApi.SetTimeCmd does), then Planetarium.SetUniversalTime.
//   place and time are refused while an autopilot program (other than the settle watch) or a
//   flight plan runs, and while the game is paused. Each placement and clock change is a
//   flight event ("simulation: placed ...") and marks the mission simulated in the flight
//   recorder (FlightRecorder.MarkSimulated).
//   Release 2 (r4): craft from elsewhere, and every craft editable.
//     near        place beside another craft (where=near, near=<craft>): its position and
//                 velocity worked out from the other craft's at that moment, in its orbit's
//                 frame (ahead, above, left) or its own (forward, top, left), with a relative
//                 velocity in that turning frame (a craft ahead on the same orbit keeps its
//                 distance), then set as an orbit (state vectors). Beside a craft on the
//                 ground: landed, so far to the north, east, south or west of it.
//     vessel=     an orbit or near placement for a craft other than the one flown (on rails:
//                 its orbit set as the game's Set Orbit sets the flown one's); landed and in
//                 flight stay for the craft flown (the game's Set Position moves that one).
//     stages, resources, state: SimulationCraft.cs (drop_stages_to and activate_engines also
//                 options of place). spawn and copy_from_server: SimulationSpawn.cs.
//     cheats      the game's own CheatOptions (infinite propellant, infinite electricity,
//                 no crash damage, ignore max temperature, unbreakable joints), each set
//                 only while Simulation is on; all five off whenever Simulation goes off (by
//                 the AI or the player, at a join, the main menu, another game). While any is
//                 on: listed under the switch in the panel, in status and state, and as
//                 "simulation_cheats" in every reply.
//   FORK: cs67 (r4)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>cs67: Simulation mode: the switch, the craft flown placed anywhere, and the game's clock set either way (offline only).</summary>
    // FORK: cs67 (r4) R2 -- partial: the craft's stages, resources and state in SimulationCraft.cs, spawn and copy_from_server in SimulationSpawn.cs
    public static partial class SimulationApi
    {
        /// <summary>The panel's orange, for the tag and the switch's words while on.</summary>
        public const string Orange = "#ff9a3c";
        /// <summary>A craft tilted more than this from the way it was set down has fallen over.</summary>
        public const double FellOverDeg = 30.0;
        const double Deg = 180.0 / Math.PI;

        static BridgeHost host;
        static bool on;
        static string onFor;                   // (the save it was switched on in: off in any other)
        static GUIStyle tagStyle;

        /// <summary>Simulation mode is on in the game loaded now (never while connected to a LunaMultiplayer server).</summary>
        public static bool On => on && onFor != null && onFor == SaveData.Save && !Multiplayer.Connected;

        static string SettingsFile => BridgeHost.DataDir + "simulation.txt";
        const string SettingsShown = "GameData/AIBridge/PluginData/simulation.txt";

        /// <summary>What the AI is told when it may not switch Simulation on itself.</summary>
        public const string AskPlayer = "Simulation mode is off, and this game does not let the AI switch it on itself. Ask the player to switch Simulation on in the AI Bridge panel (the switch below Realtime AI).";

        const string Paused = "The game is paused: go on first (ksp_time pause=false, or the player's Esc), then try again.";

        public static void Register(BridgeHost h)
        {
            host = h;
            on = false; onFor = null;
            if (h.GetComponent<SimulationWatch>() == null) h.gameObject.AddComponent<SimulationWatch>();
            // FORK: cs67 (r4) R2 -- near, vessel=, drop_stages_to, activate_engines; stages, resources, state, cheats, spawn, copy_from_server
            Rpc.Async("sim", "Simulation mode (cs67), for tests in a game of your own, offline. params: {action: status|on|off|place|time; "
                + "place: where: orbit|landed|flight|near, vessel: another craft than the one flown (orbit and near only); orbit: body, apoapsis_km, periapsis_km | altitude_km | sma_km, ecc; inclination, lan, argpe, at: periapsis|apoapsis, true_anomaly, like: craft, ahead_m; "
                + "landed: body, lat, lon, heading, height_m, settle_s; flight: body, lat, lon, height_m | altitude_m, speed, heading, vertical_speed; "
                + "near: near: craft, distance_m, direction: ahead|behind|above|below|left|right (on the ground: north|east|south|west, or bearing), offset_m: [ahead, above, left], frame: orbit|craft, rel_speed, rel_direction: toward|away|ahead|...; "
                + "place also: drop_stages_to, activate_engines (the craft flown); "
                + "time: ut | seconds (+ forward, - back); "
                + "stages: drop_stages_to: n (as once stage n has fired, nothing fired), activate_engines; "
                + "resources: resource (or all), amount: units | 50% | full | empty, preset: full|empty|as_flown, part, stage, include_locked, vessel; "
                + "cheats: infinite_propellant, infinite_electricity, no_crash_damage, ignore_max_temperature, unbreakable_joints (true|false), all (false: every one off); "
                + "state: vessel; "
                + "spawn: craft (a saved VAB/SPH craft), where: orbit|near|landed|flight with place's arguments, crew: names | a count | none, name, switch, drop_stages_to, activate_engines; "
                + "copy_from_server: vessel_node (a stored craft's VESSEL node, as text) | file (a path the game can read), kerbal_nodes: [KERBAL node texts], name, switch, source}", Sim);
        }

        // ------------------------------------------------------------------ the switch

        /// <summary>Why Simulation cannot be on in the game loaded now, or null where it can.</summary>
        public static string WhyNot()
        {
            if (Multiplayer.Connected) return "this game is connected to a LunaMultiplayer server, whose universe is shared: Simulation is for a game of your own, offline. Leave the server first (ksp_multiplayer disconnect), then load a sandbox game.";
            string save = SaveData.Save;
            if (save == null || HighLogic.CurrentGame == null) return "no game is loaded: load or start a sandbox or science game first (ksp_saves).";
            if (save.Equals("LunaMultiplayer", StringComparison.OrdinalIgnoreCase)) return "this is LunaMultiplayer's own save, which belongs to the server: use a sandbox game of your own.";
            switch (HighLogic.CurrentGame.Mode)
            {
                case Game.Modes.SANDBOX:
                case Game.Modes.SCIENCE_SANDBOX:
                    return null;
                case Game.Modes.CAREER:
                    if (save.StartsWith("sim-", StringComparison.OrdinalIgnoreCase)) return null;
                    return "this is a career game ('" + save + "'), and what Simulation does changes it for good. It is allowed only in a career save whose folder name begins with \"sim-\" (a copy made for tests), or in a sandbox or science game.";
                default:
                    return "this game's mode is " + HighLogic.CurrentGame.Mode + ": Simulation is for sandbox and science games, and career saves named sim-...";
            }
        }

        /// <summary>Whether this copy of the game lets the AI switch Simulation on itself: a line simulation_allowed = true in PluginData/simulation.txt.</summary>
        public static bool AgentMay()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return false;
                foreach (string raw in File.ReadAllLines(SettingsFile))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || line.StartsWith("//", StringComparison.Ordinal)) continue;
                    int eq = line.IndexOf('=');
                    if (eq < 0 || !line.Substring(0, eq).Trim().Equals("simulation_allowed", StringComparison.OrdinalIgnoreCase)) continue;
                    return line.Substring(eq + 1).Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex) { BridgeHost.LogWarn("simulation: " + ex.Message); }
            return false;
        }

        /// <summary>Switched on or off; null when done (or already so), else why not. by: who, for the log ("in the panel").</summary>
        public static string Set(bool want, string by)
        {
            if (!want)
            {
                if (!on) return null;
                on = false;
                Tell("switched off " + by);
                CheatsOff();  // FORK: cs67 (r4) R2
                return null;
            }
            string why = WhyNot();
            if (why != null) return why;
            if (On) return null;
            on = true;
            onFor = SaveData.Save;
            Tell("switched on " + by + ", for the game '" + onFor + "': the AI may place the craft it flies anywhere and set the clock; flights it touches are marked simulated");
            return null;
        }

        /// <summary>Multiplayer.Tick: the game has joined a server; Simulation goes off first.</summary>
        public static void Joined()
        {
            if (on) TurnOff("the game joined a LunaMultiplayer server");
        }

        /// <summary>
        /// Each frame (SimulationWatch): off once the game it was on for is left (the main menu) or another is loaded, or the game
        /// joins a server. (Not on a moment with no game: a quickload or a scene change may have one, and keeps it on.)
        /// </summary>
        internal static void Watch()
        {
            if (!on) return;
            string save = SaveData.Save;
            if (Multiplayer.Connected) TurnOff("the game joined a LunaMultiplayer server");
            else if (HighLogic.LoadedScene == GameScenes.MAINMENU) TurnOff("the game '" + onFor + "' was left for the main menu");
            else if (save != null && save != onFor) TurnOff("another game was loaded ('" + save + "')");
        }

        static void TurnOff(string why)
        {
            on = false;
            Tell("switched off: " + why);
            CheatsOff();  // FORK: cs67 (r4) R2
        }

        static void Tell(string what)
        {
            BridgeHost.Log("simulation: " + what);
            host?.Note("Simulation " + what);
            Autopilot.I.Log.Add("simulation: " + what);
        }

        /// <summary>BridgeHost: "simulation": true added to a reply that is an object, while Simulation is on (every tool's result shows it).</summary>
        public static void Tag(Call call)
        {
            if (call == null || call.Error != null || !(call.Result is JObj o) || o.Contains("simulation") || !On) return;
            o.Add("simulation", true);
            // FORK: cs67 (r4) R2 -- and the game's cheats in force, while any is
            List<object> cheats = CheatsInForce();
            if (cheats.Count > 0 && !o.Contains("simulation_cheats")) o.Add("simulation_cheats", cheats);
        }

        // ------------------------------------------------------------------ the panel

        /// <summary>The switch's row in the panel, below AI Update and Realtime AI: while a game of one's own is loaded (or while on).</summary>
        public static void PanelRow(GUIStyle label)
        {
            bool shown = On || (HighLogic.LoadedSceneIsGame && HighLogic.CurrentGame != null && SaveData.Save != null && !Multiplayer.Connected);
            if (!shown) return;
            bool now = PanelLook.ToggleRow(On, PanelLook.Tag(11) + (On ? "<color=" + Orange + ">Simulation</color>" : "Simulation")
                + " <color=#909090>(offline tests)</color></size>", label);
            // FORK: cs67 (r4) R2 -- the game's cheats in force, under the switch
            if (On)
            {
                List<object> cheats = CheatsInForce();
                if (cheats.Count > 0)
                    GUILayout.Label(PanelLook.Tag(10) + "<color=" + Orange + ">cheats on: " + string.Join(", ", cheats.ConvertAll(x => Convert.ToString(x).Replace('_', ' ')).ToArray()) + "</color></size>", label);
            }
            if (now == On) return;
            string refused = Set(now, "in the panel");
            if (refused != null) host?.Note("Simulation not switched on: " + refused);
        }

        /// <summary>While on, an orange SIMULATION at the right of the title bar (where the build's time goes; BridgeHost leaves that out meanwhile).</summary>
        public static void DrawTitleTag(float panelWidth, GUIStyle label)
        {
            if (Event.current.type != EventType.Repaint || label == null || !On) return;
            if (tagStyle == null) tagStyle = new GUIStyle(label) { alignment = TextAnchor.MiddleRight, wordWrap = false, richText = true, fontSize = 0 };
            tagStyle.font = label.font;
            float bar = Mathf.Max(16f, GUI.skin.window.padding.top);
            GUI.Label(new Rect(panelWidth - 120f, 0f, 100f, bar), "<size=10><b><color=" + Orange + ">SIMULATION</color></b></size>", tagStyle);
        }

        // ------------------------------------------------------------------ the command

        static IEnumerator Sim(Call c)
        {
            Args a = c.Args;
            string action = (a.Str("action") ?? "status").Trim().ToLowerInvariant();
            switch (action)
            {
                case "status":
                    c.Result = Status(null);
                    yield break;
                case "on":
                    if (!On)
                    {
                        string why = WhyNot();
                        if (why != null) throw new ApiException("Simulation cannot be on here: " + why);
                        if (!AgentMay()) throw new ApiException(AskPlayer);
                        Set(true, "by the AI (ksp_sim on)");
                    }
                    c.Result = Status("on");
                    yield break;
                case "off":
                    Set(false, "by the AI (ksp_sim off)");
                    c.Result = Status("off");
                    yield break;
                case "place":
                    yield return Place(c);
                    yield break;
                case "time":
                    yield return SetClock(c);
                    yield break;
                // FORK: cs67 (r4) R2 -- stages, resources, state (SimulationCraft.cs)
                case "stages":
                    yield return StagesCmd(c);
                    yield break;
                case "resources":
                    yield return ResourcesCmd(c);
                    yield break;
                case "state":
                    yield return StateCmd(c);
                    yield break;
                case "cheats":
                    yield return CheatsCmd(c);
                    yield break;
                // FORK: cs67 (r4) R2 -- spawn, copy_from_server (SimulationSpawn.cs)
                case "spawn":
                    yield return SpawnCmd(c);
                    yield break;
                case "copy_from_server":
                    yield return CopyCmd(c);
                    yield break;
            }
            throw new ApiException("action is one of: status, on, off, place, time, stages, resources, cheats, state, spawn, copy_from_server.");
        }

        static JObj Status(string switched)
        {
            string why = WhyNot();
            bool may = AgentMay();
            var o = new JObj().Add("simulation", On);
            if (switched != null) o.Add("switched", switched);
            o.Add("allowed_here", why == null);
            if (why != null) o.Add("why_not", why);
            o.Add("ai_may_switch_on", may).Add("setting", SettingsShown + ": simulation_allowed = true lets the AI switch it on in this copy of the game");
            if (SaveData.Save != null) o.Add("game", SaveData.Save);
            if (HighLogic.CurrentGame != null) o.Add("game_mode", HighLogic.CurrentGame.Mode.ToString().ToLowerInvariant());
            FlightRecorder.Mission m = FlightRecorder.InFlight ? FlightRecorder.Current : null;
            if (m != null) o.Add("this_mission_simulated", m.Simulated);
            o.Add("cheats", CheatsInForce());  // FORK: cs67 (r4) R2
            o.Add("means", On ? "On: place puts the craft you fly (or another, vessel=) in an orbit, on the ground, in flight or near another craft; time sets the clock either way; stages, resources, cheats and state edit and read the craft. Off at a game start, the main menu, another game, or a join, and the cheats with it."
                : why != null ? "Off, and it cannot be on here."
                : may ? "Off. Switch it on with action=on."
                : "Off. Only the player can switch it on here (the panel's Simulation switch).");
            return o;
        }

        static void RequireOn(string what)
        {
            if (On) return;
            string why = WhyNot();
            if (why != null) throw new ApiException(what + " needs Simulation mode, which cannot be on here: " + why);
            throw new ApiException(AgentMay() ? what + " needs Simulation mode, which is off: switch it on first (ksp_sim action=on)." : AskPlayer);
        }

        /// <summary>Nothing of the AI's may be flying the craft: a flight plan or a program (the settle watch excepted: it is stopped).</summary>
        static void RequireIdle()
        {
            if (SequenceApi.Running) throw new ApiException("A flight plan is running: let it end or stop it first (ksp_flight_plan action=abort).");
            Program p = Autopilot.I.Program;
            if (p != null && !(p is SettleWatch)) throw new ApiException("The autopilot program '" + p.Name + "' is running: let it finish or stop it first (ksp_autopilot action=abort).");
        }

        // ------------------------------------------------------------------ place

        static IEnumerator Place(Call c)
        {
            Args a = c.Args;
            RequireOn("Placing a craft");
            // FORK: cs67 (r4) R2 -- vessel=<craft>: another craft than the one flown, put in an orbit or near a craft
            Vessel v = Subject(a, out bool flown);
            RequireIdle();
            if (FlightDriver.Pause) throw new ApiException(Paused);
            string where = (a.Str("where") ?? (a.Has("near") ? "near" : "")).Trim().ToLowerInvariant();
            if (where != "orbit" && where != "landed" && where != "flight" && where != "near") throw new ApiException("Give where: orbit, landed, flight or near.");
            if (!flown)
            {
                if (where == "landed" || where == "flight")
                    throw new ApiException("where=" + where + " places the craft you fly only (the game's Set Position moves that one): switch to '" + v.GetDisplayName() + "' first (ksp_vessels switch), or put it in an orbit or near a craft (where=orbit, near).");
                if (v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH)
                    throw new ApiException("'" + v.GetDisplayName() + "' is on the ground: only the craft you fly is placed from the ground. Switch to it first (ksp_vessels switch).");
            }
            // FORK: cs67 (r4) R2 -- drop_stages_to first (the craft as it is once that stage has fired), activate_engines after
            bool light = a.Bool("activate_engines");
            if (!flown && (a.Has("drop_stages_to") || light))
                throw new ApiException("drop_stages_to and activate_engines are for the craft you fly: switch to '" + v.GetDisplayName() + "' first, or use ksp_sim action=stages after the switch.");
            JObj staging = null;
            if (a.Has("drop_stages_to"))
            {
                // FORK: cs67 (r4) R2 review -- what the placement asks for checked first, with the craft's size once its stages are
                // dropped: a refused placement drops nothing (the parts were gone before the placement's own checks ran)
                double reachAfter = ReachAfterDrop(v, a.Int("drop_stages_to", -1));
                switch (where)
                {
                    case "orbit": OrbitAsked(a, v, v, Planetarium.GetUniversalTime(), out _, out _, out _, out _, out _, out _, out _, out _); break;
                    case "landed": LandedAsked(a, v, reachAfter, v); break;
                    case "flight": FlightAsked(a, v, reachAfter); break;
                    case "near":
                        Vessel other = NearTarget(a, v);
                        if (other.LandedOrSplashed || other.situation == Vessel.Situations.PRELAUNCH) { NearGround(a, reachAfter, other); LandedAsked(a, v, reachAfter, v); }
                        else NearCheck(a, reachAfter, other);
                        break;
                }
                staging = new JObj();
                // FORK: cs67 (r4) R2 review -- a settle watch still running would count the dropped parts as destroyed: it ends first
                if (Autopilot.I.Program is SettleWatch) Autopilot.I.AbortProgram("replaced by a new placement");
                yield return DropStages(v, a.Int("drop_stages_to", -1), staging);
                v = FlightApi.Active();
            }
            switch (where)
            {
                case "orbit": yield return PlaceInOrbit(c, v, flown); break;
                case "landed": yield return PlaceLanded(c, v); break;
                case "flight": yield return PlaceInFlight(c, v); break;
                case "near": yield return PlaceNear(c, v, flown); break;
            }
            if (c.Result is JObj o)
            {
                if (staging != null) o.Add("stages_dropped", staging);
                if (light) o.Add("engines_lit", ActivateEngines(FlightApi.Active()));
                else if (staging != null) { string unlit = UnlitFiredEngines(FlightApi.Active()); if (unlit != null) o.Add("engines_not_lit", unlit); }   // FORK: R4-176 (r4)
                // FORK: R4-210 (r4) -- no engine lit at all, the next engines in a stage not fired yet: said, with both ways to light them
                // (a placed lander answered "no engine is lit" at its hop until the AI staged; a hop's brake had 0 kN)
                if (!light && flown && o["engines_not_lit"] == null) { string none = NoEngineLit(FlightApi.Active()); if (none != null) o.Add("engines_not_lit", none); }
                if (staging != null || light) { o.Remove("last_event_id"); o.Add("last_event_id", Autopilot.I.Log.LastId); }
            }
        }

        /// <summary>FORK: cs67 (r4) R2 -- the craft an action is for: vessel=<name or id>, else the one flown. flown: it is the one flown.</summary>
        static Vessel Subject(Args a, out bool flown)
        {
            Vessel active = FlightApi.Active();
            flown = true;
            if (!a.Has("vessel")) return active;
            Vessel v = NavApi.FindVessel(a.Str("vessel"));
            if (v == null) throw new ApiException("No craft named '" + a.Str("vessel") + "' (ksp_vessels lists them, with their ids).");
            flown = v == active;
            return v;
        }

        static IEnumerator PlaceInOrbit(Call c, Vessel v, bool flown)
        {
            Args a = c.Args;
            double ut = Planetarium.GetUniversalTime();
            // FORK: cs67 (r4) R2 -- the orbit asked for worked out and checked in OrbitAsked (spawn uses it too)
            OrbitAsked(a, v, v, ut, out CelestialBody body, out double sma, out double ecc, out double inc, out double lan, out double argPe, out double mean, out string like);
            string released = flown ? LetGo() : null;
            yield return StopWarp();
            if (flown) v = FlightApi.Active();
            ApplyOrbit(v, flown, body, ecc, sma, inc, lan, mean, argPe);
            string words = "placed '" + v.GetDisplayName() + "' in " + OrbitWords(body, sma, ecc) + (like != null ? ", the orbit of '" + like + "'" : "");
            Mark(v, words);
            if (flown) { yield return OffRails(v, 3f); v = FlightApi.Active(); }
            else yield return new WaitSec(0.3f);
            Orbit o = v.orbit;
            var asked = new JObj().Add("body", Places.Name(body)).Add("apoapsis_km", Round((sma * (1.0 + ecc) - body.Radius) / 1000.0, 3))
                .Add("periapsis_km", Round((sma * (1.0 - ecc) - body.Radius) / 1000.0, 3)).Add("sma_km", Round(sma / 1000.0, 3)).Add("ecc", Round(ecc, 5))
                .Add("inclination_deg", Round(inc, 3)).Add("lan_deg", Round(lan, 3)).Add("argpe_deg", Round(argPe, 3));
            if (like != null) asked.Add("like", like);
            var off = new JObj().Add("sma_pct", Round(100.0 * Math.Abs(o.semiMajorAxis - sma) / sma, 4))
                .Add("apoapsis_m", Round(o.ApA - (sma * (1.0 + ecc) - body.Radius), 1)).Add("periapsis_m", Round(o.PeA - (sma * (1.0 - ecc) - body.Radius), 1))
                .Add("inclination_deg", Round(o.inclination - inc, 3));
            c.Result = Reply(words, released).AddIf(!flown, "craft", v.GetDisplayName()).Add("orbit", OrbitNow(v)).Add("asked", asked).Add("off_by", off)
                .AddIf(flown && StagesLeft(v) != null, "stages_warning", StagesLeft(v))
                .Add("last_event_id", Autopilot.I.Log.LastId);
        }

        /// <summary>
        /// FORK: cs67 (r4) R2 -- (from R1's PlaceInOrbit) the orbit where=orbit asks for: its elements (degrees; the mean anomaly in
        /// radians at ut), checked (closed, inside the sphere of influence, the point placed 100 m or more above the ground).
        /// reference: the craft whose body is the default; self: the craft placed, which like may not name (null: a new craft).
        /// </summary>
        static void OrbitAsked(Args a, Vessel reference, Vessel self, double ut, out CelestialBody body, out double sma, out double ecc, out double inc,
            out double lan, out double argPe, out double mean, out string like)
        {
            like = null;
            if (a.Has("like"))
            {
                Vessel other = NavApi.FindVessel(a.Str("like"));
                if (other == null) throw new ApiException("No craft named '" + a.Str("like") + "' (ksp_vessels lists them).");
                if (other == self) throw new ApiException("like names the craft being placed: name the craft whose orbit to copy.");
                if (other.LandedOrSplashed) throw new ApiException("'" + other.GetDisplayName() + "' is on the ground: like copies an orbit.");
                Orbit oo = other.orbit;
                if (oo.eccentricity >= 1.0) throw new ApiException("'" + other.GetDisplayName() + "' is not on a closed orbit (it is escaping): like copies a closed orbit.");
                body = oo.referenceBody;
                sma = oo.semiMajorAxis; ecc = oo.eccentricity; inc = oo.inclination; lan = oo.LAN; argPe = oo.argumentOfPeriapsis;
                like = other.GetDisplayName();
                if (a.Has("at") || a.Has("true_anomaly")) mean = MeanFromWhere(a, ecc);
                else
                {
                    // (where the other craft will be ahead_m along its orbit from now: by default 1 km behind it, out of its way)
                    double ahead = a.Num("ahead_m", -1000);
                    double speed = Math.Max(1.0, oo.getOrbitalVelocityAtUT(ut).magnitude);
                    mean = oo.getMeanAnomalyAtUT(ut + ahead / speed);
                }
            }
            else
            {
                body = BodyArg(a, reference);
                if (a.Has("sma_km"))
                {
                    sma = a.Num("sma_km") * 1000.0;
                    ecc = a.Num("ecc", 0);
                }
                else
                {
                    double ap, pe;
                    if (a.Has("altitude_km")) ap = pe = a.Num("altitude_km");
                    else if (a.Has("apoapsis_km") || a.Has("periapsis_km")) { ap = a.Num("apoapsis_km", a.Num("periapsis_km")); pe = a.Num("periapsis_km", ap); }
                    else throw new ApiException("Give the orbit: apoapsis_km and periapsis_km (or altitude_km for a circle), or sma_km and ecc, or like=<craft>.");
                    double rA = body.Radius + Math.Max(ap, pe) * 1000.0, rP = body.Radius + Math.Min(ap, pe) * 1000.0;
                    sma = 0.5 * (rA + rP);
                    ecc = (rA - rP) / (rA + rP);
                }
                inc = a.Num("inclination", 0);
                lan = Norm360(a.Num("lan", 0));
                argPe = Norm360(a.Num("argpe", 0));
                mean = MeanFromWhere(a, ecc);
            }
            if (!(ecc >= 0.0 && ecc < 1.0)) throw new ApiException("ecc is 0 (a circle) up to below 1 (a closed orbit).");
            if (!(sma > body.Radius * 0.5)) throw new ApiException("That orbit is too small for " + Places.Spoken(body) + ".");
            if (!(inc >= 0.0 && inc <= 180.0)) throw new ApiException("inclination is 0 to 180 degrees (above 90: the other way round).");
            if (sma * (1.0 + ecc) > body.sphereOfInfluence * 0.99)
                throw new ApiException("That orbit goes beyond " + Places.Spoken(body) + "'s sphere of influence: its apoapsis must stay under " + Math.Round((body.sphereOfInfluence * 0.99 - body.Radius) / 1000.0) + " km.");
            // (where the craft is put: above the ground there)
            var trial = new Orbit(inc, ecc, sma, lan, argPe, mean, ut, body);
            Vector3d rel = trial.getRelativePositionAtUT(ut);
            double altitude = rel.magnitude - body.Radius;
            Vector3d world = body.position + rel.xzy;
            double ground = Floor(body, body.GetLatitude(world), Lon(body.GetLongitude(world)));
            if (altitude < ground + 100.0)
                throw new ApiException("That point of the orbit is " + Math.Round(altitude) + " m up, " + (altitude < ground ? "under" : "at") + " the ground there (" + Math.Round(ground) + " m): choose another point on it (at, true_anomaly) or a higher orbit.");
        }

        /// <summary>
        /// FORK: cs67 (r4) R2.1 -- the nose (the control part's up, as ksp_vessel's pitch reads it) this many degrees above the horizon
        /// as the game sets the craft down. The game's Set Position turns the craft by the control part: its "inclination" is that
        /// nose's pitch (0 lays a rocket on its side: every landed and flight placement did so until R2.1, and the settle report,
        /// which measures from the attitude it was set in, still called it upright). Default 90: straight up, as a rocket stands.
        /// </summary>
        static double PitchAsked(Args a, double lowest)
        {
            double p = a.Num("pitch", 90.0);
            if (!(p >= lowest && p <= 90.0))
                throw new ApiException("pitch is " + F(lowest, 0) + " to 90: the nose of the part you control from, degrees above the horizon (90, the default: straight up, as a rocket or lander stands; 0: level, as a plane on its wheels).");
            return p;
        }

        /// <summary>FORK: cs67 (r4) R2.1 -- the control part's nose above the horizon, degrees (as ksp_vessel's pitch).</summary>
        static double NosePitch(Vessel v)
        {
            Transform t = v != null ? v.ReferenceTransform : null;
            if (t == null) return double.NaN;
            Vector3d up = Guidance.Up(v), nose = ((Vector3d)t.up).normalized;
            return 90.0 - Math.Acos(OrbitMath.Clamp(Vector3d.Dot(up, nose), -1.0, 1.0)) * Deg;
        }

        /// <summary>FORK: cs67 (r4) R2 review -- where=landed's spot and height, worked out and checked with nothing changed (place, before drop_stages_to; spawn, before the craft is made).</summary>
        sealed class LandedSpot { public CelestialBody Body; public double Lat, Lon, Heading, Pitch, Terrain, Slope, Height, Settle; }

        /// <summary>reference: the craft whose body is the default; reach: the placed craft's, as it will be placed.</summary>
        static LandedSpot LandedAsked(Args a, Vessel reference, double reach, Vessel placed = null)
        {
            CelestialBody body = BodyArg(a, reference);
            if (!body.hasSolidSurface || body.pqsController == null) throw new ApiException(Places.Name(body) + " has no ground to stand on.");
            if (!a.Has("lat") || !a.Has("lon")) throw new ApiException("Give lat and lon (degrees) for where=landed.");
            var s = new LandedSpot { Body = body, Lat = a.Num("lat"), Lon = Lon(a.Num("lon")), Heading = Norm360(a.Num("heading", 0)), Pitch = PitchAsked(a, 0.0) };
            if (Math.Abs(s.Lat) > 89.9) throw new ApiException("lat is -89.9 to 89.9.");
            s.Terrain = body.TerrainAltitude(s.Lat, s.Lon, true);
            if (body.ocean && s.Terrain < 0)
                throw new ApiException("That spot is under " + Math.Round(-s.Terrain) + " m of sea: where=landed is for dry ground. On the water, use where=flight with height_m of a few metres.");
            s.Slope = Slope(body, s.Lat, s.Lon);
            // (its centre of mass this high above the ground: clear of it whichever way the craft is turned, on the slope there, with room
            // for the ground the legs meet being a few metres off the terrain's formula, as R4-130 found)
            s.Height = a.Has("height_m") ? a.Num("height_m") : reach * (1.0 + Math.Sin(s.Slope / Deg)) + 3.0;
            if (!(s.Height >= 0.5 && s.Height <= 200.0)) throw new ApiException("height_m is 0.5 to 200 for a landed placement (the craft's centre of mass above the ground; by default just over the craft's own size). To start higher use where=flight.");
            s.Settle = a.Num("settle_s", 30);
            if (!(s.Settle >= 0.0 && s.Settle <= 600.0)) throw new ApiException("settle_s is 0 (no settle report) to 600 game seconds.");
            // FORK: R4-294 (r4) -- not onto or against a craft on the ground: the game lowers the craft at the spot whatever stands there.
            // Three of five craft set down within 1.4-3.3 m of others on flat Minmus fell over (one touched down 3 m up on a lander lying
            // there, one 1.2 m up on the craft that had fallen before it); the same craft on clear ground stood.
            string inTheWay = GroundNeighbour(body, s.Lat, s.Lon, s.Terrain, reach, placed, a.Str("allow_near"));
            if (inTheWay != null)
                throw new ApiException("Not placing it there: " + inTheWay + ". The craft is lowered at the spot whatever stands there, and one lowered onto or against another can fall over. "
                    + "Choose a spot that far from it (0.001 deg of latitude is " + F(body.Radius * Math.PI / 180.0 / 1000.0, 1) + " m here), or allow_near=\"<its name or id>\" (or \"all\") to place it there anyway.");
            return s;
        }

        /// <summary>
        /// FORK: R4-294 (r4) -- the nearest craft on the ground (any kind: landers, kerbals, flags, deployed parts) closer to the spot
        /// than the two craft's reach from their centres and 1 m more, in words; null when clear, or allowed by name, id or "all".
        /// </summary>
        static string GroundNeighbour(CelestialBody body, double lat, double lon, double terrain, double reach, Vessel placed, string allowed)
        {
            string allow = (allowed ?? "").Trim();
            if (body == null || FlightGlobals.Vessels == null || allow.Equals("all", StringComparison.OrdinalIgnoreCase) || allow.Equals("true", StringComparison.OrdinalIgnoreCase)) return null;
            Vector3d spot = Pilot.LandingPlanner.SurfaceDirection(body, lat, lon);
            double worst = double.MaxValue;
            string words = null;
            foreach (Vessel o in FlightGlobals.Vessels)
            {
                if (o == null || o == placed || o.mainBody != body) continue;
                if (!o.LandedOrSplashed && o.situation != Vessel.Situations.PRELAUNCH) continue;
                double d = Vector3d.Angle(spot, Pilot.LandingPlanner.SurfaceDirection(body, o.latitude, o.longitude)) * Math.PI / 180.0 * (body.Radius + terrain);
                if (d > reach + 101.0) continue;   // (no craft reaches more than 100 m)
                string name = o.GetDisplayName();
                if (AllowedNear(allow, o)) continue;
                double theirs = Reach(o), need = reach + theirs + 1.0;
                // FORK: R4-302 (r4) -- 0.1 m of slack: a spot placed beside a craft at the metres asked reads a few mm less here (this
                // measures at the spot's ground, the placing at the craft's height), now that the craft beside is checked here too
                if (d + 0.1 >= need || d - need >= worst) continue;
                worst = d - need;
                words = "'" + name + "' (id " + o.persistentId + ", on the ground) is " + F(d, 1) + " m from the spot, and the two reach " + F(reach, 1) + " and " + F(theirs, 1)
                    + " m from their centres: " + F(Math.Ceiling(need), 0) + " m apart at least";
            }
            return words;
        }

        /// <summary>FORK: R4-298 (r4) -- allow_near names this craft (its name or id, comma-separated), or is "all" / "true".</summary>
        static bool AllowedNear(string allowed, Vessel o)
        {
            string allow = (allowed ?? "").Trim();
            if (allow.Equals("all", StringComparison.OrdinalIgnoreCase) || allow.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (o == null || allow.Length == 0) return false;
            string name = o.GetDisplayName(), id = o.persistentId.ToString();
            foreach (string part in allow.Split(','))
            {
                string n = part.Trim();
                if (n.Length > 0 && (n.Equals(name, StringComparison.OrdinalIgnoreCase) || n == id)) return true;
            }
            return false;
        }

        static IEnumerator PlaceLanded(Call c, Vessel v)
        {
            Args a = c.Args;
            LandedSpot spot = LandedAsked(a, v, Reach(v), v);
            CelestialBody body = spot.Body;
            double lat = spot.Lat, lon = spot.Lon, heading = spot.Heading, pitch = spot.Pitch, terrain = spot.Terrain, slope = spot.Slope, height = spot.Height, settle = spot.Settle;
            double g = body.gravParameter / Math.Pow(body.Radius + terrain, 2);
            // (the game's ease-in lowers the craft at a fraction of gravity until it is landed: one that brings it down at about 2 m/s)
            double share = OrbitMath.Clamp(4.0 / (2.0 * g * Math.Max(1.0, height)), 0.01, 0.1);
            double lowerS = Math.Sqrt(2.0 * height / (g * share));

            int index = FlightGlobals.Bodies.IndexOf(body);
            string released = LetGo();
            yield return StopWarp();
            v = FlightApi.Active();
            string parked = null;   // FORK: R4-220 (r4)
            yield return ParkFirst(v, body, s => parked = s);
            v = FlightApi.Active();
            // FORK: R4-209 (r4) -- the legs and gear lowered before the craft is set down (gear=false keeps them as they are): a lander
            // placed with its legs stowed, as ksp_build leaves them for launch, fell over until the AI lowered them first
            int legs = a.Bool("gear", true) ? Pilot.Gear.Set(v, true) : 0;
            // (the game's "inclination" is the control part's nose above the horizon: 90 stands it up; R2.1)
            FlightGlobals.fetch.SetVesselPosition(index, lat, lon, height, pitch, heading, body.ocean, true, share);
            // (the craft's axis that points straight up as the game sets it down, in its root part's own terms: its tilt is measured from it)
            Part refPart = v.rootPart;
            Vector3d upThere = ((Vector3d)refPart.transform.position - body.position).normalized;
            Vector3 axis = refPart.transform.InverseTransformDirection((Vector3)upThere);
            // FORK: R4-299 (r4) -- the craft's mission and part count read before it comes off rails: one that breaks apart as it is set
            // down (a forced spot) can lose its root part in that time, and the watch started after it then knew neither
            uint mission = refPart.missionID;
            int partsPlaced = 0;
            foreach (Part p in v.parts) if (p != null && p.missionID == mission) partsPlaced++;
            string words = "placed '" + v.GetDisplayName() + "' landed on " + Places.Spoken(body) + " at " + F(lat, 4) + ", " + F(lon, 4) + ", facing " + F(heading, 0)
                + (pitch >= 90.0 ? ", upright" : ", nose " + F(pitch, 0) + " deg above the horizon")
                + ": lowered from " + F(height, 1) + " m at " + F(share, 3) + " of gravity (ground slope " + F(slope, 1) + " deg)"
                + (legs > 0 ? ", " + legs + " legs/wheels lowered first" : "");
            Mark(v, words);
            yield return OffRails(v, 3f);
            v = FlightApi.Active();
            if (settle > 0.0) Autopilot.I.Start(new SettleWatch(v, refPart, axis, settle, slope, mission, partsPlaced));
            var ground = new JObj().Add("terrain_altitude_m", Round(terrain, 1)).Add("slope_deg", Round(slope, 1))
                .Add("landing", slope < 5 ? "flat" : slope < 12 ? "sloping: fine for wide landers, risky for tall ones" : "steep: a lander is likely to tip or slide");
            var lowering = new JObj().Add("from_height_m", Round(height, 1)).Add("gravity_share", Round(share, 3)).Add("about_s", Round(lowerS, 0))
                .Add("height_above_ground_m", Round(v.radarAltitude, 1));
            double nose = NosePitch(v);
            c.Result = Reply(words, released)
                .Add("position", new JObj().Add("body", Places.Name(body)).Add("lat", Round(v.latitude, 5)).Add("lon", Round(v.longitude, 5)).Add("heading", Round(heading, 1))
                    .Add("pitch_asked", Round(pitch, 1)).Add("nose_pitch_now", double.IsNaN(nose) ? null : (object)Round(nose, 1)))
                .Add("ground", ground).Add("lowering", lowering)
                .Add("settle", settle > 0.0
                    ? "A settle report follows as a flight event, " + F(settle, 0) + " game seconds after touchdown and once the craft has stopped (slower than " + SettleWatch.StillMps + " m/s; at most " + F(SettleWatch.StillCapS, 0) + " s more) (the program 'simulation settle', which flies nothing): the tilt from vertical at the end and at most, the ground's slope under it and at the spot aimed for, the horizontal speed, on the ground or not, upright (tilt " + FellOverDeg + " deg or less) or fallen over, parts destroyed. Wait for it with ksp_wait until {\"program_done\": true}."
                    : "No settle report (settle_s 0). It is on the ground in about " + F(lowerS, 0) + " s: ksp_wait until {\"situation\": \"LANDED\"}.")
                .AddIf(StagesLeft(v) != null, "stages_warning", StagesLeft(v))
                .Add("gear", legs > 0 ? legs + " legs/wheels lowered before it was set down (gear=false keeps them as they were)"
                    : a.Bool("gear", true) ? "no deployable legs or wheels" : "left as they were (gear=false)")
                .Add("last_event_id", Autopilot.I.Log.LastId);
            if (parked != null) ((JObj)c.Result).Add("parked_first", parked);   // FORK: R4-220 (r4)
            if (FlightDriver.Pause) ((JObj)c.Result).Add("paused", PausedAfter);
        }

        // FORK: R4-220 (r4) -- a craft flown in a world's air, or over another world than the spot, is first put in a parking orbit of the
        // spot's world, as a spawned craft is, then set down: Set Position from a craft falling through Kerbin's air (80 m/s) to Minmus's
        // ground left it "being lowered" for 150 s, situation FLYING, mass 0, with the game paused; a fresh spawn (parked first) worked
        static IEnumerator ParkFirst(Vessel v, CelestialBody body, Action<string> said)
        {
            if (v == null || body == null) yield break;
            bool inAir = v.mainBody.atmosphere && !v.LandedOrSplashed && v.altitude < v.mainBody.atmosphereDepth;
            if (v.mainBody == body && !inAir) yield break;
            string from = inAir ? "in " + Places.Spoken(v.mainBody) + "'s air" : "at " + Places.Spoken(v.mainBody);
            Orbit park = Parking(body, v, Planetarium.GetUniversalTime());
            ApplyOrbit(v, true, body, 0.0, park.semiMajorAxis, 0.0, 0.0, 0.0, 0.0);
            yield return OffRails(v, 3f);
            yield return new WaitSec(1.0f);
            string words = "put in " + OrbitWords(body, park.semiMajorAxis, 0.0) + " first (the craft was " + from + "), then set down";
            BridgeHost.Log("simulation: " + words);
            said(words);
        }

        const string PausedAfter = "the game is paused after the placement: the craft may be stuck being lowered. ksp_time pause=false; if it stays, ksp_sim spawn the craft anew where=landed";

        /// <summary>FORK: cs67 (r4) R2 review -- where=flight's spot, height and speed, worked out and checked with nothing changed (as LandedAsked).</summary>
        sealed class FlightSpot { public CelestialBody Body; public double Lat, Lon, Heading, Pitch, Height, Speed, Vs; }

        static FlightSpot FlightAsked(Args a, Vessel reference, double reach)
        {
            CelestialBody body = BodyArg(a, reference);
            if (!a.Has("lat") || !a.Has("lon")) throw new ApiException("Give lat and lon (degrees) for where=flight.");
            var s = new FlightSpot { Body = body, Lat = a.Num("lat"), Lon = Lon(a.Num("lon")), Heading = Norm360(a.Num("heading", 0)), Pitch = PitchAsked(a, -90.0) };
            if (Math.Abs(s.Lat) > 89.9) throw new ApiException("lat is -89.9 to 89.9.");
            // (the game's Set Position measures the height from the ground, or with asl from the sea's surface where the ground is under it)
            double floor = Floor(body, s.Lat, s.Lon);
            s.Height = a.Has("height_m") ? a.Num("height_m") : a.Has("altitude_m") ? a.Num("altitude_m") - floor : double.NaN;
            if (double.IsNaN(s.Height)) throw new ApiException("Give height_m (above the ground, or the sea) or altitude_m (above sea level).");
            if (s.Height < reach + 2.0) throw new ApiException("That is " + F(s.Height, 1) + " m above the ground, and the craft reaches " + F(reach, 1) + " m from its centre: it would start in the ground. Give more height, or use where=landed.");
            if (s.Height > GameSettings.DEBUG_MAX_SETPOSITION_ALTITUDE) throw new ApiException("The game sets a craft at most " + GameSettings.DEBUG_MAX_SETPOSITION_ALTITUDE + " m up: for higher, use where=orbit.");
            if (body.Radius + floor + s.Height > body.sphereOfInfluence * 0.99) throw new ApiException("That is beyond " + Places.Spoken(body) + "'s sphere of influence.");
            s.Speed = a.Num("speed", 0);
            s.Vs = a.Num("vertical_speed", 0);
            if (!(s.Speed >= 0.0)) throw new ApiException("speed is the horizontal speed over the ground (0 or more); heading gives its direction, vertical_speed the speed up (+) or down (-).");
            return s;
        }

        static IEnumerator PlaceInFlight(Call c, Vessel v)
        {
            Args a = c.Args;
            FlightSpot spot = FlightAsked(a, v, Reach(v));
            CelestialBody body = spot.Body;
            double lat = spot.Lat, lon = spot.Lon, heading = spot.Heading, pitch = spot.Pitch, height = spot.Height, speed = spot.Speed, vs = spot.Vs;

            int index = FlightGlobals.Bodies.IndexOf(body);
            string released = LetGo();
            yield return StopWarp();
            v = FlightApi.Active();
            string parked = null;   // FORK: R4-220 (r4)
            if (v.mainBody != body) { yield return ParkFirst(v, body, s => parked = s); v = FlightApi.Active(); }
            // (the game's "inclination" is the control part's nose above the horizon: 90 stands it up; R2.1)
            FlightGlobals.fetch.SetVesselPosition(index, lat, lon, height, pitch, heading, body.ocean, false);
            // (The game has set the craft at rest over the ground and leaves the rails next frame. Its orbit set again now from the same
            // position, with the speed asked for added to the ground's own: the game gives it that velocity as it leaves the rails.)
            double ut = Planetarium.GetUniversalTime();
            Orbit o = v.orbit;
            Vector3d r = o.getRelativePositionAtUT(ut), rest = o.getOrbitalVelocityAtUT(ut);
            Vector3d up = r.xzy.normalized;
            Vector3d north = Vector3d.Exclude(up, (Vector3d)body.transform.up).normalized;
            Vector3d spin = Vector3d.Exclude(up, rest.xzy);
            Vector3d east = spin.sqrMagnitude > 1e-6 ? spin.normalized : Vector3d.Cross(up, north).normalized;
            double h = heading / Deg;
            Vector3d over = (north * Math.Cos(h) + east * Math.Sin(h)) * speed + up * vs;
            o.UpdateFromStateVectors(r, rest + over.xzy, body, ut);
            v.orbitDriver.updateFromParameters();
            string words = "placed '" + v.GetDisplayName() + "' in flight over " + Places.Spoken(body) + " at " + F(lat, 4) + ", " + F(lon, 4) + ", " + F(height, 0) + " m above the ground, "
                + F(speed, 1) + " m/s heading " + F(heading, 0) + ", vertical " + F(vs, 1) + " m/s";
            Mark(v, words);
            yield return OffRails(v, 3f);
            v = FlightApi.Active();
            Vector3d upNow = Guidance.Up(v);
            Vector3d flat = Vector3d.Exclude(upNow, v.srf_velocity);
            var now = new JObj().Add("body", Places.Name(v.mainBody)).Add("lat", Round(v.latitude, 5)).Add("lon", Round(v.longitude, 5))
                .Add("altitude_m", Round(v.altitude, 1)).Add("height_above_ground_m", Round(v.radarAltitude, 1))
                .Add("horizontal_speed", Round(v.horizontalSrfSpeed, 2)).Add("vertical_speed", Round(v.verticalSpeed, 2))
                .Add("heading_of_travel", flat.magnitude > 0.1 ? Round(Norm360(Math.Atan2(Vector3d.Dot(flat, Guidance.East(v)), Vector3d.Dot(flat, Guidance.North(v))) * Deg), 1) : null)
                .Add("situation", v.situation.ToString()).Add("orbit", OrbitNow(v));
            double noseNow = NosePitch(v);
            now.Add("nose_pitch", double.IsNaN(noseNow) ? null : (object)Round(noseNow, 1));
            var asked = new JObj().Add("height_m", Round(height, 1)).Add("speed", Round(speed, 2)).Add("heading", Round(heading, 1)).Add("pitch", Round(pitch, 1)).Add("vertical_speed", Round(vs, 2));
            c.Result = Reply(words, released).Add("now", now).Add("asked", asked)
                .Add("note", "The game runs on from here: the craft falls (and flies) at once, " + (pitch >= 90.0 ? "set upright (nose up)" : "its nose " + F(pitch, 0) + " deg above the horizon") + " and facing the heading. Have your next command ready (ksp_land, ksp_attitude).")
                .AddIf(StagesLeft(v) != null, "stages_warning", StagesLeft(v))
                .Add("last_event_id", Autopilot.I.Log.LastId)
                .AddIf(parked != null, "parked_first", parked);   // FORK: R4-220 (r4)
        }

        // ------------------------------------------------------------------ near (R2)

        /// <summary>
        /// FORK: cs67 (r4) R2 -- where=near: the craft put beside another one. In space its position and velocity are worked out
        /// from the other craft's at that moment (orbit coordinates, as Orbit gives them): the offset in the other craft's orbit
        /// frame (ahead along its velocity, above away from the body, left its orbit's normal) or its own (forward the way its
        /// control point faces, top, left); the velocity the other craft's, plus that frame's turning (omega x offset: a craft
        /// ahead on the same orbit keeps its distance), plus rel_speed toward it or another way; then set as an orbit. Beside a
        /// craft on the ground: a landed placement so far from it to the north, east, south or west.
        /// </summary>
        static IEnumerator PlaceNear(Call c, Vessel v, bool flown)
        {
            Args a = c.Args;
            Vessel target = NearTarget(a, v);
            if (target.LandedOrSplashed || target.situation == Vessel.Situations.PRELAUNCH)
            {
                if (!flown) throw new ApiException("'" + target.GetDisplayName() + "' is on the ground: a craft is placed beside it landed, and only the craft you fly is placed on the ground. Switch to '" + v.GetDisplayName() + "' first.");
                JObj beside = NearGround(a, Reach(v), target);
                yield return PlaceLanded(c, v);
                if (c.Result is JObj landed) landed.Add("near", beside);
                yield break;
            }
            NearCheck(a, Reach(v), target);
            string released = flown ? LetGo() : null;
            yield return StopWarp();
            if (flown) v = FlightApi.Active();
            // (the other craft held on rails for the moment, so the place worked out from its orbit is where it is; the craft flown,
            // when it is the other one, is left as it is: its orbit follows it each physics frame)
            if (target.loaded && !target.packed && target != FlightGlobals.ActiveVessel) target.GoOnRails();
            double ut = Planetarium.GetUniversalTime();
            NearState(a, target, ut, out Vector3d r, out Vector3d vel, out JObj asked, out string where);
            CelestialBody body = target.orbit.referenceBody;
            var o = new Orbit();
            o.UpdateFromStateVectors(r, vel, body, ut);
            if (!(o.eccentricity < 1.0)) throw new ApiException("That relative speed would put the craft on an escape path: give a smaller rel_speed.");
            ApplyOrbit(v, flown, body, o.eccentricity, o.semiMajorAxis, o.inclination, o.LAN, o.getMeanAnomalyAtUT(ut), o.argumentOfPeriapsis);
            double rs = a.Num("rel_speed", 0);
            string rd = (a.Str("rel_direction") ?? "toward").Trim().ToLowerInvariant();
            string words = "placed '" + v.GetDisplayName() + "' " + where + " '" + target.GetDisplayName() + "'"
                + (rs > 0.0 ? ", moving " + F(rs, 2) + " m/s " + (rd == "toward" ? "toward it" : rd == "away" ? "away from it" : rd) : ", at rest beside it");
            Mark(v, words);
            if (flown)
            {
                FlightGlobals.fetch.SetVesselTarget(target, true);
                yield return OffRails(v, 3f);
                v = FlightApi.Active();
            }
            else yield return new WaitSec(0.3f);
            // (the other craft back off the rails, when it is close enough to be flown, before the distance is read)
            float until = Time.realtimeSinceStartup + 3f;
            while (target != null && target.loaded && target.packed && Time.realtimeSinceStartup < until) yield return null;
            c.Result = Reply(words, released).AddIf(!flown, "craft", v.GetDisplayName()).Add("near", NearNow(v, target)).Add("asked", asked)
                .AddIf(flown, "target", "'" + target.GetDisplayName() + "' is set as the target")
                .Add("note", "relative_velocity_mps is in the other craft's turning orbit frame (ahead, above, left): 0 there keeps the distance; relative_speed_navball_mps is the plain difference of the two velocities, as the navball's target mode shows it (a craft ahead on the same orbit reads a little there).")
                .Add("orbit", OrbitNow(v))
                .AddIf(flown && StagesLeft(v) != null, "stages_warning", StagesLeft(v))
                .Add("last_event_id", Autopilot.I.Log.LastId);
        }

        static Vessel NearTarget(Args a, Vessel v)
        {
            string name = a.Str("near");
            if (string.IsNullOrEmpty(name)) throw new ApiException("Give near: the craft to place beside (its name or id, ksp_vessels).");
            Vessel t = NavApi.FindVessel(name);
            if (t == null) throw new ApiException("No craft named '" + name + "' (ksp_vessels lists them).");
            if (t == v) throw new ApiException("near names the craft being placed: name another craft.");
            return t;
        }

        /// <summary>Everything near asks for, checked before anything is changed (the place is worked out again at the moment it is set). reach: the placed craft's.</summary>
        static void NearCheck(Args a, double reach, Vessel target)
        {
            if (!(target.orbit.eccentricity < 1.0)) throw new ApiException("'" + target.GetDisplayName() + "' is on an escape path: near places a craft beside one on a closed orbit.");
            double ut = Planetarium.GetUniversalTime();
            NearState(a, target, ut, out Vector3d r, out Vector3d vel, out JObj _, out string _);
            Vector3d rt = target.orbit.getRelativePositionAtUT(ut);
            double d = (r - rt).magnitude, need = reach + Reach(target) + 2.0;
            if (d < need) throw new ApiException("That is " + F(d, 1) + " m from the other craft's centre, and the two craft reach " + F(need, 1) + " m between them: give distance_m of " + F(Math.Ceiling(need), 0) + " or more.");
            CelestialBody body = target.orbit.referenceBody;
            Vector3d world = body.position + r.xzy;
            double ground = Floor(body, body.GetLatitude(world), Lon(body.GetLongitude(world)));
            if (r.magnitude - body.Radius < ground + reach + 20.0) throw new ApiException("That place is at or under the ground: choose another direction or a smaller distance.");
            double rs = a.Num("rel_speed", 0);
            if (!(rs >= 0.0 && rs <= 500.0)) throw new ApiException("rel_speed is 0 to 500 m/s; rel_direction gives its direction (default toward the other craft).");
            // FORK: cs67 (r4) R2 review -- the escape check here too, before the autopilot is let go and the other craft put on rails
            var o = new Orbit();
            o.UpdateFromStateVectors(r, vel, body, ut);
            if (!(o.eccentricity < 1.0)) throw new ApiException("That relative speed would put the craft on an escape path: give a smaller rel_speed.");
        }

        /// <summary>The place and velocity near asks for (orbit coordinates) from the other craft's state at ut; where: the words for it.</summary>
        static void NearState(Args a, Vessel target, double ut, out Vector3d r, out Vector3d vel, out JObj asked, out string where)
        {
            Orbit t = target.orbit;
            Vector3d rt = t.getRelativePositionAtUT(ut), vt = t.getOrbitalVelocityAtUT(ut);
            string frame = (a.Str("frame") ?? "orbit").Trim().ToLowerInvariant();
            Axes(target, frame, rt, vt, out Vector3d ax0, out Vector3d ax1, out Vector3d ax2);
            Vector3d offset;
            asked = new JObj().Add("near", target.GetDisplayName()).Add("frame", frame);
            if (a.Has("offset_m"))
            {
                List<object> l = a.List("offset_m");
                if (l == null || l.Count != 3 || !(l[0] is double) || !(l[1] is double) || !(l[2] is double))
                    throw new ApiException("offset_m is three numbers in metres: [ahead, above, left] (frame=craft: [forward, top, left]).");
                double x = (double)l[0], y = (double)l[1], z = (double)l[2];
                offset = ax0 * x + ax1 * y + ax2 * z;
                asked.Add("offset_m", new List<object> { x, y, z });
                where = F(offset.magnitude, 0) + " m (" + F(x, 0) + " ahead, " + F(y, 0) + " above, " + F(z, 0) + " left) from";
            }
            else
            {
                double d = a.Num("distance_m", 200);
                if (!(d > 0.0 && d <= 100000.0)) throw new ApiException("distance_m is above 0, up to 100 km.");
                string dir = (a.Str("direction") ?? "behind").Trim().ToLowerInvariant();
                offset = Dir(dir, ax0, ax1, ax2) * d;
                asked.Add("distance_m", d).Add("direction", dir);
                where = F(d, 0) + " m " + (dir == "ahead" ? "ahead of" : dir == "behind" ? "behind" : dir == "left" ? "to the left of" : dir == "right" ? "to the right of" : dir + " of");
            }
            Vector3d omega = Vector3d.Cross(rt, vt) / rt.sqrMagnitude;
            double rs = a.Num("rel_speed", 0);
            string rd = (a.Str("rel_direction") ?? "toward").Trim().ToLowerInvariant();
            Vector3d relDir = rd == "toward" ? -offset.normalized : rd == "away" ? offset.normalized : Dir(rd, ax0, ax1, ax2);
            r = rt + offset;
            vel = vt + Vector3d.Cross(omega, offset) + relDir * rs;
            asked.Add("rel_speed", rs).Add("rel_direction", rd);
        }

        /// <summary>The other craft's orbit frame (ahead, above, left) or its own (forward, top, left), in orbit coordinates.</summary>
        static void Axes(Vessel target, string frame, Vector3d rt, Vector3d vt, out Vector3d ax0, out Vector3d ax1, out Vector3d ax2)
        {
            Vector3d ahead = vt.normalized, left = Vector3d.Cross(rt, vt).normalized;
            Vector3d above = Vector3d.Cross(ahead, left).normalized;
            if (frame == "orbit") { ax0 = ahead; ax1 = above; ax2 = left; return; }
            if (frame != "craft") throw new ApiException("frame is orbit (ahead along its path, above away from the body, left) or craft (forward the way its control point faces, top, left).");
            Transform t = target.loaded ? target.ReferenceTransform : null;
            if (t == null) throw new ApiException("frame=craft needs '" + target.GetDisplayName() + "' loaded (within about 2 km of the craft you fly): use frame=orbit.");
            // (a craft's control point: up is its forward, -forward its top, as the navball reads it; world to orbit coordinates is xzy)
            ax0 = ((Vector3d)t.up).xzy.normalized;
            ax1 = (-(Vector3d)t.forward).xzy.normalized;
            ax2 = (-(Vector3d)t.right).xzy.normalized;
        }

        static Vector3d Dir(string word, Vector3d ax0, Vector3d ax1, Vector3d ax2)
        {
            switch (word)
            {
                case "ahead": case "forward": return ax0;
                case "behind": case "back": return -ax0;
                case "above": case "top": case "up": return ax1;
                case "below": case "bottom": case "down": return -ax1;
                case "left": return ax2;
                case "right": return -ax2;
            }
            throw new ApiException("'" + word + "' is not a direction here: ahead, behind, above, below, left or right (rel_direction also toward or away).");
        }

        /// <summary>Where the craft is from the other one now, read from both orbits as the game has them.</summary>
        static JObj NearNow(Vessel v, Vessel target)
        {
            double now = Planetarium.GetUniversalTime();
            Vector3d rt = target.orbit.getRelativePositionAtUT(now), vt = target.orbit.getOrbitalVelocityAtUT(now);
            Vector3d dr = v.orbit.getRelativePositionAtUT(now) - rt, dv = v.orbit.getOrbitalVelocityAtUT(now) - vt;
            Axes(target, "orbit", rt, vt, out Vector3d ahead, out Vector3d above, out Vector3d left);
            Vector3d turning = dv - Vector3d.Cross(Vector3d.Cross(rt, vt) / rt.sqrMagnitude, dr);
            double dist = dr.magnitude;
            return new JObj().Add("craft", target.GetDisplayName()).Add("distance_m", Round(dist, 1))
                .Add("offset_m", new JObj().Add("ahead", Round(Vector3d.Dot(dr, ahead), 1)).Add("above", Round(Vector3d.Dot(dr, above), 1)).Add("left", Round(Vector3d.Dot(dr, left), 1)))
                .Add("closing_mps", Round(dist > 0.01 ? -Vector3d.Dot(dv, dr / dist) : 0.0, 2))
                .Add("relative_velocity_mps", new JObj().Add("ahead", Round(Vector3d.Dot(turning, ahead), 2)).Add("above", Round(Vector3d.Dot(turning, above), 2)).Add("left", Round(Vector3d.Dot(turning, left), 2)))
                .Add("relative_speed_navball_mps", Round(dv.magnitude, 2));
        }

        /// <summary>Beside a craft on the ground: lat and lon so far from it on a bearing, put into the arguments for the landed placement. reach: the placed craft's.</summary>
        static JObj NearGround(Args a, double reach, Vessel target)
        {
            CelestialBody body = target.mainBody;
            double d = a.Num("distance_m", 50);
            double bearing;
            if (a.Has("bearing")) bearing = Norm360(a.Num("bearing"));
            else
            {
                switch ((a.Str("direction") ?? "east").Trim().ToLowerInvariant())
                {
                    case "north": bearing = 0; break;
                    case "east": bearing = 90; break;
                    case "south": bearing = 180; break;
                    case "west": bearing = 270; break;
                    default: throw new ApiException("Beside a craft on the ground, direction is north, east, south or west (or give bearing in degrees).");
                }
            }
            // FORK: R4-298 (r4) -- the R4-294 rule (the two reaches and 1 m, allow_near to go nearer), not a minimum of its own (the two
            // reaches and 3 m, refused with no way past it)
            double theirs = Reach(target), need = reach + theirs + 1.0;
            if (!(d >= 0.0 && d <= 20000.0)) throw new ApiException("distance_m is 0 to 20 km here.");
            bool allowed = AllowedNear(a.Str("allow_near"), target);
            if (d < need && !allowed)
                throw new ApiException("Not placing it there: '" + target.GetDisplayName() + "' (id " + target.persistentId + ", on the ground) would be " + F(d, 1) + " m from the spot, and the two reach "
                    + F(reach, 1) + " and " + F(theirs, 1) + " m from their centres: " + F(Math.Ceiling(need), 0) + " m apart at least. The craft is lowered at the spot whatever stands there, and one lowered onto or against another can fall over or break. "
                    + "Give distance_m " + F(Math.Ceiling(need), 0) + " or more, or allow_near=\"" + target.GetDisplayName() + "\" (or its id, or \"all\") to place it there anyway.");
            // FORK: R4-302 (r4) -- the craft beside no longer added to allow_near here: the ground check that follows, and the one made
            // again with the made craft's own reach before it is placed, hold it to the same rule (a reach measured from the craft
            // file passed it here, and the craft placed after could then stand against it)
            double radius = body.Radius + Math.Max(0.0, target.altitude), b = bearing / Deg;
            double lat = target.latitude + d * Math.Cos(b) / radius * Deg;
            double lon = target.longitude + d * Math.Sin(b) / (radius * Math.Max(0.01, Math.Cos(target.latitude / Deg))) * Deg;
            if (Math.Abs(lat) > 89.9) throw new ApiException("That is too near a pole: choose another bearing.");
            a.Map["body"] = body.bodyName;
            a.Map["lat"] = lat;
            a.Map["lon"] = Lon(lon);
            return new JObj().Add("craft", target.GetDisplayName()).Add("distance_m", Round(d, 1)).Add("bearing_deg", Round(bearing, 1))
                .Add("its_position", new JObj().Add("lat", Round(target.latitude, 5)).Add("lon", Round(target.longitude, 5)));
        }

        /// <summary>
        /// FORK: cs67 (r4) R2 -- a craft put on an orbit (degrees; the mean anomaly in radians at this moment): the craft flown by the
        /// game's own Set Orbit (FlightGlobals.SetShipOrbit); another one held on rails and its orbit set as that does for the flown
        /// one (Orbit.SetOrbit, OrbitDriver.updateFromParameters, the unpacking held off 10 frames, the g forces ignored 20).
        /// </summary>
        static void ApplyOrbit(Vessel v, bool flown, CelestialBody body, double ecc, double sma, double inc, double lan, double mean, double argPe)
        {
            if (flown)
            {
                FlightGlobals.fetch.SetShipOrbit(FlightGlobals.Bodies.IndexOf(body), ecc, sma, inc, lan, mean, argPe, 0.0);
                return;
            }
            if (v.loaded && !v.packed) v.GoOnRails();
            v.Landed = false;
            v.Splashed = false;
            v.orbit.SetOrbit(inc, ecc, sma, lan, argPe, mean, Planetarium.GetUniversalTime(), body);
            v.orbitDriver.updateFromParameters();
            // (a craft not loaded keeps the situation it is given until it is)
            double air = body.atmosphere ? body.atmosphereDepth : 0.0;
            v.situation = ecc >= 1.0 ? Vessel.Situations.ESCAPING : v.orbit.PeA > air ? Vessel.Situations.ORBITING : Vessel.Situations.SUB_ORBITAL;
            OrbitPhysicsManager.HoldVesselUnpack(10);
            v.IgnoreGForces(20);
        }

        // ------------------------------------------------------------------ cheats (R2)

        /// <summary>FORK: cs67 (r4) R2 -- the game's own test switches (CheatOptions) that Simulation may set, by their names here.</summary>
        static readonly string[] CheatNames = { "infinite_propellant", "infinite_electricity", "no_crash_damage", "ignore_max_temperature", "unbreakable_joints" };

        static bool Cheat(string name)
        {
            switch (name)
            {
                case "infinite_propellant": return CheatOptions.InfinitePropellant;
                case "infinite_electricity": return CheatOptions.InfiniteElectricity;
                case "no_crash_damage": return CheatOptions.NoCrashDamage;
                case "ignore_max_temperature": return CheatOptions.IgnoreMaxTemperature;
                case "unbreakable_joints": return CheatOptions.UnbreakableJoints;
            }
            return false;
        }

        static void SetCheat(string name, bool value)
        {
            switch (name)
            {
                case "infinite_propellant": CheatOptions.InfinitePropellant = value; break;
                case "infinite_electricity": CheatOptions.InfiniteElectricity = value; break;
                case "no_crash_damage": CheatOptions.NoCrashDamage = value; break;
                case "ignore_max_temperature": CheatOptions.IgnoreMaxTemperature = value; break;
                case "unbreakable_joints": CheatOptions.UnbreakableJoints = value; break;
            }
        }

        /// <summary>The cheats on now (of the five Simulation sets), by name.</summary>
        public static List<object> CheatsInForce()
        {
            var list = new List<object>();
            foreach (string n in CheatNames) if (Cheat(n)) list.Add(n);
            return list;
        }

        /// <summary>Every one of the five off, as Simulation goes off (by the AI or the player, at a join, the main menu or another game).</summary>
        static void CheatsOff()
        {
            List<object> were = CheatsInForce();
            if (were.Count == 0) return;
            foreach (string n in CheatNames) SetCheat(n, false);
            Tell("cheats switched off with it (" + string.Join(", ", were.ConvertAll(x => Convert.ToString(x)).ToArray()) + ")");
        }

        /// <summary>action=cheats: each of the five on or off (all=false: every one off); with none given, which are on.</summary>
        static IEnumerator CheatsCmd(Call c)
        {
            Args a = c.Args;
            bool any = a.Has("all");
            foreach (string n in CheatNames) if (a.Has(n)) any = true;
            if (any) RequireOn("A cheat");
            var turned = new List<string>();
            if (a.Has("all"))
            {
                bool all = a.Bool("all");
                foreach (string n in CheatNames) if (Cheat(n) != all) { SetCheat(n, all); turned.Add(n.Replace('_', ' ') + (all ? " on" : " off")); }
            }
            foreach (string n in CheatNames)
            {
                if (!a.Has(n)) continue;
                bool want = a.Bool(n);
                if (Cheat(n) == want) continue;
                SetCheat(n, want);
                turned.Add(n.Replace('_', ' ') + (want ? " on" : " off"));
            }
            var state = new JObj();
            foreach (string n in CheatNames) state.Add(n, Cheat(n));
            var o = new JObj();
            if (turned.Count > 0)
            {
                string words = "cheats: " + string.Join(", ", turned.ToArray());
                Mark(HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null, words);
                o.Add("done", words);
            }
            else if (!any) o.Add("note", "Nothing changed. Give infinite_propellant, infinite_electricity, no_crash_damage, ignore_max_temperature or unbreakable_joints as true or false (all=false: every one off).");
            else o.Add("done", "nothing to change: they are already so");
            c.Result = o.Add("cheats", state).Add("in_force", CheatsInForce())
                .Add("rule", "Only while Simulation is on; every one goes off when Simulation does (by you or the player, at a join, the main menu or another game).")
                .Add("last_event_id", Autopilot.I.Log.LastId);
            yield break;
        }

        // ------------------------------------------------------------------ time

        static IEnumerator SetClock(Call c)
        {
            Args a = c.Args;
            RequireOn("Setting the clock");
            RequireIdle();
            if (!HighLogic.LoadedSceneHasPlanetarium || Planetarium.fetch == null)
                throw new ApiException("The clock cannot be set in this scene (" + GameApi.SceneName(HighLogic.LoadedScene) + "): in flight, at the Space Center or in the tracking station.");
            bool flight = HighLogic.LoadedScene == GameScenes.FLIGHT;
            if (flight && FlightDriver.Pause) throw new ApiException(Paused);
            double now = Planetarium.GetUniversalTime(), target;
            // FORK: cs67 (r4) R1.1 -- seconds counted from the moment of the jump, not from the call (the game runs on while the craft are put on rails)
            bool relative = !a.Has("ut") && a.Has("seconds");
            double shift = relative ? a.Num("seconds") : 0.0;
            if (a.Has("ut")) target = a.Num("ut");
            else if (relative) target = now + shift;
            else throw new ApiException("Give ut (the game time to set) or seconds (+ forward, - back).");
            if (double.IsNaN(target) || double.IsInfinity(target)) throw new ApiException("That is not a time.");
            if (target < 0) throw new ApiException("The clock cannot go before the game's start (UT 0): that would be UT " + Math.Round(target) + ".");
            if (Math.Abs(target - now) < 0.5)
            {
                c.Result = new JObj().Add("done", "nothing: the clock is already at that time").Add("ut", Round(now, 1));
                yield break;
            }
            // (the settle watch would read the jump as time on the ground)
            if (Autopilot.I.Program is SettleWatch) Autopilot.I.AbortProgram("replaced by a clock change");
            yield return StopWarp();
            var held = new List<Vessel>();
            var onPad = new HashSet<Vessel>();
            // FORK: R4-156 (r4) -- the craft on the ground before the jump: the reply waits until the game has put them back on it
            var grounded = new List<Vessel>();
            bool warped = false;
            if (flight)
            {
                foreach (Vessel one in FlightGlobals.VesselsLoaded)
                    if (one != null && !one.packed)
                    {
                        if (one.situation == Vessel.Situations.PRELAUNCH) onPad.Add(one);
                        if (OnGround(one)) grounded.Add(one);
                        held.Add(one);
                    }
                // (held on rails by the game's own warp at its lowest step for the moment of the jump, as NavApi's set_time does: put on
                // rails by hand, a craft in range is taken off them again at the next frame)
                if (held.Count > 0 && TimeWarp.fetch != null)
                {
                    TimeWarp.fetch.Mode = TimeWarp.Modes.HIGH;
                    TimeWarp.SetRate(1, true, false);
                    yield return new WaitSec(0.3f);
                    warped = TimeWarp.CurrentRateIndex >= 1;
                    if (!warped)
                        throw new ApiException("The game will not hold the craft on rails here (in the air, or under thrust), so the clock was not set: land, splash down or be in space first.");
                }
            }
            yield return null;
            double from = Planetarium.GetUniversalTime();
            if (relative) target = Math.Max(0.0, from + shift);
            Planetarium.SetUniversalTime(target);
            // (a few frames for the planets, the sun and the craft on rails to be put where they are at the new time)
            yield return new WaitSec(0.4f);
            if (warped) TimeWarp.SetRate(0, true, false);
            yield return new WaitSec(0.5f);
            // FORK: R4-156 (r4) -- after a long jump the game lifts a landed craft a few metres and sets it down again over some seconds
            // (a Minmus probe hovered ~8 m after 194 days; a switch meanwhile was refused NOT_WHILE_ABOUT_TO_CRASH): waited for, bounded
            float settleWaited = 0f;
            const float SettleLimit = 10f;
            List<string> notDown = NotDown(grounded);
            while (notDown.Count > 0 && settleWaited < SettleLimit)
            {
                yield return new WaitSec(0.25f);
                settleWaited += 0.25f;
                notDown = NotDown(grounded);
            }
            // (a craft that stood ready on the pad stands ready still: off the rails the game calls it merely landed)
            foreach (Vessel one in onPad) if (one != null && one.loaded && one.situation == Vessel.Situations.LANDED) one.situation = Vessel.Situations.PRELAUNCH;
            double after = Planetarium.GetUniversalTime();
            double jumped = target - from, ranOn = (after - now) - jumped;
            string words = "the clock set " + (jumped >= 0 ? "forward " : "back ") + Span(Math.Abs(jumped)) + " (UT " + F(from, 1) + " to UT " + F(target, 1) + ")";
            Vessel active = flight ? FlightGlobals.ActiveVessel : null;
            Mark(active, words);
            // FORK: cs67 (r4) R1.1 -- the jump itself is exact; the seconds the game ran on around it (rails on and off) said apart
            JObj o = new JObj().Add("done", words).Add("ut", Round(after, 1)).Add("was", Round(now, 1)).Add("jumped_s", Round(jumped, 1)).Add("moved_s", Round(after - now, 1))
                .Add("ran_on_s", Round(ranOn, 1))
                .Add("note", "The jump itself is exactly as asked; the game ran on " + F(ranOn, 1) + " s around it (the craft put on rails and taken off), so a jump and its opposite leave the clock and the craft that much later.")
                .Add("date", KSPUtil.PrintDateCompact(after, true)).Add("held_on_rails", held.Count);
            // FORK: R4-156 (r4) -- whether the craft that were on the ground are on it again
            if (grounded.Count > 0)
                o.Add("set_down", notDown.Count == 0
                    ? (settleWaited > 0f ? "the craft on the ground before the jump are down again (" + F(settleWaited, 1) + " s after the jump; the game lifts them a little and sets them down)" : "the craft on the ground before the jump are still down")
                    : "not down again " + F(SettleLimit, 0) + " s after the jump: " + string.Join(", ", notDown.ToArray()) + " (the game sets them down by itself; a switch or a save is refused until then)");
            if (active != null)
            {
                if (active.LandedOrSplashed)
                    o.Add("craft", new JObj().Add("name", active.GetDisplayName()).Add("situation", active.situation.ToString()).Add("body", Places.Name(active.mainBody))
                        .Add("lat", Round(active.latitude, 5)).Add("lon", Round(active.longitude, 5)));
                else o.Add("craft", new JObj().Add("name", active.GetDisplayName()).Add("orbit", OrbitNow(active)));
            }
            c.Result = o.Add("last_event_id", Autopilot.I.Log.LastId);
        }

        // ------------------------------------------------------------------ shared

        // FORK: R4-156 (r4) -- on the ground (the pad, landed or splashed), and the names of those held that are not down
        static bool OnGround(Vessel v) =>
            v.situation == Vessel.Situations.LANDED || v.situation == Vessel.Situations.SPLASHED || v.situation == Vessel.Situations.PRELAUNCH;

        static List<string> NotDown(List<Vessel> vessels)
        {
            var names = new List<string>();
            foreach (Vessel v in vessels)
                if (v != null && v.loaded && v.state != Vessel.State.DEAD && !OnGround(v))
                    names.Add(v.GetDisplayName() + " (" + v.situation + ", " + F(v.radarAltitude, 1) + " m up)");
            return names;
        }

        /// <summary>A placement or clock change: a flight event, a line in the panel, and the mission marked simulated.</summary>
        static void Mark(Vessel v, string words)
        {
            Autopilot.I.Log.Add("simulation: " + words);
            host?.Note("Simulation: " + words);
            if (v != null) FlightRecorder.MarkSimulated(v);
        }

        static JObj Reply(string words, string released)
        {
            var o = new JObj().Add("done", words);
            if (released != null) o.Add("released", "the autopilot let go first (" + released + ")");
            // FORK: R4-325 (r4) -- placed craft pile up: a game was killed for memory with 224 craft in the scene
            string memory = MemoryWatch.Warning();
            if (memory != null) o.Add("memory_warning", memory);
            return o;
        }

        /// <summary>
        /// FORK: cs67 (r4) R1.1 -- the engines in stages not fired yet, as a warning, or null: a program that stages (ksp_land, the
        /// auto stager) fires them in order, launch boosters included (a placed full launch stack lit its boosters at a landing).
        /// </summary>
        static string StagesLeft(Vessel v)
        {
            if (v == null) return null;
            // FORK: cs67 (r4) R2 test -- nothing left to drop: the engines in stages not fired are the craft's own (a lander's engine
            // after drop_stages_to read as launch boosters); the warning is for a craft that still carries stages it would drop
            bool dropsLeft = false;
            foreach (KeyValuePair<Part, int> kv in DropStageOf(v.parts, v.rootPart)) if (kv.Value >= 0) { dropsLeft = true; break; }
            if (!dropsLeft) return null;
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            int n = 0;
            foreach (Part p in v.parts)
            {
                if (p == null || p.inverseStage >= v.currentStage || p.FindModuleImplementing<ModuleEngines>() == null) continue;
                string title = p.partInfo != null ? p.partInfo.title : p.name;
                if (!counts.ContainsKey(title)) { counts[title] = 0; order.Add(title); }
                counts[title]++;
                n++;
            }
            if (n == 0) return null;
            var parts = new List<string>();
            foreach (string t in order) parts.Add(counts[t] + " x " + t);
            return n + " engine" + (n == 1 ? "" : "s") + " in stages not fired yet (" + string.Join(", ", parts.ToArray()) + "). A program that stages (ksp_land with staging, the auto stager) fires them in order, launch boosters included: place a craft whose launch stages are spent, or drop them first (drop_stages_to), unless these are the engines you mean to use.";
        }

        /// <summary>Before a placement: every hold of the AI let go and the throttle cut; what was held, or null.</summary>
        static string LetGo()
        {
            // (a settle watch from an earlier placement ends quietly: "stopped", not "FAILED")
            if (Autopilot.I.Program is SettleWatch) Autopilot.I.AbortProgram("replaced by a new placement");
            string was = Autopilot.Engaged ? Autopilot.Describe() : null;
            Autopilot.I.Release("the craft was placed by the simulation", true);
            if (FlightInputHandler.state != null && FlightInputHandler.state.mainThrottle > 0f)
            {
                FlightInputHandler.state.mainThrottle = 0f;
                was = (was != null ? was + "; " : "") + "the throttle cut";
            }
            return was;
        }

        static IEnumerator StopWarp()
        {
            if (TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0) yield break;
            TimeWarp.fetch.CancelAutoWarp();
            TimeWarp.SetRate(0, true, false);
            yield return new WaitSec(0.3f);
        }

        /// <summary>Until the craft has left the rails (the game lets it go a frame or ten after a placement), and one frame more.</summary>
        static IEnumerator OffRails(Vessel v, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (v != null && v.packed && Time.realtimeSinceStartup < until) yield return null;
            yield return null;
        }

        static CelestialBody BodyArg(Args a, Vessel v)
        {
            if (!a.Has("body")) return v.mainBody;
            CelestialBody b = Places.Body(a.Str("body"));
            if (b == null) throw new ApiException("No body named '" + a.Str("body") + "'. Bodies: " + Places.AllNames() + ".");
            return b;
        }

        /// <summary>The mean anomaly (radians) of the point asked for: at periapsis (the default) or apoapsis, or a true anomaly in degrees.</summary>
        static double MeanFromWhere(Args a, double ecc)
        {
            double nu = 0.0;
            if (a.Has("true_anomaly")) nu = a.Num("true_anomaly") / Deg;
            else if (a.Has("at"))
            {
                string at = a.Str("at").Trim().ToLowerInvariant();
                if (at == "apoapsis") nu = Math.PI;
                else if (at != "periapsis") throw new ApiException("at is periapsis or apoapsis (or give true_anomaly in degrees).");
            }
            double e = 2.0 * Math.Atan(Math.Sqrt((1.0 - ecc) / (1.0 + ecc)) * Math.Tan(nu / 2.0));
            double m = (e - ecc * Math.Sin(e)) % (2.0 * Math.PI);
            return m < 0 ? m + 2.0 * Math.PI : m;
        }

        /// <summary>The orbit the craft is on now, as the game has it.</summary>
        static JObj OrbitNow(Vessel v)
        {
            Orbit o = v.orbit;
            double ut = Planetarium.GetUniversalTime();
            bool closed = o.eccentricity < 1.0;
            return new JObj().Add("body", Places.Name(o.referenceBody)).Add("situation", v.situation.ToString())
                .Add("apoapsis_km", closed ? Round(o.ApA / 1000.0, 3) : null).Add("periapsis_km", Round(o.PeA / 1000.0, 3))
                .Add("sma_km", Round(o.semiMajorAxis / 1000.0, 3)).Add("ecc", Round(o.eccentricity, 5))
                .Add("inclination_deg", Round(o.inclination, 3)).Add("lan_deg", Round(o.LAN, 3)).Add("argpe_deg", Round(o.argumentOfPeriapsis, 3))
                .Add("true_anomaly_deg", Round(Norm360(o.TrueAnomalyAtUT(ut) * Deg), 2)).Add("altitude_km", Round(v.altitude / 1000.0, 3))
                .Add("orbital_speed", Round(o.getOrbitalVelocityAtUT(ut).magnitude, 1)).Add("period_s", closed ? Round(o.period, 1) : null);
        }

        static string OrbitWords(CelestialBody body, double sma, double ecc)
        {
            double ap = (sma * (1.0 + ecc) - body.Radius) / 1000.0, pe = (sma * (1.0 - ecc) - body.Radius) / 1000.0;
            return (Math.Abs(ap - pe) < Math.Max(1.0, 0.01 * ap) ? "a " + Km(pe) + " km orbit" : "a " + Km(ap) + " x " + Km(pe) + " km orbit") + " of " + Places.Spoken(body);
        }

        static string Km(double km) => km.ToString(Math.Abs(km) < 100 ? "0.#" : "0", CultureInfo.InvariantCulture);

        /// <summary>
        /// What a placement there is measured from: the ground (the terrain's formula), or the sea's surface where the sea covers it
        /// (on a body with seas the game's Set Position is called with asl, which does that); 0 on a body with no ground.
        /// </summary>
        static double Floor(CelestialBody body, double lat, double lon)
        {
            if (body.pqsController == null) return 0.0;
            double ground = body.TerrainAltitude(lat, lon, true);
            return body.ocean ? Math.Max(ground, 0.0) : ground;
        }

        /// <summary>The ground's slope at a spot (degrees), from four samples 15 m out, as the terrain command reads it.</summary>
        internal static double Slope(CelestialBody body, double lat, double lon)
        {
            if (body == null || body.pqsController == null) return double.NaN;
            double step = 15.0 / body.Radius * Deg;
            double north = body.TerrainAltitude(lat + step, lon, true), south = body.TerrainAltitude(lat - step, lon, true);
            double cosLat = Math.Max(0.05, Math.Cos(lat / Deg));
            double east = body.TerrainAltitude(lat, lon + step / cosLat, true), west = body.TerrainAltitude(lat, lon - step / cosLat, true);
            double gradient = Math.Sqrt(Math.Pow((north - south) / 30.0, 2) + Math.Pow((east - west) / 30.0, 2));
            return Math.Atan(gradient) * Deg;
        }

        /// <summary>How far the craft reaches from its centre of mass, any way round (its colliders' bounds), 1 to 100 m.</summary>
        static double Reach(Vessel v)
        {
            // FORK: cs67 (r4) R2 review -- a craft not loaded has no parts: its size from its stored parts (it counted as 1 m across)
            // FORK: R4-302 (r4) -- a craft not loaded now but measured loaded before keeps that measure (a craft does not change on
            // rails): a spawn checks its spot with the craft there loaded, and again once the flight is loaded on the new craft, when
            // that one is not; the stored parts' estimate read 8.3 m for a lander measured 4.8 m loaded, and refused a spot passed.
            if (v.parts == null || v.parts.Count == 0)
                return v.loaded || !loadedReach.TryGetValue(v.id, out double known) ? StoredReach(v.protoVessel) : known;
            double r = Reach(v.parts);
            loadedReach[v.id] = r;
            return r;
        }

        static readonly Dictionary<Guid, double> loadedReach = new Dictionary<Guid, double>();

        /// <summary>How far these parts reach from their centre of mass (the craft as it will be, drop_stages_to's parts left out), 1 to 100 m.</summary>
        static double Reach(List<Part> parts)
        {
            // (the centre of mass from the parts themselves: on rails the craft's own figure may be old)
            Vector3d sum = Vector3d.zero;
            double mass = 0.0;
            foreach (Part p in parts)
            {
                double m = Math.Max(1e-3, p.mass + p.GetResourceMass());
                sum += (Vector3d)p.transform.position * m;
                mass += m;
            }
            if (mass <= 0.0) return 1.0;
            Vector3d com = sum / mass;
            double reach = 1.0;
            foreach (Part p in parts)
                foreach (Collider col in p.GetComponentsInChildren<Collider>())
                {
                    if (col == null || !col.enabled || col.isTrigger) continue;
                    // FORK: R4-302 (r4) -- this part's own colliders only: parts built from a craft file hang under one another (the
                    // editor's tree), so a part's children are every part below it, the stages drop_stages_to leaves out included
                    if (col.GetComponentInParent<Part>() != p) continue;
                    Bounds b = col.bounds;
                    reach = Math.Max(reach, ((Vector3d)b.center - com).magnitude + b.extents.magnitude);
                }
            return Math.Min(reach, 100.0);
        }

        /// <summary>
        /// FORK: cs67 (r4) R2 review -- a craft not loaded: how far its stored parts reach (their places from the root part, each
        /// with its own shape's size from the part's prefab), from the root and from the middle of the parts, the larger; 1 to 100 m.
        /// </summary>
        static double StoredReach(ProtoVessel pv)
        {
            if (pv == null || pv.protoPartSnapshots == null || pv.protoPartSnapshots.Count == 0) return 1.0;
            Vector3 sum = Vector3.zero;
            foreach (ProtoPartSnapshot s in pv.protoPartSnapshots) sum += s.position;
            Vector3 mid = sum / pv.protoPartSnapshots.Count;
            double reach = 1.0;
            foreach (ProtoPartSnapshot s in pv.protoPartSnapshots)
            {
                double size = 1.25;
                if (s.partInfo != null && s.partInfo.partPrefab != null)
                {
                    Bounds b = PartGeometry.For(s.partInfo).Bounds;
                    size = b.center.magnitude + b.extents.magnitude;
                }
                reach = Math.Max(reach, Math.Max(s.position.magnitude, (s.position - mid).magnitude) + size);
            }
            return Math.Min(reach, 100.0);
        }

        /// <summary>The angle (degrees) between a part's axis (in its own terms) and the local vertical where the part is.</summary>
        internal static double Tilt(Part p, Vector3 axis)
        {
            if (p == null || p.vessel == null || p.vessel.mainBody == null) return double.NaN;
            Vector3d up = ((Vector3d)p.transform.position - p.vessel.mainBody.position).normalized;
            Vector3d now = ((Vector3d)p.transform.TransformDirection(axis)).normalized;
            return Math.Acos(OrbitMath.Clamp(Vector3d.Dot(up, now), -1.0, 1.0)) * Deg;
        }

        /// <summary>The settle watch's report: how the craft stood once it had been on the ground so long.</summary>
        internal static string SettleReport(Vessel v, string ship, double settleS, double touchSpeed, double tilt, double most, uint mission, int partsAtStart, bool moved,
            double aimSlope, double waitedS, bool stillMoving)
        {
            int left = 0, pieces = 0;
            foreach (Vessel one in FlightGlobals.VesselsLoaded)
            {
                if (one == null) continue;
                int n = 0;
                foreach (Part p in one.parts) if (p != null && p.missionID == mission) n++;
                if (n > 0) { left += n; pieces++; }
            }
            bool ground = v.situation == Vessel.Situations.LANDED || v.situation == Vessel.Situations.SPLASHED;
            bool upright = ground && !double.IsNaN(tilt) && tilt <= FellOverDeg;
            // FORK: cs67 (r4) R1.1 -- reported once the craft has stopped (or at the cap, said so); the slope at the spot aimed for as well
            var s = new StringBuilder("settle report for '" + ship + "', " + F(waitedS, 0) + " s after touchdown at " + F(touchSpeed, 1) + " m/s: ");
            s.Append(!ground ? "NOT on the ground (" + v.situation + ")" : upright ? "standing upright" : "FELL OVER");
            s.Append("; tilt from vertical " + F(tilt, 1) + " deg at the end, " + F(most, 1) + " deg at most");
            s.Append("; ground slope " + F(Slope(v.mainBody, v.latitude, v.longitude), 1) + " deg under it now, " + F(aimSlope, 1) + " deg at the spot aimed for");
            s.Append("; horizontal speed " + F(v.horizontalSrfSpeed, 2) + " m/s");
            if (stillMoving) s.Append(" (STILL MOVING " + F(v.srfSpeed, 2) + " m/s when the report was due: " + F(settleS, 0) + " s asked, " + F(waitedS - settleS, 0) + " s more waited for it to stop)");
            s.Append(left < partsAtStart ? "; " + (partsAtStart - left) + " of " + partsAtStart + " parts destroyed" : "; no part destroyed");
            if (pieces > 1) s.Append(", in " + pieces + " pieces (parts broke off)");
            if (moved) s.Append("; the game now flies '" + v.GetDisplayName() + "'");
            return s.ToString();
        }

        static object Round(double x, int digits) => double.IsNaN(x) || double.IsInfinity(x) ? null : (object)Math.Round(x, digits);
#if DEV
        /// <summary>Dev probe (R4-299): destroy the flown craft's root part ("die"), optionally on rails first ("rails"); says the state.</summary>
        public static string DevKillRoot(string how)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || v.rootPart == null) return "no craft";
            string before = v.GetDisplayName() + " packed=" + v.packed + " parts=" + v.parts.Count + " root=" + v.rootPart.partInfo.title;
            if ((how ?? "").Contains("rails")) v.GoOnRails();
            v.rootPart.Die();
            return before + " -> root Die() called; packed now " + v.packed;
        }

        static string DevOne(Vessel v) => v == null ? "null" : (object)v == null ? "destroyed-object" : "'" + v.GetDisplayName() + "' id " + v.persistentId + " packed=" + v.packed + " loaded=" + v.loaded
            + " root=" + (v.rootPart == null ? "NULL" : v.rootPart.partInfo.title + " mission " + v.rootPart.missionID) + " parts=" + v.parts.Count + " sit=" + v.situation + " alt=" + Math.Round(v.radarAltitude, 1);

        /// <summary>Dev probe (R4-299): the active craft, the autopilot's bound one, the craft near the active one.</summary>
        public static string DevActive(string unused)
        {
            var sb = new StringBuilder();
            Vessel a = FlightGlobals.ActiveVessel, b = Autopilot.I.Vessel;
            sb.Append("active: " + DevOne(a) + "\nbound: " + (ReferenceEquals(b, null) ? "none" : DevOne(b)) + " same=" + ReferenceEquals(a, b));
            sb.Append("\nprogram: " + (Autopilot.I.Program == null ? "none" : Autopilot.I.Program.Name + " phase " + Autopilot.I.Program.Phase + " done=" + Autopilot.I.Program.Done));
            if (a != null) foreach (Vessel o in FlightGlobals.Vessels) if (o != null && o != a && o.mainBody == a.mainBody && Vector3d.Distance(o.GetWorldPos3D(), a.GetWorldPos3D()) < 200) sb.Append("\nnear: " + DevOne(o));
            return sb.ToString();
        }
#endif
        static string F(double x, int digits) => double.IsNaN(x) ? "?" : Math.Round(x, digits).ToString(CultureInfo.InvariantCulture);
        static double Norm360(double d) { d %= 360.0; return d < 0 ? d + 360.0 : d; }
        static double Lon(double d) { d = (d + 180.0) % 360.0; if (d < 0) d += 360.0; return d - 180.0; }

        static string Span(double s)
        {
            if (s < 120) return F(s, 0) + " s";
            if (s < 7200) return F(s / 60.0, 1) + " min";
            // (game days: the home world's, 6 h on Kerbin)
            double day = GameSettings.KERBIN_TIME ? 21600.0 : 86400.0;
            return s < 2 * day ? F(s / 3600.0, 1) + " h" : F(s / day, 1) + " days (" + F(s / 3600.0, 0) + " h)";
        }
    }

    /// <summary>cs67: Simulation goes off once the game it was on for is left or joins a server (in Update, not while the panel is drawn).</summary>
    public sealed class SimulationWatch : MonoBehaviour
    {
        void Update()
        {
            try { SimulationApi.Watch(); }
            catch (Exception) { }
        }
    }

    /// <summary>
    /// cs67: after a landed placement, the craft watched (nothing is flown) until it has stood settle_s game seconds on the ground;
    /// then how it stood is the program's result, a flight event ("program simulation settle finished: settle report ..."), and
    /// ksp_wait until program_done ends with it. Its tilt is measured on the root part's axis that pointed straight up as the game
    /// set the craft down.
    /// </summary>
    sealed class SettleWatch : Pilot.Program
    {
        public override string Name => "simulation settle";
        const double LoweringLimitS = 240.0;   // (game seconds after the placement to touch down)
        // FORK: cs67 (r4) R1.1 -- after settle_s, the report waits until the craft has stopped (a falling or sliding craft), this long at most
        public const double StillMps = 0.1, StillCapS = 60.0;
        readonly Part refPart;
        readonly Vector3 axis;
        readonly double settleS, aimSlope;
        readonly uint mission;
        readonly int partsAtStart;
        readonly string ship;
        double touchUT = double.NaN, touchSpeed, most, tilt = double.NaN;
        bool moved;

        public SettleWatch(Vessel v, Part refPart, Vector3 axis, double settleS, double aimSlope, uint mission, int partsAtStart)
        {
            this.refPart = refPart;
            this.axis = axis;
            this.settleS = settleS;
            this.aimSlope = aimSlope;
            this.mission = mission;
            this.partsAtStart = partsAtStart;
            ship = v.GetDisplayName();
            Phase = "being lowered onto the ground";
        }

        /// <summary>FORK: R4-299 (r4) -- the watch ends, saying why, when the craft is gone or broke apart so that its tilt cannot be read.</summary>
        bool Gone(Vessel v)
        {
            // FORK: cs67 (r4) R2 test -- the craft watched destroyed, the game flying another: this watch ends (it carried on, shown as
            // engaged on the next craft launched from the pad: a destroyed craft reads as null, so the autopilot saw no change of craft)
            if (v == null || v.rootPart == null || v.rootPart.missionID != mission)
            {
                Fail("'" + ship + "' is no longer flown (destroyed, or the game flies " + (v != null ? "'" + v.GetDisplayName() + "'" : "no craft") + ")"
                    + (refPart == null ? "; it BROKE APART: its root part was destroyed" : "") + ": no settle report");
                return true;
            }
            // FORK: R4-299 (r4) -- the part the tilt is measured on (the root part when it was placed) destroyed: the craft broke apart.
            // A root part that dies leaves the game flying a husk of the craft (no parts, its dead root part still there, 13 m up and
            // SUB_ORBITAL in a test, and a forced spot 1.8 m from another lander alike): the watch said "being lowered" until its
            // 240 s, which AI Freeze's pauses had not let come after 9 minutes; the rest of the parts are other craft now
            if (refPart == null || v.parts.Count == 0 || !v.parts.Contains(refPart))
            {
                int here = 0, elsewhere = 0;
                var pieces = new List<string>();
                foreach (Vessel o in FlightGlobals.Vessels)
                {
                    if (o == null || !o.loaded) continue;
                    int n = 0;
                    foreach (Part p in o.parts) if (p != null && p.missionID == mission) n++;
                    if (n == 0) continue;
                    if (o == v) here = n;
                    else { elsewhere += n; if (pieces.Count < 4) pieces.Add("'" + o.GetDisplayName() + "' (" + n + (n == 1 ? " part" : " parts") + ")"); }
                }
                bool dead = refPart == null || refPart.vessel == null || !refPart.vessel.parts.Contains(refPart);
                Fail("'" + ship + "' BROKE APART " + (double.IsNaN(touchUT) ? "as it was set down" : "on the ground")
                    + ": its root part (the one its tilt is measured on) " + (dead ? "was destroyed" : "is in another piece, '" + refPart.vessel.GetDisplayName() + "'")
                    + "; of its " + partsAtStart + " parts " + here + " are in the craft flown now"
                    + (elsewhere > 0 ? ", " + elsewhere + " in " + string.Join(", ", pieces.ToArray()) + (pieces.Count < 4 ? "" : " and more") : "")
                    + ". No settle report. Spawn it anew (ksp_sim spawn) at a spot clear of other craft; allow_near only where the two cannot touch");
                return true;
            }
            return false;
        }

        public override void Tick(Autopilot ap, Vessel v)
        {
            if (Gone(v)) return;
            double ut = Planetarium.GetUniversalTime();
            tilt = SimulationApi.Tilt(refPart, axis);
            if (double.IsNaN(touchUT))
            {
                if (v.situation == Vessel.Situations.LANDED || v.situation == Vessel.Situations.SPLASHED)
                {
                    touchUT = ut;
                    touchSpeed = v.srfSpeed;
                    most = double.IsNaN(tilt) ? 0.0 : tilt;
                    Phase = "on the ground, settling";
                }
                else if (ut - StartedUT > LoweringLimitS)
                    Fail("'" + ship + "' was not on the ground " + LoweringLimitS + " s after it was placed (" + Math.Round(v.radarAltitude, 1) + " m above it, " + v.situation + ")");
                return;
            }
            if (!double.IsNaN(tilt)) most = Math.Max(most, tilt);
            double on = ut - touchUT;
            if (on < settleS) return;
            bool still = v.srfSpeed < StillMps;
            if (still || on >= settleS + StillCapS)
            {
                Finish(SimulationApi.SettleReport(v, ship, settleS, touchSpeed, tilt, most, mission, partsAtStart, moved, aimSlope, on, !still));
                return;
            }
            Phase = "settle time over, waiting for it to stop (" + Math.Round(v.srfSpeed, 2) + " m/s)";
        }

        public override JObj Detail()
        {
            var o = new JObj().Add("tilt_deg", double.IsNaN(tilt) ? null : (object)Math.Round(tilt, 1));
            if (double.IsNaN(touchUT)) return o.Add("touched_down", false);
            return o.Add("touched_down", true).Add("most_tilt_deg", Math.Round(most, 1))
                .Add("settle_left_s", Math.Round(Math.Max(0.0, settleS - (Planetarium.GetUniversalTime() - touchUT)), 1));
        }

        /// <summary>A part that broke off can leave the game flying another piece of the same craft: still watched.</summary>
        public override bool SurvivesVesselChange(Vessel now)
        {
            if (now == null || now.rootPart == null || now.rootPart.missionID != mission) return false;
            moved = true;
            return true;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-10 - 1.0.0: First version, change set cs67 Release 1 (r4): the Simulation switch
//                     (the panel, the title tag, the status and every reply; offline only,
//                     sandbox, science and sim- career games; the AI's own on where
//                     simulation.txt allows it), sim place (orbit, landed, in flight; the
//                     settle watch after a landed placement) and sim time (either way).
// 2026-12-10 - 1.1.0: cs67 R1.1 (r4), from the first offline test: the settle report waits
//                     until the craft has stopped (under 0.1 m/s, 60 s more at most, said
//                     so) and gives the slope at the spot aimed for too; time's seconds count
//                     from the jump, which is exact (jumped_s, and ran_on_s for the game's
//                     own seconds around it); a placement warns of engines in stages not
//                     fired yet (stages_warning).
// 2026-12-10 - 2.0.0: cs67 Release 2 (r4): place near another craft (where=near) and
//                     vessel= (another craft than the one flown, orbit and near); place's
//                     drop_stages_to and activate_engines; the actions stages, resources
//                     and state (SimulationCraft.cs); cheats (the game's CheatOptions, all
//                     off when Simulation goes off; shown in the panel, status, state and
//                     every reply); spawn and copy_from_server (SimulationSpawn.cs).
// 2026-12-10 - 2.0.1: Review fixes (r4): place checks the whole placement (orbit, landed,
//                     flight, near) before drop_stages_to takes parts off, with the craft's
//                     size once they are gone, and ends a settle watch first; the landed and
//                     flight checks are LandedAsked and FlightAsked (spawn uses them too);
//                     a craft not loaded gets its size from its stored parts (it counted as
//                     1 m across); near refuses an escape path before letting go.
// 2026-12-10 - 2.0.2: From the first offline test (r4): no stages_warning when nothing is
//                     left to drop (the craft's own engines); the settle watch ends when the
//                     craft it watches is no longer flown (it carried on to the next craft).
// 2026-12-11 - 2.0.3: R2.1 (r4): place where=landed and where=flight stand the craft up. The
//                     game's Set Position takes the control part's nose pitch ("inclination")
//                     and 0 was passed: every placed craft lay on its side, and the settle
//                     report (tilt from the attitude it was set in) still said upright; a
//                     lift-off swung it up through the ground. Now pitch (default 90; 0 to 90
//                     landed, -90 to 90 in flight) and the nose pitch measured after it.
// 2026-12-14 - 2.0.4: R4-302 (r4): a part's reach counts its own colliders only (parts built
//                     from a craft file hang under one another); near a craft on the ground,
//                     that craft is no longer let through the later ground checks; a craft
//                     not loaded keeps the reach it was measured at loaded.
//-------------------------------------------------------------------------------------/
