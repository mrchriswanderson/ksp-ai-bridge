//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/MultiplayerRole.cs
// Version: 1.0.1
// Changed: 2026-12-06 10:48:02 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   r2 plan R4, R5 (cs45; moved to r3, release-r2-results sec. 9 N1). The LMP fork's
//   lmp-cs20 lets a game join as a spectator (LmpClient.Network.SpectatorRole.Active):
//   its game sends nothing that changes the universe and the server drops it if it does.
//   The bridge knows the role (R4): multiplayer_connect takes role=full|spectator and
//   always sets LMP's role before it connects (a role left from an earlier join must not
//   carry over); the multiplayer command's status gives it. As a spectator the bridge
//   refuses every changing command with one reason (R5), before LMP would drop it in
//   silence; reading, planning, the camera and switching still work (LMP takes no lock
//   for a spectator, so a switch is safe). R6: a role only takes commands away.
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Reflection;

namespace AIBridge.Api
{
    public static partial class Multiplayer
    {
        /// <summary>The commands that change the universe: refused while this game is a spectator (R5).</summary>
        static readonly HashSet<string> SpectatorRefused = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "control", "attitude", "autostage", "ascent", "execute_node", "land", "fly", "drive", "dock", "undock", "eva",
            "part_do", "part_set", "science_run", "science_reset", "science_restore", "science_transmit", "sequence_start", "recover", "warp",
            "rename_vessel", "resource_transfer", "resource_flow", "resource_stop", "launch", "crew_hire", "building_upgrade",
            "contract_accept", "contract_cancel", "contract_decline", "research_buy", "research_unlock",
            "strategy_activate", "strategy_end", "vessel_recover", "vessel_terminate", "set_time",
            "add_node", "edit_node", "remove_nodes", "quickload", "quicksave", "revert", "load_save", "new_save",
            "dev_destroy", "dev_explode", "dev_set_orbit", "dev_set_position", "dev_timescale",
        };

        static Type SpectatorRoleType() => lmp?.GetType("LmpClient.Network.SpectatorRole");

        /// <summary>"spectator" or "full"; null where LMP has no roles (before lmp-cs20).</summary>
        public static string Role()
        {
            try
            {
                FieldInfo f = SpectatorRoleType()?.GetField("Active", StaticPublic);
                if (f == null) return null;
                return f.GetValue(null) is bool b && b ? "spectator" : "full";
            }
            catch (Exception) { return null; }
        }

        /// <summary>Sets LMP's role before a join; throws where a spectator is asked of an LMP without roles.</summary>
        static void SetRole(string role)
        {
            role = string.IsNullOrEmpty(role) ? "full" : role.ToLowerInvariant();
            if (role != "full" && role != "spectator") throw new ApiException("Unknown role '" + role + "': use full or spectator.");
            FieldInfo f = SpectatorRoleType()?.GetField("Active", StaticPublic);
            if (f == null)
            {
                if (role == "spectator") throw new ApiException("This LunaMultiplayer has no spectator role (it needs the LMP fork's lmp-cs20): join as full, or update LMP.");
                return;
            }
            f.SetValue(null, role == "spectator");
        }

        /// <summary>Why a spectator may not run this command, or null.</summary>
        static string SpectatorRefusal(string command, Args a)
        {
            if (Role() != "spectator") return null;
            bool crewChange = command == "crew" && a != null && a.Has("action") && !string.Equals(a.Str("action"), "list", StringComparison.OrdinalIgnoreCase);
            if (!crewChange && !SpectatorRefused.Contains(command)) return null;
            return "Refused: this game joined the server as a spectator, and a spectator never changes the universe (" + command
                + "). Reading, planning, the camera and switching craft still work. To take part, rejoin as a full player: "
                + "ksp_multiplayer action=rejoin role=full (a role change counts as a rejoin)."; // N24
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - 1.0.0: R4 (the role: connect's role parameter, status) and R5 (a spectator's
//                     changing commands refused), for the LMP fork's lmp-cs20.
// 2026-12-07 - 1.0.1: The spectator's refusal names the tool to rejoin with (ksp_multiplayer),
//                     not the bridge's call (N24, r3 Test 2 C10).
//-------------------------------------------------------------------------------------/
