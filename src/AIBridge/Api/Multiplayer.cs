//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/Multiplayer.cs
// Version: 1.16.0
// Changed: 2026-12-10 12:02:05 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs27 (a check for LunaMultiplayer that stops what it does not support, such as
//   ksp_flight_save). LunaMultiplayer (LMP) keeps one universe on a server for every
//   player. Its own patches refuse the game's pause and quickload while connected,
//   allow a revert only of the craft launched in the flight, and check every time warp
//   against the server's settings. Its clock sync also sets the game's speed back to 1. The
//   bridge's own quickload, revert, pause and slow motion do not go through the menus LMP
//   patches, so LMP cannot stop them: a quickload by the bridge would put back an old local
//   copy of the shared universe. So the bridge asks first:
//     Connected   LMP is loaded and its client connected (LmpClient.MainSystem.NetworkState
//                 at Connected or past it, as LMP's own patches ask). Read by reflection:
//                 the bridge does not depend on LMP to build or to run.
//     Refusal     for a command and its params, null where allowed, or the AI's message:
//                 what is not supported, why, and what to do instead. Asked in
//                 BridgeHost.Begin (the AI's commands), and in SequenceApi for a flight
//                 plan's steps, when the plan starts and again before each step runs.
//     Status      the "multiplayer" part of the status command, where LMP is loaded.
//     Tick        each frame (RealtimeAi.Tick): a note in the panel when the connection
//                 begins or ends. AI Freeze is not held while connected (RealtimeAi.WhyNot).
//   Spectating: while the player watches a craft another player flies, the commands that fly
//   or change the ship are refused; reading, planning and switching to another craft are not.
//   Where LMP is loaded and its state cannot be read (a later LMP that renamed it), the
//   bridge counts it as connected, and says so: refusing a quickload is safer than
//   rewinding a shared universe.
//   cs67 (r4): Simulation mode (SimulationApi) is refused while connected, but for its status and
//   off, and goes off by itself as the game joins a server (Tick).
//   cs68 (r4): a launch with allow_gap is refused while connected: a craft with a part that
//   does not touch what it is attached to never goes to the server (PreflightApi, AttachCheck).
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>cs27: LunaMultiplayer seen, and the bridge's commands it does not support refused.</summary>
    public static partial class Multiplayer
    {
        const BindingFlags StaticPublic = BindingFlags.Public | BindingFlags.Static;
        const int ClientConnected = 2;       // (LmpCommon.Enums.ClientState.Connected; Running is 36)

        static bool looked;
        static Assembly lmp;
        static PropertyInfo networkState;
        static int frame = -1;
        static bool connected;
        static string state = "";
        static bool wasConnected;

        /// <summary>LunaMultiplayer's client is installed (its assembly loaded by the game).</summary>
        public static bool Loaded { get { Look(); return lmp != null; } }

        // FORK: cs62 -- LMP's assembly for WindowsApi
        /// <summary>LunaMultiplayer's client assembly, or null where it is not loaded.</summary>
        internal static Assembly LmpAssembly { get { Look(); return lmp; } }

        /// <summary>LunaMultiplayer's client is connected to a server (or loaded and its state cannot be read).</summary>
        public static bool Connected { get { Read(); return connected; } }

        static void Look()
        {
            if (looked) return;
            looked = true;
            try
            {
                // By the file's name or the assembly's own: the game renames la.name to a KSPAssembly attribute's
                // name, and LMP's is "LMP" ([assembly: KSPAssembly("LMP", 0, 30)]), so la.name is not "LmpClient".
                foreach (AssemblyLoader.LoadedAssembly la in AssemblyLoader.loadedAssemblies)
                    if (la != null && la.assembly != null && (la.dllName == "LmpClient" || la.assembly.GetName().Name == "LmpClient")) { lmp = la.assembly; break; }
                if (lmp == null) return;
                Type main = lmp.GetType("LmpClient.MainSystem");
                networkState = main != null ? main.GetProperty("NetworkState", StaticPublic) : null;
                if (networkState == null) BridgeHost.LogWarn("multiplayer: LunaMultiplayer is loaded but its NetworkState was not found; counted as connected");
            }
            catch (Exception ex) { BridgeHost.LogWarn("multiplayer: " + ex.Message); }
        }

        /// <summary>The connection, read once a frame.</summary>
        static void Read()
        {
            Look();
            if (lmp == null) { connected = false; state = ""; return; }
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (networkState == null) { connected = true; state = "unknown (counted as connected)"; return; }
            try
            {
                object v = networkState.GetValue(null, null);
                state = v != null ? v.ToString() : "unknown";
                connected = v != null && Convert.ToInt32(v) >= ClientConnected;
            }
            catch (Exception ex) { connected = true; state = "unknown (counted as connected): " + ex.Message; }
        }

        /// <summary>Each frame: the panel told when the connection begins or ends; the game's clock watched for jumps; the
        /// autopilot let go of a craft the player only watches.</summary>
        public static void Tick()
        {
            if (!Loaded) return;
            ForgetJoined();   // (cs35, MultiplayerConnect.cs: the joined server's name, once the connection is gone)
            AutoJoinTick();   // FORK: cs53 -- MultiplayerAutoJoin.cs (the master's game joins its server by itself)
            bool now = Connected, changed = now != wasConnected;
            if (changed)
            {
                wasConnected = now;
                lastUT = double.NaN;
                appliedSeen = -1;   // (cs41, MultiplayerForcedSync.cs: counted again from this connection)
                // FORK: cs67 (r4) -- Simulation mode goes off as the game joins a server (a join, the auto join, multiplayer_connect)
                if (now) SimulationApi.Joined();
                BridgeHost h = BridgeHost.Instance;
                if (h != null)
                    h.Note(now ? "multiplayer (LunaMultiplayer) connected: Realtime AI on; no quickload, quicksave, pause, slow motion or AI Freeze; revert only as LunaMultiplayer allows"
                               : "multiplayer (LunaMultiplayer) disconnected: every command allowed again");
            }
            if (!now) return;
            WatchClock();
            WatchForcedSync();   // (cs41, MultiplayerForcedSync.cs: lmp-cs16's forced sync told; the bridge's veto)
            WatchChat(changed);   // (cs33: the server's chat, MultiplayerServer.cs)
            // (spectating can begin with a program or hold running: the player's kerbal boards another player's craft, or
            // another player takes this craft's control. The refusals stop new commands only; the hook would go on steering.)
            if (Autopilot.Engaged && Spectating())
            {
                Autopilot.I.Release("watching a craft another player flies (LunaMultiplayer): only its pilot flies it", false);
                BridgeHost.Instance?.Note("multiplayer: the autopilot let go: this game now watches a craft another player flies");
            }
        }

        // ------------------------------------------------------------------ what is refused

        /// <summary>Why the command is not supported in multiplayer now, or null where it is (or not connected).</summary>
        public static string Refusal(string command, Args a)
        {
            if (string.IsNullOrEmpty(command) || !Connected) return null;
            if (a == null) a = new Args(null);
            // FORK: r2 A13 -- the server's incident hold (MultiplayerHold.cs)
            string held = HoldRefusal(command, a);
            if (held != null) return held;
            // FORK: cs45 R5 -- a spectator's game changes nothing (lmp-cs20; MultiplayerRole.cs)
            string watching = SpectatorRefusal(command, a);
            if (watching != null) return watching;
            // FORK: cs50 -- the server's warp gate (lmp-cs27): no warp in a no-warp window, under the hold, or while another player warps
            string gated = GateRefusal(command, a);
            if (gated != null) return gated;
            // FORK: R4-235 (r4) -- no leaving the flight, switching craft or quitting while a clock jump waits that would carry this craft
            // into the air or the ground on rails: LunaMultiplayer holds its forced sync only while the craft it reads (the active one, in
            // the flight scene) flies, and a join goes to the newest time
            if (command == "goto" || command == "switch_vessel" || command == "quit")
            {
                string trap = JumpTrapRefusal(command, a);
                if (trap != null) return trap;
            }
            if (FliesTheShip.Contains(command) && Spectating())
                return No("flying or changing a craft you are only watching (" + command + ")", "You are watching a craft another player flies (spectating): only its pilot flies it. Switch to a craft of your own (ksp_vessels, then switch_vessel), or wait until the other player has left it.");
            switch (command)
            {
                case "quickload":
                    return No("loading a saved flight (quickload)", "The server keeps one universe for every player. A quickload would put back an old local copy of it, so LunaMultiplayer has no quickload; its own F9 is refused too. Fly with care instead; a craft launched in this flight can be reverted (ksp_flight_save revert_to_launch).");
                case "quicksave":
                    return No("saving the flight (quicksave)", "A saved flight cannot be loaded again in multiplayer (no quickload), so none is saved. The server keeps the universe itself.");
                case "load_save":
                case "new_save":
                    return No("loading or starting another game", "While connected, the server's universe is the game. Leave the server first (LunaMultiplayer's own window: Disconnect), then load or start a game.");
                case "revert":
                    string why = RevertRefusal();
                    return why == null ? null : No("reverting the flight", why);
                case "pause":
                    if (!a.Bool("on", !FlightDriver.Pause)) return null;
                    return No("pausing the game", NoHold);
                case "time_control":
                    if (a.Has("pause") && a.Bool("pause", false)) return No("pausing the game", NoHold);
                    if (a.Has("speed") && a.Num("speed", 1) < 0.9999) return No("slow motion", NoHold);
                    return null;
                case "realtime_ai":
                    if (!a.Has("on") || a.Bool("on", true)) return null;
                    return No("switching Realtime AI off", "While connected, Realtime AI stays on: the game is never held for the AI (it came on by itself when the game joined the server). It can be switched off again after leaving the server.");
                case "auto_pause":
                    if (!(a.Has("on") || a.Has("rate") || a.Has("response_s") || a.Has("cap_s"))) return null;
                    if (!a.Bool("on", true) || a.Num("rate", 0) >= 0.9999) return null;
                    return No("AI Freeze (auto_pause)", NoHold);
                case "dev_timescale":
                    if (Math.Abs(a.Num("scale", 1) - 1) < 0.0001) return null;
                    return No("changing the game's speed", NoHold);
                case "set_time":
                    return No("setting the game's clock (set_time)", "LunaMultiplayer keeps each player's clock to the server's, and the bridge's clock jump has not been tried with it. Use ksp_warp: LunaMultiplayer allows time warp (it takes you ahead of the other players, into a later time of your own, until they catch up or you sync).");
                case "warp":
                    if (WarpMode() != 0) return null;
                    return No("time warp", "This server allows no time warp (its warp mode is None). Plan with the game's clock as it runs.");
                case "dev_set_orbit":
                case "dev_set_position":
                    if (AllowCheats()) return null;
                    return No("moving a craft by hand (a cheat)", "This server does not allow cheats.");
                // FORK: cs67 (r4) -- Simulation mode is for a game of one's own, offline: only its status and off while connected
                case "sim":
                    string act = (a.Str("action") ?? "status").Trim().ToLowerInvariant();
                    if (act == "status" || act == "off") return null;
                    return No("Simulation mode (ksp_sim " + act + ")", "It places craft and sets the clock by hand, which a shared universe cannot have: it is for a game of your own, offline. Leave the server first (ksp_multiplayer disconnect), then load a sandbox game.");
                // FORK: cs68 (r4) -- no craft with a part off what it is attached to goes to the server: allow_gap is for a game of one's own
                case "launch":
                    if (!a.Bool("allow_gap", false)) return null;
                    return No("allow_gap (launching a craft with parts that do not touch what they are attached to)", "A craft like that is always refused while connected, so that it never goes to the server: the game would join each such part across its gap as if by an invisible stiff arm. Launch without allow_gap; the pre-flight check (ksp_launch check_only, or the preflight in ksp_craft info) lists any part that is not attached, and the craft is built again with each part on its parent or a real part in between.");
            }
            return null;
        }

        /// <summary>FORK: R4-235 (r4) -- why leaving the flight, switching craft or quitting would let a waiting clock jump carry the active
        /// craft through the air or into the ground (a crewed capsule 164,859 s behind the newest time, its periapsis inside the air and
        /// inside the jump: LunaMultiplayer's forced sync is safe outside the flight scene and for another craft), or null.</summary>
        static string JumpTrapRefusal(string command, Args a)
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || Spectating()) return null;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH) return null;
            double behind = BehindByS();
            bool pending = ForcedSyncPending(out string _);
            if (!pending && !(behind > 60)) return null;
            double now = Planetarium.GetUniversalTime();
            double jump = double.IsNaN(behind) || behind <= 0 ? 1e6 : behind;
            string path = null;
            CelestialBody b = v.mainBody;
            if (v.situation == Vessel.Situations.FLYING) path = "it flies in " + AIBridge.Api.Places.Name(b) + "'s air";
            else
            {
                double entry = b.atmosphere && v.altitude > b.atmosphereDepth ? NavApi.AtmosphereEntryUT(v.orbit, now, now + jump + 60) : double.NaN;
                if (!double.IsNaN(entry)) path = "its path enters " + AIBridge.Api.Places.Name(b) + "'s air in " + Math.Round(entry - now) + " s, inside that jump";
                else
                {
                    double impact = Pilot.WarpWatch.ImpactUT(v.orbit, now, now + jump + 60, out double _, out double _, out double _);
                    if (!double.IsNaN(impact)) path = "its path meets the ground in " + Math.Round(impact - now) + " s, inside that jump";
                }
            }
            if (path == null) return null;
            string what = command == "goto" ? "leaving the flight (" + (a.Str("scene") ?? "another scene") + ")" : command == "switch_vessel" ? "switching to another craft" : "quitting the game";
            return "Not now: " + what + ". This game is " + (double.IsNaN(behind) ? "behind" : Math.Round(behind) + " s behind") + " the newest time, and LunaMultiplayer moves it forward"
                + " at the first safe moment; it holds that only while " + v.vesselName + " is flown here in the flight scene. Now " + path + ": outside the flight, with another craft"
                + " active, or after leaving and rejoining the server, the clock would jump forward and carry " + v.vesselName + " along its path on rails, through the air or into the ground."
                + " Bring it down first (landed or splashed, at rest), or raise its periapsis above the air, or warp this game forward to the event (ksp_warp: its own time moves, the craft with it); then go.";
        }

        /// <summary>The commands that fly or change the active craft: refused while spectating (reading, planning and switching are not).</summary>
        static readonly System.Collections.Generic.HashSet<string> FliesTheShip = new System.Collections.Generic.HashSet<string>
        {
            "control", "attitude", "autostage", "ascent", "execute_node", "land", "fly", "drive", "dock", "undock", "eva",
            "part_do", "part_set", "science_run", "science_reset", "science_restore", "science_transmit", "sequence_start", "recover", "warp",
            "rename_vessel", "resource_transfer", "resource_flow",
        };

        /// <summary>Connected, and watching a craft another player flies (LMP's VesselCommon.IsSpectating); false where it cannot be read.</summary>
        static bool Spectating()
        {
            try { return lmp != null && StaticValue(lmp.GetType("LmpClient.VesselUtilities.VesselCommon"), "IsSpectating") is bool s && s; }
            catch (Exception) { return false; }
        }

        // FORK: R4-200, R4-203 (r4) -- for the vessel summary and the leave paths
        /// <summary>Connected and watching a craft another player flies (spectating): the flown craft is not this game's.</summary>
        public static bool WatchingOther => Connected && Spectating();

        /// <summary>Why a pause, slow motion or AI Freeze cannot be had in multiplayer.</summary>
        public const string NoHold = "Other players share the universe's clock, so LunaMultiplayer refuses the game's pause, and its clock sync sets the game's speed back to normal. The game runs in real time while you think, as with Realtime AI on. For anything of more than a step or two, use ksp_flight_plan: the game runs its steps without waiting for you.";

        static string No(string what, string why) => "Not supported in multiplayer (LunaMultiplayer, connected to a server): " + what + ". " + why;

        /// <summary>LunaMultiplayer's own rule for a revert (its PauseMenu_DrawRevertOptions): only the craft launched in this flight, and not while watching another player's craft.</summary>
        static string RevertRefusal()
        {
            try
            {
                if (lmp == null) return "LunaMultiplayer's rule for a revert could not be read, so the revert is refused.";
                object revert = StaticValue(lmp.GetType("LmpClient.Systems.Revert.RevertSystem"), "Singleton");
                PropertyInfo startProp = revert != null ? revert.GetType().GetProperty("StartingVesselId") : null;
                object start = startProp != null ? startProp.GetValue(revert, null) : null;
                object spectating = StaticValue(lmp.GetType("LmpClient.VesselUtilities.VesselCommon"), "IsSpectating");
                if (!(start is Guid launched) || !(spectating is bool watching))
                    return "LunaMultiplayer's rule for a revert could not be read, so the revert is refused.";
                if (watching) return "You are watching a craft another player flies (spectating): only its pilot can revert it.";
                Vessel v = FlightGlobals.ActiveVessel;
                if (v == null || launched == Guid.Empty || v.id != launched)
                    return "LunaMultiplayer reverts only the craft launched in this flight, and only before switching to another one.";
                return null;
            }
            catch (Exception ex) { return "LunaMultiplayer's rule for a revert could not be read (" + ex.Message + "), so the revert is refused."; }
        }

        /// <summary>The server's warp mode: 0 None, 1 Subspace; 1 where it cannot be read (LunaMultiplayer then checks each warp itself).</summary>
        static int WarpMode()
        {
            object v = ServerSetting("WarpMode");
            try { return v != null ? Convert.ToInt32(v) : 1; } catch (Exception) { return 1; }
        }

        /// <summary>Whether the server allows cheats; false where it cannot be read.</summary>
        static bool AllowCheats() => ServerSetting("AllowCheats") is bool b && b;

        /// <summary>
        /// FORK: R4-43 (r4) -- the LMP server's crew respawn rule (GameplaySettings CrewRespawnSeconds, given to every game):
        /// -1 no respawn, 0 or more the seconds a lost kerbal stays missing; null when not connected, when the server sets
        /// none (the game's difficulty decides) or when LMP is older than the setting.
        /// </summary>
        public static int? CrewRespawnSeconds() => Connected && ServerSetting("CrewRespawnSeconds") is int s ? s : (int?)null;

        /// <summary>
        /// FORK: R4-300 (r4) -- on a LunaMultiplayer server, whether a place is inside its safety bubble (SafetyBubbleDistance round every
        /// launch site's spawn point): LMP loads no craft there but the one flown, so a part set down there stays unloaded (no deployed
        /// science, no pick-up) in every game. Null when not on a server, no bubble, or outside it; else the words, and the bubble's
        /// size, the distance and the nearest spawn point.
        /// </summary>
        public static string SafetyBubbleAt(CelestialBody body, Vector3d world, out double bubbleM, out double fromM, out double spLat, out double spLon)
        {
            bubbleM = fromM = spLat = spLon = double.NaN;
            if (!Connected || body == null) return null;
            object b = ServerSetting("SafetyBubbleDistance");
            if (b == null) return null;
            try { bubbleM = Convert.ToDouble(b, System.Globalization.CultureInfo.InvariantCulture); } catch (Exception) { return null; }
            if (!(bubbleM > 0)) return null;
            string site = global::AIBridge.Api.Places.NearestSpawnPoint(body, world, out fromM, out spLat, out spLon);
            if (site == null || fromM >= bubbleM) return null;
            return "inside LunaMultiplayer's safety bubble: " + Math.Round(fromM) + " m from the " + site + "'s spawn point, and this server's bubble reaches "
                + Math.Round(bubbleM) + " m; there the game loads no craft but the one flown";
        }

        static object ServerSetting(string name)
        {
            try
            {
                if (lmp == null) return null;
                object settings = StaticValue(lmp.GetType("LmpClient.Systems.SettingsSys.SettingsSystem"), "ServerSettings");
                PropertyInfo p = settings != null ? settings.GetType().GetProperty(name) : null;
                return p != null ? p.GetValue(settings, null) : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>A public static property's value, declared on the type or a base type (LMP's Singleton is on its generic System&lt;T&gt;).</summary>
        static object StaticValue(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                PropertyInfo p = t.GetProperty(name, StaticPublic | BindingFlags.DeclaredOnly);
                if (p != null) return p.GetValue(null, null);
            }
            return null;
        }

        /// <summary>A public static field's value (LMP keeps its events and its module store in fields), or null.</summary>
        static object StaticField(Type t, string name)
        {
            FieldInfo f = t != null ? t.GetField(name, StaticPublic) : null;
            return f != null ? f.GetValue(null) : null;
        }

        // ------------------------------------------------------------------ part buttons: the AI's presses relayed as a click is

        static int relayed;
        static bool relayFailTold;

        /// <summary>
        /// Just before the bridge presses a part's button (ksp_part_action, the Klaw's Arm and Release): under
        /// LunaMultiplayer, tell LMP as its own click hook does (Harmony/UIPartActionButton_OnClick: a prefix that fires
        /// PartModuleEvent.onPartModuleMethodCalling when the module's PartSync XML lists that method), so the other
        /// players' copies of the part do the same. Nothing when not connected, or for a button LMP does not relay.
        /// </summary>
        public static void PartButton(PartModule m, string method)
        {
            if (m == null || string.IsNullOrEmpty(method) || !Connected) return;
            try
            {
                IDictionary modules = StaticField(lmp.GetType("LmpClient.ModuleStore.FieldModuleStore"), "CustomizedModuleBehaviours") as IDictionary;
                if (modules == null || !modules.Contains(m.moduleName)) return;
                IDictionary methods = Prop(modules[m.moduleName], "CustomizedMethods") as IDictionary;
                if (methods == null || !methods.Contains(method)) return;
                var calling = StaticField(lmp.GetType("LmpClient.Events.PartModuleEvent"), "onPartModuleMethodCalling") as EventData<PartModule, string>;
                if (calling == null) return;
                calling.Fire(m, method);
                relayed++;
            }
            catch (Exception e)
            {
                if (!relayFailTold) { relayFailTold = true; Debug.LogWarning("[AIBridge] LunaMultiplayer part button relay: " + e.Message); }
            }
        }

        // ------------------------------------------------------------------ time: each player's subspace, the clock's jumps, the sync

        const double InStep = 1.0;            // (seconds: closer than this counts as the same time)
        static double lastUT = double.NaN, lastJumpS, lastJumpUT, quietUntil, warpSettledAt;
        static float lastWarpRate = 1f;
        static int jumps, jumpsUntold;
        // FORK: R4-12 (r4) -- a jump just after a scene load is the clock catching up on the load, counted apart
        const double AfterLoadS = 20;   // real seconds after a scene load (or a frame over a second) that a jump is its catch-up
        static double loadedAt = double.NegativeInfinity, lastLoadJumpS;
        static int loadJumps;
        static GameScenes watchedScene = GameScenes.LOADING;

        sealed class Place { public string Player; public int Subspace; public double AheadS; }

        /// <summary>LunaMultiplayer's WarpSystem (each player's subspace, the Sync button), or null.</summary>
        static object Warp()
        {
            try { return lmp != null ? StaticValue(lmp.GetType("LmpClient.Systems.Warp.WarpSystem"), "Singleton") : null; }
            catch (Exception) { return null; }
        }

        static object Prop(object o, string name)
        {
            PropertyInfo p = o != null ? o.GetType().GetProperty(name) : null;
            return p != null ? p.GetValue(o, null) : null;
        }

        // FORK: cs40 -- sec. 5: no repair on a craft another player controls
        /// <summary>The player holding a craft's Control lock, when it is another player; null when not connected, when
        /// nobody or this game holds it, or when LMP's locks cannot be read.</summary>
        public static string ControlHeldByOther(Vessel v) => v == null ? null : ControlHeldByOther(v.id);

        /// <summary>FORK: R4-244 (r4) -- the same by the craft's id (a craft not loaded in this scene: the editor's launch site).</summary>
        public static string ControlHeldByOther(Guid id)
        {
            if (id == Guid.Empty || !Connected) return null;
            try
            {
                object query = StaticValue(lmp.GetType("LmpClient.Systems.Lock.LockSystem"), "LockQuery");
                MethodInfo owner = query != null ? query.GetType().GetMethod("GetControlLockOwner", new[] { typeof(Guid) }) : null;
                string who = owner != null ? owner.Invoke(query, new object[] { id }) as string : null;
                if (string.IsNullOrEmpty(who) || who == MyName()) return null;
                return who;
            }
            catch (Exception) { return null; }
        }

        // FORK: cs42 -- a craft's owner in ksp_universe
        /// <summary>The player holding a craft's Control lock (this game's player too), or null when none or not connected.</summary>
        public static string ControlOwner(Vessel v)
        {
            if (v == null || !Connected) return null;
            try
            {
                object query = StaticValue(lmp.GetType("LmpClient.Systems.Lock.LockSystem"), "LockQuery");
                MethodInfo owner = query != null ? query.GetType().GetMethod("GetControlLockOwner", new[] { typeof(Guid) }) : null;
                string who = owner != null ? owner.Invoke(query, new object[] { v.id }) as string : null;
                return string.IsNullOrEmpty(who) ? null : who;
            }
            catch (Exception) { return null; }
        }

        /// <summary>This game's player name on the server, or null.</summary>
        static string MyName()
        {
            try { return Prop(StaticValue(lmp.GetType("LmpClient.Systems.SettingsSys.SettingsSystem"), "CurrentSettings"), "PlayerName") as string; }
            catch (Exception) { return null; }
        }

        /// <summary>The other players, each with its subspace and how far it is ahead of this game's (negative: behind; NaN: not known).</summary>
        static List<Place> Places(object warp, out int mine)
        {
            var list = new List<Place>();
            mine = Prop(warp, "CurrentSubspace") is int c ? c : int.MinValue;
            string me = MyName();
            MethodInfo diff = warp.GetType().GetMethod("GetTimeDifferenceWithGivenSubspace", new[] { typeof(int) });
            if (Prop(warp, "ClientSubspaceList") is IDictionary players)
                foreach (DictionaryEntry e in players)
                {
                    string name = e.Key as string;
                    if (name == null || name == me) continue;
                    int sub = Convert.ToInt32(e.Value);
                    double ahead = double.NaN;
                    try
                    {
                        if (sub == mine) ahead = 0;
                        else if (diff != null && sub != -1)
                        {
                            double d = Convert.ToDouble(diff.Invoke(warp, new object[] { sub }));
                            if (d != double.MaxValue) ahead = d;
                        }
                    }
                    catch (Exception) { }
                    list.Add(new Place { Player = name, Subspace = sub, AheadS = ahead });
                }
            return list;
        }

        /// <summary>FORK: cs72 (r4) -- how far this game is behind the player furthest ahead (0 in step, NaN when not connected or not known).</summary>
        public static double BehindByS()
        {
            if (!Connected) return double.NaN;
            try
            {
                object warp = Warp();
                if (warp == null) return double.NaN;
                List<Place> places = Places(warp, out int mine);
                if (mine == int.MinValue) return double.NaN;
                double most = 0;
                foreach (Place p in places) if (!double.IsNaN(p.AheadS) && p.AheadS > InStep && p.AheadS > most) most = p.AheadS;
                return most;
            }
            catch (Exception) { return double.NaN; }
        }

        /// <summary>Each player's place in time, for status and the multiplayer command.</summary>
        static JObj TimeStatus()
        {
            object warp = Warp();
            if (warp == null) return null;
            List<Place> places = Places(warp, out int mine);
            // FORK: cs50 (1.9.1) -- not yet placed in time (a join still loading: LMP's subspace is int.MinValue and the clock
            //   near 0): no times and no sync advice, which would read as a huge gap (a test rejoin, 2026-12-07)
            if (mine == int.MinValue)
                return new JObj().Add("you", MyName()).Add("subspace", "joining")
                    .Add("joining", "LunaMultiplayer is still placing this game in time (the join is loading). The players' times, and whether this game is behind, come once it is placed, in a few seconds; don't sync or connect again meanwhile.");
            var others = new List<object>();
            Place ahead = null;
            bool anyBehind = false;
            foreach (Place p in places)
            {
                bool known = !double.IsNaN(p.AheadS);
                var o = new JObj().Add("player", p.Player).Add("subspace", p.Subspace == -1 ? (object)"warping" : p.Subspace);
                if (known) o.Add("ahead_s", Math.Round(p.AheadS, 1));
                o.Add("where", !known ? "not known" : p.AheadS > InStep ? "ahead of you" : p.AheadS < -InStep ? "behind you" : "in step with you");
                others.Add(o);
                if (known && p.AheadS > InStep && (ahead == null || p.AheadS > ahead.AheadS)) ahead = p;
                if (known && p.AheadS < -InStep) anyBehind = true;
            }
            var t = new JObj().Add("you", MyName()).Add("subspace", mine == -1 ? (object)"warping" : mine).Add("players", others);
            if (Prop(warp, "WaitingSubspaceIdFromServer") is bool w && w) t.Add("waiting_for_server", true);
            if (ahead != null)
                t.Add("behind_by_s", Math.Round(ahead.AheadS, 1))
                 .Add("sync", "You are " + Math.Round(ahead.AheadS) + " s behind " + ahead.Player + ": their changes to craft (new parts, docks, undocks, resources) reach you only once your clock passes theirs, which waiting never does; removals and positions come at once. Don't fly, dock to or transfer on a craft they changed until you have synced: your old copy would replace theirs on the server. ksp_multiplayer sync (player " + ahead.Player + ") jumps your clock ahead to theirs; agree it with them first, and only with no program, plan or burn running.");
            else if (anyBehind)
                t.Add("sync", "Another player is behind you. A sync only goes forward, so they sync to you (ask them).");
            if (jumps > 0) t.Add("clock_jumps", new JObj().Add("count", jumps).Add("last_s", Math.Round(lastJumpS, 1)).Add("last_ut", Math.Round(lastJumpUT))
                .Add("why", "LunaMultiplayer sets this game's clock when it falls 3.5 s behind the server (a low frame rate), taking the craft off its physics for a moment; a jump of minutes is a sync."));
            if (loadJumps > 0) t.Add("clock_catch_ups_after_load", new JObj().Add("count", loadJumps).Add("last_s", Math.Round(lastLoadJumpS, 1))
                .Add("why", "The game's clock stands still while a scene loads and the server's runs on, so LunaMultiplayer moves it forward just after (a launch, a recovery, a join). Not a fault; not in clock_jumps."));
            return t;
        }

        /// <summary>Each frame, connected: a jump of the game's clock counted, and told (the first, every jump of 30 s or more, then a
        /// summary at most once a minute).</summary>
        static void WatchClock()
        {
            double real = UnityEngine.Time.realtimeSinceStartup;
            // (R4-12: a scene load, the game's clock away, or a frame over a second each start the catch-up window)
            if (HighLogic.LoadedScene != watchedScene || UnityEngine.Time.unscaledDeltaTime > 1f) { watchedScene = HighLogic.LoadedScene; loadedAt = real; }
            if (Planetarium.fetch == null) { lastUT = double.NaN; loadedAt = real; return; }
            double ut = Planetarium.GetUniversalTime();
            float rate = TimeWarp.fetch != null ? TimeWarp.CurrentRate : 1f;
            // (F41: a time warp's last frames still step the clock by seconds after the rate reads 1 again; test flight
            // 007 had one counted as a LunaMultiplayer jump of +4 s. Not counted until half a second after any warp.)
            if (rate > 1.01f || lastWarpRate > 1.01f) warpSettledAt = real + 0.5;
            lastWarpRate = rate;
            double was = lastUT;
            lastUT = ut;
            if (double.IsNaN(was) || rate > 1.01f || real < warpSettledAt) return;
            double jump = (ut - was) - UnityEngine.Time.deltaTime;
            if (Math.Abs(jump) < 2.0) return;
            if (jump > 0 && jump < 30 && real - loadedAt < AfterLoadS)
            {
                // FORK: R4-12 (r4) -- not a flight event: the AI caused the load, and an event would end its ksp_wait
                loadJumps++;
                lastLoadJumpS = jump;
                BridgeHost.Log("multiplayer: the game's clock caught up +" + Math.Round(jump, 1) + " s after a scene load (LunaMultiplayer's time sync)");
                return;
            }
            jumps++;
            lastJumpS = jump;
            lastJumpUT = ut;
            bool big = Math.Abs(jump) >= 30;
            // FORK: cs41 -- a forced sync's jump is told by Told, with what it broke
            if (big && ForcedSyncJustApplied()) return;
            if (!big && jumps > 1 && real < quietUntil) { jumpsUntold++; return; }
            string line = big
                ? "the game's clock jumped " + (jump > 0 ? "+" : "") + Math.Round(jump) + " s (a LunaMultiplayer sync to another player's time)"
                : "the game's clock jumped " + (jump > 0 ? "+" : "") + Math.Round(jump, 1) + " s (LunaMultiplayer's time sync: this game had fallen behind the server, often a low frame rate; the craft was off its physics for a moment)"
                  + (jumpsUntold > 0 ? "; " + jumpsUntold + " more such jump" + (jumpsUntold == 1 ? "" : "s") + " in the last minute" : "");
            jumpsUntold = 0;
            quietUntil = real + 60;
            Autopilot.I?.Log.Add(line);   // (the panel shows it from the flight log; a panel note too printed it twice)
            if (big || jumps == 1) BridgeHost.Instance?.Note("multiplayer: " + line, false);
        }

        /// <summary>Why a jump in time is not safe now, or null. Stricter than LunaMultiplayer's own check, which allows one in the air.</summary>
        static string UnsafeToJump()
        {
            if (Spectating()) return "you are watching a craft another player flies (spectating).";
            if (SequenceApi.Running) return "a flight plan is running, and its steps would see the clock jump.";
            if (Autopilot.I != null && Autopilot.I.Program != null) return "an autopilot program is running (" + Autopilot.I.Program.Name + "), and it would see the clock jump.";
            if (HighLogic.LoadedScene != GameScenes.FLIGHT) return null;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return null;
            if (FlightInputHandler.state != null && FlightInputHandler.state.mainThrottle > 0.001f) return "the throttle is open: a jump would cut the burn short. Set it to 0 first.";
            switch (v.situation)
            {
                case Vessel.Situations.FLYING: return "the craft is in the air, and a jump moves it along its path without its physics.";
                case Vessel.Situations.SUB_ORBITAL: return "the craft is on a suborbital path, and a jump could put it into the air or the ground.";
                case Vessel.Situations.ESCAPING: return "the craft is leaving this world's sphere of influence.";
            }
            if (v.situation == Vessel.Situations.ORBITING && v.mainBody != null && v.mainBody.atmosphere && v.orbit != null && v.orbit.PeA < v.mainBody.atmosphereDepth)
                return "the orbit dips into the atmosphere (periapsis " + Math.Round(v.orbit.PeA / 1000.0, 1) + " km), and a jump would skip the drag.";
            return null;
        }

        /// <summary>LunaMultiplayer's Sync button: this game's clock forward to another player's time.</summary>
        static JObj Sync(Args a)
        {
            if (!Connected) throw new ApiException("Not connected to a LunaMultiplayer server.");
            object warp = Warp();
            if (warp == null) throw new ApiException("LunaMultiplayer's time sync could not be read.");
            List<Place> places = Places(warp, out int mine);
            if (mine == -1) throw new ApiException("This game is in time warp: stop the warp first, then sync.");
            if (mine == int.MinValue) throw new ApiException("This game is still joining (LunaMultiplayer has not placed it in time yet): wait a few seconds, then check status before any sync."); // FORK: cs50 (1.9.1)
            if (Prop(warp, "WaitingSubspaceIdFromServer") is bool w && w) throw new ApiException("LunaMultiplayer is still waiting for the server after a warp; try again in a few seconds.");
            string who = a.Str("player", null);
            Place target = null;
            var names = new List<string>();
            foreach (Place p in places)
            {
                names.Add(p.Player);
                if (who != null) { if (string.Equals(p.Player, who, StringComparison.OrdinalIgnoreCase)) target = p; }
                else if (!double.IsNaN(p.AheadS) && (target == null || p.AheadS > target.AheadS)) target = p;
            }
            if (target == null)
                throw new ApiException(who != null ? "No player called '" + who + "' on the server (" + (names.Count > 0 ? "players: " + string.Join(", ", names.ToArray()) : "no other player") + ")." : "No other player on the server whose time is known.");
            if (double.IsNaN(target.AheadS)) throw new ApiException(target.Player + "'s time is not known (they may be warping); try again shortly.");
            if (target.AheadS <= InStep)
                throw new ApiException(target.AheadS < -InStep ? target.Player + " is " + Math.Round(-target.AheadS) + " s behind you. A sync only goes forward, so " + target.Player + " syncs to you (ask them)." : "Already in step with " + target.Player + ".");
            string why = UnsafeToJump();
            if (why != null) throw new ApiException("Not now: " + why + " (The jump would be " + Math.Round(target.AheadS) + " s.)");
            MethodInfo sync = warp.GetType().GetMethod("SyncToSubspace", new[] { typeof(int) });
            if (sync == null) throw new ApiException("LunaMultiplayer's sync could not be found.");
            double before = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0;
            sync.Invoke(warp, new object[] { target.Subspace });
            if (!(Prop(warp, "CurrentSubspace") is int now) || now != target.Subspace)
            {
                // FORK: R4-240 (r4) -- LunaMultiplayer's own reason when it is another craft's path (R4-235: a crewed craft the jump would
                // carry into the air or the ground); the test-14 J4 refusal read only the old general words
                string other = OtherCraftWhy(target.AheadS);
                throw new ApiException(other != null
                    ? "LunaMultiplayer refused the sync (" + Math.Round(target.AheadS) + " s forward): " + other + "."
                    : "LunaMultiplayer refused the sync (its own check: not while spectating, nor on a path too low or leaving the world).");
            }
            lastUT = double.NaN;   // (this jump is the AI's own, not counted as LunaMultiplayer's)
            string line = "synced with " + target.Player + ": the clock jumps " + Math.Round(target.AheadS) + " s ahead (LunaMultiplayer subspace " + target.Subspace + ")";
            Autopilot.I?.Log.Add(line);   // (shown in the panel from the flight log)
            BridgeHost.Instance?.Note("multiplayer: " + line, false);
            return new JObj().Add("synced", true).Add("with", target.Player).Add("jump_s", Math.Round(target.AheadS, 1)).Add("subspace", target.Subspace).Add("ut_before", Math.Round(before, 1));
        }

        /// <summary>The multiplayer command (ksp_multiplayer).</summary>
        public static void Register(BridgeHost h)
        {
            Rpc.Sync("multiplayer", "LunaMultiplayer, when this game is connected to a server: params {action: \"status\" (default) | \"sync\" | \"chat\" | \"say\" | \"stay\" | \"turn\" | \"done\" | \"alarm\" | \"pause_warp\" | \"resume_warp\" | \"parts\" | \"servers\", minutes and reason (stay: a no-warp window for this player, minutes any length or \"open\"; off=true ends it), player: a player's name (sync: whose time to come to; the player furthest ahead when left out), text and to (say: all, the default, or server), last (chat: how many lines, default 20), parts (parts: names or titles; default the craft in the editor or the craft flown)}. status: the server (its name, LunaMultiplayer's version, game mode, mod control), the players online with their craft, each player's place in time (subspace, ahead_s), whether this game is behind and by how much, and the clock jumps LunaMultiplayer made. sync: LunaMultiplayer's Sync button, forward only; refused while spectating, in the air, on a suborbital path or one that dips into the atmosphere, with the throttle open, or while a program or flight plan runs. chat: the server chat's last lines. say: a line in the server chat for every player (or for the server's console only), one every 2 s at most. stay: asks the server for a no-warp window (LMP's /stay): nobody else warps until it ends (its owner may: R4-126), for a docking, a landing or any precise moment; status's warp_gate shows the windows, the player warping, the warp turn and its queue, and why no warp may start (this_game_not_because: for this game). turn: asks for the warp turn (LMP's /warp turn, a server with lmp-cs41): one player warps at a time, in turns of 5 minutes of real time; given at once when nobody holds it, else this game is queued; it ends after 3 minutes without a warp, but not while a program, flight plan or wait runs here. done: ends this game's turn, or leaves the queue. alarm: the shared alarms (a server with lmp-cs41 phase 2): alone, the list (and the server's answer to this game's last set or remove: server_said); ut (game time) or in_s (seconds from this game's time) with name sets one (LMP's /alarm): every warp, this game's too, stops 60 s before it and none starts inside those 60 s; off=true with name (or \"all\") removes this game's own. pause_warp (reason): stops the warp under way for everyone, the warper too, for up to 5 minutes (LMP's /warp pause); resume_warp ends this game's pause (/warp go). ksp_warp asks for a turn by itself when another player holds it. parts: whether the server's mod control is on, and the parts it would refuse. servers: the servers saved in LunaMultiplayer's window, by name (joining and leaving: multiplayer_connect).", a =>
            {
                if (!Loaded) throw new ApiException("LunaMultiplayer is not installed in this game.");
                string action = a.Str("action", "status");
                if (action == "sync") return Sync(a);
                // (cs33: the server's chat and parts, MultiplayerServer.cs)
                if (action == "chat") return ChatRead(a);
                if (action == "say") return Say(a);
                if (action == "stay") return Stay(a);   // (cs50: MultiplayerHold.cs)
                if (action == "turn" || action == "done") return WarpTurn(a, action == "done");   // FORK: cs70 (r4) -- the warp turn (LMP lmp-cs41)
                if (action == "alarm") return AlarmCmd(a);   // FORK: cs70 (r4) phase 2 -- the shared alarms (LMP lmp-cs41 phase 2a)
                if (action == "pause_warp" || action == "resume_warp") return PauseWarp(a, action == "resume_warp");   // FORK: cs70 (r4) R12
                if (action == "parts") return Parts(a);
                // (cs35: the saved servers; joining and leaving are multiplayer_connect, MultiplayerConnect.cs)
                if (action == "servers") return Servers();
                if (action != "status") throw new ApiException("Unknown action '" + action + "': use status, sync, chat, say, stay, turn, done, alarm, pause_warp, resume_warp, parts or servers.");
                return Status() ?? new JObj();
            });
            RegisterConnect();
        }

        // ------------------------------------------------------------------ status

        /// <summary>The status command's "multiplayer" part, or null where LunaMultiplayer is not installed.</summary>
        public static JObj Status() => Status(true);

        // FORK: R4-46 (r4) -- ksp_status gives the connected game's multiplayer block as one line and what needs acting on
        //   (chat waiting, a hold, a forced sync, spectating) unless all=true: the whole block was ~1,500 characters a call.
        /// <summary>The multiplayer block: whole (full), or a summary line with what needs acting on.</summary>
        public static JObj Status(bool full)
        {
            JObj o = FullStatus();
            return full || o == null || !Connected ? o : Lean(o);
        }

        static JObj Lean(JObj all)
        {
            var server = all["server"] as JObj;
            var others = new List<string>();
            if (all["players_online"] is List<object> online)
                foreach (object p in online)
                    if (p is JObj j && !(j["you"] is bool y && y))
                        others.Add(j["player"] + (j["craft"] is string craft ? " (" + craft + ")" : j["doing"] is string doing ? " (" + doing + ")" : ""));
            var time = all["time"] as JObj;
            string when = time == null ? "not known"
                : time["joining"] != null ? "joining (being placed in time)"
                : time["behind_by_s"] is double behind ? "BEHIND by " + behind + " s (sync before touching a craft another player changed)"
                : time["sync"] != null ? "another player is behind you" : "in step";
            // FORK: cs72 (r4) -- a forced sync ordered and waiting, and why
            if (ForcedSyncPending(out string syncBecause)) when += "; SYNC PENDING" + (syncBecause != null ? " (waits: " + syncBecause + ")" : "") + ", applied at the next safe moment (a powered start lets it in first)";
            int jumpCount = time?["clock_jumps"] is JObj cj && cj["count"] is int n ? n : 0;
            string line = "LunaMultiplayer server " + (server?["name"] ?? "?") + ": "
                + (others.Count == 0 ? "no other player online" : others.Count + " other" + (others.Count == 1 ? "" : "s") + " online: " + string.Join(", ", others.ToArray()))
                + "; time: " + when + "; clock jumps: " + jumpCount
                + (WarpMode() == 0 ? "; no time warp" : "")
                + (CrewRespawnSeconds() is int rule ? "; crew respawn: " + (rule == -1 ? "off (a lost kerbal is dead)" : rule + " s") : "") + ".";  // FORK: R4-43 (r4)
            var o = new JObj().Add("connected", true).Add("summary", line);
            foreach (string key in new[] { "server_chat_waiting", "forced_sync", "hold", "warp_request" })
                if (all[key] != null) o.Add(key, all[key]);
            if (all["spectating"] is bool watching && watching) o.Add("spectating", true);
            if (all["role"] is string role && role != "full") o.Add("role", role);
            if (server?["version_warning"] is string versionWarning) o.Add("version_warning", versionWarning); // FORK: R4-30 (r4)
            return o.Add("more", "ksp_multiplayer status (players, time, warp gate), ksp_status all=true (everything)");
        }

        /// <summary>
        /// R4-128: KSP numbers each launch (Game.launchID, on every part of the new craft); a contract that wants a new craft
        /// stores the number when accepted and counts only parts with it or a higher one. LunaMultiplayer started the counter at
        /// 1 at each join and each game counted on its own, so a new craft could not complete such a goal. launch_id_now is the
        /// counter, max_part_launch_id the highest on a part of any craft here, max_contract_launch_id the highest a goal of an
        /// offered or active contract stored; the fork's client keeps the first above the other two.
        /// </summary>
        static JObj LaunchIds()
        {
            try
            {
                if (HighLogic.CurrentGame == null) return null;
                ulong now = HighLogic.CurrentGame.launchID, part = 0, contract = 0;
                foreach (Vessel v in FlightGlobals.Vessels)
                {
                    if (v == null) continue;
                    if (v.loaded) { foreach (Part p in v.parts) if (p != null && p.launchID > part) part = p.launchID; }
                    else if (v.protoVessel != null) foreach (ProtoPartSnapshot pp in v.protoVessel.protoPartSnapshots) if (pp != null && pp.launchID > part) part = pp.launchID;
                }
                if (Contracts.ContractSystem.Instance != null)
                    foreach (Contracts.Contract c in Contracts.ContractSystem.Instance.Contracts)
                    {
                        if (c == null || (c.ContractState != Contracts.Contract.State.Active && c.ContractState != Contracts.Contract.State.Offered)) continue;
                        foreach (Contracts.ContractParameter cp in c.AllParameters)
                        {
                            FieldInfo f = null;
                            for (Type t = cp?.GetType(); t != null && f == null; t = t.BaseType)
                                f = t.GetField("launchID", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                            object value = f?.GetValue(cp);
                            if (value == null) continue;
                            try { ulong n = Convert.ToUInt64(value); if (n > contract && n < uint.MaxValue) contract = n; } catch (Exception) { }
                        }
                    }
                bool fine = now > part && now > contract;
                return new JObj().Add("launch_id_now", now).Add("max_part_launch_id", part).Add("max_contract_launch_id", contract)
                    .Add("note", fine ? "a craft launched next carries a higher launch number than any part or contract here: it counts for a contract that wants a new craft"
                                      : "the counter is not above every launch number here: a craft launched now may not count for a contract that wants a new craft (the fork's client raises it within 2 s; read again)");
            }
            catch (Exception e) { return new JObj().Add("error", e.Message); }
        }

        static JObj FullStatus()
        {
            if (!Loaded) return null;
            var o = new JObj().Add("mod", "LunaMultiplayer").Add("connected", Connected).Add("state", state);
            if (!Connected)
            {
                // (cs35: the connection in a word and the saved servers' names, so an AI at the main menu knows it can join)
                o.Add("connection", ConnectionWord(StateNumber())).Add("servers", ServerNames());
                return o;
            }
            // (cs33: which server, LunaMultiplayer's version, who is online, and a line saying it plainly, MultiplayerServer.cs)
            JObj server = null;
            List<object> online = null;
            try { server = ServerInfo(); online = PlayersOnline(); } catch (Exception ex) { BridgeHost.LogWarn("multiplayer server: " + ex.Message); }
            if (server != null && online != null) o.Add("note", Note(server, online));
            if (server != null) o.Add("server", server);
            if (online != null) o.Add("players_online", online);
            if (ChatWaiting > 0) o.Add("server_chat_waiting", ChatWaiting);
            object spectating = null;
            try { spectating = StaticValue(lmp.GetType("LmpClient.VesselUtilities.VesselCommon"), "IsSpectating"); } catch (Exception) { }
            o.Add("time_warp", WarpMode() == 0 ? "none (the server allows no time warp)" : "subspace (a warp takes you ahead of the other players until they catch up)")
             .Add("cheats", AllowCheats());
            if (spectating is bool s) o.Add("spectating", s);
            JObj time = null;
            try { time = TimeStatus(); } catch (Exception ex) { BridgeHost.LogWarn("multiplayer: " + ex.Message); }
            if (time != null) o.Add("time", time);
            // FORK: cs41 -- lmp-cs16's forced sync: waiting, why, the last
            JObj forced = ForcedSyncStatus();
            if (forced != null) o.Add("forced_sync", forced);
            // FORK: r2 A13 -- the server's incident hold
            JObj hold = HoldStatus();
            if (hold != null) o.Add("hold", hold);
            // FORK: cs45 R4 -- this game's role (lmp-cs20): full or spectator
            string role = Role();
            if (role != null) o.Add("role", role);
            o.Add("auto_join", AutoJoinState); // FORK: cs53 -- the server this game joins by itself (PluginData/auto_join.txt), or off; R4-33: or paused (left by hand)
            // FORK: cs49 -- the time keeper's warp request (lmp-cs26)
            JObj warpReq = WarpRequestStatus();
            if (warpReq != null) o.Add("warp_request", warpReq);
            // FORK: cs50 -- the server's warp gate (lmp-cs27)
            JObj gate = WarpGateStatus();
            if (gate != null) o.Add("warp_gate", gate);
            // FORK: R4-128 (r4) -- the game's launch counter against the launch numbers it knows of
            JObj launchIds = LaunchIds();
            if (launchIds != null) o.Add("launch_ids", launchIds);
            o.Add("not_supported", "quickload and quicksave, loading or starting another game, pause, slow motion, AI Freeze (the game runs in real time while you think), set_time"
                + (WarpMode() == 0 ? ", time warp" : "") + "; a revert only of the craft launched in this flight, before switching to another"
                + "; while spectating (watching another player's craft), flying or changing it");
            return o;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-03 - 1.0.0: First version, change set cs27 (a check for LunaMultiplayer that stops
//                     what it does not support, such as ksp_flight_save):
//                     LunaMultiplayer seen by reflection; quickload, quicksave, another game,
//                     pause, slow motion, AI Freeze and set_time refused while connected;
//                     a revert as LunaMultiplayer allows it; warp and cheats as the server
//                     allows them; the status command's "multiplayer".
// 2026-12-03 - 1.1.0: Spectating: the commands that fly or change the craft refused while the
//                     player watches another player's.
// 2026-12-03 - 1.1.1: LMP never seen in the game (the first test flight on the trial server: no
//                     "multiplayer" in status while connected). The game sets a loaded
//                     assembly's name from its KSPAssembly attribute, and LMP's is "LMP",
//                     so the match on la.name "LmpClient" failed; now the file's name (dllName)
//                     or the assembly's own name.
// 2026-12-03 - 1.2.0: Realtime AI on by itself while connected (RealtimeAi.cs 1.7.0; after the
//                     first two-player flight); realtime_ai on:false refused while connected;
//                     the connect note says so.
// 2026-12-03 - 1.3.0: Time (LunaMultiplayer's sync button, so two AIs can agree to sync; the
//                     log review): status's multiplayer.time, each player's subspace and
//                     ahead_s, behind_by_s; the multiplayer command
//                     (ksp_multiplayer) with sync, LunaMultiplayer's Sync button forward only,
//                     refused while spectating, in the air, suborbital, an orbit into the
//                     atmosphere, the throttle open, or a program or plan running; the clock's
//                     jumps counted and told (WatchClock); the autopilot let go when spectating
//                     begins with it engaged.
// 2026-12-03 - 1.4.0: The bridge's part button presses relayed to the other players as LMP's own
//                     click hook relays them (PartButton);
//                     rename_vessel (cs30) refused while spectating.
// 2026-12-04 - 1.5.0: cs33 (MultiplayerServer.cs, a partial of this class): status's note,
//                     server and players_online; the multiplayer command's chat, say and
//                     parts; the server's chat watched from Tick.
// 2026-12-05 - 1.6.0: resource_transfer (cs34) refused while spectating.
// 2026-12-05 - 1.7.0: cs35 (MultiplayerConnect.cs, a partial of this class): the multiplayer
//                     command's servers; multiplayer_connect registered; status gives the
//                     connection and the saved servers' names while not connected; the
//                     server's address no longer in the command's description.
// 2026-12-05 - 1.7.1: F41 (test flight 007): a time warp's last frames, which still step
//                     the clock after the rate reads 1, are no longer counted as LunaMultiplayer
//                     clock jumps (none counted until half a second after any warp). The
//                     behind-in-time advice corrected from LMP's code:
//                     waiting never closes the gap; never fly or dock to a craft changed ahead.
// 2026-12-05 - 1.7.2: cs35 review: Tick forgets the joined server's name once the connection
//                     is gone (MultiplayerConnect.ForgetJoined).
// 2026-12-05 - 1.7.3: The clock-jump and sync lines once in the panel, not twice: the panel
//                     shows each flight-log line already (found with cs34's doubled "transfer
//                     done", test flight 008); their notes kept out of the panel.
// 2026-12-06 - 1.7.4: cs40 (EVA repair): ControlHeldByOther, the player holding a craft's
//                     Control lock when it is another player (LMP's LockQuery, by reflection),
//                     for the repair's refusal.
// 2026-12-06 - 1.7.5: cs41 phase A (MultiplayerForcedSync.cs, a partial of this class): Tick
//                     watches lmp-cs16's forced sync; WatchClock leaves a forced sync's jump
//                     to it; status gives forced_sync.
// 2026-12-06 - 1.7.6: resource_flow (r2 plan A1) refused while spectating.
// 2026-12-06 - 1.9.0: cs50: the server's warp gate (lmp-cs27): a warp refused with its reason
//                     (GateRefusal), action=stay (a no-warp window, sent as LMP's /stay), and
//                     warp_gate in status.
// 2026-12-07 - 1.9.1: cs45 R4/R5 (109b6ac, recorded here late): a spectator's changing commands
//                     refused (MultiplayerRole.SpectatorRefusal) and status's role. cs50:
//                     TimeStatus says "joining" while LMP has not yet placed this game in
//                     time, instead of a sync gap measured from a clock near 0 (found in a test
//                     rejoin). The Change Log's footer moved to its end.
// 2026-12-07 - 1.10.0: cs53: Tick runs the auto join (MultiplayerAutoJoin.cs).
// 2026-12-07 - 1.10.1: status gives auto_join (the server named in auto_join.txt, or off);
//                     cs53, asked for in r3 Test 3.
// 2026-12-08 - 1.10.2: R4-33: status's auto_join says "paused (left by hand): <server>" after
//                     a deliberate disconnect.
// 2026-12-08 - 1.11.0: R4-12: a forward jump under 30 s within 20 s of a scene load (or a
//                     frame over a second) is the clock catching up on the load, not a
//                     fault: counted apart (status clock_catch_ups_after_load), in the
//                     bridge's log only, no flight event; clock_jumps keeps the rest.
// 2026-12-08 - 1.12.0: R4-46 (token diet): Status(full): ksp_status gives the connected
//                     game's block as a summary line plus what needs acting on (chat
//                     waiting, forced sync, hold, warp request, spectating, a spectator
//                     role) unless all=true; ksp_multiplayer status and all=true give it all.
// 2026-12-08 - 1.13.0: R4-43 (r4): CrewRespawnSeconds(), the server's crew respawn rule read
//                     from LMP's settings; the summary line gives it when the server sets one.
// 2026-12-08 - 1.14.0: R4-30 (r4): the summary block also gives version_warning, LMP's note
//                     when this game's release or build is not the server's.
// 2026-12-10 - 1.15.0: cs67 (r4): Simulation mode refused while connected (but its status and
//                     off), and switched off as the game joins a server.
// 2026-12-10 - 1.16.0: cs68 (r4), R4-136: a launch with allow_gap refused while connected.
// 2026-12-13 - 1.17.0: cs70 (r4) phase 2: action=alarm (the shared alarms, MultiplayerHold.cs).
// 2026-12-13 - 1.18.0: cs70 (r4) R12: action=pause_warp and resume_warp (MultiplayerHold.cs).
//-------------------------------------------------------------------------------------/
