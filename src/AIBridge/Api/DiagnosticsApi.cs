//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/DiagnosticsApi.cs
// Version: 1.1.0
// Changed: 2026-12-09 9:10 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   What the game's debug window (Alt+F12) shows, for the AI: the commands input_locks and
//   input_locks_clear (KSP's InputLockManager: every lock, what it blocks, clear one or all,
//   as the window's own button does) and game_log (the lines Unity logs, kept by a
//   listener from the time the bridge started, or the end of Player.log).
//   FORK: cs04
//   game_log's lines have every saved LunaMultiplayer server's host and anything shaped like
//   an IP address taken out (cs35):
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
            // FORK: R4-122 (r4) -- the reference frame and the body's rotation, to find where a ground longitude jumps
            Rpc.Sync("frame_state", "The reference frame now: UT, whether the frame turns with the body, KSP's inverse rotation angle, the body's rotation angle and the one its UT gives, the craft's latitude and longitude from its position and from its orbit at the same UT.", Frame).AlwaysAllowed = true;
            if (host.GetComponent<LogWatch>() == null) host.gameObject.AddComponent<LogWatch>();
        }

        /// <summary>
        /// FORK: R4-122 (r4) -- a craft's ground longitude jumped by about 60 degrees across each warp after a large
        /// LunaMultiplayer clock jump (+25,133 s, about 65 degrees of the Mun's turn). Both ways of placing the craft and
        /// the body are given side by side, so a reading before and after a clock jump or a warp shows which one moved:
        /// the body's rotation angle against the angle its UT gives, the frame's inverse rotation, and the craft's
        /// latitude and longitude from its own position against those from its orbit.
        /// </summary>
        static object Frame(Args a)
        {
            if (Planetarium.fetch == null || FlightGlobals.fetch == null || HighLogic.LoadedScene == GameScenes.MAINMENU)
                return new JObj().Add("scene", HighLogic.LoadedScene.ToString()).Add("note", "no game loaded: read it in a flight or at the Space Center");
            double ut = Planetarium.GetUniversalTime();
            var o = new JObj().Add("ut", Math.Round(ut, 2)).Add("warp_rate", TimeWarp.CurrentRate)
                .Add("frame_turns_with_body", FlightGlobals.RefFrameIsRotating)
                .Add("inverse_rot_angle", Math.Round(Planetarium.InverseRotAngle, 4));
            Vessel v = FlightGlobals.ActiveVessel;
            CelestialBody b = v != null ? v.mainBody : FlightGlobals.currentMainBody;
            if (b != null)
            {
                o.Add("body", b.bodyName).Add("body_inverse_rotation", b.inverseRotation)
                    .Add("rotation_angle", Math.Round(b.rotationAngle, 4))
                    .Add("direct_rot_angle", Math.Round(b.directRotAngle, 4));
                if (b.rotates && b.rotationPeriod != 0)
                    o.Add("rotation_angle_from_ut", Math.Round(Mod360(b.initialRotation + 360.0 * ut / b.rotationPeriod), 4));
            }
            if (v != null && b != null)
            {
                Vector3d fromOrbit = v.orbit.getPositionAtUT(ut);
                o.Add("vessel", v.vesselName).Add("packed", v.packed).Add("situation", v.situation.ToString())
                    .Add("latitude", Math.Round(v.latitude, 4)).Add("longitude", Math.Round(v.longitude, 4))
                    .Add("latitude_from_orbit", Math.Round(b.GetLatitude(fromOrbit), 4))
                    .Add("longitude_from_orbit", Math.Round(b.GetLongitude(fromOrbit), 4))
                    .Add("orbit_epoch", Math.Round(v.orbit.epoch, 2));
            }
            return o;
        }

        static double Mod360(double x) { x %= 360.0; return x < 0 ? x + 360.0 : x; }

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
// 2026-12-02 - 1.0.0: First version, change set cs04 (asked for: the input locks cleared
//                     from the mod, and the same message and log window readable by the AI
//                     to review issues).
// 2026-12-05 - 1.0.1: cs35 review: game_log's lines (the listener's and Player.log's) with the
//                     LunaMultiplayer server's address taken out (Multiplayer.ScrubAll).
// 2026-12-10 - 1.1.0: R4-122: frame_state (ksp_debug action=frame): the reference frame, the body's rotation and the
//                     craft's position two ways, to find what a large clock jump leaves out of step.
//-------------------------------------------------------------------------------------/
