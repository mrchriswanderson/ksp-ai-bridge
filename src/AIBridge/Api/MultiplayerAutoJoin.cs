//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerAutoJoin.cs
// Version: 1.0.0
// Changed: 2026-12-07 08:39:46 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs53 (CustomCodeDoc/change-sets/cs53-master-auto-join.md). The master's game joins a
//   server by itself, so a lost master session no longer keeps the players out (lmp-cs15
//   S11 refuses them while the master is away). Set by one file in the game's folder:
//   GameData/AIBridge/PluginData/auto_join.txt, its first line the name of a server saved
//   in LunaMultiplayer's window ("KSP Career"); no file, an empty line or "off": nothing
//   happens. At the main menu, 20 s after the game is up, with no connection: it joins
//   that server (as full), as ksp_multiplayer connect does. A failed join is tried again
//   after 15 s, then 30, 60 ... at most 300 s; a refusal that says the master is held off
//   by the server's console waits 60 s each time. Each try and outcome is a log line and a
//   panel line; a join made this way says so in the server's chat.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AIBridge.Api
{
    public static partial class Multiplayer
    {
        const float AutoFirstS = 20f, AutoBackoffFirstS = 15f, AutoBackoffMostS = 300f, AutoHeldS = 60f, AutoReadEveryS = 10f;
        static string autoServer;                       // (the server named in auto_join.txt, or null)
        static float autoReadAt = -999f, autoMenuSince = -1f, autoNextTry, autoBackoff = AutoBackoffFirstS;
        static bool autoBusy;

        static string AutoJoinFile => BridgeHost.DataDir + "auto_join.txt";

        /// <summary>The server auto-join is set to, or null (for status).</summary>
        public static string AutoJoinServer => autoServer;

        /// <summary>Each frame (from Tick): read the file now and then; at the main menu with no connection, start a join.</summary>
        static void AutoJoinTick()
        {
            float now = Time.realtimeSinceStartup;
            if (now - autoReadAt > AutoReadEveryS)
            {
                autoReadAt = now;
                string was = autoServer;
                try
                {
                    string line = File.Exists(AutoJoinFile) ? (File.ReadAllText(AutoJoinFile).Split('\n')[0] ?? "").Trim() : "";
                    autoServer = line.Length == 0 || line.Equals("off", StringComparison.OrdinalIgnoreCase) ? null : line;
                }
                catch { autoServer = null; }
                if (autoServer != was)
                    BridgeHost.Log("auto join: " + (autoServer != null ? "on, server '" + autoServer + "'" : "off"));
            }
            if (autoServer == null || autoBusy) return;
            if (HighLogic.LoadedScene != GameScenes.MAINMENU || SceneWatch.Loading) { autoMenuSince = -1f; if (Connected) autoBackoff = AutoBackoffFirstS; return; }
            if (autoMenuSince < 0f) autoMenuSince = now;
            if (now - autoMenuSince < AutoFirstS || now < autoNextTry) return;
            if (StateNumber() != 0) return;   // (connecting, connected or closing: nothing to do)
            autoBusy = true;
            BridgeHost.Instance?.RunBackground(AutoJoin(autoServer), "auto join");
        }

        static IEnumerator AutoJoin(string server)
        {
            BridgeHost.Log("auto join: joining '" + server + "'");
            var c = new Call { Method = "multiplayer_connect", Args = new Args(new Dictionary<string, object> { { "server", server }, { "role", "full" } }) };
            IEnumerator join = Join(c, server);
            string why = null;
            while (true)
            {
                bool more;
                try { more = join.MoveNext(); }
                catch (Exception ex) { why = ex.Message; break; }
                if (!more) break;
                yield return join.Current;
            }
            bool joined = why == null && c.Result is JObj r && r["joined"] is string;
            float now = Time.realtimeSinceStartup;
            if (joined)
            {
                autoBackoff = AutoBackoffFirstS;
                BridgeHost.Log("auto join: joined '" + server + "' by itself");
                BridgeHost.Instance?.Note("multiplayer: joined " + server + " by itself (auto join)");
                yield return new WaitSec(10f);   // (the Space Center settled before the chat line)
                try { if (Connected) Say(new Args(new Dictionary<string, object> { { "text", (MyName() ?? "This game") + " joined by itself (auto join)." } })); }
                catch (Exception ex) { BridgeHost.LogWarn("auto join: chat line not sent: " + ex.Message); }
            }
            else
            {
                bool held = why != null && why.IndexOf("held", StringComparison.OrdinalIgnoreCase) >= 0;
                float wait = held ? AutoHeldS : autoBackoff;
                autoNextTry = now + wait;
                if (!held) autoBackoff = Math.Min(autoBackoff * 2f, AutoBackoffMostS);
                BridgeHost.Log("auto join: '" + server + "' not joined (" + (why ?? "still connecting") + "); next try in " + Math.Round(wait) + " s");
            }
            autoBusy = false;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - 1.0.0: cs53, the master's game joins its server by itself (auto_join.txt).
//-------------------------------------------------------------------------------------/
