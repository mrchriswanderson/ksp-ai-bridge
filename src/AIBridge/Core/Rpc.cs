using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace AIBridge
{
    /// <summary>One request travelling from a network thread to the Unity main thread and back.</summary>
    public sealed class Call
    {
        public string Method;
        public Args Args;
        public object Result;
        public string Error;
        public readonly ManualResetEvent Done = new ManualResetEvent(false);
        /// <summary>Set when the HTTP side gave up waiting; long routines may check it to stop early.</summary>
        public volatile bool Abandoned;

        public void Fail(string message) { Error = message; }
    }

    public delegate object SyncHandler(Args a);
    public delegate IEnumerator AsyncHandler(Call c);

    /// <summary>Yield instruction for the bridge's own coroutine runner (real time, unaffected by warp or pause).</summary>
    public sealed class WaitSec
    {
        public readonly float Seconds;
        public WaitSec(float seconds) { Seconds = seconds; }
    }

    /// <summary>Yield this to resume at the end of the current rendered frame (needed for screen capture).</summary>
    public sealed class WaitFrameEnd
    {
        public static readonly WaitFrameEnd Instance = new WaitFrameEnd();
    }

    public sealed class RpcEntry
    {
        public string Name;
        public string Help;
        public SyncHandler Sync;
        public AsyncHandler Async;
        /// <summary>True for calls that still work while the player has paused AI control.</summary>
        public bool AlwaysAllowed;

        // FORK: R4-316 (r4) -- a command that declares its arguments refuses any other: "warp" read only the keys it knew, so a
        // check-only request ({"check": true, "seconds": 89300}) warped the shared game 60,895 s for real
        /// <summary>The arguments this command reads, when it declares them (null: any, the old way); see Rpc.Unknown.</summary>
        public string[] Accepts;
        /// <summary>Added to the refusal of an unknown argument: where the asker may have meant to go.</summary>
        public string UnknownHint;

        /// <summary>Declares the arguments this command reads: any other is refused before it runs (R4-316).</summary>
        public RpcEntry Takes(string hint, params string[] names) { Accepts = names; UnknownHint = hint; return this; }
    }

    public static class Rpc
    {
        static readonly Dictionary<string, RpcEntry> entries = new Dictionary<string, RpcEntry>(StringComparer.OrdinalIgnoreCase);

        public static void Clear() => entries.Clear();

        public static RpcEntry Sync(string name, string help, SyncHandler handler)
        {
            var e = new RpcEntry { Name = name, Help = help, Sync = handler };
            entries[name] = e;
            return e;
        }

        public static RpcEntry Async(string name, string help, AsyncHandler handler)
        {
            var e = new RpcEntry { Name = name, Help = help, Async = handler };
            entries[name] = e;
            return e;
        }

        public static RpcEntry Find(string name) => name != null && entries.TryGetValue(name, out RpcEntry e) ? e : null;

        public static IEnumerable<RpcEntry> All => entries.Values;

        // FORK: R4-316 (r4) -- words for a reader that a flight plan's steps may carry; never an argument
        static readonly HashSet<string> notes = new HashSet<string> { "note", "comment", "label", "why" };

        /// <summary>
        /// Null when every argument is one the command reads (or it declares none); else the refusal, naming the unknown ones and
        /// what it takes. Checked before the command runs, so nothing is done (R4-316).
        /// </summary>
        public static string Unknown(RpcEntry e, Args a)
        {
            if (e == null || e.Accepts == null || a == null) return null;
            var unknown = new List<string>();
            foreach (string key in a.Map.Keys)
                if (!notes.Contains(key) && Array.IndexOf(e.Accepts, key) < 0) unknown.Add("'" + key + "'");
            if (unknown.Count == 0) return null;
            return e.Name + ": refused, nothing done: " + (unknown.Count == 1 ? "unknown argument " : "unknown arguments ") + string.Join(", ", unknown.ToArray())
                + ". It takes: " + string.Join(", ", e.Accepts) + "." + (string.IsNullOrEmpty(e.UnknownHint) ? "" : " " + e.UnknownHint);
        }
    }
}
