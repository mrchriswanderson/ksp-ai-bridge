//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/DiagnosticsApi.cs
// Version: 1.0.1
// Changed: 2026-12-05 04:04:39 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   What the game's debug window (Alt+F12) shows, for the AI: the commands input_locks and
//   input_locks_clear (KSP's InputLockManager: every lock, what it blocks, clear one or all,
//   as the window's own button does) and game_log (the lines Unity logs, kept by a
//   listener from the time the bridge started, or the end of Player.log).
//   FORK: cs04 -- CustomCodeDoc/change-sets/cs04-input-locks-and-game-log.md
//   game_log's lines have every saved LunaMultiplayer server's host and anything shaped like
//   an IP address taken out (cs35, CustomCodeDoc/change-sets/cs35-multiplayer-connect.md):
//   LMP logs the address it connects to, and these lines reach the AI and its transcript.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>The game's input locks and its log.</summary>
    public static class DiagnosticsApi
    {
        public static void Register(BridgeHost host)
        {
            Rpc.Sync("input_locks", "The game's input locks: what each blocks, whether it blocks the space centre's buildings, whether it is the bridge's own.", Locks).AlwaysAllowed = true;
            Rpc.Sync("input_locks_clear", "Remove one input lock, or all of them, as the game's debug window does. params: {id} or {all: true}", Clear);
            Rpc.Sync("game_log", "The game's log, as the debug window's console shows it. params: {level: error|warning|all (warning: errors and warnings), contains: text, lines: 40 (up to 300), since: an id, file: true for the end of Player.log}", Log).AlwaysAllowed = true;
            if (host.GetComponent<LogWatch>() == null) host.gameObject.AddComponent<LogWatch>();
        }

        static object Locks(Args a) => LockList();

        static JObj LockList()
        {
            var locks = new List<object>();
            var blockingBuildings = new List<object>();
            foreach (KeyValuePair<string, ulong> l in new Dictionary<string, ulong>(InputLockManager.lockStack))
            {
                bool buildings = (l.Value & (ulong)ControlTypes.KSC_FACILITIES) != 0;
                if (buildings) blockingBuildings.Add(l.Key);
                locks.Add(new JObj().Add("id", l.Key).Add("blocks", Names(l.Value)).Add("blocks_buildings", buildings)
                    .Add("ours", l.Key.StartsWith("AIBridge", StringComparison.Ordinal)));
            }
            return new JObj().Add("count", locks.Count).Add("buildings_blocked", blockingBuildings.Count > 0)
                .Add("blocked_by", blockingBuildings).Add("locks", locks);
        }

        static object Clear(Args a)
        {
            JObj before = LockList();
            if (a.Bool("all")) InputLockManager.ClearControlLocks();
            else
            {
                string id = a.Str("id");
                if (string.IsNullOrEmpty(id)) throw new ApiException("Say which lock (its id from input_locks), or all: true.");
                if (!InputLockManager.lockStack.ContainsKey(id))
                    throw new ApiException("There is no input lock '" + id + "'. input_locks lists them: " + string.Join(", ", new List<string>(InputLockManager.lockStack.Keys).ToArray()));
                InputLockManager.RemoveControlLock(id);
            }
            BridgeHost.Log("input locks cleared: " + (a.Bool("all") ? "all" : a.Str("id")));
            return new JObj().Add("before", before).Add("after", LockList());
        }

        /// <summary>What a lock blocks, in the game's own names: the largest named group that fits first.</summary>
        static List<object> Names(ulong mask)
        {
            var names = new List<object>();
            if (mask == 0) return names;
            var values = new List<ulong>();
            foreach (ControlTypes v in Enum.GetValues(typeof(ControlTypes)))
                if ((ulong)v != 0 && !values.Contains((ulong)v)) values.Add((ulong)v);
            values.Sort((x, y) => Bits(y).CompareTo(Bits(x)));
            ulong left = mask;
            foreach (ulong v in values)
                if ((mask & v) == v && (left & v) != 0) { names.Add(Enum.GetName(typeof(ControlTypes), v)); left &= ~v; }
            if (left != 0) names.Add("0x" + left.ToString("X"));
            return names;
        }

        static int Bits(ulong v) { int n = 0; for (; v != 0; v &= v - 1) n++; return n; }

        static object Log(Args a)
        {
            string level = (a.Str("level") ?? "warning").ToLowerInvariant();
            if (level != "error" && level != "warning" && level != "all")
                throw new ApiException("level is error, warning (errors and warnings) or all.");
            int lines = (int)Math.Max(1, Math.Min(300, a.Num("lines", 40)));
            string contains = a.Str("contains");
            if (a.Bool("file")) return FileTail(lines, contains);

            LogWatch watch = LogWatch.Instance;
            if (watch == null) throw new ApiException("The log listener is not running.");
            long since = (long)a.Num("since", 0);
            List<string> hosts = Multiplayer.SavedHosts();
            var picked = new List<object>();
            foreach (LogWatch.Line l in watch.Copy())
            {
                if (l.Id <= since) continue;
                if (level == "error" && l.Kind != LogType.Error && l.Kind != LogType.Exception && l.Kind != LogType.Assert) continue;
                if (level == "warning" && l.Kind == LogType.Log) continue;
                string text = Multiplayer.ScrubAll(l.Text, hosts);   // (cs35: no server address)
                if (!string.IsNullOrEmpty(contains) && (text ?? "").IndexOf(contains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var o = new JObj().Add("id", l.Id).Add("time", l.Time).Add("kind", l.Kind.ToString().ToLowerInvariant()).Add("text", text);
                if (!string.IsNullOrEmpty(l.Where)) o.Add("where", l.Where);
                picked.Add(o);
            }
            if (picked.Count > lines) picked.RemoveRange(0, picked.Count - lines);
            return new JObj().Add("source", "listener, since the bridge started at " + watch.Started).Add("last_id", watch.LastId)
                .Add("level", level).Add("lines", picked);
        }

        /// <summary>The end of Player.log: everything since the game started, without kinds; Unity's "(Filename: ...)" lines left out.</summary>
        static object FileTail(int lines, string contains)
        {
            string path = Application.consoleLogPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) throw new ApiException("The game's log file was not found.");
            string text;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long take = Math.Min(fs.Length, 512 * 1024);
                fs.Seek(-take, SeekOrigin.End);
                var buffer = new byte[take];
                int read = 0;
                while (read < take) { int n = fs.Read(buffer, read, (int)take - read); if (n <= 0) break; read += n; }
                text = Encoding.UTF8.GetString(buffer, 0, read);
            }
            var kept = new List<object>();
            List<string> hosts = Multiplayer.SavedHosts();
            string[] all = text.Split('\n');
            // (from the end back, so only the lines returned are scrubbed; contains is matched on the scrubbed line)
            for (int i = all.Length - 1; i >= 0 && kept.Count < lines; i--)
            {
                string line = all[i].TrimEnd('\r');
                if (line.Trim().Length == 0 || line.StartsWith("(Filename:", StringComparison.Ordinal)) continue;
                bool search = !string.IsNullOrEmpty(contains);
                if (search && line.IndexOf(contains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                line = Multiplayer.ScrubAll(line, hosts);   // (cs35: no server address)
                if (search && line.IndexOf(contains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                kept.Insert(0, line.Length > 500 ? line.Substring(0, 500) + "..." : line);
            }
            return new JObj().Add("source", "Player.log (" + Path.GetFileName(path) + "), its last 512 KB").Add("lines", kept);
        }
    }

    /// <summary>
    /// Keeps the last 1,000 lines Unity logs, from any thread. It lives on the bridge's own object, so a hot reload, which
    /// destroys that object, unhooks it with it.
    /// </summary>
    public sealed class LogWatch : MonoBehaviour
    {
        public sealed class Line
        {
            public long Id;
            public string Time, Text, Where;
            public LogType Kind;
        }

        public static LogWatch Instance { get; private set; }
        const int Keep = 1000;
        readonly Queue<Line> lines = new Queue<Line>();
        readonly object gate = new object();
        long lastId;
        public string Started { get; private set; }
        public long LastId { get { lock (gate) return lastId; } }

        void Awake()
        {
            Instance = this;
            Started = DateTime.Now.ToString("HH:mm:ss");
            Application.logMessageReceivedThreaded += OnLog;
        }

        void OnDestroy()
        {
            Application.logMessageReceivedThreaded -= OnLog;
            if (Instance == this) Instance = null;
        }

        void OnLog(string text, string stack, LogType kind)
        {
            string where = null;
            if (kind != LogType.Log && kind != LogType.Warning && !string.IsNullOrEmpty(stack))
            {
                string[] parts = stack.Split('\n');
                where = string.Join(" | ", parts, 0, Math.Min(3, parts.Length)).Trim();
            }
            if (text != null && text.Length > 500) text = text.Substring(0, 500) + "...";
            lock (gate)
            {
                lines.Enqueue(new Line { Id = ++lastId, Time = DateTime.Now.ToString("HH:mm:ss"), Text = text ?? "", Where = where, Kind = kind });
                while (lines.Count > Keep) lines.Dequeue();
            }
        }

        public List<Line> Copy() { lock (gate) return new List<Line>(lines); }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs04 (the owner: "Is there a way our MOD can
//                     enable things like that?", and "Does the AI Bridge have access to the
//                     same message/log window to review if issues?").
// 2026-12-05 - 1.0.1: cs35 review: game_log's lines (the listener's and Player.log's) with the
//                     LunaMultiplayer server's address taken out (Multiplayer.ScrubAll).
//-------------------------------------------------------------------------------------/
