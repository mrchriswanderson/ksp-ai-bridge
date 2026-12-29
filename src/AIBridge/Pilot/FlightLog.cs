using System;
using System.Collections.Generic;
using AIBridge.Api;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// A running record of what happened in flight (staging, explosions, sphere-of-influence changes...).
    /// An AI polls every few seconds at best, so the game has to remember what it would otherwise miss.
    /// </summary>
    public sealed class FlightLog
    {
        // FORK: R4-340 (r4) -- Loud and Contract kept per entry: the event that ended a wait is named in its reply
        struct Entry { public int Id; public double UT, MET; public string Text; public bool Loud, Contract; }

        readonly List<Entry> entries = new List<Entry>();
        int nextId = 1;
        bool hooked;
        double lastJointBreakUT = -100, lastStageUT = -100;
        // FORK: R4-57 (r4) -- when the flown craft last came off rails (the end of a warp)
        double lastOffRailsUT = -100;
        // FORK: R4-74 (r4) -- "an autostrut gave way ... nothing came off" about ten times a flight, each within 2 s of a warp's end,
        // a sphere-of-influence change or the craft's first frames on the pad, with no break in the game's log: the game making its
        // autostruts again, reported before its own off-rails event (so the R4-57 window after it never applied), and after a physics
        // warp, which has no off-rails at all. Such a line is now held 2 s of game time: dropped when the craft came off rails, the warp
        // rate changed or the craft changed sphere of influence within 3 s either side, when it went with no force (taken apart, not
        // pulled apart), or when the part has an autostrut again; told otherwise.
        double lastSettleUT = -100;
        sealed class HeldBreak { public PartJoint Joint; public Part Host, Target; public float Force; public double UT; public int Frames; public string Text; public bool ComesOff; }

        // FORK: R4-256 (r4) -- when the flown craft (or a craft it touched) last undocked: the game rebuilds the joints around the ports,
        // which a joint break reads as a part coming off (a probe kept all its parts; the event named the other craft)
        double lastUndockUT = -100;
        const double UndockWindowS = 60;
        readonly List<HeldBreak> held = new List<HeldBreak>();

        public int LastId => nextId - 1;

        // FORK: R4-145 (r4) -- the id of the last entry that ends a wait or a warp (stop_on_event). A quiet entry is listed and recorded
        // with the others but ends neither: a contract objective that comes and goes (ContractWatch). Upstream: every entry ended both.
        int lastLoudId;
        public int LastLoudId => lastLoudId;

        // FORK: R4-340 (r4) -- the last loud entry that is not contract news (ContractWatch: an objective's first "now met", a contract
        // accepted, completed, failed ...). A wait with an until ends only on these unless asked (stop_on_contract): an outpost
        // contract's "Maintain stability" first met at lift-off ended a wait for speed_above 190 after 0.1 s, the throttle was cut at
        // 79 m and an uncrewed lob fell back on the pad (test-12, 2026-12-15).
        int lastLoudNotContractId;
        public int LastLoudNotContractId => lastLoudNotContractId;

        public void Add(string text) => Add(text, false);

        public void Add(string text, bool quiet) => Add(text, quiet, false);

        // FORK: R4-340 (r4) -- contract: contract news (ContractWatch)
        public void Add(string text, bool quiet, bool contract)
        {
            double ut = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0;
            Vessel v = FlightGlobals.ActiveVessel;
            int id = nextId++;
            if (!quiet) { lastLoudId = id; if (!contract) lastLoudNotContractId = id; }
            entries.Add(new Entry { Id = id, UT = ut, MET = v != null ? v.missionTime : 0, Text = text, Loud = !quiet, Contract = contract });
            if (entries.Count > 500) entries.RemoveRange(0, entries.Count - 500);
            Autopilot.I?.Narrator.OnLog(text);
        }

        // FORK: cs18 -- sec. 3.10: how many events after id a reader was not given, those cut to its max and those already gone from the log's 500
        public int NotShown(int id, int shown)
        {
            if (id < 0) id = 0;
            int oldest = entries.Count > 0 ? entries[0].Id : nextId, kept = 0;
            foreach (Entry e in entries) if (e.Id > id) kept++;
            return System.Math.Max(0, oldest - 1 - id) + kept - shown;
        }

        // FORK: cs17 -- F40: the recorder stamps each line with the time it happened, not the time it read it
        public void ForEachSince(int id, Action<double, double, string> each)
        {
            foreach (Entry e in entries) if (e.Id > id) each(e.UT, e.MET, e.Text);
        }

        /// <summary>FORK: R4-340 (r4) -- the first loud entry after id (contract news only when withContract), or null.</summary>
        public string FirstLoudSince(int id, bool withContract)
        {
            foreach (Entry e in entries)
                if (e.Id > id && e.Loud && (withContract || !e.Contract)) return e.Text;
            return null;
        }

        public List<object> Since(int id, int max)
        {
            var list = new List<object>();
            foreach (Entry e in entries)
            {
                if (e.Id <= id) continue;
                list.Add(new JObj().Add("id", e.Id).Add("met", Math.Round(e.MET, 1)).Add("event", e.Text));
            }
            if (list.Count > max) list.RemoveRange(0, list.Count - max);
            return list;
        }

        public void Hook()
        {
            if (hooked) return;
            hooked = true;
            GameEvents.onStageActivate.Add(OnStage);
            GameEvents.onPartDie.Add(OnPartDie);
            GameEvents.onCrash.Add(OnCrash);
            GameEvents.onCrashSplashdown.Add(OnCrash);
            GameEvents.onCrewKilled.Add(OnCrewKilled);
            GameEvents.onVesselSituationChange.Add(OnSituation);
            GameEvents.onVesselSOIChanged.Add(OnSoi);
            GameEvents.onPartCouple.Add(OnCouple);
            GameEvents.onPartUndock.Add(OnUndock);   // FORK: R4-256 (r4) -- an instance method (EventData.Add throws on a static handler)
            GameEvents.onPartJointBreak.Add(OnJointBreak);
            GameEvents.onVesselChange.Add(OnVesselChange);
            GameEvents.onLaunch.Add(OnLaunch);
            GameEvents.onVesselGoOffRails.Add(OnOffRails); // FORK: R4-57 (r4)
            GameEvents.onTimeWarpRateChanged.Add(OnWarpRate); // FORK: R4-74 (r4)
            // FORK: R4-63 (r4) -- what the game says broke a part, kept for its "part destroyed" line; instance methods (EventData.Add throws on a static handler)
            GameEvents.onPartWillDie.Add(OnPartWillDie);
            GameEvents.onCollision.Add(OnCollisionReport);
            GameEvents.onOverheat.Add(OnOverheatReport);
            GameEvents.onOverPressure.Add(OnOverPressureReport);
            GameEvents.onOverG.Add(OnOverGReport);
        }

        public void Unhook()
        {
            if (!hooked) return;
            hooked = false;
            GameEvents.onStageActivate.Remove(OnStage);
            GameEvents.onPartDie.Remove(OnPartDie);
            GameEvents.onCrash.Remove(OnCrash);
            GameEvents.onCrashSplashdown.Remove(OnCrash);
            GameEvents.onCrewKilled.Remove(OnCrewKilled);
            GameEvents.onVesselSituationChange.Remove(OnSituation);
            GameEvents.onVesselSOIChanged.Remove(OnSoi);
            GameEvents.onPartCouple.Remove(OnCouple);
            GameEvents.onPartUndock.Remove(OnUndock);   // FORK: R4-256 (r4)
            GameEvents.onPartJointBreak.Remove(OnJointBreak);
            GameEvents.onVesselChange.Remove(OnVesselChange);
            GameEvents.onLaunch.Remove(OnLaunch);
            GameEvents.onVesselGoOffRails.Remove(OnOffRails); // FORK: R4-57 (r4)
            GameEvents.onTimeWarpRateChanged.Remove(OnWarpRate); // FORK: R4-74 (r4)
            GameEvents.onPartWillDie.Remove(OnPartWillDie);  // FORK: R4-63 (r4)
            GameEvents.onCollision.Remove(OnCollisionReport);
            GameEvents.onOverheat.Remove(OnOverheatReport);
            GameEvents.onOverPressure.Remove(OnOverPressureReport);
            GameEvents.onOverG.Remove(OnOverGReport);
        }

        static bool IsActive(Vessel v) => v != null && v == FlightGlobals.ActiveVessel;

        void OnStage(int stage)
        {
            lastStageUT = Planetarium.GetUniversalTime();
            lastStageNumber = stage;   // FORK: R4-423 (r5)
            // FORK: R4-173 (r4) -- who fired it and why: the bridge's own stagings carry their reason (AutoStager.ActivateNextStage);
            // any other is the player's, a part's or another mod's
            string why = AutoStager.WhyNow();
            Add("stage " + stage + " activated" + (why != null ? " by the bridge: " + why : " (not by the bridge: the player, the game or another mod)"));
        }

        // FORK: R4-63 (r4) -- a lost part said which part, where on the craft and why. "part destroyed: FL-T400 Fuel Tank" with
        // a craft of six such tanks, the debris gone from the vessel list and no cause left nobody able to tell which tank
        // went 1.1 s after the boosters separated, or what hit it. Upstream: "part destroyed: <title>".
        struct Cause { public double UT; public string Text; public Vector3d Where; public Part Origin; }
        readonly List<Cause> causes = new List<Cause>();
        readonly Dictionary<uint, string> dying = new Dictionary<uint, string>();
        double debrisWindowUT = -100;
        int debrisLines;

        void Remember(EventReport r, string what)
        {
            try
            {
                if (r?.origin == null) return;
                double ut = Planetarium.GetUniversalTime();
                causes.RemoveAll(c => ut - c.UT > 3.0 || c.Origin == null);
                if (causes.Count > 60) causes.RemoveRange(0, causes.Count - 60);
                string other = string.IsNullOrEmpty(r.other) ? null : r.other.Split('^')[0];
                causes.Add(new Cause { UT = ut, Origin = r.origin, Where = r.origin.transform.position, Text = what + (other != null && what.StartsWith("collision", StringComparison.Ordinal) ? " with " + other : "") });
            }
            catch (Exception ex) { BridgeHost.LogWarn("part-lost cause: " + ex.Message); }
        }

        void OnCollisionReport(EventReport r) => Remember(r, "collision");
        void OnOverheatReport(EventReport r) => Remember(r, "overheated");
        void OnOverPressureReport(EventReport r) => Remember(r, "over its pressure limit");
        void OnOverGReport(EventReport r) => Remember(r, "over its g limit");

        void OnPartWillDie(Part p)
        {
            try
            {
                if (p == null || p.vessel == null) return;
                if (Removing.Contains(p.flightID)) return;  // FORK: cs67 (r4) R2
                if (dying.Count > 100) dying.Clear();
                if (IsActive(p.vessel)) { dying[p.flightID] = Describe(p); return; }
                // a part of a craft just separated: its cause now, while its colliders still stand (at its death they are gone,
                // and the first part looked at read as touching it: a pod 15 m away "at a gap of 0 m")
                if (Planetarium.GetUniversalTime() - lastStageUT <= 20) dying[p.flightID] = CauseOf(p, out bool _);
            }
            catch (Exception ex) { BridgeHost.LogWarn("part-lost detail: " + ex.Message); }
        }

        // FORK: cs67 (r4) R2 -- the parts Simulation mode takes off a craft (drop_stages_to): no "part destroyed" line for them, it says what it took off
        public static readonly HashSet<uint> Removing = new HashSet<uint>();

        // FORK: R4-178 (r4) -- parts the craft flown lost lately (game time of the first and the last, how many, a few titles)
        public double LostSinceUT = -1e9, LostLastUT = -1e9;
        // FORK: R4-252 (r4) -- every part the craft flown lost (destroyed, or come off by force: not decouplers, staging or wheels), counted
        // up for the part_lost condition, which compares with its own first reading; and the last one said
        public static int PartsLostTotal;
        public static string LastPartLost;
        public int LostCount;
        public readonly List<string> LostTitles = new List<string>();

        /// <summary>R4-178: "the craft lost 9 parts (...) in the last 6 s of game time", for a refusal they explain; null if none in 2 minutes.</summary>
        public string RecentLosses()
        {
            double now = Planetarium.GetUniversalTime();
            if (LostCount == 0 || now - LostLastUT > 120 || now < LostSinceUT) return null;   // (or the clock went back: a revert, a quickload)
            return "the craft lost " + LostCount + " part" + (LostCount == 1 ? "" : "s") + " (" + string.Join(", ", LostTitles.ToArray()) + (LostCount > LostTitles.Count ? ", ..." : "")
                + ") from " + Math.Round(now - LostSinceUT) + " s ago, the last " + Math.Round(now - LostLastUT) + " s ago";
        }

        void OnPartDie(Part p)
        {
            if (p == null) return;
            if (Removing.Contains(p.flightID)) return;  // FORK: cs67 (r4) R2
            if (IsActive(p.vessel))
            {
                string text;
                if (!dying.TryGetValue(p.flightID, out text))
                {
                    try { text = Describe(p); } catch (Exception) { text = "part destroyed: " + p.partInfo.title + " [id " + p.flightID + "]"; }
                }
                dying.Remove(p.flightID);
                Add(text);
                PartsLostTotal++; LastPartLost = text;   // FORK: R4-252 (r4)
                // FORK: R4-178 (r4) -- the craft flown's own losses, kept for a refusal that they explain ("No stages left" after the
                // decoupler burnt off)
                double now = Planetarium.GetUniversalTime();
                if (now - LostSinceUT > 120) { LostSinceUT = now; LostCount = 0; LostTitles.Clear(); }
                LostCount++; LostLastUT = now;
                if (LostTitles.Count < 6 && p.partInfo != null && !LostTitles.Contains(p.partInfo.title)) LostTitles.Add(p.partInfo.title);
                return;
            }
            // Parts of a craft just separated from this one (boosters, a dropped stage) going within 200 m: named, so a
            // booster coming back into the craft shows. At most eight lines in the 20 s after a staging.
            try
            {
                Vessel me = FlightGlobals.ActiveVessel;
                double ut = Planetarium.GetUniversalTime();
                if (me == null || p.vessel == null || !p.vessel.loaded || ut - lastStageUT > 20) return;
                if (debrisWindowUT != lastStageUT) { debrisWindowUT = lastStageUT; debrisLines = 0; }
                double d = (p.transform.position - me.CoMD).magnitude;
                if (d > 200 || ++debrisLines > 8) return;
                if (!dying.TryGetValue(p.flightID, out string cause)) cause = ": the game reported no cause";
                dying.Remove(p.flightID);
                Add("debris destroyed: " + p.partInfo.title + " [id " + p.flightID + "] on '" + p.vessel.GetDisplayName() + "', " + Math.Round(d) + " m from '" +
                    me.GetDisplayName() + "', " + Math.Round(ut - lastStageUT, 1) + " s after the last staging" + cause);
            }
            catch (Exception ex) { BridgeHost.LogWarn("part-lost detail: " + ex.Message); }
        }

        /// <summary>The "part destroyed" line for a part of the flown craft, taken while it is still attached.</summary>
        string Describe(Part p)
        {
            Vessel v = p.vessel;
            var sb = new System.Text.StringBuilder("part destroyed: " + p.partInfo.title + " [id " + p.flightID + "] on '" + v.GetDisplayName() + "'");
            var where = new List<string>();
            if (p.parent != null) where.Add((p.parent.children.Count > 1 && p.attachMode == AttachModes.SRF_ATTACH ? "on the side of " : "on ") + p.parent.partInfo.title + " [id " + p.parent.flightID + "]");
            int depth = 0;
            for (Part q = p; q.parent != null && depth < 500; q = q.parent) depth++;
            Part root = v.rootPart;
            // FORK: R4-225 (r4) -- and the angle round the root's axis, as ksp_vessel_parts' "where" and ksp_build's radial angle count it
            if (root != null && root != p && PartPlace.Of(p, out PartPlace.Place w))
            {
                where.Add(depth + (depth == 1 ? " joint" : " joints") + " from the root (" + root.partInfo.title + "), " + Math.Round(Math.Abs(w.Height), 1) + " m " + (w.Height >= 0 ? "above" : "below") +
                          " it along its axis and " + Math.Round(w.OffAxis, 1) + " m off it" + (w.HasAngle ? " at angle " + (Math.Round(w.Angle) % 360) : ""));
            }
            else if (root == p) where.Add("the root part");
            if (where.Count > 0) sb.Append(" (" + string.Join("; ", where.ToArray()) + ")");
            sb.Append(CauseOf(p, out bool _));
            sb.Append("; at " + Math.Round(v.altitude) + " m, " + Math.Round(v.srfSpeed) + " m/s, q " + Math.Round(v.dynamicPressurekPa, 1) + " kPa, " + Math.Round(v.geeForce, 1) + " g");
            double sinceStage = Planetarium.GetUniversalTime() - lastStageUT;
            if (sinceStage < 20) sb.Append(", " + Math.Round(sinceStage, 1) + " s after the last staging");
            return sb.ToString();
        }

        /// <summary>
        /// ": cause" for a part going now: what the game reported for it in the last second (a collision, a crash, heat,
        /// pressure, g); else its own temperature, g or pressure past the limit; else the nearest part of another craft
        /// touching it, with how fast they closed. Empty when nothing is known.
        /// </summary>
        string CauseOf(Part p, out bool known)
        {
            known = true;
            double ut = Planetarium.GetUniversalTime();
            for (int n = causes.Count - 1; n >= 0; n--)
                if (causes[n].Origin == p && ut - causes[n].UT < 1.0) return ": " + causes[n].Text + Partner(p);
            if (p.maxTemp > 0 && p.temperature >= 0.97 * p.maxTemp) return ": overheated (" + Math.Round(p.temperature) + " of " + Math.Round(p.maxTemp) + " K)";
            if (p.skinMaxTemp > 0 && p.skinTemperature >= 0.97 * p.skinMaxTemp) return ": its skin overheated (" + Math.Round(p.skinTemperature) + " of " + Math.Round(p.skinMaxTemp) + " K)";
            if (p.vessel != null && p.gTolerance > 0 && p.vessel.geeForce > p.gTolerance) return ": over its g limit (" + Math.Round(p.vessel.geeForce, 1) + " of " + Math.Round(p.gTolerance) + " g)";
            if (p.maxPressure > 0 && p.staticPressureAtm * 101.325 > p.maxPressure) return ": over its pressure limit";
            string partner = Partner(p);
            if (partner.Length > 0) return ": the game reported no cause; touching it then" + partner;
            // a part of another craft that reported a collision close by in the last second
            for (int n = causes.Count - 1; n >= 0; n--)
                if (ut - causes[n].UT < 1.0 && causes[n].Origin != null && causes[n].Origin.vessel != p.vessel && (causes[n].Where - (Vector3d)p.transform.position).magnitude < 8)
                    return ": the game reported no cause; " + causes[n].Origin.partInfo.title + " [id " + causes[n].Origin.flightID + "] on '" + causes[n].Origin.vessel?.GetDisplayName() + "' reported a collision " +
                           Math.Round((causes[n].Where - (Vector3d)p.transform.position).magnitude, 1) + " m away";
            known = false;
            return ": the game reported no cause";
        }

        /// <summary>" (X [id] on 'craft', 0.2 m apart; relative speed 16 m/s, 1 m/s of it toward each other)" for the nearest part of another craft within 1.5 m, or "".</summary>
        static string Partner(Part p)
        {
            Part best = null;
            double gap = 1.5;
            Vector3 at = p.transform.position;
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
            {
                if (o == null || o == p.vessel || o.parts == null) continue;
                if ((o.CoMD - (Vector3d)at).magnitude > 60 + o.vesselSize.magnitude) continue;
                foreach (Part q in o.parts)
                {
                    if (q == null || (q.transform.position - at).magnitude > 25) continue;
                    double g = Gap(p, q);
                    if (g < gap) { gap = g; best = q; }
                }
            }
            if (best == null) return "";
            string speeds = "";
            if (p.Rigidbody != null && best.Rigidbody != null)
            {
                // (toward each other: along the line between the two parts' middles; a booster sliding down the side of a tank has
                // a high relative speed and next to none of it toward the tank)
                Vector3 rel = best.Rigidbody.velocity - p.Rigidbody.velocity, toP = (at - best.transform.position).normalized;
                double toward = Vector3.Dot(rel, toP);
                speeds = "; relative speed " + Math.Round(rel.magnitude, 1) + " m/s, " + Math.Round(Math.Abs(toward), 1) + " m/s of it " + (toward >= 0 ? "toward each other" : "apart");
            }
            return ": " + best.partInfo.title + " [id " + best.flightID + "] on '" + best.vessel.GetDisplayName() + "', " + (gap < 0.05 ? "in contact" : Math.Round(gap, 2) + " m apart") + speeds;
        }

        /// <summary>The gap between two parts' colliders (0 when touching or overlapping; MaxValue when it cannot be told).</summary>
        static double Gap(Part a, Part b)
        {
            double best = double.MaxValue;
            // (never closer than their bounding spheres allow: a collider that is switched off or on an inactive object gives
            // back the point it was asked about, which reads as touching)
            Bounds ba = a.GetPartRendererBound(), bb = b.GetPartRendererBound();
            double floor = ba.size.sqrMagnitude > 0 && bb.size.sqrMagnitude > 0 ? (ba.center - bb.center).magnitude - ba.extents.magnitude - bb.extents.magnitude : double.MinValue;
            foreach (Collider ca in a.GetComponentsInChildren<Collider>())
            {
                if (ca == null || !ca.enabled || !ca.gameObject.activeInHierarchy || ca.isTrigger || (ca is MeshCollider ma && !ma.convex)) continue;
                foreach (Collider cb in b.GetComponentsInChildren<Collider>())
                {
                    if (cb == null || !cb.enabled || !cb.gameObject.activeInHierarchy || cb.isTrigger || (cb is MeshCollider mb && !mb.convex)) continue;
                    Vector3 onB = cb.ClosestPoint(ca.bounds.center), onA = ca.ClosestPoint(onB);
                    best = Math.Min(best, (onA - onB).magnitude);
                }
            }
            if (best < floor - 0.5) return double.MaxValue;
            return best;
        }
        void OnCrash(EventReport r)
        {
            Remember(r, "crashed into " + (string.IsNullOrEmpty(r?.other) ? "something" : r.other.Split('^')[0]));  // FORK: R4-63 (r4)
            if (r?.origin == null || !IsActive(r.origin.vessel)) return;
            // Names of planets arrive with a grammar tag on the end ("Kerbin^N"); drop it.
            string other = string.IsNullOrEmpty(r.other) ? "something" : r.other.Split('^')[0];
            Add("crash: " + r.origin.partInfo.title + " hit " + other);
        }

        void OnCrewKilled(EventReport r) => Add("crew member killed: " + (r?.sender ?? "unknown"));

        // FORK: R4-96 (r4) -- a change between the ground and the air (LANDED, SPLASHED, PRELAUNCH and FLYING, SUB_ORBITAL) is held for
        // 2 s of game time and 25 steps: a landed probe on the Mun read LANDED -> SUB_ORBITAL -> LANDED within 0.3-1 s again and again
        // (going on and off rails), and each flick was a flight event that ended a ksp_warp ("stopped_because": "flight event", five
        // warps cut in one wait). A change that stands is told as before, 2 s late; one that goes back is a quiet line (listed, ends
        // nothing), at most one in 10 s with the count. Other changes (orbit, escape) are told at once.
        Vessel.Situations heldFrom, heldTo;
        double heldSince = double.NaN, flickerToldUT = -1e9;
        int heldSteps, flickers;
        Guid heldVessel;

        static bool OnGround(Vessel.Situations s) => s == Vessel.Situations.LANDED || s == Vessel.Situations.SPLASHED || s == Vessel.Situations.PRELAUNCH;
        static bool InAir(Vessel.Situations s) => s == Vessel.Situations.FLYING || s == Vessel.Situations.SUB_ORBITAL;

        void OnSituation(GameEvents.HostedFromToAction<Vessel, Vessel.Situations> a)
        {
            if (!IsActive(a.host)) return;
            double ut = Planetarium.GetUniversalTime();
            if (!double.IsNaN(heldSince))
            {
                if (a.host.id == heldVessel && a.to == heldFrom) { heldSince = double.NaN; Flicker(ut); return; }
                TellHeld();
            }
            if ((OnGround(a.from) && InAir(a.to)) || (InAir(a.from) && OnGround(a.to)))
            {
                heldFrom = a.from; heldTo = a.to; heldSince = ut; heldSteps = 0; heldVessel = a.host.id;
                return;
            }
            Add("situation changed: " + a.from + " -> " + a.to);
        }

        void TellHeld()
        {
            if (double.IsNaN(heldSince)) return;
            heldSince = double.NaN;
            Add("situation changed: " + heldFrom + " -> " + heldTo);
        }

        void Flicker(double ut)
        {
            flickers++;
            if (ut - flickerToldUT < 10.0) return;
            flickerToldUT = ut;
            Add("situation flicked " + heldFrom + " -> " + heldTo + " -> " + heldFrom + (flickers > 1 ? " (" + flickers + " times since the last such line)" : "")
                + " within 2 s: not a change, so no wait or warp ends for it", true);
            flickers = 0;
        }

        /// <summary>FORK: R4-96 (r4) -- every step: a held ground/air change told once it has stood 2 s and 25 steps; dropped if the craft changed.</summary>
        void TickSituation()
        {
            if (double.IsNaN(heldSince)) return;
            Vessel v = FlightGlobals.ActiveVessel;
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || v == null || v.id != heldVessel) { heldSince = double.NaN; return; }
            heldSteps++;
            if (Planetarium.GetUniversalTime() - heldSince < 2.0 || heldSteps < 25) return;
            if (v.situation == heldFrom) { heldSince = double.NaN; Flicker(Planetarium.GetUniversalTime()); }
            else TellHeld();
        }

        void OnSoi(GameEvents.HostedFromToAction<Vessel, CelestialBody> a)
        {
            if (IsActive(a.host)) lastSettleUT = Planetarium.GetUniversalTime();  // FORK: R4-74 (r4)
            if (IsActive(a.host)) Add("entered the sphere of influence of " + Places.Name(a.to) + " (left " + Places.Name(a.from) + ")");
        }

        void OnCouple(GameEvents.FromToAction<Part, Part> a)
        {
            if (a.to != null && a.from != null && (IsActive(a.to.vessel) || IsActive(a.from.vessel)))
            {
                // Docking and undocking rebuild the joints around the ports, which looks like breakage.
                lastStageUT = Planetarium.GetUniversalTime();
                Add("docked: " + a.from.partInfo.title + " to " + a.to.partInfo.title);
            }
        }

        // FORK: R4-256 (r4) -- an undock of a port on the flown craft (or on a craft docked to it until now)
        void OnUndock(Part port)
        {
            if (port != null && port.vessel != null && IsActive(port.vessel) && Planetarium.fetch != null) lastUndockUT = Planetarium.GetUniversalTime();
        }

        void OnJointBreak(PartJoint joint, float force)
        {
            if (joint == null || joint.Host == null || !IsActive(joint.Host.vessel)) return;
            // FORK: cs67 (r4) R2 test -- a joint of a part Simulation mode takes off (drop_stages_to) is not a failure
            if (Removing.Contains(joint.Host.flightID) || (joint.Target != null && Removing.Contains(joint.Target.flightID))) return;
            // (how far it had been pulled apart when it went, for the account of the craft's strain)
            Api.StructureApi.Broke(joint, force);
            // Decouplers break their own joint when they fire; that is not a failure.
            if (IsSeparator(joint.Host) || IsSeparator(joint.Target)) return;
            double ut = Planetarium.GetUniversalTime();
            // Staging rebuilds the joints of legs and wheels; those are not failures either.
            if (Math.Abs(ut - lastStageUT) < 1.5 || joint.Host.FindModuleImplementing<ModuleWheelBase>() != null) return;
            if (ut - lastJointBreakUT < 1.0) return;
            lastJointBreakUT = ut;
            // FORK: R4-57 (r4) -- the craft named, and a part's own attachment (it comes off) told apart from a strut or an
            // autostrut giving way (nothing comes off): six "structural failure" events with the craft whole read as some
            // debris breaking up; upstream: "structural failure at <part>" for every joint
            string craft = " on '" + joint.Host.vessel.GetDisplayName() + "'";
            bool comesOff = joint == joint.Host.attachJoint || (joint.Target != null && joint == joint.Target.attachJoint);
            if (comesOff && joint.Target != null && ut - lastUndockUT >= 0 && ut - lastUndockUT <= UndockWindowS)
            {
                // FORK: R4-256 (r4) -- after an undock it is held 2 s and told only if the two parts are on different craft by then
                held.Add(new HeldBreak { Joint = joint, Host = joint.Host, Target = joint.Target, Force = force, UT = ut, ComesOff = true,
                    Text = "structural failure at " + joint.Host.partInfo.title + " (it came off " + joint.Target.partInfo.title + ")" });
            }
            else if (comesOff)
            {
                PartsLostTotal++; LastPartLost = "structural failure at " + joint.Host.partInfo.title;   // FORK: R4-252 (r4)
                Add("structural failure at " + joint.Host.partInfo.title + craft + (joint.Target != null ? " (it came off " + joint.Target.partInfo.title + ")" : ""));
            }
            else if (!(joint.Host is CompoundPart) && ut - lastOffRailsUT < 3.0)
                return; // an autostrut snapping in the first physics frames after a warp: the game makes it again (seen at every warp-out)
            else
            {
                string text = (joint.Host is CompoundPart ? "a strut broke at " : "an autostrut gave way at ") + joint.Host.partInfo.title + craft
                    + (joint.Target != null ? " (to " + joint.Target.partInfo.title + ")" : "") + ": nothing came off";
                if (joint.Host is CompoundPart) Add(text);
                else held.Add(new HeldBreak { Joint = joint, Host = joint.Host, Target = joint.Target, Force = force, UT = ut, Text = text });  // FORK: R4-74 (r4)
            }
        }

        // FORK: R4-74 (r4) -- every physics step: held autostrut lines told or dropped once 2 s of game time (and 25 steps) have passed
        // FORK: R4-423 (r5) -- a solar panel, an antenna or a radiator that BREAKS. The game has no event for it and wrote nothing:
        // a panel read "retracted" after the fairing left and "broken" in orbit, and nobody could say when or why. Read here a
        // few times a second on the craft being flown; the line says which part, what it was doing, where, and what else
        // happened in that second (a staging, a collision the game reported).
        readonly Dictionary<uint, ModuleDeployablePart.DeployState> deployWas = new Dictionary<uint, ModuleDeployablePart.DeployState>();
        Vessel deployVessel;
        int deploySteps, lastStageNumber = -1;
        /// <summary>How many deployable parts of the craft flown have broken in this flight scene (for conditions and tests).</summary>
        public static int DeployablesBrokenTotal;

        void TickDeployables()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || Planetarium.fetch == null) { deployWas.Clear(); deployVessel = null; return; }
            if (++deploySteps < 10) return;
            deploySteps = 0;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || !v.loaded || v.packed || v.isEVA) return;
            // (another craft in focus: its parts are read once before anything is told of them)
            if (v != deployVessel) { deployVessel = v; deployWas.Clear(); }
            try
            {
                foreach (Part p in v.parts)
                {
                    if (p == null || p.Modules == null) continue;
                    foreach (PartModule m in p.Modules)
                    {
                        if (!(m is ModuleDeployablePart d)) continue;
                        bool had = deployWas.TryGetValue(p.flightID, out ModuleDeployablePart.DeployState was);
                        deployWas[p.flightID] = d.deployState;
                        if (!had || was == ModuleDeployablePart.DeployState.BROKEN || d.deployState != ModuleDeployablePart.DeployState.BROKEN) break;
                        DeployablesBrokenTotal++;
                        double sinceStage = Planetarium.GetUniversalTime() - lastStageUT;
                        string cause = CauseOf(p, out bool known);
                        Add(p.partInfo.title + " [id " + p.flightID + "] BROKE (it was " + was.ToString().ToLowerInvariant() + ")" + (known ? cause : ": the game reported no cause")
                            + "; at " + Math.Round(v.altitude) + " m, " + Math.Round(v.srfSpeed) + " m/s, q " + Math.Round(v.dynamicPressurekPa, 2) + " kPa, " + Math.Round(v.geeForce, 1) + " g"
                            + (sinceStage < 20 ? ", " + Math.Round(sinceStage, 1) + " s after stage " + lastStageNumber + " fired" : ", no staging in the 20 s before")
                            + ". It gives no power, signal or cooling now; an engineer on EVA can repair it (ksp_eva repair).");
                        break;
                    }
                }
            }
            catch (Exception ex) { BridgeHost.LogWarn("deployable watch: " + ex.Message); }
        }

        public void Tick()
        {
            TickSituation();   // FORK: R4-96 (r4)
            TickDeployables(); // FORK: R4-423 (r5)
            if (held.Count == 0) return;
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || Planetarium.fetch == null) { held.Clear(); return; }
            double ut = Planetarium.GetUniversalTime();
            for (int n = held.Count - 1; n >= 0; n--)
            {
                HeldBreak b = held[n];
                b.Frames++;
                if (ut - b.UT < 2.0 || b.Frames < 25) continue;
                held.RemoveAt(n);
                string why = null;
                if (b.ComesOff)
                {
                    // FORK: R4-256 (r4) -- a part that "came off" just after an undock: told only if it is no longer on the craft of the part
                    // it sat on (the game rebuilt the joints around the ports otherwise); the craft named as it is now
                    bool apart = b.Host == null || b.Target == null || b.Host.vessel == null || b.Target.vessel == null || b.Host.vessel != b.Target.vessel;
                    BridgeHost.Log("flight log: " + (apart ? "told: " : "not told (both parts still on one craft after an undock: the joints around the ports were rebuilt): ") + b.Text);
                    if (apart && b.Host != null && b.Host.vessel != null && IsActive(b.Host.vessel))
                    {
                        PartsLostTotal++; LastPartLost = "structural failure at " + (b.Host.partInfo != null ? b.Host.partInfo.title : "a part");
                        Add(b.Text.Replace(" (it came off", " on '" + b.Host.vessel.GetDisplayName() + "' (it came off"));
                    }
                    continue;
                }
                if (Math.Abs(lastSettleUT - b.UT) <= 3.0 || Math.Abs(lastOffRailsUT - b.UT) <= 3.0) why = "the craft had just come off rails, changed warp or changed sphere of influence";
                else if (b.Force <= 0f) why = "it went with no force (taken apart by the game, not pulled apart)";
                else if (StrutBack(b)) why = "the part has an autostrut again";
                BridgeHost.Log("flight log: " + (why != null ? "not told (" + why + "): " : "told: ") + b.Text + " [force " + b.Force.ToString("F1") + ", met " + (b.Host != null && b.Host.vessel != null ? b.Host.vessel.missionTime.ToString("F1") : "?") + "]");
                if (why == null && b.Host != null && b.Host.vessel != null && IsActive(b.Host.vessel)) Add(b.Text + " (not made again within 2 s)");
            }
        }

        /// <summary>Whether the part is joined again, other than to the part it sits on or a part on it: an autostrut made anew.</summary>
        static bool StrutBack(HeldBreak b)
        {
            Part host = b.Host;
            if (host == null || host.gameObject == null || host.vessel == null) return false;
            foreach (PartJoint pj in host.GetComponents<PartJoint>())
            {
                if (pj == null || pj == b.Joint || pj == host.attachJoint || pj.Host != host || pj.Target == null || pj.Target == host.parent || pj.Target.parent == host) continue;
                foreach (ConfigurableJoint cj in host.GetComponents<ConfigurableJoint>())
                    if (cj != null && cj.connectedBody != null && cj.connectedBody == pj.Target.rb) return true;
            }
            return false;
        }

        // FORK: R4-57 (r4) -- the flown craft off rails; an instance method (EventData.Add throws on a static handler)
        void OnOffRails(Vessel v)
        {
            if (IsActive(v)) lastOffRailsUT = Planetarium.GetUniversalTime();
        }

        // FORK: R4-74 (r4) -- the warp rate changed (a physics warp has no off-rails); instance method, as above
        void OnWarpRate()
        {
            if (Planetarium.fetch != null) lastSettleUT = Planetarium.GetUniversalTime();
        }

        static bool IsSeparator(Part p) =>
            p != null && (p.FindModuleImplementing<ModuleDecouplerBase>() != null || p.FindModuleImplementing<LaunchClamp>() != null || p.FindModuleImplementing<ModuleDockingNode>() != null);

        void OnVesselChange(Vessel v)
        {
            if (v != null) Add("now controlling '" + v.GetDisplayName() + "'");
        }

        void OnLaunch(EventReport r)
        {
            // The game also reports a "launch" for the new vessel that staging creates in mid-flight.
            Vessel v = FlightGlobals.ActiveVessel;
            if (v != null && v.radarAltitude > 500 && v.missionTime > 30) return;
            // FORK: cs23 -- F21: a craft put in orbit before it ever lifted off, by dev_set_orbit from the pad, is launched by the game at its first staging there: not a lift-off
            if (v != null && (v.situation == Vessel.Situations.ORBITING || v.situation == Vessel.Situations.ESCAPING))
            {
                Add("mission clock started: the craft's first staging, " + (v.situation == Vessel.Situations.ORBITING ? "in orbit" : "on an escape path") + " (it never lifted off)");
                return;
            }
            Add("lift-off");
        }
    }
}
