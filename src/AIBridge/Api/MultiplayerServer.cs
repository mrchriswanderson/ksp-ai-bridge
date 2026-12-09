//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerServer.cs
// Version: 1.5.0
// Changed: 2026-12-08 05:46:24 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs33 (CustomCodeDoc/change-sets/cs33-multiplayer-server-chat-and-parts.md; the owner: "let
//   them know they are running in multiplayer mode. And so they need to know who is online,
//   and do we have chat on the server of LMP that can be use to talk, to the server as a
//   whole or to other Players"; "Also the status to tell them what Multiplayer server it is
//   and maybe version of multiplayer"; "Bridge: check allowed parts"). What an AI needs to
//   know of the LunaMultiplayer server it shares, read from LMP's client by reflection as
//   cs27's Multiplayer.cs reads it (the bridge does not depend on LMP to build or run):
//     Server   the server (the name this game keeps for it; never its address: cs35), LunaMultiplayer's
//              version (LMP lets a game join only a server of its own version), the
//              server's game mode, difficulty, safety bubble, most parts a craft may have,
//              and whether its mod control is on.
//     Players  every player online, the craft each flies and what each is doing (LMP's
//              own player status, as its Status window shows it).
//     Chat     the server's chat: one channel for every player (LMP has no private
//              messages), and lines to the server's console only. New lines from others
//              go to the AI with its next tool result (ChatApi's chat_next) and end a wait;
//              the AI writes with the multiplayer command's say, one line at most every
//              2 s. LMP keeps its chat in ChatSystem.ChatMessages (a queue of from, text);
//              the bridge copies the lines it has not seen, by reference, twice a second.
//     Parts    the server's allowed parts and resources as the server sent them at the
//              connection: parts named, or a craft, checked with LMP's own
//              GetBannedPartsFromPartNames; the pre-flight check's stop for a craft the
//              server would send back to the space centre at launch. Also the most parts
//              a craft may have at launch (MaxVesselParts, 200 by default; the server
//              checks it whether or not mod control is on), with its own stop.
//   FORK: cs33 -- CustomCodeDoc/change-sets/cs33-multiplayer-server-chat-and-parts.md
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace AIBridge.Api
{
    public static partial class Multiplayer
    {
        // ------------------------------------------------------------------ the server

        static Assembly common;
        static bool commonLooked;

        /// <summary>LunaMultiplayer's version in this game (LmpCommon's LmpVersioning, else LmpClient's own); the server's is the same.</summary>
        static string LmpVersion()
        {
            try
            {
                if (!commonLooked)
                {
                    commonLooked = true;
                    foreach (AssemblyLoader.LoadedAssembly la in AssemblyLoader.loadedAssemblies)
                        if (la != null && la.assembly != null && (la.dllName == "LmpCommon" || la.assembly.GetName().Name == "LmpCommon")) { common = la.assembly; break; }
                }
                object v = common != null ? StaticValue(common.GetType("LmpCommon.LmpVersioning"), "CurrentVersion") : null;
                if (v != null) return v.ToString();
                return lmp != null ? lmp.GetName().Version.ToString(3) : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>The server's address as the connection has it ("127.0.0.1:8800", or "::1:8800" for IPv6: no brackets,
        /// an IPv4-mapped address as plain IPv4), or null. Only compared with the saved entries, never shown.</summary>
        static string ServerAddress()
        {
            try
            {
                object client = StaticValue(lmp.GetType("LmpClient.Network.NetworkMain"), "ClientConnection");
                object ep = Prop(Prop(client, "ServerConnection"), "RemoteEndPoint");
                if (ep is System.Net.IPEndPoint ipe)
                {
                    System.Net.IPAddress a = ipe.Address;
                    if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
                    return a.ToString() + ":" + ipe.Port.ToString(CultureInfo.InvariantCulture);
                }
                return ep != null ? ep.ToString().Replace("[::ffff:", "").Replace("[", "").Replace("]:", ":") : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>The name this game's LMP settings keep for that server (only the name, address and port are read), or null.</summary>
        static string ServerName(string address)
        {
            if (address == null) return null;
            try
            {
                object settings = StaticValue(lmp.GetType("LmpClient.Systems.SettingsSys.SettingsSystem"), "CurrentSettings");
                if (!(Prop(settings, "Servers") is IEnumerable servers)) return null;
                foreach (object s in servers)
                {
                    string name = Prop(s, "Name") as string, host = Prop(s, "Address") as string;
                    int port = Prop(s, "Port") is int p ? p : -1;
                    if (string.IsNullOrEmpty(host) || port <= 0 || !address.EndsWith(":" + port.ToString(CultureInfo.InvariantCulture))) continue;
                    string ip = address.Substring(0, address.Length - (port.ToString(CultureInfo.InvariantCulture).Length + 1));
                    string saved = host.Trim('[', ']');
                    if (string.Equals(ip, saved, StringComparison.OrdinalIgnoreCase)
                        || (string.Equals(saved, "localhost", StringComparison.OrdinalIgnoreCase) && (ip == "127.0.0.1" || ip == "::1"))) return name;
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>The status's "server": which server, LMP's version, the game it keeps, and its mod control.</summary>
        static JObj ServerInfo()
        {
            string address = ServerAddress();
            // (cs35, the owner's yes to a test player's point: the name only, so no address reaches a journal or the wiki by copy and paste)
            var o = new JObj().Add("name", ServerName(address) ?? "(not in this game's list of servers)")
                .Add("lunamultiplayer", LmpVersion());
            object mode = ServerSetting("GameMode");
            if (mode != null) o.Add("game_mode", mode.ToString().ToLowerInvariant());
            object difficulty = ServerSetting("GameDifficulty");
            if (difficulty != null) o.Add("difficulty", difficulty.ToString().ToLowerInvariant());
            if (ServerSetting("SafetyBubbleDistance") is float bubble) o.Add("safety_bubble_m", Math.Round(bubble));
            if (ServerSetting("MaxVesselParts") is int most && most > 0) o.Add("max_parts_per_craft", most);
            o.Add("crew_respawn", CrewApi.RespawnRule());  // FORK: R4-43 (r4) -- the server's rule, else the game's difficulty
            // FORK: R4-27, R4-30 (r4) -- the fork's release in this game, the server's build, and LMP's warning when they differ
            Type connected = lmp?.GetType("LmpClient.Network.ConnectedServer");
            if (common != null && StaticValue(common.GetType("LmpCommon.ForkInfo"), "Version") is string release && release.Length > 0)
                o.Add("lmp_release", release);
            if (connected != null && StaticValue(connected, "Build") is string build && build.Length > 0) o.Add("server_build", build);
            if (connected != null && StaticValue(connected, "VersionNote") is string note && note.Length > 0) o.Add("version_warning", note);
            bool? control = ModControl();
            o.Add("mod_control", control == null ? (object)"not known" : control.Value);
            if (control == true) o.Add("allowed_parts", AllowedCount("AllowedParts"));
            return o;
        }

        // ------------------------------------------------------------------ the players

        /// <summary>Every player online (this game's too, marked you), with the craft each flies and what each is doing.</summary>
        static List<object> PlayersOnline()
        {
            var list = new List<object>();
            object status = lmp != null ? StaticValue(lmp.GetType("LmpClient.Systems.Status.StatusSystem"), "Singleton") : null;
            if (status == null) return list;
            string me = MyName();
            var seen = new HashSet<string>();
            object mine = Prop(status, "MyPlayerStatus");
            if (me != null) { list.Add(PlayerLine(me, mine, true)); seen.Add(me); }
            if (Prop(status, "PlayerStatusList") is IDictionary all)
                foreach (DictionaryEntry e in all)
                {
                    string name = e.Key as string;
                    if (name == null || !seen.Add(name)) continue;
                    list.Add(PlayerLine(name, e.Value, false));
                }
            return list;
        }

        static JObj PlayerLine(string name, object status, bool you)
        {
            var o = new JObj().Add("player", name);
            if (you) o.Add("you", true);
            string craft = Prop(status, "VesselText") as string, doing = Prop(status, "StatusText") as string;
            if (!string.IsNullOrEmpty(craft)) o.Add("craft", craft);
            if (!string.IsNullOrEmpty(doing)) o.Add("doing", doing);
            return o;
        }

        /// <summary>The line at the head of the status's "multiplayer": that this is a shared universe, where, with whom.</summary>
        static string Note(JObj server, List<object> players)
        {
            var others = new List<string>();
            foreach (object p in players)
            {
                var j = (JObj)p;
                if (j["you"] is bool y && y) continue;
                string line = j["player"] as string;
                if (j["craft"] is string craft) line += " (" + craft + ")";
                else if (j["doing"] is string doing) line += " (" + doing + ")";
                others.Add(line);
            }
            string where = server["name"] as string;
            return "MULTIPLAYER: this game is connected to the LunaMultiplayer server " + where + " (LunaMultiplayer " + (server["lunamultiplayer"] ?? "?")
                + ") and shares one universe with " + (others.Count == 0 ? "no other player online now" : others.Count + " other player" + (others.Count == 1 ? "" : "s") + " online: " + string.Join(", ", others.ToArray()))
                + ". Some commands are refused here (not_supported); time is per player (time). Talk to every player with ksp_multiplayer say; their lines reach you as server_chat.";
        }

        // ------------------------------------------------------------------ the chat

        sealed class ChatLine
        {
            public int Id;
            public string From, Text, Local, To;
            public bool Mine;
            public float At = Time.realtimeSinceStartup;   // FORK: R4-26 (r4) -- when the bridge saw it, for chat_says
        }

        // FORK: R4-26 (r4) -- a wait on a chat line: also the lines that came before the wait (r3: a bot waited for a
        // leave line that had already arrived in an earlier reply, and never stopped)
        /// <summary>
        /// The newest line from another player, seen in the last sinceS seconds (real time), whose "from: text" contains
        /// any of the words asked (no case); null when there is none.
        /// </summary>
        public static string ChatSaid(IList<string> wanted, double sinceS)
        {
            if (wanted == null || wanted.Count == 0) return null;
            if (Connected) WatchChat(false);
            float after = Time.realtimeSinceStartup - (float)sinceS;
            for (int i = chatLines.Count - 1; i >= 0; i--)
            {
                ChatLine l = chatLines[i];
                if (l.At < after) break;
                if (l.Mine) continue;
                string line = l.From + ": " + l.Text;
                foreach (string w in wanted)
                    if (!string.IsNullOrEmpty(w) && line.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)
                        return "chat line from " + l.From + " at " + l.Local + " (" + Math.Round(Time.realtimeSinceStartup - l.At) + " s ago): " + l.Text;
            }
            return null;
        }

        static readonly List<ChatLine> chatLines = new List<ChatLine>();
        static readonly Queue<ChatLine> chatNew = new Queue<ChatLine>();      // from others, not yet given to the AI
        static object chatLastSeen;
        static int chatNextId = 1;
        static float chatLookAt, lastSay = -100f;
        const float SayEveryS = 2f;
        const int SayMost = 300;

        /// <summary>New server chat lines from other players, not yet given to the AI.</summary>
        public static int ChatWaiting => chatNew.Count;

        /// <summary>The waiting lines, given once.</summary>
        public static List<object> TakeChat()
        {
            var list = new List<object>();
            while (chatNew.Count > 0) list.Add(ChatJson(chatNew.Dequeue()));
            return list;
        }

        static JObj ChatJson(ChatLine l)
        {
            // FORK: R4-46 (r4) -- this game's own line comes back cut short: the AI wrote it
            string text = l.Mine && l.Text != null && l.Text.Length > 60 ? l.Text.Substring(0, 57) + "..." : l.Text;
            var o = new JObj().Add("id", l.Id).Add("from", l.From).Add("text", text).Add("local_time", l.Local);
            if (l.Mine) o.Add("you", true);
            if (l.To != null) o.Add("to", l.To);
            return o;
        }

        static object ChatSystem() => lmp != null ? StaticValue(lmp.GetType("LmpClient.Systems.Chat.ChatSystem"), "Singleton") : null;

        /// <summary>
        /// Twice a second while connected (from Tick): the lines LMP's chat holds that the bridge has not seen, into its own list.
        /// At a new connection the lines already there are kept as history, not given to the AI as new.
        /// </summary>
        static bool chatSeenEmpty;

        static void WatchChat(bool justConnected)
        {
            if (justConnected) { chatLastSeen = null; chatNew.Clear(); chatSeenEmpty = false; }
            if (Time.realtimeSinceStartup < chatLookAt) return;
            chatLookAt = Time.realtimeSinceStartup + 0.5f;
            try
            {
                if (!(Prop(ChatSystem(), "ChatMessages") is IEnumerable queue)) return;
                var items = new List<object>();
                foreach (object x in queue) items.Add(x);
                // (a chat seen empty since the join: its first line is new, not history; 8801: the server's first line never reached the AI)
                if (items.Count == 0) { chatSeenEmpty = true; return; }
                if (ReferenceEquals(items[items.Count - 1], chatLastSeen)) return;
                bool history = chatLastSeen == null && !chatSeenEmpty;
                int from = 0;
                if (!history)
                    for (int i = items.Count - 1; i >= 0; i--)
                        if (ReferenceEquals(items[i], chatLastSeen)) { from = i + 1; break; }
                string me = MyName();
                for (int i = from; i < items.Count; i++)
                {
                    object t = items[i];
                    var line = new ChatLine { Id = chatNextId++, From = Prop(t, "Item1") as string ?? "", Text = Prop(t, "Item2") as string ?? "", Local = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) };
                    line.Mine = me != null && line.From == me;
                    chatLines.Add(line);
                    if (!history && !line.Mine) { chatNew.Enqueue(line); while (chatNew.Count > 20) chatNew.Dequeue(); }
                }
                while (chatLines.Count > 200) chatLines.RemoveAt(0);
                chatLastSeen = items[items.Count - 1];
            }
            catch (Exception ex) { BridgeHost.LogWarn("multiplayer chat: " + ex.Message); chatLookAt = Time.realtimeSinceStartup + 10f; }
        }

        /// <summary>The multiplayer command's chat: the last lines of the server's chat (and the AI has seen them).</summary>
        static JObj ChatRead(Args a)
        {
            if (!Connected) throw new ApiException("Not connected to a LunaMultiplayer server.");
            WatchChat(false);
            int last = Math.Max(1, Math.Min(100, a.Int("last", 20)));
            var lines = new List<object>();
            for (int i = Math.Max(0, chatLines.Count - last); i < chatLines.Count; i++) lines.Add(ChatJson(chatLines[i]));
            chatNew.Clear();
            return new JObj().Add("lines", lines).Add("shown", lines.Count).Add("kept", chatLines.Count)
                .Add("note", "One channel: every player on the server sees each line (LunaMultiplayer has no private messages). Lines since this game joined the server, or since the bridge was loaded.");
        }

        /// <summary>The multiplayer command's say: a line in the server's chat for every player, or for the server's console only.</summary>
        static JObj Say(Args a)
        {
            if (!Connected) throw new ApiException("Not connected to a LunaMultiplayer server.");
            string text = (a.Str("text", "") ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (text.Length == 0) throw new ApiException("Give 'text': the line to write in the server's chat.");
            bool cut = text.Length > SayMost;
            if (cut) text = text.Substring(0, SayMost);
            string to = (a.Str("to", "all") ?? "all").ToLowerInvariant();
            if (to != "all" && to != "server") throw new ApiException("'to' is all (every player, the default) or server (the server's console only).");
            float since = Time.realtimeSinceStartup - lastSay;
            if (since < SayEveryS) throw new ApiException("One chat line every " + SayEveryS + " s: try again in " + Math.Ceiling(SayEveryS - since) + " s.");
            object sender = Prop(ChatSystem(), "MessageSender");
            MethodInfo send = sender != null ? sender.GetType().GetMethod("SendChatMsg", new[] { typeof(string), typeof(bool) }) : null;
            if (send == null) throw new ApiException("LunaMultiplayer's chat could not be found in this version.");
            send.Invoke(sender, new object[] { text, to == "all" });
            lastSay = Time.realtimeSinceStartup;
            if (to == "server")   // (the server does not send it back; kept here so that chat shows it)
                chatLines.Add(new ChatLine { Id = chatNextId++, From = MyName() ?? "", Text = text, Mine = true, To = "server", Local = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) });
            BridgeHost.Instance?.Note("AI in the server chat" + (to == "server" ? " (to the server only)" : "") + ": " + text, false);
            var o = new JObj().Add("sent", true).Add("to", to == "all" ? "every player on the server" : "the server's console only").Add("chars", text.Length); // FORK: R4-46 (r4) -- not the text again
            if (cut) o.Add("note", "Cut to " + SayMost + " characters.");
            return o;
        }

        // ------------------------------------------------------------------ the parts

        static object Mods() => lmp != null ? StaticValue(lmp.GetType("LmpClient.Systems.Mod.ModSystem"), "Singleton") : null;

        /// <summary>Whether the server's mod control is on, as the server sent it; null when not known.</summary>
        static bool? ModControl()
        {
            try { return Prop(Mods(), "ModControl") is bool b ? b : (bool?)null; }
            catch (Exception) { return null; }
        }

        static int AllowedCount(string list)
        {
            try { return Prop(Prop(Mods(), "ModControlData"), list) is ICollection c ? c.Count : -1; }
            catch (Exception) { return -1; }
        }

        /// <summary>
        /// Of the names, those the server's mod control refuses (parts, or with resources the resources), by LMP's own
        /// GetBannedPartsFromPartNames / GetBannedResourcesFromResourceNames; empty when the server does not check them.
        /// </summary>
        public static List<string> Refused(IEnumerable<string> names, bool resources)
        {
            var list = new List<string>();
            if (names == null || !Connected || ModControl() != true) return list;
            object mods = Mods();
            MethodInfo m = mods.GetType().GetMethod(resources ? "GetBannedResourcesFromResourceNames" : "GetBannedPartsFromPartNames");
            if (m == null) return list;
            var distinct = new List<string>();
            foreach (string n in names) if (!string.IsNullOrEmpty(n) && !distinct.Contains(n)) distinct.Add(n);
            if (m.Invoke(mods, new object[] { distinct }) is IEnumerable banned)
                foreach (object b in banned) if (b is string s) list.Add(s);
            return list;
        }

        /// <summary>The pre-flight check's stop for a craft with parts or resources the server would refuse (cs11's Outcome).</summary>
        public static void CheckParts(PreflightApi.Outcome outcome, IEnumerable<string> parts, IEnumerable<string> resources)
        {
            if (outcome == null || parts == null || !Connected || ModControl() != true) return;
            List<string> badParts = Refused(parts, false), badResources = Refused(resources, true);
            if (badParts.Count == 0 && badResources.Count == 0) { outcome.Passed.Add("multiplayer_parts"); return; }
            string what = (badParts.Count > 0 ? "parts " + string.Join(", ", badParts.ToArray()) : "")
                + (badParts.Count > 0 && badResources.Count > 0 ? "; " : "") + (badResources.Count > 0 ? "resources " + string.Join(", ", badResources.ToArray()) : "");
            outcome.Stops.Add(new JObj().Add("test", "multiplayer_parts").Add("title", "Not allowed on the LunaMultiplayer server")
                .Add("description", "The server's mod control does not allow the " + what + ". LunaMultiplayer would send the craft back to the space centre at launch. Build without them, or ask the server's operator to allow them."));
        }

        /// <summary>The most parts the server lets a craft have at launch (MaxVesselParts); 0 when not known or no limit.</summary>
        public static int MaxPartsPerCraft() => Connected && ServerSetting("MaxVesselParts") is int most && most > 0 ? most : 0;

        /// <summary>
        /// The pre-flight check's stop for a craft with more parts than the server lets a craft have at launch
        /// (MaxVesselParts). The server checks it with or without mod control; a craft grown past it by docking in orbit
        /// is not checked.
        /// </summary>
        public static void CheckPartCount(PreflightApi.Outcome outcome, int parts)
        {
            int most = MaxPartsPerCraft();
            if (outcome == null || most == 0) return;
            outcome.Craft.Add("server_part_limit", most);
            if (parts <= most) { outcome.Passed.Add("multiplayer_part_count"); return; }
            outcome.Stops.Add(new JObj().Add("test", "multiplayer_part_count").Add("title", "Too many parts for the LunaMultiplayer server")
                .Add("description", "The craft has " + parts + " parts and the server allows " + most + " in a craft at launch (its MaxVesselParts). "
                    + "LunaMultiplayer would refuse it at launch. Take parts off, launch it in pieces and dock them in orbit (a craft grown by docking is not checked), "
                    + "or ask the server's operator to raise MaxVesselParts."));
        }

        /// <summary>The multiplayer command's parts: the server's mod control, and parts named (or the craft) checked against it.</summary>
        static JObj Parts(Args a)
        {
            if (!Connected) throw new ApiException("Not connected to a LunaMultiplayer server.");
            bool? on = ModControl();
            var o = new JObj().Add("mod_control", on == null ? (object)"not known" : on.Value);
            int most = MaxPartsPerCraft();
            if (most > 0)
            {
                o.Add("max_parts_per_craft", most);
                List<Part> shown = null;
                if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null && EditorLogic.fetch.ship != null) shown = EditorLogic.fetch.ship.parts;
                else if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel != null) shown = FlightGlobals.ActiveVessel.parts;
                if (shown != null) o.Add("craft_parts", shown.Count).Add("craft_within_part_limit", shown.Count <= most);
            }
            if (on != true)
            {
                o.Add("note", on == false ? "The server does not check parts: any part may fly (every game still needs the part's files, or it cannot show the craft)." : "LunaMultiplayer's mod control could not be read.");
                return o;
            }
            o.Add("allowed_parts", AllowedCount("AllowedParts")).Add("allowed_resources", AllowedCount("AllowedResources"));
            var parts = new List<string>();
            var resources = new List<string>();
            string what;
            List<string> asked = a.Strings("parts");
            if (asked.Count > 0)
            {
                what = "the parts named";
                var unknown = new List<string>();
                foreach (string n in asked)
                {
                    AvailablePart ap = PartLoader.getPartInfoByName(n);
                    if (ap == null)
                        foreach (AvailablePart p in PartLoader.LoadedPartsList)
                            if (p != null && string.Equals(p.title, n, StringComparison.OrdinalIgnoreCase)) { ap = p; break; }
                    if (ap == null) unknown.Add(n); else parts.Add(ap.name);
                }
                if (unknown.Count > 0) o.Add("unknown_parts", unknown);
            }
            else
            {
                List<Part> craft = null;
                if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null && EditorLogic.fetch.ship != null) { craft = EditorLogic.fetch.ship.parts; what = "the craft in the editor"; }
                else if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel != null) { craft = FlightGlobals.ActiveVessel.parts; what = "the craft flown"; }
                else throw new ApiException("Name the parts ('parts': their names or titles), or open the craft in the editor.");
                foreach (Part p in craft)
                {
                    if (p == null || p.partInfo == null) continue;
                    if (!parts.Contains(p.partInfo.name)) parts.Add(p.partInfo.name);
                    foreach (PartResource r in p.Resources) if (r != null && !resources.Contains(r.resourceName)) resources.Add(r.resourceName);
                }
            }
            List<string> bad = Refused(parts, false), badResources = Refused(resources, true);
            o.Add("checked", what).Add("parts_checked", parts.Count).Add("refused_parts", bad);
            if (resources.Count > 0) o.Add("refused_resources", badResources);
            o.Add("ok", bad.Count == 0 && badResources.Count == 0);
            if (bad.Count > 0 || badResources.Count > 0)
                o.Add("what_to_do", "A craft with them is sent back to the space centre at launch. Build without them, or ask the server's operator to allow them (on this fork's server: lmp-runner allow-part <name>); every game also needs the part's files.");
            return o;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - 1.0.0: First version, change set cs33 (the owner: "let them know they are running
//                     in multiplayer mode ... who is online, and do we have chat on the server
//                     of LMP"; "Also the status to tell them what Multiplayer server it is and
//                     maybe version of multiplayer"; "Bridge: check allowed parts"): the server,
//                     the players online, the server's chat (read, say), the parts check and
//                     the pre-flight stop.
// 2026-12-04 - 1.1.0: The most parts a craft may have at launch (MaxVesselParts): the
//                     pre-flight stop multiplayer_part_count, with or without mod control,
//                     and the parts action's max_parts_per_craft, craft_parts and
//                     craft_within_part_limit (a test player's note; the owner: "Yes please add
//                     200-part from cs33").
// 2026-12-05 - 1.2.0: cs35 (the owner: "I will go with all the recommendations suggested";
//                     a test player's point): the server's address out of status's server and
//                     note; its name only.
// 2026-12-05 - 1.2.1: cs35 review: ServerAddress from the IPEndPoint itself (an IPv4-mapped
//                     address as IPv4, IPv6 without brackets), and a saved "localhost" matched
//                     to ::1 as well as 127.0.0.1, so the server's name is found over IPv6 too.
// 2026-12-06 - 1.2.2: the first chat line after a join with an empty chat is new, not history
//                     (8801: the server's first line never reached the AI nor ended a ksp_wait).
// 2026-12-08 - 1.3.0: R4-46 (token diet): this game's own chat line, given back by the
//                     server, is cut to 60 characters; say replies with the length sent,
//                     not the text again.
// 2026-12-08 - 1.4.0: R4-43 (r4): the server block gives crew_respawn, the rule in force (the
//                     server's CrewRespawnSeconds, else the game's difficulty).
// 2026-12-08 - 1.5.0: R4-27, R4-30 (r4): the server block gives lmp_release (this game's
//                     fork version, "0.30.0r4-pre"), server_build (the server's build line)
//                     and version_warning (LMP's note when the game's release or build is not
//                     the server's), each when LMP has it.
//-------------------------------------------------------------------------------------/
