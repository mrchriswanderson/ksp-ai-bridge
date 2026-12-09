//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MilestoneApi.cs
// Version: 1.3.0
// Changed: 2026-12-08 4:58:28 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   World firsts for the AI: the command milestones (the game's progress tree: the firsts
//   done, and for each world reached which of its firsts are done and which are open), and
//   the news of a new one in the flight's event log (ksp_events). Records broken again and
//   again (altitude, speed, distance, depth) are not news: they come many to an ascent.
//   The player's own research in the R&D building is news there too, named as the
//   player's (the AI's own is noted by ResearchApi).
//   FORK: cs03 -- CustomCodeDoc/change-sets/cs03-research-and-milestones.md
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Reflection;
using AIBridge.Pilot;
using KSPAchievements;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>The world firsts: done and open, per world.</summary>
    public static class MilestoneApi
    {
        public static void Register(BridgeHost host)
        {
            Rpc.Sync("milestones", "The world firsts (milestones): those done, and for each world reached which of its firsts are done (by a crew or uncrewed) and which are still open; the worlds not reached yet.", List).AlwaysAllowed = true;
            if (host.GetComponent<ProgressWatch>() == null) host.gameObject.AddComponent<ProgressWatch>();
        }

        sealed class Lists
        {
            public readonly List<object> Done = new List<object>(), UnderWay = new List<object>(), Open = new List<object>(), Worlds = new List<object>(), NotReached = new List<object>();
            public readonly HashSet<ProgressNode> Seen = new HashSet<ProgressNode>();
        }

        static object List(Args a)
        {
            ProgressTracking tracking = ProgressTracking.Instance;
            if (tracking == null || tracking.achievementTree == null)
                throw new ApiException("The world firsts are not loaded here: the game keeps them in every saved game (a career, a science game, a sandbox), at the space centre, in the editors, in flight and in the tracking station.");
            var l = new Lists();
            foreach (ProgressNode n in tracking.achievementTree) Walk(n, null, null, l);
            return new JObj().Add("done", l.Done).Add("under_way", l.UnderWay).Add("open", l.Open)
                .Add("worlds", l.Worlds).Add("not_reached", l.NotReached);
        }

        /// <summary>One node and what is under it; worldDone and worldOpen are the lists of the world it is in, if any.</summary>
        static void Walk(ProgressNode n, List<object> worldDone, List<object> worldOpen, Lists l)
        {
            if (n == null || !l.Seen.Add(n)) return;
            if (n is CelestialBodySubtree tree)
            {
                if (tree.Body == null) return;
                var done = new List<object>();
                var open = new List<object>();
                if (tree.IsReached) l.Worlds.Add(new JObj().Add("body", tree.Body.bodyName).Add("done", done).Add("open", open));
                else l.NotReached.Add(tree.Body.bodyName);
                if (tree.Subtree != null) foreach (ProgressNode c in tree.Subtree) Walk(c, done, open, l);
                return;
            }
            if (worldDone != null) (n.IsComplete ? worldDone : worldOpen).Add(Label(n) + Crew(n));
            else if (n.IsComplete) l.Done.Add(Label(n) + Crew(n));
            else if (n.IsReached) l.UnderWay.Add(Label(n));
            else l.Open.Add(Label(n));
            if (n.Subtree != null) foreach (ProgressNode c in n.Subtree) Walk(c, worldDone, worldOpen, l);
        }

        static string Crew(ProgressNode n) =>
            !n.IsComplete ? "" : n.IsCompleteManned ? " (crewed)" : n.IsCompleteUnmanned ? " (uncrewed only)" : "";

        /// <summary>
        /// The game's ids that mislead, by what the game completes them for. CelestialBodyTransfer is not a change of
        /// sphere of influence: it is a kerbal moved into a part of another launch (another missionID) while around
        /// that world (CelestialBodyTransfer.OnCrewTransfer, on GameEvents.onCrewTransferred), in practice across a dock.
        /// </summary>
        static readonly Dictionary<string, string> Readable = new Dictionary<string, string> { { "CelestialBodyTransfer", "CrewTransfer" } };

        static readonly Dictionary<string, string> Meaning = new Dictionary<string, string> { { "CelestialBodyTransfer", "a kerbal moved into a craft from another launch" } };

        /// <summary>A milestone's id as shown: the game's own, but CrewTransfer for CelestialBodyTransfer.</summary>
        static string Label(ProgressNode n) => Readable.TryGetValue(n.Id, out string shown) ? shown : n.Id;

        /// <summary>A milestone's id with the world it belongs to, found by the type of its fields: "Orbit (Kerbin)".</summary>
        internal static string Name(ProgressNode n)
        {
            string meaning = Meaning.TryGetValue(n.Id, out string m) ? ": " + m : "";
            for (Type t = n.GetType(); t != null && t != typeof(ProgressNode); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (typeof(CelestialBody).IsAssignableFrom(f.FieldType) && f.GetValue(n) is CelestialBody body)
                        return Label(n) + " (" + body.bodyName + ")" + meaning;
            return Label(n) + meaning;
        }

        /// <summary>A line in the bridge's log and the flight's event log, where ksp_events and ksp_wait report it.</summary>
        internal static void Note(string text)
        {
            BridgeHost.Log(text);
            try { Autopilot.I?.Log?.Add(text); }
            catch (Exception ex) { BridgeHost.LogWarn("career news: " + ex.Message); }
        }
    }

    /// <summary>
    /// Puts world-first news into the flight's event log. It lives on the bridge's own object, so a hot reload, which
    /// destroys that object, unhooks it with it.
    /// </summary>
    public sealed class ProgressWatch : MonoBehaviour
    {
        void Start()
        {
            GameEvents.OnProgressComplete.Add(OnComplete);
            GameEvents.OnProgressReached.Add(OnReached);
            GameEvents.OnTechnologyResearched.Add(OnResearched);
        }

        void OnDestroy()
        {
            GameEvents.OnProgressComplete.Remove(OnComplete);
            GameEvents.OnProgressReached.Remove(OnReached);
            GameEvents.OnTechnologyResearched.Remove(OnResearched);
        }

        /// <summary>
        /// The player's research in the R&amp;D building, in the AI's words (ResearchApi) and named as the player's, so the AI
        /// reading the events knows it was not its own: the building names its node. The AI's own research names none
        /// (there is no building's node to pass), and says so itself.
        /// </summary>
        void OnResearched(GameEvents.HostTargetAction<RDTech, RDTech.OperationResult> done)
        {
            if (done.host == null || ResearchApi.ownFire || done.target != RDTech.OperationResult.Successful) return; // FORK: cs55 (the AI's own research names itself)
            MilestoneApi.Note("researched by the player: " + done.host.title + " (" + done.host.scienceCost + " science)");
        }

        void OnComplete(ProgressNode n)
        {
            if (n == null) return;
            announced.Add(n);
            if (n is CelestialBodySubtree) return;
            // FORK: 1.2.2 (N38) -- a world first applied from another game's (LunaMultiplayer's receive) says so; not paid here
            MilestoneApi.Note("world first" + (Multiplayer.ApplyingReceivedAchievement() ? " (from another game, received)" : "") + ": " + MilestoneApi.Name(n));
        }

        void OnReached(ProgressNode n)
        {
            if (n == null) return;
            announced.Add(n);
            if (n is CelestialBodySubtree tree && tree.Body != null)
                MilestoneApi.Note("world reached" + (Multiplayer.ApplyingReceivedAchievement() ? " (from another game, received)" : "") + ": " + tree.Body.bodyName);
        }

        // FORK: R4-17 (r4) -- world firsts another game sent that arrived without a game event. LunaMultiplayer applies a
        // received top node with Reach()/Complete() (an event, noted above), but the nodes under it (SurfaceEVA under
        // Kerbin, say) with ProgressNode.Load, which fires none. So every few seconds, while connected, the tree is read
        // and a node newly complete (a world newly reached) that no event announced is noted as received.

        /// <summary>Each node's state when last read (0 open, 1 reached, 2 complete), by its path in the tree.</summary>
        readonly Dictionary<string, int> known = new Dictionary<string, int>();
        /// <summary>Nodes the game's events announced since the last read: not noted twice.</summary>
        readonly HashSet<ProgressNode> announced = new HashSet<ProgressNode>();
        /// <summary>The game the states were read in; another one (a join, a quickload, a revert) is read again silently.</summary>
        Game knownGame;
        float nextRead;

        void Update()
        {
            if (Time.realtimeSinceStartup < nextRead) return;
            nextRead = Time.realtimeSinceStartup + 3f;
            try { ReadTree(); }
            catch (Exception ex) { BridgeHost.LogWarn("world firsts: " + ex.Message); }
            announced.Clear();
        }

        void ReadTree()
        {
            ProgressTracking tracking = ProgressTracking.Instance;
            if (!Multiplayer.Connected || HighLogic.CurrentGame == null)
            {
                knownGame = null;
                return;
            }
            if (tracking == null || tracking.achievementTree == null) return; // between scenes: the states are kept
            bool tell = ReferenceEquals(knownGame, HighLogic.CurrentGame);
            if (!tell) { known.Clear(); knownGame = HighLogic.CurrentGame; }
            var seen = new HashSet<ProgressNode>();
            foreach (ProgressNode n in tracking.achievementTree) ReadNode(n, "", tell, seen);
        }

        void ReadNode(ProgressNode n, string parent, bool tell, HashSet<ProgressNode> seen)
        {
            if (n == null || !seen.Add(n)) return;
            string path = parent + "/" + n.Id;
            int now = n.IsComplete ? 2 : n.IsReached ? 1 : 0;
            known.TryGetValue(path, out int was);
            known[path] = now;
            if (tell && now > was && !announced.Contains(n))
            {
                if (n is CelestialBodySubtree tree)
                {
                    if (was == 0 && tree.Body != null) MilestoneApi.Note("world reached (from another game, received): " + tree.Body.bodyName);
                }
                else if (now == 2) MilestoneApi.Note("world first (from another game, received): " + MilestoneApi.Name(n));
            }
            if (n.Subtree != null) foreach (ProgressNode c in n.Subtree) ReadNode(c, path, tell, seen);
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs03 (the owner: "Does the MCP have access to the
//                     'World First Milestones'?", then "please write up CS03 and code it").
// 2026-12-02 - 1.1.0: The player's research in the R&D building in the event log too,
//                     "researched by the player: ..." (for the AI panel's career news, cs05,
//                     the owner's choice answer 6).
// 2026-12-03 - 1.1.1: The refusal no longer says the world firsts are only in a career or
//                     science game: a sandbox game keeps them too (seen in the test save
//                     aibridge-test, bridge_check.py 1.21.0).
// 2026-12-03 - 1.2.0: CelestialBodyTransfer shown as CrewTransfer, and its news says what it is
//                     (a kerbal moved into a craft from another launch): read as it stood, it
//                     looked like a change of sphere of influence (the review of the two-game
//                     flights' KSP logs; the owner: "Also work on fixing the bugs and next items
//                     ion the list").
// 2026-12-07 - 1.2.1: The AI's own research (cs55's stand-in host) is not reported as the
//                     player's.
// 2026-12-07 - 1.2.2: N38 (r3 Test 4 C5c): a world first or world reached applied from another
//                     game (LunaMultiplayer's receive, its IgnoreEvents on) says "(from another game,
//                     received)": a test player's log named a test player's FirstLaunch as if its own (not paid).
// 2026-12-08 - 1.3.0: R4-17: a world first received from another game without a game event
//                     (LunaMultiplayer loads the nodes under a received top node, so SurfaceEVA at
//                     Kerbin was paid and listed but never in ksp_events) is noted too: while
//                     connected, the tree is read every 3 s and a node newly complete (a world
//                     newly reached) that no event announced is noted "(from another game,
//                     received)". A new game (a join, a quickload, a revert) is read silently first.
//-------------------------------------------------------------------------------------/
