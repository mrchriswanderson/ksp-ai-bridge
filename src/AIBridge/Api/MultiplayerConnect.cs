//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerConnect.cs
// Version: 1.2.0
// Changed: 2026-12-08 03:35:14 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs35 (CustomCodeDoc/change-sets/cs35-multiplayer-connect.md; the owner: "The a test player and
//   a test player do not have access to connect into the LMP server. Can we write that up as a cs
//   feature."; then "I will go with all the recommendations suggested"). LunaMultiplayer's
//   connection window is drawn with Unity's IMGUI, which ksp_ui cannot press, so the AI
//   could not join a server. This partial of Multiplayer calls the methods LMP's own buttons
//   call, by reflection like the rest of cs27:
//     servers     the servers saved in LMP's window, by name only, the selected one marked;
//                 LMP's own status line (address taken out) while not running.
//     connect     LmpClient.Network.NetworkConnection.ConnectToServer(address, port,
//                 password) with the saved entry, as the Connect button does; at the main
//                 menu only; the server named, unless only one is saved; waits until LMP is
//                 Running (180 s at most: the first connect after a game start patches every
//                 part module first), and keeps watching after the HTTP call gives up, so the
//                 panel and the log still get the outcome.
//     disconnect  NetworkConnection.Disconnect(reason), as the Disconnect button does; from
//                 the Space Center or the tracking station (there LMP goes back to the main
//                 menu), or at the main menu while still connecting (a cancel; not while LMP
//                 patches part modules, which a cancel does not stop). Refused in a flight
//                 or an editor: there LMP leaves the player in a server's game with no server.
//     rejoin      disconnect, then connect to the same server: lesson L56's remedy after a
//                 revert under LMP.
//   Private: no address, port or password in a reply, a panel line, a log line or an error.
//   The entry's password is read in one place only, the ConnectToServer call (bridge_check
//   checks it), and LMP's status text is passed on with the address taken out. ScrubAll
//   (every saved server's host, then anything shaped like an IP address) is public for
//   game_log (DiagnosticsApi.cs), whose lines include LMP's own. Joining is
//   for when the player asks (the tool's description says so); nothing here enforces it.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    public static partial class Multiplayer
    {
        const int ClientRunning = 36;            // (LmpCommon.Enums.ClientState.Running; Disconnected is 0)
        const float ConnectLimitS = 180f, LeaveLimitS = 60f;
        static string lastJoined;                // (the server this game last joined through the bridge, by name)

        static void RegisterConnect()
        {
            Rpc.Async("multiplayer_connect", "LunaMultiplayer: join or leave a server saved in LMP's window. params {action: \"connect\" | \"disconnect\" | \"rejoin\", server: its name (connect; may be left out only when one server is saved), role: \"full\" (default) | \"spectator\" (connect, rejoin: a spectator watches and changes nothing; needs the LMP fork's lmp-cs20)}. connect: at the main menu only; the reply comes once LMP runs (or with LMP's reason); a join slower than the call goes on in the game: follow it with the multiplayer command's servers action. disconnect: from the Space Center or the tracking station, back to the main menu (or a cancel at the main menu while connecting). rejoin: disconnect, then connect to the same server. Join only when the player asks. The server's address and password are never shown.", ConnectCmd);
        }

        // ------------------------------------------------------------------ reading LMP's state

        /// <summary>LMP's NetworkState as a number (-1 DisconnectRequested, 0 Disconnected, 1 Connecting ... 36 Running), or null.</summary>
        static int? StateNumber()
        {
            Look();
            if (networkState == null) return null;
            try { object v = networkState.GetValue(null, null); return v != null ? Convert.ToInt32(v) : (int?)null; }
            catch (Exception) { return null; }
        }

        /// <summary>The connection in a word.</summary>
        static string ConnectionWord(int? n)
        {
            if (n == null) return "not known";
            if (n <= 0) return "disconnected";
            if (n == 1) return "connecting";
            if (n < 35) return "syncing";
            return n == 35 ? "starting" : "running";
        }

        static object LmpSettings()
        {
            try { return StaticValue(lmp.GetType("LmpClient.Systems.SettingsSys.SettingsSystem"), "CurrentSettings"); }
            catch (Exception) { return null; }
        }

        /// <summary>The saved server entries (LMP's ServerEntry objects), in the window's order.</summary>
        static List<object> Entries()
        {
            var list = new List<object>();
            if (Prop(LmpSettings(), "Servers") is IEnumerable servers)
                foreach (object s in servers) if (s != null) list.Add(s);
            return list;
        }

        static string EntryName(object entry) => (Prop(entry, "Name") as string) ?? "";

        /// <summary>The row selected in LMP's connection window (a private static there, not saved), or -1.</summary>
        static int SelectedRow()
        {
            try
            {
                FieldInfo f = lmp.GetType("LmpClient.Windows.Connection.ConnectionWindow")?.GetField("_selectedIndex", BindingFlags.NonPublic | BindingFlags.Static);
                return f != null && f.GetValue(null) is int i ? i : -1;
            }
            catch (Exception) { return -1; }
        }

        /// <summary>LMP's own status line ("Connecting to ...", "Disconnected: reason"), with any address taken out.</summary>
        static string LmpStatusText(string host)
        {
            try
            {
                object main = StaticValue(lmp.GetType("LmpClient.MainSystem"), "Singleton");
                return Scrub(Prop(main, "Status") as string, host);
            }
            catch (Exception) { return null; }
        }

        // (an IPv4 address, maybe IPv4-mapped or bracketed, not part of a longer dotted number such as a 5-part version;
        // an IPv6 address with "::" and a hex digit; the full 8-group IPv6 form, which a clock time never matches)
        static readonly Regex Ipv4 = new Regex(@"(?<![\w.])\[?(?:::ffff:)?\d{1,3}(?:\.\d{1,3}){3}\]?(?::\d+)?(?!\.?\d)", RegexOptions.IgnoreCase);
        static readonly Regex Ipv6Short = new Regex(@"(?<![\w:])\[?(?=[0-9A-Fa-f:.]*::)(?=[0-9A-Fa-f:.]*[0-9A-Fa-f])[0-9A-Fa-f:.]{3,}\]?(?::\d+)?");
        static readonly Regex Ipv6Full = new Regex(@"(?<![\w:])\[?(?:[0-9A-Fa-f]{1,4}:){7}[0-9A-Fa-f]{1,4}\]?(?::\d+)?(?![\w:])");
        static readonly Regex WithPort = new Regex(@"<address>(?::\d+|\s+port\s+\d+)?");

        /// <summary>A text with the server's address (and anything shaped like an IP address, with its port) taken out.</summary>
        static string Scrub(string text, string host) => ScrubAll(text, string.IsNullOrEmpty(host) ? null : new List<string> { host });

        /// <summary>A text with each of these hosts, and anything shaped like an IP address, taken out (with a port after it).</summary>
        public static string ScrubAll(string text, List<string> hosts)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (hosts != null)
                foreach (string h in hosts)
                    if (!string.IsNullOrEmpty(h) && h.Length >= 3) text = text.Replace(h, "<address>");
            text = Ipv4.Replace(text, "<address>");
            text = Ipv6Full.Replace(text, "<address>");
            text = Ipv6Short.Replace(text, "<address>");
            return WithPort.Replace(text, "<address>");
        }

        /// <summary>Every host saved in LMP's window (empty without LMP): for ScrubAll.</summary>
        public static List<string> SavedHosts()
        {
            var hosts = new List<string>();
            try { if (Loaded) foreach (object e in Entries()) if (Prop(e, "Address") is string h && h.Length > 0) hosts.Add(h); }
            catch (Exception) { }
            foreach (HostServer h in HostServers()) if (!hosts.Contains(h.Address)) hosts.Add(h.Address);   // FORK: R4-39 (r4)
            return hosts;
        }

        static string Normal(string s) => (s ?? "").Replace(" ", "").ToLowerInvariant();

        // ------------------------------------------------------------------ servers (the multiplayer command's action)

        /// <summary>The saved servers by name, the selected one marked, and the connection in a word.</summary>
        static JObj Servers()
        {
            int? n = StateNumber();
            List<object> entries = Entries();
            int selected = SelectedRow();
            var names = new List<object>();
            for (int i = 0; i < entries.Count; i++)
            {
                var o = new JObj().Add("name", EntryName(entries[i]));
                if (i == selected) o.Add("selected", true);
                names.Add(o);
            }
            var r = new JObj().Add("servers", names).Add("connection", ConnectionWord(n));
            // FORK: R4-39 (r4) -- servers the host offers that are not saved yet: connect adds and joins them
            var offered = new List<object>();
            foreach (HostServer h in HostServers())
                if (!entries.Exists(e => Normal(EntryName(e)) == Normal(h.Name))) offered.Add(h.Name);
            if (offered.Count > 0) r.Add("offered", offered);
            if (n > 0) { string on = ServerName(ServerAddress()) ?? lastJoined; if (on != null) r.Add("on", on); }
            if (!(n >= ClientRunning)) { string why = LmpStatusText(null); if (!string.IsNullOrEmpty(why)) r.Add("lmp_status", why); }
            if (!(Prop(LmpSettings(), "DisclaimerAccepted") is bool ok) || !ok)
                r.Add("disclaimer", "not accepted: the player accepts LunaMultiplayer's disclaimer in its window first");
            r.Add("note", entries.Count == 0 && offered.Count == 0
                ? "No server saved: the player adds one in LunaMultiplayer's window (name, address, port, password)."
                : "ksp_multiplayer connect (at the main menu, when the player asks) joins one by name, saved or offered (an offered one is saved first; no game restart); the address and password stay in LunaMultiplayer's settings.");
            return r;
        }

        /// <summary>For status while not connected: the saved servers' names.</summary>
        static List<object> ServerNames()
        {
            var names = new List<object>();
            try { foreach (object e in Entries()) names.Add(EntryName(e)); } catch (Exception) { }
            return names;
        }

        // ------------------------------------------------------------------ connect, disconnect, rejoin

        static IEnumerator ConnectCmd(Call c)
        {
            if (!Loaded) throw new ApiException("LunaMultiplayer is not installed in this game.");
            string action = c.Args.Str("action", "connect");
            if (action == "connect")
            {
                AutoJoinPause(false);   // FORK: R4-33 (r4) -- a connect asked for turns auto-join back on
                IEnumerator join = Join(c, c.Args.Str("server"));
                while (join.MoveNext()) yield return join.Current;
            }
            else if (action == "disconnect")
            {
                IEnumerator leave = Leave(c, false);
                while (leave.MoveNext()) yield return leave.Current;
            }
            else if (action == "rejoin")
            {
                string name = ServerName(ServerAddress()) ?? lastJoined;
                if (name == null) throw new ApiException("Which server this game is on is not known (not in LunaMultiplayer's list); disconnect, then connect by name.");
                IEnumerator leave = Leave(c, true);
                while (leave.MoveNext()) yield return leave.Current;
                yield return new WaitSec(2f);   // (LMP closes its network client after the scene change)
                IEnumerator join = Join(c, name);
                while (join.MoveNext()) yield return join.Current;
                if (c.Result is JObj r && r["joined"] is string) r.Add("rejoined", true);
            }
            else throw new ApiException("Unknown action '" + action + "': use connect, disconnect or rejoin (servers and status are actions of the multiplayer command).");
        }

        /// <summary>Each frame (Multiplayer.Tick): the name forgotten once the connection is gone.</summary>
        static void ForgetJoined()
        {
            if (lastJoined != null && !(StateNumber() > 0)) lastJoined = null;
        }

        /// <summary>The saved entry for a name (or the only one). Not the row selected in LMP's window: nothing on screen
        /// says which that is to the AI, and it is not saved (cs35 review, 2026-12-05).</summary>
        static object PickEntry(string name)
        {
            // FORK: R4-39 (r4) -- a server the host offers (mp_servers.json) is added to LMP's list here, or its saved
            // entry of the same name brought up to date, so a new test server needs no game restart
            List<HostServer> offered = HostServers();
            List<object> entries = Entries();
            if (entries.Count == 0 && offered.Count == 0) throw new ApiException("No server is saved in LunaMultiplayer's window: the player adds one there (name, address, port, password).");
            var names = new List<string>();
            foreach (object e in entries) names.Add(EntryName(e));
            foreach (HostServer h in offered) if (!names.Exists(x => Normal(x) == Normal(h.Name))) names.Add(h.Name);
            if (string.IsNullOrEmpty(name))
            {
                if (names.Count == 1) name = names[0];
                else throw new ApiException("Several servers are saved; say which (server): " + string.Join(", ", names.ToArray()) + ".");
            }
            HostServer host = offered.Find(h => Normal(h.Name) == Normal(name));
            foreach (object e in entries)
                if (Normal(EntryName(e)) == Normal(name)) return host != null ? UpdateEntry(e, host) : e;
            if (host != null) return AddEntry(host);
            throw new ApiException("No server called '" + name + "' is saved in LunaMultiplayer's window or offered by the host. Known: " + string.Join(", ", names.ToArray()) + ".");
        }

        // ------------------------------------------------------------------ R4-39: servers the host offers

        // FORK: R4-39 (r4) -- PluginData/mp_servers.json, written by the host's test-server tool while the game runs:
        // [{"name": ..., "address": ..., "port": 8800, "password": ...}]. Read fresh at each use; never shown but by name.
        sealed class HostServer { public string Name, Address, Password; public int Port; }

        static string HostServersFile => BridgeHost.DataDir + "mp_servers.json";
        static bool hostFileWarned;

        static List<HostServer> HostServers()
        {
            var list = new List<HostServer>();
            try
            {
                if (!File.Exists(HostServersFile)) return list;
                if (!(Json.Parse(File.ReadAllText(HostServersFile)) is List<object> items)) throw new FormatException("not a list");
                foreach (object it in items)
                {
                    if (!(it is Dictionary<string, object> d)) continue;
                    string name = d.TryGetValue("name", out object n) ? (n as string ?? "").Trim() : "";
                    string address = d.TryGetValue("address", out object a) ? (a as string ?? "").Trim() : "";
                    int port = d.TryGetValue("port", out object pt) && pt is double pd ? (int)pd : 8800;
                    if (name.Length == 0 || address.Length == 0 || port <= 0 || port > 65535) continue;
                    list.Add(new HostServer { Name = name, Address = address, Port = port, Password = d.TryGetValue("password", out object pw) ? pw as string ?? "" : "" });
                }
                hostFileWarned = false;
            }
            catch (Exception ex)
            {
                // (the file's text is not logged: it holds the passwords)
                if (!hostFileWarned) { hostFileWarned = true; BridgeHost.LogWarn("mp_servers.json could not be read (" + ex.GetType().Name + "): no servers offered by the host"); }
            }
            return list;
        }

        static void SetProp(object o, string name, object value) => o.GetType().GetProperty(name)?.SetValue(o, value, null);

        /// <summary>The host's server put into LMP's saved list (and settings.xml), as the player's Add button would.</summary>
        static object AddEntry(HostServer h)
        {
            Type type = lmp.GetType("LmpClient.Systems.SettingsSys.ServerEntry");
            if (!(Prop(LmpSettings(), "Servers") is IList servers) || type == null)
                throw new ApiException("LunaMultiplayer's saved server list cannot be changed in this version; the player adds '" + h.Name + "' in its window.");
            object e = Activator.CreateInstance(type);
            SetProp(e, "Name", h.Name);
            SetProp(e, "Address", h.Address);
            SetProp(e, "Port", h.Port);
            SetProp(e, "Password", h.Password);
            servers.Add(e);
            SaveLmpSettings("added " + h.Name);
            return e;
        }

        /// <summary>A saved entry of the host's server's name, brought up to date (a test server made again has a new password).</summary>
        static object UpdateEntry(object e, HostServer h)
        {
            if (Prop(e, "Address") as string == h.Address && Prop(e, "Port") is int p && p == h.Port && (Prop(e, "Password") as string ?? "") == h.Password) return e;
            SetProp(e, "Address", h.Address);
            SetProp(e, "Port", h.Port);
            SetProp(e, "Password", h.Password);
            SaveLmpSettings("updated " + h.Name);
            return e;
        }

        static void SaveLmpSettings(string what)
        {
            try
            {
                lmp.GetType("LmpClient.Systems.SettingsSys.SettingsSystem")?.GetMethod("SaveSettings", StaticPublic, null, Type.EmptyTypes, null)?.Invoke(null, null);
                BridgeHost.Log("multiplayer: " + what + " in LunaMultiplayer's saved servers (offered by the host)");
            }
            catch (Exception ex) { BridgeHost.LogWarn("multiplayer: " + what + " for this run only; LunaMultiplayer's settings were not saved: " + (ex.InnerException ?? ex).GetType().Name); }
        }

        static IEnumerator Join(Call c, string name)
        {
            int? n = StateNumber();
            // (just after a disconnect, as in a rejoin, LMP can sit at DisconnectRequested (-1) for a moment)
            float settle = Time.realtimeSinceStartup;
            while (n < 0 && Time.realtimeSinceStartup - settle < 2f) { yield return null; n = StateNumber(); }
            if (n == null) throw new ApiException("LunaMultiplayer's connection state cannot be read in this version; join from its window.");
            if (n < 0) throw new ApiException("LunaMultiplayer is still closing the last connection; try again in a few seconds.");
            if (n > 0) throw new ApiException("Already " + ConnectionWord(n) + (ServerName(ServerAddress()) is string on ? " on " + on : "") + ". To start again: ksp_multiplayer rejoin (from the Space Center).");
            if (SceneWatch.Loading) throw new ApiException("The game is still loading; try again in a few seconds.");
            if (HighLogic.LoadedScene != GameScenes.MAINMENU)
                throw new ApiException("Join a server from the main menu only (LunaMultiplayer starts the server's game from there; here it would replace this one). ksp_goto main_menu first.");
            if (!(Prop(LmpSettings(), "DisclaimerAccepted") is bool ok) || !ok)
                throw new ApiException("LunaMultiplayer's disclaimer has not been accepted: the player accepts it in LunaMultiplayer's window first.");
            object entry = PickEntry(name);
            string server = EntryName(entry), host = Prop(entry, "Address") as string;
            int port = Prop(entry, "Port") is int p ? p : 0;
            if (string.IsNullOrEmpty(host) || port <= 0) throw new ApiException("The saved server '" + server + "' has no address or port: the player fixes it in LunaMultiplayer's window.");
            MethodInfo connect = lmp.GetType("LmpClient.Network.NetworkConnection")?.GetMethod("ConnectToServer", StaticPublic, null, new[] { typeof(string), typeof(int), typeof(string) }, null);
            if (connect == null) throw new ApiException("LunaMultiplayer's connect method was not found in this version; join from its window.");

            // FORK: cs45 R4 -- the role set every time (a spectator role left from an earlier join must not carry over)
            string role = c.Args.Str("role", "full");
            SetRole(role);
            BridgeHost.Instance?.Note("multiplayer: joining " + server + (role == "spectator" ? " as a spectator" : ""));
            float start = Time.realtimeSinceStartup;
            lastJoined = server;   // (from here: servers' "on", and a rejoin, know the name while LMP connects)
            try { connect.Invoke(null, new object[] { host, port, Prop(entry, "Password") as string ?? "" }); }
            catch (TargetInvocationException ex) { lastJoined = null; throw new ApiException("LunaMultiplayer's connect failed: " + Scrub((ex.InnerException ?? ex).Message, host)); }
            if (!(StateNumber() > 0)) { lastJoined = null; throw new ApiException("LunaMultiplayer did not start connecting to '" + server + "': " + (LmpStatusText(host) ?? "no reason given") + "."); }

            // (watched to the end even after the HTTP call has given up (c.Abandoned): the panel line and the log line
            // still record the outcome, and the MCP tool follows it with the servers action. cs35 review, 2026-12-05.)
            bool begun = false;
            while (true)
            {
                int? now = StateNumber();
                if (now > 0) begun = true;
                if (now >= ClientRunning && HighLogic.LoadedScene != GameScenes.MAINMENU && !SceneWatch.Loading) break;
                if (begun && !(now > 0))
                {
                    lastJoined = null;
                    string why = LmpStatusText(host);
                    string said = "could not join " + server + (why != null ? ": " + why : "");
                    BridgeHost.Instance?.Note("multiplayer: " + said);   // (the panel's line; not the flight log too, or it shows twice)
                    throw new ApiException("Could not join '" + server + "': " + (why ?? "LunaMultiplayer gave no reason") + "."
                        + (why != null && why.IndexOf("mod", StringComparison.OrdinalIgnoreCase) >= 0 ? " LunaMultiplayer's window lists what the server refuses." : ""));
                }
                if (Time.realtimeSinceStartup - start > ConnectLimitS)
                {
                    BridgeHost.Instance?.Note("multiplayer: still " + ConnectionWord(now) + " to " + server + " after " + Math.Round(ConnectLimitS) + " s");
                    c.Result = new JObj().Add("joined", false).Add("server", server).Add("connection", ConnectionWord(now))
                        .Add("lmp_status", LmpStatusText(host))
                        .Add("note", "Still " + ConnectionWord(now) + " after " + Math.Round(Time.realtimeSinceStartup - start) + " s; the multiplayer command's servers action follows it. Don't connect again meanwhile.");
                    yield break;
                }
                yield return new WaitSec(0.25f);
            }
            double took = Math.Round(Time.realtimeSinceStartup - start, 1);
            string me = MyName();
            object warp = Warp();
            string line = "joined " + server + (me != null ? " as " + me : "") + " (" + took + " s)";
            BridgeHost.Instance?.Note("multiplayer: " + line);   // (the panel's line; not the flight log too, or it shows twice)
            var r = new JObj().Add("joined", server).Add("player", me).Add("took_s", took).Add("scene", SceneWord(HighLogic.LoadedScene));
            if (Prop(warp, "CurrentSubspace") is int sub) r.Add("subspace", sub);
            r.Add("next", "ksp_multiplayer status: the players online, their craft and their times.");
            c.Result = r;
        }

        static string SceneWord(GameScenes s)
        {
            switch (s)
            {
                case GameScenes.SPACECENTER: return "space_center";
                case GameScenes.TRACKSTATION: return "tracking_station";
                case GameScenes.MAINMENU: return "main_menu";
                case GameScenes.FLIGHT: return "flight";
                case GameScenes.EDITOR: return "editor";
                default: return s.ToString().ToLowerInvariant();
            }
        }

        static IEnumerator Leave(Call c, bool forRejoin)
        {
            int? n = StateNumber();
            if (n == null) throw new ApiException("LunaMultiplayer's connection state cannot be read in this version; leave from its window.");
            if (!(n > 0)) throw new ApiException("Not connected to a server.");
            yield return null;   // (a frame, so the state and the scene are read together, after any change this frame)
            n = StateNumber();
            if (!(n > 0)) throw new ApiException("Not connected to a server.");
            GameScenes scene = HighLogic.LoadedScene;
            bool cancel = scene == GameScenes.MAINMENU && n < ClientRunning;
            // (LMP's connect waits in a background task for its part-module patching, then starts the network client
            // anyway: a Disconnect during the patching is lost, and the join goes on. cs35 review, 2026-12-05.)
            if (cancel && (LmpStatusText(null) ?? "").StartsWith("Patching", StringComparison.OrdinalIgnoreCase))
                throw new ApiException("LunaMultiplayer is still patching part modules (the first connect after a game start); a cancel now would not stop the join. Wait until it is connecting (the multiplayer command's servers action), then disconnect.");
            if (scene == GameScenes.FLIGHT || scene == GameScenes.EDITOR)
                throw new ApiException("Not from " + (scene == GameScenes.FLIGHT ? "a flight" : "the editor") + ": there LunaMultiplayer leaves the game running with no server. ksp_goto space_center first (a flight is saved), then " + (forRejoin ? "rejoin" : "disconnect") + ".");
            if (!cancel && scene != GameScenes.SPACECENTER && scene != GameScenes.TRACKSTATION)
                throw new ApiException("Leave the server from the Space Center or the tracking station (now: " + SceneWord(scene) + ").");
            if (forRejoin && n < ClientRunning) throw new ApiException("Still " + ConnectionWord(n) + "; wait until LunaMultiplayer runs, or disconnect to cancel.");
            MethodInfo disconnect = lmp.GetType("LmpClient.Network.NetworkConnection")?.GetMethod("Disconnect", StaticPublic, null, new[] { typeof(string) }, null);
            if (disconnect == null) throw new ApiException("LunaMultiplayer's disconnect method was not found in this version; leave from its window.");

            string server = ServerName(ServerAddress()) ?? lastJoined ?? "the server";
            float start = Time.realtimeSinceStartup;
            try { disconnect.Invoke(null, new object[] { forRejoin ? "Rejoining (AI Bridge)" : cancel ? "Cancelled connection to server" : "Left by the AI (AI Bridge)" }); }
            catch (TargetInvocationException ex) { throw new ApiException("LunaMultiplayer's disconnect failed: " + Scrub((ex.InnerException ?? ex).Message, null)); }
            while (!(HighLogic.LoadedScene == GameScenes.MAINMENU && !SceneWatch.Loading && !(StateNumber() > 0)))
            {
                // (a plain disconnect whose HTTP call has given up stops watching quietly; a rejoin goes on to its join)
                if (c.Abandoned && !forRejoin) yield break;
                if (Time.realtimeSinceStartup - start > LeaveLimitS)
                    throw new ApiException("Asked LunaMultiplayer to leave " + server + ", but after " + LeaveLimitS + " s the game is at " + SceneWord(HighLogic.LoadedScene) + ", " + ConnectionWord(StateNumber()) + "; ksp_status shows where it got to.");
                yield return new WaitSec(0.25f);
            }
            if (!forRejoin) AutoJoinPause(true);   // FORK: R4-33 (r4) -- left on purpose: auto-join waits for a connect or a game restart
            string line = (cancel ? "stopped joining " : "left ") + server;
            BridgeHost.Instance?.Note("multiplayer: " + line);   // (the panel's line; not the flight log too, or it shows twice)
            c.Result = new JObj().Add("left", server).Add("scene", "main_menu").Add("took_s", Math.Round(Time.realtimeSinceStartup - start, 1))
                .Add("next", forRejoin ? "joining again" : "ksp_multiplayer connect joins again (when the player asks)." + (AutoJoinServer != null ? " Auto join is paused until then (or a game restart)." : ""));
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-05 - 1.0.0: First version, change set cs35 (the owner: "Can we write that up as a cs
//                     feature."; "I will go with all the recommendations suggested"): the
//                     servers saved in LMP's window by name; connect, disconnect and rejoin
//                     through LMP's own methods; refused in a flight or an editor; the
//                     address and the password never shown.
// 2026-12-05 - 1.0.1: The cs35 review's findings (the owner: "put a higher priority on bugs that
//                     you created during this code change"): a join is watched to its end
//                     even after the HTTP call gives up, and running counts in any scene but
//                     the main menu; the name kept from the connect call and forgotten when
//                     the connection ends; a server must be named when several are saved; no
//                     cancel while LMP patches part modules; a disconnect whose call gave up
//                     stops quietly, a rejoin goes on; a moment's wait at state -1 before a
//                     join; the full IPv6 form scrubbed, and ScrubAll for game_log; servers
//                     gives LMP's status line while not running; "rejoined" only on a join.
// 2026-12-05 - 1.0.2: Joined, left and could-not-join as one panel line each: a note only,
//                     not the flight log too, which the panel shows as well (the doubled line
//                     a test player found with cs34 in flight 008).
// 2026-12-08 - 1.1.0: R4-33: a disconnect (not a rejoin) pauses this game's auto join until a
//                     connect or a game restart, and its reply says so.
// 2026-12-08 - 1.2.0: R4-39: servers the host offers in PluginData/mp_servers.json (its
//                     test-server tool writes it while the game runs): connect adds one to
//                     LMP's saved list (and settings.xml) or brings a saved entry of that name
//                     up to date, then joins, with no game restart; servers lists them as
//                     "offered"; their addresses are scrubbed like the saved ones.
//-------------------------------------------------------------------------------------/
