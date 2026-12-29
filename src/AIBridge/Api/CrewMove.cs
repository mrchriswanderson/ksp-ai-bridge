//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/CrewMove.cs
// Version: 1.0.0
// Changed: 2026-12-29 01:57:48 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   Moving a kerbal from one part of the craft to another without going outside, as the
//   game's own "Transfer Crew" button does (crew_transfer), and the list of the craft's
//   seats that goes with it (crew_seats). The game's button wants a click on the
//   destination part in the 3D view, which no command can give; this does the same move
//   through the game's own calls: the kerbal is taken out of its part and put into the
//   other (Part.RemoveCrewmember, Part.AddCrewmember), the game is told of the transfer
//   (GameEvents.onCrewTransferred, which contracts and milestones listen to, and
//   Vessel.CrewWasModified, which multiplayer mods listen to), and the crew's portraits
//   and seats are drawn again a frame later. Both parts must be on the craft being flown:
//   two craft that are docked are one craft. The game's own rule is kept: a part that
//   does not allow crew transfer (Part.crewTransferAvailable) is refused.
//   FORK: R4-425 (r5)
//-------------------------------------------------------------------------------------/
using System;
using System.Collections;
using System.Collections.Generic;

namespace AIBridge.Api
{
    /// <summary>A kerbal moved between two parts of the craft being flown, and the craft's seats.</summary>
    public static class CrewMove
    {
        public static void Register()
        {
            Rpc.Sync("crew_seats", "The seats of the craft being flown, part by part: each part that has seats with its id, how many seats, who sits there, whether it has a hatch a kerbal can use from outside, and whether the game allows crew transfer through it. params: none", Seats);
            Rpc.Async("crew_transfer", "Move a kerbal from its part to another part of the craft being flown, inside the craft, as the game's Transfer Crew button does (two docked craft are one craft). params: {kerbal: the name or part of it, to: the part (its id from crew_seats or vessel_parts, or its name)}", Transfer);
        }

        static Vessel Craft()
        {
            if (!HighLogic.LoadedSceneIsFlight) throw new ApiException("Crew is moved between parts in flight, on the craft being flown.");
            Vessel v = FlightApi.Active();
            if (v.isEVA) throw new ApiException(v.GetDisplayName() + " is outside. Board a part that has a hatch first (ksp_eva board), then move inside the craft with ksp_crew transfer.");
            return v;
        }

        static JObj Describe(Part p)
        {
            var who = new List<object>();
            foreach (ProtoCrewMember k in p.protoModuleCrew) if (k != null) who.Add(k.name);
            return new JObj().Add("part", p.partInfo.title).Add("id", PartApi.IdOf(p)).Add("seats", p.CrewCapacity).Add("free", Math.Max(0, p.CrewCapacity - p.protoModuleCrew.Count))
                .Add("crew", who).Add("hatch", p.airlock != null).Add("transfer_allowed", p.crewTransferAvailable);
        }

        static object Seats(Args a)
        {
            Vessel v = Craft();
            var list = new List<object>();
            int seats = 0, aboard = 0;
            foreach (Part p in v.parts)
            {
                if (p.CrewCapacity <= 0) continue;
                list.Add(Describe(p));
                seats += p.CrewCapacity;
                aboard += p.protoModuleCrew.Count;
            }
            return new JObj().Add("craft", v.GetDisplayName()).Add("seats", seats).Add("aboard", aboard).Add("parts", list);
        }

        /// <summary>The kerbal aboard that the name means, with its part: the exact name first, then a part of it.</summary>
        static ProtoCrewMember Find(Vessel v, string name, out Part seat)
        {
            seat = null;
            var aboard = new List<string>();
            ProtoCrewMember found = null;
            Part foundIn = null;
            int matches = 0;
            for (int pass = 0; pass < 2 && found == null; pass++)
            {
                aboard.Clear();
                matches = 0;
                foreach (Part p in v.parts)
                    foreach (ProtoCrewMember k in p.protoModuleCrew)
                    {
                        if (k == null) continue;
                        aboard.Add(k.name);
                        bool hit = pass == 0 ? k.name.Equals(name, StringComparison.OrdinalIgnoreCase) : k.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (hit) { matches++; found = k; foundIn = p; }
                    }
                if (matches > 1) throw new ApiException("'" + name + "' fits " + matches + " kerbals aboard (" + string.Join(", ", aboard.ToArray()) + "). Give the full name.");
            }
            if (found == null)
                throw new ApiException(aboard.Count == 0 ? "No kerbal is aboard '" + v.GetDisplayName() + "'."
                    : "No kerbal named '" + name + "' is aboard '" + v.GetDisplayName() + "'. Aboard: " + string.Join(", ", aboard.ToArray()) + ".");
            seat = foundIn;
            return found;
        }

