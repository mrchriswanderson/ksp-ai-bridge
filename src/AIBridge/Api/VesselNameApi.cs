//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/VesselNameApi.cs
// Version: 1.0.1
// Changed: 2026-12-03 09:20:25 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs30 (CustomCodeDoc/change-sets/cs30-vessel-name-and-type.md; Chris, form Mac-1203-7a3b,
//   answer 1 "A": "A bridge command to set a craft's name and type (ksp_vessel rename, e.g.
//   type Station) ... so the AI can make the station core a Station without your Rename
//   Vessel click"). The command rename_vessel does what the game's Rename Vessel dialog does
//   when its Accept is pressed, read in the game's code (Vessel.onVesselRenameAccept):
//     the name checked (Vessel.IsValidVesselName); vesselName and vesselType set; the same
//     two set on the part that named the vessel (the private vesselNamedBy, read by
//     reflection; its vesselNaming is public), so a later
//     undock names that half the same; GameEvents.onVesselRename fired.
//   Why it matters at a dock: the game keeps the craft of the higher vessel type, then the
//   heavier (Vessel.GetDominantVessel), and under LunaMultiplayer the other craft is removed
//   (cs27 sec. 2). LMP sends the flown craft's name and type to the other players every
//   1.5 s (VesselUpdateSystem). So under LMP only the craft being flown is renamed; another
//   craft is refused (switch to it first), and so is a craft another player flies (cs27's
//   spectating refusal).
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Reflection;

namespace AIBridge.Api
{
    /// <summary>A craft's name and type, as the game's Rename Vessel dialog sets them.</summary>
    public static class VesselNameApi
    {
        /// <summary>The types the game's Rename Vessel dialog offers.</summary>
        static readonly Dictionary<string, VesselType> Types = new Dictionary<string, VesselType>(StringComparer.OrdinalIgnoreCase)
        {
            { "base", VesselType.Base }, { "debris", VesselType.Debris }, { "lander", VesselType.Lander }, { "plane", VesselType.Plane },
            { "probe", VesselType.Probe }, { "relay", VesselType.Relay }, { "rover", VesselType.Rover }, { "ship", VesselType.Ship },
            { "station", VesselType.Station },
        };

        public static void Register(BridgeHost h)
        {
            Rpc.Sync("rename_vessel", "Set a craft's name and type, as the game's Rename Vessel does. params: {name: which craft (default the one flown), new_name, type: " +
                     string.Join("|", new List<string>(Types.Keys).ToArray()) + "}", Rename);
        }

        /// <summary>The part that named the craft (the game's private Vessel.vesselNamedBy), or null.</summary>
        static Part NamedBy(Vessel v)
        {
            try { return typeof(Vessel).GetField("vesselNamedBy", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(v) as Part; }
            catch (Exception) { return null; }
        }

        static object Rename(Args a)
        {
            string which = a.Str("name");
            Vessel v = string.IsNullOrEmpty(which) ? FlightApi.Active() : NavApi.FindVessel(which);
            if (v == null) throw new ApiException("No vessel named '" + which + "'. ksp_vessels list shows them.");
            if (!v.loaded) throw new ApiException("'" + v.GetDisplayName() + "' is not loaded: switch to it (ksp_vessels switch) or come within about 2 km.");
            if (Multiplayer.Connected && v != FlightGlobals.ActiveVessel)
                throw new ApiException("Under LunaMultiplayer only the craft you fly is sent to the other players: switch to '" + v.GetDisplayName() + "' first (ksp_vessels switch).");
            string newName = a.Str("new_name");
            string typeName = a.Str("type");
            if (string.IsNullOrEmpty(newName) && string.IsNullOrEmpty(typeName)) throw new ApiException("Give new_name, type, or both.");
            VesselType type = v.vesselType;
            if (!string.IsNullOrEmpty(typeName) && !Types.TryGetValue(typeName.Trim(), out type))
                throw new ApiException("Unknown type '" + typeName + "'. One of: " + string.Join(", ", new List<string>(Types.Keys).ToArray()) + ".");
            string name = string.IsNullOrEmpty(newName) ? v.vesselName : newName.Trim();
            if (!Vessel.IsValidVesselName(name)) throw new ApiException("'" + name + "' is not a name the game accepts.");

            string oldName = v.vesselName, oldShown = v.GetDisplayName();
            VesselType oldType = v.vesselType;
            v.vesselName = name;
            v.vesselType = type;
            Part namer = NamedBy(v);
            if (namer != null && namer.vesselNaming != null)
            {
                namer.vesselNaming.vesselName = name;
                namer.vesselNaming.vesselType = type;
            }
            GameEvents.onVesselRename.Fire(new GameEvents.HostedFromToAction<Vessel, string>(v, oldName, name));
            BridgeHost.Instance?.Note("renamed '" + oldShown + "' to '" + v.GetDisplayName() + "', type " + type.ToString().ToLowerInvariant());

            var o = new JObj().Add("renamed", v.GetDisplayName()).Add("was", oldShown).Add("type", type.ToString().ToLowerInvariant()).Add("type_was", oldType.ToString().ToLowerInvariant());
            o.Add("note", "at a dock the game keeps the craft of the higher type (station over ship over probe), then the heavier" +
                          (Multiplayer.Connected ? "; the other players see the new name and type within seconds" : ""));
            return o;
        }
    }
}

// 2026-12-03 - 1.0.0: First version, change set cs30 (Chris, form Mac-1203-7a3b, answer 1 "A").
// 2026-12-03 - 1.0.1: The reply and the note give the names as shown, not a stock craft's
//                     "#autoLOC_" tag (Chris: "Also work on fixing the bugs and next items ion the list").
