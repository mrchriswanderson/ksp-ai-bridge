//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/VesselRemoveApi.cs
// Version: 1.0.1
// Changed: 2026-12-06 03:40:00 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   cs48 (the owner, 2026-12-06 3:10 PM, in a test player's conversation: "Can we add the capability
//   to do this inside of the KSPAI Bridge as we do not want to do manual things like this").
//   The tracking station's Delete (terminate) and Recover for any craft but the one flown,
//   by its name or id: vessel_terminate and vessel_recover. The bridge opens the station on
//   the craft (show_vessel's own way), selects it, and runs the game's own confirm step
//   (SpaceTracking.OnVesselDeleteConfirm / OnRecoverConfirm), so everything that hooks the
//   game's buttons, LunaMultiplayer's vessel removal included, sees what a player's click
//   gives. Refused for the craft being flown, a flag or an asteroid, a craft another player
//   controls under LMP (the game's buttons are locked then too), and, for terminate, a
//   craft with crew unless crew_ok is given: its reply names the crew and what the game's
//   respawn setting will do to them ("Always save the life of a Kerbal").
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using KSP.UI.Screens;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>The tracking station's Delete (terminate) and Recover, for a craft that is not the one flown.</summary>
    public static class VesselRemoveApi
    {
        public static void Register(BridgeHost host)
        {
            Rpc.Async("vessel_terminate", "Terminate a craft, as the tracking station's Delete does: the craft is gone from the save (and, under LunaMultiplayer, from the server). Not the craft being flown, a flag or an asteroid, nor one another player controls. With crew aboard it is refused unless crew_ok=true: the refusal names them and what happens to them (missing, then back after the game's respawn time if respawn is on; lost if not). Opens the tracking station on the craft first, from the space centre or a flight. params: {name: the craft's exact name, or its id from vessels; crew_ok}", Terminate);
            Rpc.Async("vessel_recover", "Recover a craft that is not the one flown, as the tracking station's Recover does: landed or splashed down on the home planet only; its crew come home, and in a career its value is paid. Not a craft another player controls. Opens the tracking station on the craft first. params: {name: the craft's exact name, or its id from vessels}", Recover);
        }

        static IEnumerator Terminate(Call c) => Remove(c, false);
        static IEnumerator Recover(Call c) => Remove(c, true);

        static IEnumerator Remove(Call c, bool recover)
        {
            string verb = recover ? "recover" : "terminate";
            string name = (c.Args.Str("name") ?? "").Trim();
            if (name.Length == 0) throw new ApiException("Which craft? Give its exact name or its id from vessels.");
            if (!HighLogic.LoadedSceneIsGame || HighLogic.CurrentGame == null || FlightGlobals.Vessels == null) throw new ApiException("No game is loaded.");
            Vessel v = Find(name);
            Check(v, recover, c.Args.Bool("crew_ok"));
            Guid id = v.id;
            string shown = v.GetDisplayName();
            var crew = new List<string>();
            foreach (ProtoCrewMember k in v.GetVesselCrew()) if (k != null) crew.Add(k.name);

            // (the tracking station on the craft, show_vessel's own way; already there, only selected)
            if (HighLogic.LoadedScene != GameScenes.TRACKSTATION || SpaceTracking.Instance == null || SpaceTracking.Instance.SelectedVessel != v)
            {
                var show = new Call { Method = "show_vessel", Args = new Args(new Dictionary<string, object> { { "name", v.persistentId.ToString() } }) };
                yield return TrackingApi.Show(show);
            }
            SpaceTracking station = SpaceTracking.Instance;
            Vessel there = ById(id);
            if (station == null || there == null || station.SelectedVessel != there)
                throw new ApiException("The tracking station opened, but " + shown + " is not selected in it; nothing was " + (recover ? "recovered" : "terminated") + ".");
            // (checked again in the station: a player may have taken the craft while it opened)
            Check(there, recover, c.Args.Bool("crew_ok"));

            MethodInfo confirm = typeof(SpaceTracking).GetMethod(recover ? "OnRecoverConfirm" : "OnVesselDeleteConfirm", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (confirm == null) throw new ApiException("This version of the game has no tracking-station " + verb + " step the bridge knows; nothing was done. The station's own button does it.");
            BridgeHost.Instance?.Note((recover ? "recovering " : "terminating ") + shown + (crew.Count > 0 ? " (crew: " + string.Join(", ", crew.ToArray()) + ")" : ""));
            string failed = null;
            bool done = false;
            BridgeHost.Instance.StartCoroutine(EditorApi.AfterUpdates(() =>
            {
                try { confirm.Invoke(station, null); done = true; }
                catch (TargetInvocationException ex) { failed = (ex.InnerException ?? ex).Message; }
                catch (Exception ex) { failed = ex.Message; }
            }));
            float until = Time.realtimeSinceStartup + 5f;
            while (!done && failed == null && Time.realtimeSinceStartup < until) yield return null;
            if (failed != null) throw new ApiException("The game's " + verb + " step failed: " + failed);
            yield return new WaitSec(1f);

            var o = new JObj().Add(recover ? "recovered" : "terminated", shown).Add("gone", ById(id) == null);
            var people = new List<object>();
            KerbalRoster roster = HighLogic.CurrentGame.CrewRoster;
            bool missing = false;
            foreach (string k in crew)
            {
                ProtoCrewMember p = roster != null ? roster[k] : null;
                if (p != null && p.rosterStatus == ProtoCrewMember.RosterStatus.Missing) missing = true;
                people.Add(new JObj().Add("name", k).Add("status", p != null ? p.rosterStatus.ToString().ToLowerInvariant() : "not on the roster"));
            }
            if (crew.Count > 0) o.Add("crew", people);
            // (what happened, read after the step: T19 c on 8801 gave "available" while this said "missing, then back")
            if (!recover && missing) o.Add("respawn", RespawnRule());
            if (Multiplayer.Connected) o.Add("multiplayer", "the game sent the removal to the server (\"" + (recover ? "Recovered" : "Terminated") + "\"), as for the station's own button");
            o.Add("scene", GameApi.SceneName(HighLogic.LoadedScene));
            c.Result = o;
        }

        /// <summary>A craft by its id from vessels or its exact name; refuses a name several craft share or one that only partly matches.</summary>
        static Vessel Find(string name)
        {
            if (uint.TryParse(name, out uint pid))
                foreach (Vessel v in FlightGlobals.Vessels)
                    if (v != null && v.persistentId == pid) return v;
            var same = new List<Vessel>();
            var like = new List<string>();
            foreach (Vessel v in FlightGlobals.Vessels)
            {
                if (v == null) continue;
                string n = v.GetDisplayName();
                if (n.Equals(name, StringComparison.OrdinalIgnoreCase)) same.Add(v);
                else if (n.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && like.Count < 5) like.Add(n);
            }
            if (same.Count == 1) return same[0];
            if (same.Count > 1)
            {
                var ids = new List<string>();
                foreach (Vessel v in same) ids.Add(v.persistentId + " (" + v.situation + ", " + Places.Name(v.mainBody) + ")");
                throw new ApiException(same.Count + " craft are called '" + name + "'; give the id of the one meant: " + string.Join("; ", ids.ToArray()) + ".");
            }
            throw new ApiException("No craft is called exactly '" + name + "'" + (like.Count > 0 ? " (close: " + string.Join(", ", like.ToArray()) + ")" : "") + ". The whole name or the id from vessels says which; a part of a name is not enough to remove a craft.");
        }

        static void Check(Vessel v, bool recover, bool crewOk)
        {
            string shown = v.GetDisplayName();
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && v == FlightGlobals.ActiveVessel)
                throw new ApiException(shown + " is the craft being flown. " + (recover ? "flight_save recover recovers it from the flight." : "Leave it first (goto space_center), then terminate it from there."));
            if (v.vesselType == VesselType.Flag) throw new ApiException(shown + " is a flag: the tracking station does not list flags.");
            if (v.vesselType == VesselType.SpaceObject) throw new ApiException(shown + " is an asteroid or comet: the tracking station stops tracking those rather than terminating them, and the bridge does not.");
            string other = Multiplayer.ControlHeldByOther(v);
            if (other != null) throw new ApiException(other + " controls " + shown + " (its Control lock). Only that player can " + (recover ? "recover" : "terminate") + " it; the station's buttons are locked for it too.");
            if (recover)
            {
                if (!v.LandedOrSplashed) throw new ApiException(shown + " is not landed or splashed down (" + v.situation + "): only those can be recovered.");
                if (!v.IsRecoverable) throw new ApiException(shown + " cannot be recovered where it is: only on " + FlightGlobals.GetHomeBodyName() + ".");
                return;
            }
            var crew = new List<string>();
            foreach (ProtoCrewMember k in v.GetVesselCrew()) if (k != null) crew.Add(k.name);
            if (crew.Count > 0 && !crewOk)
                throw new ApiException(shown + " has crew aboard: " + string.Join(", ", crew.ToArray()) + ". Terminating it leaves them " + RespawnRule() + " Is it landed on " + FlightGlobals.GetHomeBodyName() + "? Then recover it instead and they come home. To terminate it anyway, give crew_ok=true (with the player's word).");
        }

        /// <summary>What the game's difficulty settings do to the crew of a terminated craft (under LMP, the server's).</summary>
        static string RespawnRule()
        {
            try
            {
                GameParameters.DifficultyParams d = HighLogic.CurrentGame.Parameters.Difficulty;
                if (!d.MissingCrewsRespawn) return "lost for good: this game's respawn setting (Missing Crews Respawn) is off.";
                return "missing, then back at the astronaut complex after the game's respawn time (" + KSPUtil.PrintDateDeltaCompact(d.RespawnTimer, true, true, true) + ").";
            }
            catch (Exception) { return "missing (the game's respawn setting could not be read)."; }
        }

        static Vessel ById(Guid id)
        {
            if (FlightGlobals.Vessels == null) return null;
            foreach (Vessel v in FlightGlobals.Vessels) if (v != null && v.id == id) return v;
            return null;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - 1.0.0: First version, change set cs48: vessel_terminate and vessel_recover.
// 2026-12-06 - 1.0.1: The reply's respawn line only when a crew member is missing after the
//                     step (T19 c: the crew were kept available, and the line said otherwise).
//-------------------------------------------------------------------------------------/
