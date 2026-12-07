//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerUniverse.cs
// Version: 1.0.2
// Changed: 2026-12-07 11:02:15 AM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   r2 A19 (the owner: "any of the requests from a KSP AI Bridge can also make a request to the
//   master KSP universe information"; the owner's choice: the LMP server's record).
//   The LMP fork's lmp-cs24 (LmpClient.Systems.UniverseQuery.UniverseQuerySystem) asks the
//   server for its record over the LMP connection; the bridge reads it by reflection, as
//   cs27 reads LMP: ServerAnswers, Request(sections) -> id, TryTake(id, out json).
//   With an LMP without lmp-cs24, or a server older than lmp-cs24, it says so.
//   1.0.1: ApplyingReceivedContract (N29) looks for ShareContractsSystem.Singleton again until it
//   exists, so a call before LMP makes it no longer returns false for the rest of the game.
//   1.0.2: N38: ApplyingReceivedAchievement, the same check on LMP's ShareAchievementsSystem (one
//   Sharing class for both).
//-------------------------------------------------------------------------------------/
using System;
using System.Reflection;

namespace AIBridge.Api
{
    public static partial class Multiplayer
    {
        // FORK: r2 A19 -- the server's record of the universe, through LMP's lmp-cs24

        static Type universeQueryType;
        static bool universeQueryLooked;

        // FORK: N29 -- LMP's sharing systems apply a change received from another game with their IgnoreEvents on, so
        //   an event seen while it is on is the other game's, not this one's. 1.0.2 (N38): the same for world firsts.
        sealed class Sharing
        {
            readonly string typeName; Type type; PropertyInfo ignore; object system; bool looked;
            internal Sharing(string typeName) { this.typeName = typeName; }
            internal bool Applying()
            {
                try
                {
                    if (!looked)
                    {
                        looked = true;
                        Look();
                        type = lmp != null ? lmp.GetType(typeName) : null;
                        ignore = type?.GetProperty("IgnoreEvents", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                    }
                    // LMP's Singleton may not exist yet on an early call: look again until it does (only when LMP is there).
                    if (system == null && type != null)
                        system = type.GetProperty("Singleton", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null, null);
                    return system != null && ignore != null && Connected && (bool)ignore.GetValue(system, null);
                }
                catch (Exception) { return false; }
            }
        }
        static readonly Sharing contracts = new Sharing("LmpClient.Systems.ShareContracts.ShareContractsSystem");
        static readonly Sharing achievements = new Sharing("LmpClient.Systems.ShareAchievements.ShareAchievementsSystem");
        internal static bool ApplyingReceivedContract() => contracts.Applying();
        internal static bool ApplyingReceivedAchievement() => achievements.Applying();

        static Type UniverseQueryType()
        {
            if (!universeQueryLooked)
            {
                universeQueryLooked = true;
                Look();
                try { universeQueryType = lmp != null ? lmp.GetType("LmpClient.Systems.UniverseQuery.UniverseQuerySystem") : null; }
                catch (Exception) { universeQueryType = null; }
            }
            return universeQueryType;
        }

        /// <summary>Sends a query for the server's record; returns its id, or 0 with why not.</summary>
        public static int UniverseRequest(string sections, out string why)
        {
            why = null;
            if (!Loaded) { why = "LunaMultiplayer is not installed in this game."; return 0; }
            if (!Connected) { why = "This game is not connected to a LunaMultiplayer server."; return 0; }
            Type t = UniverseQueryType();
            if (t == null) { why = "This game's LunaMultiplayer is older than the fork's lmp-cs24 (no universe query)."; return 0; }
            try
            {
                object answers = StaticValue(t, "ServerAnswers");
                if (!(answers is bool b) || !b) { why = "The server is older than the fork's lmp-cs24: it does not answer universe queries."; return 0; }
                object singleton = StaticValue(t, "Singleton");
                MethodInfo request = t.GetMethod("Request", BindingFlags.Public | BindingFlags.Instance);
                if (singleton == null || request == null) { why = "LunaMultiplayer's universe query was not found."; return 0; }
                object id = request.Invoke(singleton, new object[] { sections ?? "" });
                return id is int i ? i : 0;
            }
            catch (Exception ex) { why = "The universe query failed: " + (ex.InnerException ?? ex).Message; return 0; }
        }

        /// <summary>The reply to a query, once it has come.</summary>
        public static bool UniverseTake(int id, out string json)
        {
            json = null;
            Type t = UniverseQueryType();
            if (t == null) return false;
            try
            {
                object singleton = StaticValue(t, "Singleton");
                MethodInfo take = t.GetMethod("TryTake", BindingFlags.Public | BindingFlags.Instance);
                if (singleton == null || take == null) return false;
                object[] args = { id, null };
                bool got = (bool)take.Invoke(singleton, args);
                json = args[1] as string;
                return got;
            }
            catch (Exception) { return false; }
        }
    }
}