        /// <summary>The part the kerbal goes to: one that has seats, of several that match the nearest with a free one.</summary>
        static Part Destination(Vessel v, string selector, Part from)
        {
            List<Part> named = PartApi.Select(v.parts, selector);
            Part best = null, full = null, same = null;
            float bestDistance = float.MaxValue;
            foreach (Part p in named)
            {
                if (p.CrewCapacity <= 0) continue;
                if (p == from) { same = p; continue; }
                if (p.protoModuleCrew.Count >= p.CrewCapacity) { full = p; continue; }
                float d = (p.transform.position - from.transform.position).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = p; }
            }
            if (best != null) return best;
            if (full != null)
            {
                var who = new List<string>();
                foreach (ProtoCrewMember k in full.protoModuleCrew) if (k != null) who.Add(k.name);
                throw new ApiException("Not moved: " + full.partInfo.title + " is full (" + full.CrewCapacity + (full.CrewCapacity == 1 ? " seat: " : " seats: ") + string.Join(", ", who.ToArray()) + "). Move one of them out first, or name another part (ksp_crew seats lists them).");
            }
            if (same != null) throw new ApiException("Not moved: the kerbal already sits in " + same.partInfo.title + ".");
            throw new ApiException("Not moved: '" + selector + "' has no seats (" + named[0].partInfo.title + "). ksp_crew seats lists the parts that have.");
        }

        static IEnumerator Transfer(Call c)
        {
            Args a = c.Args;
            Vessel v = Craft();
            string name = a.Str("kerbal") ?? a.Str("name");
            string to = a.Str("to") ?? a.Str("into") ?? a.Str("part");
            if (string.IsNullOrEmpty(name)) throw new ApiException("Say which kerbal: kerbal=<name> (ksp_crew seats lists who sits where).");
            if (string.IsNullOrEmpty(to)) throw new ApiException("Say where to: to=<the part's id or name> (ksp_crew seats lists the parts that have seats).");

            ProtoCrewMember k = Find(v, name.Trim(), out Part from);
            Part dest = Destination(v, to, from);
            // (the game's own rule, the one its Transfer Crew button follows)
            if (!from.crewTransferAvailable) throw new ApiException("Not moved: the game does not allow crew transfer out of " + from.partInfo.title + ". The way out of it is the hatch (ksp_eva start).");
            if (!dest.crewTransferAvailable) throw new ApiException("Not moved: the game does not allow crew transfer into " + dest.partInfo.title + ". The way into it is its hatch (ksp_eva board into=" + PartApi.IdOf(dest) + ").");

            from.RemoveCrewmember(k);
            dest.AddCrewmember(k);
            if (k.seat != null) k.seat.SpawnCrew();
            GameEvents.onCrewTransferred.Fire(new GameEvents.HostedFromToAction<ProtoCrewMember, Part>(k, from, dest));
            Vessel.CrewWasModified(v);
            // (the portraits and the seats inside are drawn again a frame later, as the game's own transfer does)
            v.DespawnCrew();
            yield return null;
            if (v != null && v.loaded) v.SpawnCrew();

            bool there = dest != null && dest.protoModuleCrew.Contains(k);
            if (!there) throw new ApiException("The transfer was made but " + k.name + " does not read as sitting in " + dest.partInfo.title + " afterwards. ksp_crew seats shows where everyone is now.");
            BridgeHost.Instance?.Note(k.name + " moved from " + from.partInfo.title + " to " + dest.partInfo.title + " inside " + v.GetDisplayName());
            var r = new JObj().Add("moved", k.name).Add("role", string.IsNullOrEmpty(k.trait) ? "none" : k.trait.ToLowerInvariant())
                .Add("from", Describe(from)).Add("to", Describe(dest)).Add("craft", v.GetDisplayName());
            // (a pod left empty no longer steers the craft: said here, not found out at the next burn)
            // (the game works out the craft's control again over the next frames: read it after them, not at once)
            for (int i = 0; i < 20; i++) yield return null;
            if (v != null && v.loaded && !v.IsControllable)
                r.Add("warning", "The craft has no control now: " + from.partInfo.title + " was left without the crew it needs to fly the craft and nothing else aboard controls it. Move a kerbal (a pilot keeps the SAS modes) back into a command part before any burn.");
            c.Result = r;
        }
    }
}
// Change log:
// 2026-12-29 - 1.0.0: R4-425 (r5): new. crew_transfer and crew_seats.
//-------------------------------------------------------------------------------------/
