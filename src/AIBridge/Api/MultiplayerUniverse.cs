//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerUniverse.cs
// Version: 1.0.0
// Changed: 2026-12-06 02:20:00 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   r2 A19 (the owner: "any of the requests from a KSP AI Bridge can also make a request to the
//   master KSP universe information"; the owner's choice: the LMP server's record).
//   The LMP fork's lmp-cs24 (LmpClient.Systems.UniverseQuery.UniverseQuerySystem) asks the
//   server for its record over the LMP connection; the bridge reads it by reflection, as
//   cs27 reads LMP: ServerAnswers, Request(sections) -> id, TryTake(id, out json).
//   With an LMP without lmp-cs24, or a server older than lmp-cs24, it says so.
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

        // FORK: N29 -- LMP's contract sharing applies a change received from another game with its IgnoreEvents on, so
        //   a contract event seen while it is on is the other game's, not this one's
        static PropertyInfo contractsIgnore; static object contractsSystem; static bool contractsLooked;
        internal static bool ApplyingReceivedContract()
        {
            try
            {
                if (!contractsLooked)
                {
                    contractsLooked = true;
                    Look();
                    Type t = lmp != null ? lmp.GetType("LmpClient.Systems.ShareContracts.ShareContractsSystem") : null;
                    contractsSystem = t?.GetProperty("Singleton", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null, null);
                    contractsIgnore = t?.GetProperty("IgnoreEvents", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                }
                return contractsSystem != null && contractsIgnore != null && Connected && (bool)contractsIgnore.GetValue(contractsSystem, null);
            }
            catch (Exception) { return false; }
        }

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
