using System;
using System.Collections.Generic;
using AIBridge.Api;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: R4-159, R4-170 (r4) -- one warp watchdog (pattern D of the real-time review). Upstream nothing watched the ground in a
    /// warp: a warp by seconds on a Minmus descent (periapsis -1 km) carried the craft into 3,123 m terrain at 176 m/s (R4-159); a rate
    /// warp set the rate and returned with no stop at all, and a ksp_wait did not end it (R4-170); the programs' own rails warps
    /// checked only the target's clearance.
    ///
    /// ImpactUT finds where the path meets the ground (the terrain, turning under the craft; the sea's surface on a world with one).
    /// ksp_warp by time uses it to stop 30 s before (NavApi.WarpCmd, which watches its own warp). Tick, every frame, watches every
    /// other warp on rails: the programs' warp-to, a rate warp, a warp ksp_warp left running, and the player's own; it slows and
    /// stops one that would reach the ground, 30 s before. A rate warp from ksp_warp is also stopped at the end asked for (seconds or
    /// ut), 180 s before the atmosphere (air_lead_s; unless into_atmosphere) and at a sphere-of-influence change; a ksp_wait whose until is met
    /// stops it. Each stop is a flight event.
    /// </summary>
    public static class WarpWatch
    {
        const double GroundLead = 30;   // game seconds before the ground at which a warp ends

        /// <summary>The highest ground of a body above its sea level (m); 0 when unknown.</summary>
        /// <summary>
        /// FORK: R4-178 (r4) -- how long before the air a warp stops by default (was 30 s): time for the AI to act
        /// after it. Sized for a LunaMultiplayer server, where AI Freeze never holds the game and an AI often thinks 30 to 90 s
        /// between two calls: two calls fit. ksp_warp's air_lead_s changes it for one warp.
        /// </summary>
        public const double AirLead = 180;

        /// <summary>R4-178: a warp's air_lead_s, or the default; 10 to 900 s.</summary>
        public static double AirLeadOf(Args a) => a != null && a.Has("air_lead_s") ? Math.Max(10, Math.Min(900, a.Num("air_lead_s"))) : AirLead;
        static double rateAirLead = AirLead;

        public static double MaxTerrain(CelestialBody b)
        {
            try { if (b != null && b.pqsController != null) return Math.Max(0, b.pqsController.radiusMax - b.Radius); } catch { }
            return 0;
        }

        /// <summary>
        /// The first time in [from, to] at which the craft on this orbit patch meets the ground (NaN: it does not), with the ground's
        /// height and place there. Stepped by a share of the clearance over the speed, so a slope cannot be stepped over; the ground is
        /// looked up only below the body's highest terrain.
        /// </summary>
        public static double ImpactUT(Orbit o, double from, double to, out double ground, out double lat, out double lon) =>
            ImpactUT(o, from, to, 3000, out ground, out lat, out lon, out double _);

        /// <summary>
        /// FORK: R4-314 follow-up (r4) -- the same with a step budget, and how far it looked: checkedTo is the end asked for when
        /// the whole span was looked at, else the time the steps ran out (a low orbit over a long jump: 3,000 steps are a few
        /// orbits). A NaN result with checkedTo short of the end means "not met so far", not "never".
        /// </summary>
        public static double ImpactUT(Orbit o, double from, double to, int maxSteps, out double ground, out double lat, out double lon, out double checkedTo)
        {
            ground = lat = lon = double.NaN;
            checkedTo = to;
            CelestialBody b = o != null ? o.referenceBody : null;
            if (b == null || !b.hasSolidSurface) return double.NaN;
            if (o.patchEndTransition != Orbit.PatchTransitionType.FINAL && o.EndUT < to) to = o.EndUT;
            if (!(to > from)) return double.NaN;
            double top = b.Radius + MaxTerrain(b) + 50;
            if (o.PeR > top) return double.NaN;
            double now = Planetarium.GetUniversalTime();
            double turn = b.rotates && b.rotationPeriod > 0 ? 360.0 / b.rotationPeriod : 0;
            double t = from;
            for (int n = 0; t <= to; n++)
            {
                if (n >= maxSteps) { checkedTo = t; return double.NaN; }
                Vector3d rel = o.getRelativePositionAtUT(t).xzy;
                double r = rel.magnitude, clearance;
                if (r > top) clearance = r - top + 50;
                else
                {
                    Vector3d world = b.position + rel;
                    double la = b.GetLatitude(world), lo = b.GetLongitude(world) - (t - now) * turn;
                    double h = b.TerrainAltitude(la, lo, false);
                    clearance = r - b.Radius - h;
                    if (clearance <= 0)
                    {
                        ground = h; lat = la; lon = ((lo + 540.0) % 360.0) - 180.0;
                        return t;
                    }
                }
                double speed = Math.Max(1.0, o.getOrbitalSpeedAt(t));
                t += OrbitMath.Clamp(clearance / speed * 0.3, 0.2, 600);
            }
            return double.NaN;
        }

        /// <summary>The ground meeting in words, for a stop's text.</summary>
        public static string GroundText(Vessel v, double impact, double ground, double lat, double lon, double now)
        {
            // FORK: R4-159 (r4) test note (check h) -- the time said with the moment it counts from ("in 00:24:53" read as time left)
            return "the craft would meet the ground on " + Places.Name(v.mainBody) + " at UT " + Math.Round(impact) + ", " + KSPUtil.PrintTimeCompact(Math.Max(0, impact - now), false)
                + " after UT " + Math.Round(now) + " when this was found (terrain " + Math.Round(ground) + " m at latitude " + Math.Round(lat, 2) + ", longitude " + Math.Round(lon, 2) + "; periapsis " + Math.Round(v.orbit.PeA) + " m)";
        }

        // ------------------------------------------------------------------ the watch

        // ksp_warp's own loop marks its warp each frame (it checks the ground itself): the watch leaves that warp alone meanwhile,
        // and takes it over a moment after the loop ends (a warp it left running)
        static float ownedUntil = -1f;
        public static void OwnByWarpCmd() => ownedUntil = UnityEngine.Time.realtimeSinceStartup + 1.5f;
        public static void ReleaseWarpCmd() => ownedUntil = -1f;

        static double autoTarget = double.NaN;
        static float autoSetAt = -100f;

        // FORK: cs70 (r4) phase 2 -- a program's warp-to cut at a shared alarm: its own end, the alarm, the program, the last try
        static double alarmResumeTo = double.NaN, alarmPassUT = double.NaN;
        static Program alarmResumeFor;
        static float alarmResumeTry = -100f;
        // FORK: cs70 (r4) test-14 R1 fix -- what the resume waits for, said once per change (R1: a program sat at 1x for 4 min after the
        // alarm passed and nothing said why); and whether it waits for an alarm (its "has passed" line) or for the gate
        static string resumeWaitSaid;
        static bool resumeAfterAlarm;
        // FORK: R4-231 (r4) -- the latest game time seen while a resume waits (a clock pulled back below it is told apart), and how far
        // ahead an alarm must be, at 1x after such a jump, for the warp to go on to its cut again (a cut stops 60 s before it)
        static double alarmMaxUT = double.NaN;
        const double AlarmBackS = 90;
        // FORK: R4-229 (r4) -- the reason compared without its numbers: a pause's "N s left at most" and a turn's "(N min left)" changed
        // every try, so the say-once check said the same wait again every 5 s (about 60 lines in one 5-minute pause, test-14 P3)
        static string WaitKey(string why) => why == null ? null : System.Text.RegularExpressions.Regex.Replace(why, @"\d[\d,.]*", "#");

        /// <summary>Once the alarm that cut a program's warp has passed (or the gate that stopped it opens for this game), the warp goes
        /// on to the program's own end, while that program still runs, its end is more than 30 s away and this game may warp (a turn, a
        /// hold, a pause: tried again every 5 s, the reason it waits said once in the flight log).</summary>
        static void AlarmResume(float real)
        {
            double now = Planetarium.GetUniversalTime();
            Program p = Autopilot.I?.Program;
            string drop = alarmResumeFor == null ? "no program" : !ReferenceEquals(p, alarmResumeFor) ? "the program changed" : p.Done ? "the program ended"
                        : alarmResumeTo <= now + 30 ? "its end, UT " + Math.Round(alarmResumeTo) + ", is near" : null;
            if (drop != null)
            {
                BridgeHost.Log("warp resume dropped: " + drop);   // (KSP.log: the program's own log has its end)
                alarmResumeTo = double.NaN; alarmResumeFor = null; resumeWaitSaid = null;
                return;
            }
            if (real - alarmResumeTry < 5f) return;
            // FORK: R4-231 (r4) -- only a resume after an alarm waits for a time (the alarm passing). A resume waiting for the gate (a pause,
            // a turn, a hold) did too, for the time of its stop: a checkpoint's hold pulled a program's clock 6,502 s back (test-14, slack
            // 0) and it sat at 1x, to go on only once the clock passed the stop again. And an alarm that a clock pulled back (a hold, a
            // sync) puts far ahead again is warped to again, to its cut, rather than waited for at 1x
            if (double.IsNaN(alarmMaxUT) || now > alarmMaxUT) alarmMaxUT = now;
            bool clockBack = false;
            if (resumeAfterAlarm && now < alarmPassUT + 1)
            {
                if (alarmMaxUT - now <= 30 || TimeWarp.CurrentRateIndex != 0 || alarmPassUT - now <= AlarmBackS || real - autoSetAt < 3f) return;
                clockBack = true;
            }
            alarmResumeTry = real;
            // (the game warps already: whoever started it, the watch follows it; FORK: cs70 (r4) test-14 R1 follow-up -- said once, as the
            // gate's reasons are: a resume that waits here said nothing)
            string wait = TimeWarp.CurrentRateIndex != 0 ? "the game is warping already: it goes on once that warp ends"
                        : Multiplayer.Connected ? Multiplayer.WhyNoWarpHere(true) : null;
            if (wait != null)
            {
                string key = WaitKey(wait);   // FORK: R4-229 (r4)
                if (key != resumeWaitSaid) Autopilot.I?.Log.Add("the warp waits to go on to UT " + Math.Round(alarmResumeTo) + ": " + wait);
                resumeWaitSaid = key;
                return;
            }
            double to = alarmResumeTo;
            Autopilot.I?.Log.Add((clockBack ? "the clock went back " + Math.Round(alarmMaxUT - now) + " s (a hold or a sync), the alarm is " + Math.Round(alarmPassUT - now) + " s ahead again"
                                  : resumeAfterAlarm ? "the alarm has passed" : "this game may warp again") + ": the warp goes on to UT " + Math.Round(to));
            resumeWaitSaid = null;
            WarpTo(to);   // (cut again at a next alarm; a start the gate refuses is armed again in Tick)
        }

        // FORK: R4-230 (r4) -- a plain ksp_warp with an end of its own (a warp-to, or a rate warp with ut or seconds) stopped by a pause
        // of the warp (the server's checkpoint, a player's /warp pause) goes on by itself once the pause is over, as a program's does
        // (R12): a test bot called its warp again six times across checkpoints. Its end, rate (-1: a warp-to), the rate warp's air
        // settings, the craft, how long it may wait (a pause lasts 5 min at most), the last try and the reason said
        const float PlainWaitS = 360f;
        static double plainTo = double.NaN, plainAirLead = AirLead;
        static int plainRate = -1;
        static bool plainIntoAir;
        static Guid plainVessel;
        static float plainUntil, plainTry;
        static string plainSaid;

        // FORK: R4-239 (r4) -- stopped for another player (its flight hold, warp turn or warp), not a pause: how long it may wait
        const float PlainOthersWaitS = 1200f;
        static bool plainOthers;
        static string PlainOver() => plainOthers ? "the other player's hold, turn or warp is over" : "the pause is over";

        /// <summary>A plain warp waits for a pause (or, R4-239, another player's hold, turn or warp) to end (ksp_warp's own loop waits for
        /// it instead of trying physics warp).</summary>
        public static bool PlainResumeWaiting => !double.IsNaN(plainTo);
        public static string PlainResumeText() => double.IsNaN(plainTo) ? null
            : (plainOthers ? "the warp waits for another player" : "the warp is paused") + "; it goes on to UT " + Math.Round(plainTo) + (plainRate > 0 ? " at rate " + plainRate : "")
              + " by itself once " + PlainOver() + " (watch for \"the warp goes on\" in the events)";
        public static void ForgetPlainResume() { plainTo = double.NaN; plainSaid = null; plainOthers = false; }

        static void PlainResume(float real)
        {
            double now = Planetarium.GetUniversalTime();
            Vessel v = FlightGlobals.ActiveVessel;
            string drop = Autopilot.I?.Program != null ? "a program started" : v == null || v.id != plainVessel ? "another craft is flown"
                        : plainTo <= now + 1 ? "its end, UT " + Math.Round(plainTo) + ", has come" : real > plainUntil ? (plainOthers ? "the other player's hold, turn or warp lasted over " + PlainOthersWaitS + " s" : "no end of the pause within " + PlainWaitS + " s")
                        : !Multiplayer.Connected ? "the game left the server" : TimeWarp.CurrentRateIndex != 0 ? "the game warps again (another warp, or the game's own)" : null;
            if (drop != null) { BridgeHost.Log("plain warp resume dropped: " + drop); ForgetPlainResume(); return; }
            if (real - plainTry < 1f) return;
            plainTry = real;
            string wait = Multiplayer.WhyNoWarpHere(true);
            if (wait != null)
            {
                string key = WaitKey(wait);
                if (key != plainSaid) Autopilot.I?.Log.Add("the warp waits to go on to UT " + Math.Round(plainTo) + ": " + wait, true);
                plainSaid = key;
                return;
            }
            double to = plainTo;
            int rate = plainRate;
            bool intoAir = plainIntoAir;
            double airLead = plainAirLead;
            string over = PlainOver();
            ForgetPlainResume();
            // (quiet: ksp_warp's own loop, waiting through the pause, would end at a loud line and stop the warp it just got back)
            Autopilot.I?.Log.Add(over + ": the warp goes on to UT " + Math.Round(to) + (rate > 0 ? " at rate " + rate : ""), true);
            if (rate < 0) WarpTo(to);   // (cut again at a next alarm; refused by the gate, it is armed again in Tick)
            else
            {
                NavApi.PreferRails();
                TimeWarp.SetRate(rate, false, true);
                ArmRate(to, intoAir, v, airLead, rate);
            }
        }

        /// <summary>A "warp to" by the bridge (a program, ksp_warp): its end is known, so the watch acts only if the ground comes first.</summary>
        public static void WarpTo(double ut)
        {
            ForgetPlainResume();   // FORK: R4-230 (r4) -- a new warp replaces one waiting for a pause
            // FORK: cs70 (r4) phase 2 -- the end cut at the next shared alarm (LMP stops every warp 60 s before one): the bridge ends there
            // itself instead of LMP pulling the rate down under KSP's warp-to; a program's warp goes on to its own end once the alarm has
            // passed (AlarmResume: it asked for one warp and would wait at 1x for the rest)
            double now = Planetarium.GetUniversalTime(), cut = ut;
            double alarmUT = Multiplayer.AlarmCut(now, ref cut, out string who);
            alarmResumeTo = double.NaN; alarmResumeFor = null;
            if (!double.IsNaN(alarmUT))
            {
                alarmResumeFor = Autopilot.I?.Program;
                if (alarmResumeFor != null) { alarmResumeTo = ut; alarmPassUT = alarmUT; resumeAfterAlarm = true; alarmMaxUT = now; }   // FORK: R4-231 (r4) -- alarmMaxUT
                Autopilot.I?.Log.Add((cut > now + 1 ? "warp cut to UT " + Math.Round(cut) : "no warp for now") + ": " + who + " (every warp stops 60 s before a shared alarm)"
                    + (alarmResumeFor != null ? "; it goes on to UT " + Math.Round(ut) + " once the alarm has passed" : ""));
                if (cut <= now + 1)
                {
                    // (inside the alarm's last 60 s: no warp, and one under way stops)
                    try { TimeWarp.fetch.CancelAutoWarp(); if (TimeWarp.CurrentRateIndex != 0) TimeWarp.SetRate(0, true, false); } catch { }
                    autoTarget = double.NaN;
                    return;
                }
                ut = cut;
            }
            autoTarget = ut;
            autoSetAt = UnityEngine.Time.realtimeSinceStartup;
            rateArmed = false; stopUT = double.NaN; stopWhy = null;   // (it replaces a rate warp and its stops)
            TimeWarp.fetch.WarpTo(ut);
        }

        // a rate warp from ksp_warp: its end (NaN: none), into the air or not, the body it began around
        static bool rateArmed;
        static double rateUntil = double.NaN;
        static bool rateIntoAir;
        static CelestialBody rateBody;
        static float rateSetAt = -100f;
        static int rateIndex;   // FORK: R4-230 (r4) -- the rate asked for, to set again after a pause

        public static bool RateArmed => rateArmed;

        /// <summary>A rate warp started by ksp_warp: watched for its end, the air and the sphere, besides the ground.</summary>
        public static void ArmRate(double until, bool intoAir, Vessel v, double airLead = AirLead, int index = 0)
        {
            ForgetPlainResume();   // FORK: R4-230 (r4)
            rateIndex = index;
            rateAirLead = airLead;   // FORK: R4-178 (r4)
            rateArmed = true;
            rateUntil = until;
            rateIntoAir = intoAir;
            rateBody = v != null ? v.mainBody : null;
            rateSetAt = UnityEngine.Time.realtimeSinceStartup;
            autoTarget = double.NaN;
            stopUT = double.NaN; stopWhy = null;
        }

        // the stop being flown: when, and why (null: none yet)
        static double stopUT = double.NaN;
        static string stopWhy;
        static bool stopIsCharge;                       // FORK: R4-153 (r4) -- the stop is the charge's (it may be lifted)
        static double chargeCutAuto = double.NaN;       // (the bridge warp-to it cut, to go on with when lifted)
        static float nextCheck;

        /// <summary>Stop the bridge's rate warp now (a ksp_wait whose until is met); what was done, or null if none ran.</summary>
        public static string StopRate(string why)
        {
            if (!rateArmed || TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0) { rateArmed = false; return null; }
            End("rate warp stopped: " + why);
            return "the rate warp was stopped (" + why + ")";
        }

        static void End(string text)
        {
            try { TimeWarp.fetch.CancelAutoWarp(); TimeWarp.SetRate(0, true, false); } catch { }
            // FORK: R4-153 (r4) retest H2 (a) -- a charge stop says the charge it ended at (was only in ksp_warp's own reply)
            if (stopIsCharge) text += ChargeNow(FlightGlobals.ActiveVessel, "; at the stop ");
            Autopilot.I.Log.Add(text);
            BridgeHost.Instance?.Note(text);
            rateArmed = false;
            autoTarget = double.NaN;
            stopUT = double.NaN; stopWhy = null; stopIsCharge = false; chargeCutAuto = double.NaN;
            alarmResumeTo = double.NaN; alarmResumeFor = null;   // FORK: cs70 (r4) phase 2 -- a stop with a reason is not resumed after an alarm
            ForgetPlainResume();   // FORK: R4-230 (r4) -- nor after a pause
        }

        static void Reset()
        {
            rateArmed = false; autoTarget = double.NaN; stopUT = double.NaN; stopWhy = null; stopIsCharge = false; chargeCutAuto = double.NaN;
            // (R4-153 retest H2: the charge samples are NOT cleared here: this runs whenever the warp has sat at 1x for 3 s, which
            // ksp_warp's own cut does as it lands on its end; cleared, the estimate began again, the cut was lifted and the warp
            // ran on to 1 %. They go with the craft (ChargeStopUT) and with a clock that went back)
        }

        // FORK: R4-153 (r4) -- the electric charge in a warp: an awake probe core drained a satellite's 210 EC in a 20,000 s coast warp
        // with no word (the craft dead 2.2 Mm from the Mun). Read every frame (a high warp covers thousands of seconds in one real
        // second): the charge now against a sample at least 5 game seconds and 0.25 s of real time old gives the rate (at a high
        // warp that spans whole orbits, sun and shadow together); a fall that reaches 5 % of the capacity within the look-ahead is a
        // stop like the ground's, and ksp_warp's own loop shortens its warp to it.
        // (R4-153 retest of 1b3a2ed: samples were taken at most every 0.25 s of real time and the rate needed one a whole span
        // old, so at 10,000x the first rate came after some 5,000 game seconds: a 110 EC probe was found at 1.2 EC. Now a sample
        // whenever the game's clock has moved a fiftieth of the span (1 s at least), whatever the real time, and two rates: over
        // the last 5 game seconds or more (steady drain: no solar panel out) and over the span (panels out: sun and shadow
        // averaged); with panels out the short one counts too when it would reach the floor within two spans)
        static readonly List<double> ecUTs = new List<double>(), ecVals = new List<double>();

        /// <summary>When the charge will be down to 5 % of the capacity (NaN: not falling, or no battery), and the text for the stop.</summary>
        public static double ChargeStopUT(Vessel v, double now, float real, out string why)
        {
            why = null;
            v.GetConnectedResourceTotals(PartResourceLibrary.ElectricityHashcode, out double ec, out double max);
            // FORK: R4-354 (r4) -- the readings so far are no use when the clock moved more since the last call than one frame at this
            // warp can move it (a jump: ksp_sim time, a forced sync, a quickload) or the watch did not run for a while (between warps).
            // A craft's 'one frame' was taken as the time since its last reading: after a ksp_sim time jump of 294.6 days a landing's
            // warp to its burn stopped at 210 of 210 EC, 'one frame at this warp is about 294.6 days'
            float rateNow = Math.Max(1f, TimeWarp.CurrentRate);
            double frameMax = Math.Max(rateNow, ecLastRate) * Math.Max(UnityEngine.Time.maximumDeltaTime, 0.02f) * 1.5 + 1.0;
            bool jumped = !double.IsNaN(ecLastCallUT) && (Math.Abs(now - ecLastCallUT) > frameMax || real - ecLastCallReal > 2f);
            ecLastCallUT = now; ecLastCallReal = real; ecLastRate = rateNow;
            if (max <= 0) return double.NaN;
            double floor = 0.05 * max;
            // (told once at the floor: no stop again until the charge is back above 10 %, so a warp to sunrise can be made; per craft)
            if (belowTold && belowVessel != v.id) belowTold = false;
            if (belowTold) { if (ec > 2 * floor) belowTold = false; else return double.NaN; }
            // (retest H2 (b): the charge itself at the floor is a stop now, whatever the estimate said: a stop timed from a rate 6 % low
            // came when the 10 EC battery was empty. Not in the dark with panels out: the sun will charge it again)
            if (ec <= floor && !PanelsDark(v))
            {
                belowTold = true; belowVessel = v.id;
                string awakeNow = AwakeCores(v);
                why = "the electric charge is down to " + Math.Round(ec, 1) + " of " + Math.Round(max, 1) + " EC (" + Math.Round(100 * ec / max) + " %): the warp ends here so the craft stays controllable"
                    + (awakeNow != null ? ". Set " + awakeNow + " to hibernate in warp (ksp_part_action action=set field=hibernateOnWarp value=true), or warp less at a time" : ". Turn things off, extend the solar panels or warp less at a time");
                return now;
            }
            // (review 2026-12-11: the rate over a tenth of an orbit (of a day on the ground), 5 to 600 game seconds; over 5 s at
            // a low warp a shadow's fall was taken for the whole orbit's)
            double cycle = v.LandedOrSplashed ? v.mainBody.rotationPeriod : (v.orbit != null ? v.orbit.period : double.NaN);
            double span = double.IsNaN(cycle) || double.IsInfinity(cycle) || cycle <= 0 ? 60 : Math.Max(5, Math.Min(600, 0.1 * cycle));
            int last = ecUTs.Count - 1;
            // FORK: R4-226 (r4) -- and when the capacity changes (a staging, a docking, a part lost): a staging that dropped a service
            // module's batteries (250 to 50 EC) was taken for a fall of 200 EC, and the next warp stopped at 50 of 50 EC "falling 6.4
            // EC/s" with nothing drawing (three times in one crewed flight)
            bool panels = PanelsOut(v);
            bool shade = panels && Shadowed(v);   // FORK: R4-242 (r4)
            if (last < 0 || now < ecUTs[last] || v.id != ecVessel || Math.Abs(max - ecMaxSeen) > 1e-3 * Math.Max(1.0, max) || jumped)
            {
                ecVessel = v.id; belowTold = false; ecMaxSeen = max; ecShade = shade;
                steepestFall = 0; longestFrame = 0; coarseCut = false;
                ecUTs.Clear(); ecVals.Clear();
                ecUTs.Add(now); ecVals.Add(ec);
                return double.NaN;
            }
            // FORK: R4-242 v2 (r4) -- check C1 (2026-12-13, an awake probe with panels out, 104 x 655 km Kerbin orbit, 3,240 s,
            // ksp_warp seconds=64800 at 100,000x) still had six "would run out" stops at 208 of 210 EC: one frame there spans most of
            // an orbit, so each reading lands at a random point of day and night and any rate from them is noise. With panels out
            // and a frame (or a physics step) longer than 2 % of the orbit (of a day on the ground), no rate is projected: the warp
            // ends only when the charge is within one frame's worst fall of the floor (the steepest fall seen, per game second, times
            // the longest frame seen), which a craft whose panels cannot keep up still reaches, a few frames before it is flat.
            double frame = Math.Max(TimeWarp.fixedDeltaTime, now - ecUTs[last]);
            if (panels && !double.IsNaN(cycle) && !double.IsInfinity(cycle) && cycle > 0 && frame > 0.02 * cycle)
            {
                if (now > ecUTs[last])
                {
                    double fall = (ecVals[last] - ec) / (now - ecUTs[last]);
                    if (fall > steepestFall) steepestFall = fall;
                }
                if (frame > longestFrame) longestFrame = frame;
                ecShade = shade;
                ecUTs.Clear(); ecVals.Clear();
                ecUTs.Add(now); ecVals.Add(ec);
                if (steepestFall <= 1e-6 || ec - floor > steepestFall * longestFrame) return double.NaN;
                // (in the dark with panels out, as at the floor: the sun will charge it again; a long night on the ground is warped through)
                if (PanelsDark(v)) return double.NaN;
                coarseCut = true;
                string awakeCoarse = AwakeCores(v);
                why = "the electric charge could run out before the next reading: " + Math.Round(ec, 1) + " of " + Math.Round(max, 1) + " EC, falling up to "
                    + Math.Round(steepestFall, 4) + " EC/s at times, and one frame at this warp is about " + Span(longestFrame) + " of game time; the warp ends here so the craft stays controllable"
                    + (awakeCoarse != null ? ". Set " + awakeCoarse + " to hibernate in warp (ksp_part_action action=set field=hibernateOnWarp value=true), or warp less at a time" : ". Turn things off, warp at a lower rate, or warp less at a time");
                return now;
            }
            // FORK: R4-242 (r4) -- with panels out, the samples also start again when the craft passes into or out of a world's shadow
            // (the floor's "told" is kept): a rate taken across a sunrise still held the night's fall, so an awake probe's long warp
            // was slowed "the electric charge would run out" just after a sunrise and let go "the charge no longer falls" a moment
            // later, about ten times in a 3-day warp (104 x 655 km Kerbin orbit, 0.02 EC/s). The span is a tenth of an orbit, and at
            // 100,000x one frame is over half of such an orbit, so the sample before a sunrise was often taken in the dark.
            if (panels && shade != ecShade)
            {
                ecShade = shade;
                ecUTs.Clear(); ecVals.Clear();
                ecUTs.Add(now); ecVals.Add(ec);
                return double.NaN;
            }
            if (now - ecUTs[last] >= Math.Max(1.0, span / 50))
            {
                ecUTs.Add(now); ecVals.Add(ec);
                // (one sample a span old or more is kept, for the long rate)
                while (ecUTs.Count > 2 && (now - ecUTs[1] >= span || ecUTs.Count > 120)) { ecUTs.RemoveAt(0); ecVals.RemoveAt(0); }
            }
            int sh = -1;
            for (int i = ecUTs.Count - 1; i >= 0; i--) if (now - ecUTs[i] >= 5) { sh = i; break; }
            if (sh < 0) return double.NaN;
            double shortRate = (ec - ecVals[sh]) / (now - ecUTs[sh]);
            double longRate = now - ecUTs[0] >= span ? (ec - ecVals[0]) / (now - ecUTs[0]) : double.NaN;
            double rate;
            if (!panels) rate = shortRate;
            else
            {
                bool steep = shortRate < -1e-6 && (ec - floor) / -shortRate < 2 * span;
                rate = !double.IsNaN(longRate) ? (steep ? Math.Min(longRate, shortRate) : longRate) : (steep ? shortRate : double.NaN);
            }
            if (double.IsNaN(rate) || rate >= -1e-6) return double.NaN;
            // (in the dark with panels out: the sun will charge it again; not a stop)
            if (PanelsDark(v)) return double.NaN;
            double toFloor = Math.Max(0, (ec - floor) / -rate), toEmpty = ec / -rate;
            if (toFloor <= 0) { belowTold = true; belowVessel = v.id; }
            string awake = AwakeCores(v);
            why = "the electric charge would run out: " + Math.Round(ec, 1) + " of " + Math.Round(max, 1) + " EC when this was found, falling " + Math.Round(-rate, 4) + " EC/s,"
                + " empty in " + Span(toEmpty) + "; the warp ends at about 5 % so the craft stays controllable"
                + (awake != null ? ". Set " + awake + " to hibernate in warp (ksp_part_action action=set field=hibernateOnWarp value=true), or warp less at a time" : ". Turn things off, extend the solar panels or warp less at a time");
            return now + toFloor;
        }

        /// <summary>R4-153: "<lead>X of Y EC (N %)" for the craft, or "".</summary>
        public static string ChargeNow(Vessel v, string lead)
        {
            if (v == null) return "";
            v.GetConnectedResourceTotals(PartResourceLibrary.ElectricityHashcode, out double ec, out double max);
            return max > 0 ? lead + Math.Round(ec, 1) + " of " + Math.Round(max, 1) + " EC (" + Math.Round(100 * ec / max) + " %)" : "";
        }

        // (R4-153 retest H2 (b): a cut was lifted on one reading of "not falling" with 7 of 10 EC left and falling 0.033 EC/s, and
        // the warp to the apoapsis ran the probe flat. A cut is lifted only when "not falling" has held 10 game seconds and a real
        // second without a break, and never at 10 % of the capacity or less)
        static double liftSinceUT = double.NaN;
        static float liftSinceReal;

        /// <summary>Called every frame while a charge cut stands, with the estimate of the frame: whether the cut may be lifted.</summary>
        public static bool ChargeMayLift(Vessel v, double chargeAt, double now, float real)
        {
            if (!double.IsNaN(chargeAt) || v == null) { liftSinceUT = double.NaN; return false; }
            v.GetConnectedResourceTotals(PartResourceLibrary.ElectricityHashcode, out double ec, out double max);
            if (max <= 0 || ec <= 0.1 * max) { liftSinceUT = double.NaN; return false; }
            // FORK: R4-242 v2 (r4) -- a stop from the coarse-warp rule holds until the charge is a frame's worst fall above the floor
            // again (else the warp went on at once and the next frame stopped it, over and over)
            if (coarseCut && v.id == ecVessel && ec - 0.05 * max <= steepestFall * longestFrame) { liftSinceUT = double.NaN; return false; }
            if (double.IsNaN(liftSinceUT) || now < liftSinceUT) { liftSinceUT = now; liftSinceReal = real; return false; }
            bool lift = now - liftSinceUT >= 10 && real - liftSinceReal >= 1f;
            if (lift) coarseCut = false;
            return lift;
        }

        /// <summary>R4-153: any solar panel extended (its charge comes and goes with the sun).</summary>
        static bool PanelsOut(Vessel v)
        {
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleDeployableSolarPanel sp && sp.deployState == ModuleDeployablePart.DeployState.EXTENDED) return true;
            return false;
        }

        static bool belowTold;
        static Guid belowVessel = Guid.Empty;   // (the craft it was told of)
        static Guid ecVessel = Guid.Empty;   // (the craft the samples are of)
        static double ecMaxSeen = double.NaN;   // FORK: R4-226 (r4) -- (and its capacity then)
        static bool ecShade;   // FORK: R4-242 (r4) -- (and, with panels out, whether it was in a world's shadow then)
        static double steepestFall, longestFrame;   // FORK: R4-242 v2 (r4) -- (coarse warp, panels out: the worst fall per game second and the longest frame seen)
        static bool coarseCut;   // (and whether the stop standing came from that rule)
        // FORK: R4-354 (r4) -- the game and real clocks and the warp rate at the last call, to tell a frame from a jump
        static double ecLastCallUT = double.NaN;
        static float ecLastCallReal, ecLastRate = 1f;

        /// <summary>
        /// R4-153 (review): solar panels out and none of them making charge, in a shadow or at night: the sun comes back.
        /// FORK: R4-153 (r4) test note -- only in a world's shadow (Shadowed): panels facing away from the sun or blocked by the craft
        /// itself make nothing for the whole warp (a craft's attitude stays fixed on rails). A probe in Minmus orbit with its panels
        /// out reading "Sun Exposure 0" was taken to be in a passing shadow at every check, so neither the 5 % stop nor the floor
        /// stop came, and an execute_node warp of 26,000 s ran its 610 EC flat (0.020 EC/s, an awake core) and lost the craft.
        /// </summary>
        static bool PanelsDark(Vessel v)
        {
            bool any = false;
            double flow = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleDeployableSolarPanel sp && sp.deployState == ModuleDeployablePart.DeployState.EXTENDED) { any = true; flow += sp.flowRate; }
            return any && flow < 1e-4 && Shadowed(v);
        }

        /// <summary>FORK: R4-153 (r4) test note -- the line from the craft to the sun passes through its world or that world's parent (night, an orbit's shadow).</summary>
        internal static bool Shadowed(Vessel v)
        {
            try
            {
                CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
                if (sun == null || v == null || v.mainBody == null || v.mainBody == sun) return false;
                Vector3d from = v.GetWorldPos3D(), to = sun.position;
                for (CelestialBody b = v.mainBody; b != null && b != sun; b = b.referenceBody == b ? null : b.referenceBody)
                {
                    Vector3d d = to - from;
                    double t = Vector3d.Dot(b.position - from, d) / Math.Max(1e-9, d.sqrMagnitude);
                    if (t <= 0 || t >= 1) continue;
                    if ((from + d * t - b.position).magnitude < b.Radius) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>The probe cores awake in a warp (hibernation not set for it), by title, or null.</summary>
        internal static string AwakeCores(Vessel v)
        {
            var names = new List<string>();
            foreach (Part p in v.parts)
            {
                ModuleCommand c = p.FindModuleImplementing<ModuleCommand>();
                if (c != null && c.minimumCrew == 0 && c.hasHibernation && !c.hibernation && !c.hibernateOnWarp && p.partInfo != null && !names.Contains(p.partInfo.title)) names.Add(p.partInfo.title);
            }
            return names.Count > 0 ? "the probe core" + (names.Count > 1 ? "s " : " ") + string.Join(", ", names.ToArray()) : null;
        }

        static string Span(double s) =>
            s >= 86400 ? Math.Round(s / 21600, 1) + " Kerbin days" : s >= 3600 ? Math.Round(s / 3600, 1) + " h" : s >= 60 ? Math.Round(s / 60) + " min" : Math.Round(s) + " s";

        /// <summary>Every frame, from the host.</summary>
        public static void Tick()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || TimeWarp.fetch == null || !FlightGlobals.ready)
            {
                Reset();
                // FORK: cs70 (r4) test-14 R1 follow-up -- a resume armed is dropped when the flight scene is left, said in KSP.log (it went
                // silently, and R1's resume never came, cause not found); a flight scene not ready for a moment (a vessel reload) keeps it:
                // AlarmResume drops it there if the program changed or ended meanwhile
                if (!double.IsNaN(alarmResumeTo) && HighLogic.LoadedScene != GameScenes.FLIGHT)
                {
                    BridgeHost.Log("warp resume dropped: the flight scene was left");
                    alarmResumeTo = double.NaN; alarmResumeFor = null; resumeWaitSaid = null;
                }
                if (!double.IsNaN(plainTo) && HighLogic.LoadedScene != GameScenes.FLIGHT) { BridgeHost.Log("plain warp resume dropped: the flight scene was left"); ForgetPlainResume(); }   // FORK: R4-230 (r4)
                return;
            }
            float real = UnityEngine.Time.realtimeSinceStartup;
            if (!double.IsNaN(alarmResumeTo)) AlarmResume(real);   // FORK: cs70 (r4) phase 2
            if (!double.IsNaN(plainTo)) PlainResume(real);   // FORK: R4-230 (r4)
            if (TimeWarp.CurrentRateIndex == 0)
            {
                // FORK: cs70 (r4) R12 -- a program's warp-to stopped by a pause of the warp (LMP's /warp pause) goes on to its end once
                // the pause is over (AlarmResume waits for the gate to open for this game)
                // FORK: cs70 (r4) test-14 R1 fix -- and one the gate stopped or never let start for any reason of this game's (another's
                // turn, a flight hold, a window, another game warping): a program asks for its warp once, so an execute_node refused while
                // another game held the turn sat at 1x after the turn came free. (A stop of the program's own, or the watch's, leaves no
                // gate reason and is not resumed.)
                // FORK: cs70 (r4) test-14 X1 fix -- also when a resume after an alarm is armed and that alarm is still ahead: a program's warp cut
                // at its own burn alarm (every warp stops 60 s before it) and then refused by the gate (another game held the turn) waited
                // silently for the alarm, 6,990 s at 1x; it now waits for the gate instead, and the alarm cuts it again at the resume
                double nowUT0 = Planetarium.GetUniversalTime();
                bool armedForAlarmAhead = !double.IsNaN(alarmResumeTo) && resumeAfterAlarm && alarmPassUT > nowUT0;
                if (!rateArmed && !double.IsNaN(autoTarget) && (double.IsNaN(alarmResumeTo) || armedForAlarmAhead) && Autopilot.I?.Program != null && real - autoSetAt > 1.5f)
                {
                    string paused = Multiplayer.PausedNow();
                    string shut = paused ?? Multiplayer.WhyNoWarpHere(true);   // (fresh: at the stop the cached copy can still read open)
                    double nowUT = nowUT0;
                    if (shut != null && autoTarget > nowUT + 30)
                    {
                        // (the program's own end where the alarm's resume knew it, else this warp's)
                        alarmResumeTo = armedForAlarmAhead ? alarmResumeTo : autoTarget; alarmPassUT = nowUT - 2; alarmResumeFor = Autopilot.I.Program; resumeAfterAlarm = false; resumeWaitSaid = WaitKey(shut); alarmMaxUT = nowUT;
                        Autopilot.I.Log.Add((paused != null ? "warp stopped: " + paused + "; it goes on to UT " + Math.Round(alarmResumeTo) + " once the pause is over"
                                                           : "warp stopped or not started: " + shut + "; it goes on to UT " + Math.Round(alarmResumeTo) + " once this game may warp"));
                    }
                }
                // FORK: R4-230 (r4) -- a plain ksp_warp with an end of its own, stopped by a pause: remembered here before the Reset below
                // forgets it, and gone on with by PlainResume once the pause is over (R4-239: or another player's flight hold, warp turn or
                // warp; a warp refused or stopped for another reason, the incident hold or a no-warp window, is said by ksp_warp as before)
                if (double.IsNaN(plainTo) && Autopilot.I?.Program == null && Multiplayer.Connected)
                {
                    bool auto = !rateArmed && !double.IsNaN(autoTarget) && real - autoSetAt > 1.5f;
                    bool byRate = rateArmed && !double.IsNaN(rateUntil) && rateIndex > 0 && real - rateSetAt > 1.5f;
                    Vessel pv = FlightGlobals.ActiveVessel;
                    if ((auto || byRate) && pv != null)
                    {
                        Multiplayer.WhyNoWarpHere(true);   // (fresh: at the stop the cached copy can still read open)
                        string paused = Multiplayer.PausedNow();
                        // FORK: R4-239 (r4) -- or another player's flight hold, warp turn or warp (each ends by itself): the same resume,
                        // waiting longer (a hold lasted 6 min in test-14 TH1, and the bot had to ask for its warp again)
                        string others = paused == null ? Multiplayer.OthersHoldNow() : null;
                        string why = paused ?? others;
                        double end = auto ? autoTarget : rateUntil;
                        if (why != null && end > nowUT0 + 1)
                        {
                            plainTo = end; plainRate = auto ? -1 : rateIndex; plainIntoAir = rateIntoAir; plainAirLead = rateAirLead;
                            plainOthers = paused == null;
                            plainVessel = pv.id; plainUntil = real + (plainOthers ? PlainOthersWaitS : PlainWaitS); plainTry = real; plainSaid = WaitKey(why);
                            Autopilot.I?.Log.Add("warp stopped: " + why + "; it goes on to UT " + Math.Round(end) + (plainRate > 0 ? " at rate " + plainRate : "") + " by itself once " + PlainOver(), true);
                        }
                    }
                }
                // (a warp just asked for can take a moment to start)
                if (real - rateSetAt > 1.5f && real - autoSetAt > 3f) Reset();
                return;
            }
            if (real < ownedUntil) return;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return;
            // FORK: R4-153 (r4) -- a craft on the ground is watched for its charge only (was: not watched)
            bool grounded = v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH;
            double now = Planetarium.GetUniversalTime();
            bool rails = TimeWarp.WarpMode == TimeWarp.Modes.HIGH;

            // FORK: cs70 (r4) phase 2 -- an alarm set while the bridge's warp-to runs (another game's burn): cut at it and resumed after it,
            // as if it had been there at the start (LMP would stop the warp there, and the program would wait at 1x for the rest)
            if (!rateArmed && !double.IsNaN(autoTarget) && real - autoSetAt > 1f)
            {
                double t = autoTarget;
                if (!double.IsNaN(Multiplayer.AlarmCut(now, ref t, out string _))) { WarpTo(!double.IsNaN(alarmResumeTo) ? alarmResumeTo : autoTarget); return; }   // (the program's own end, not an earlier cut)
            }

            if (rateArmed && rateBody != null && v.mainBody != rateBody)
            {
                End("rate warp stopped: the craft left " + Places.Name(rateBody) + "'s sphere of influence for " + Places.Name(v.mainBody) + "'s");
                return;
            }

            // FORK: R4-153 (r4) -- the charge, every frame, as a stop like the others when it comes within the look-ahead (8 s of real
            // time at this rate); a warp-to by the bridge that ends first needs nothing
            // FORK: R4-189 (r4) -- not on a program's own physics warp: the craft draws the same per game second at any rate, so the stop
            // saved nothing, and the program set its warp again at once (an entry logged 'warp stopped ... 5 %' then 'warp began: 3x
            // physics' each time); the program's flight is watched, and a loss of control is said (Autopilot.WatchControl)
            if (!(TimeWarp.WarpMode == TimeWarp.Modes.LOW && Autopilot.I.Program != null))
            {
                double charge = ChargeStopUT(v, now, real, out string chargeWhy);
                double ahead = Math.Max(300, Math.Max(1.0, TimeWarp.CurrentRate) * 8);
                bool autoFirst = !rateArmed && !double.IsNaN(autoTarget) && autoTarget < charge;
                if (!double.IsNaN(charge) && charge < now + ahead && !autoFirst && (stopWhy == null || charge < stopUT - 1))
                {
                    bool first = stopWhy == null;
                    stopUT = Math.Max(now, charge); stopWhy = chargeWhy; stopIsCharge = true;
                    if (!rateArmed && !double.IsNaN(autoTarget)) { chargeCutAuto = autoTarget; try { TimeWarp.fetch.CancelAutoWarp(); } catch { } autoTarget = double.NaN; }
                    if (first) Autopilot.I.Log.Add("warp: slowing down, " + chargeWhy, true);
                }
                // (retest H2 (a): a charge stop follows its estimate later too: set from the first rate, taken at 1x with the reaction
                // wheels drawing (0.042 EC/s where the warp drew 0.020), it stopped a warp at 54 %)
                else if (stopIsCharge && stopWhy != null && !double.IsNaN(charge) && charge > stopUT + Math.Max(1.0, 0.05 * (stopUT - now)))
                {
                    stopUT = charge; stopWhy = chargeWhy;
                    ChargeMayLift(v, charge, now, real);
                }
                // (review 2026-12-11: lifted again when the charge no longer falls toward the floor; a bridge warp-to it cut goes on)
                // (check H2: lifted only when the charge no longer falls, not because the look-ahead shrank as the warp slowed)
                else if (stopIsCharge && stopWhy != null && ChargeMayLift(v, charge, now, real))   // (retest H2 (b): held, not one reading)
                {
                    stopIsCharge = false; stopUT = double.NaN; stopWhy = null;
                    Autopilot.I.Log.Add("warp: going on, the charge no longer falls toward empty" + ChargeNow(v, " (") + (ChargeNow(v, "").Length > 0 ? ")" : ""), true);
                    if (!double.IsNaN(chargeCutAuto) && chargeCutAuto > now + 1) WarpTo(chargeCutAuto);
                    chargeCutAuto = double.NaN;
                }
            }

            // FORK: R4-170 (r4) test fix (R4-182 test S2) -- the end asked for, every frame: at 100,000x one real second is 100,000 game
            // seconds (checked once a second, a 3,071 s warp ran 48,000 s past its end)
            if (rateArmed && !double.IsNaN(rateUntil) && (stopWhy == null || rateUntil < stopUT - 1))
            {
                stopUT = rateUntil; stopWhy = "reached the end asked for (UT " + Math.Round(rateUntil) + ")"; stopIsCharge = false;
            }

            // what to look for, once a second of real time (cheap enough: the ground is looked up only below the highest terrain)
            if (real >= nextCheck)
            {
                nextCheck = real + 1.0f;
                double rate = Math.Max(1.0, TimeWarp.CurrentRate);
                double window = Math.Max(300, rate * 8);
                double when = double.NaN;
                string why = null;
                if (rateArmed && !double.IsNaN(rateUntil)) { when = rateUntil; why = "reached the end asked for (UT " + Math.Round(rateUntil) + ")"; }
                if (rateArmed && !grounded && !rateIntoAir && v.mainBody.atmosphere && v.altitude > v.mainBody.atmosphereDepth)
                {
                    double entry = NavApi.AtmosphereEntryUT(v.orbit, now, now + window);
                    if (!double.IsNaN(entry) && (double.IsNaN(when) || entry - rateAirLead < when))   // FORK: R4-178 (r4) -- the warp's lead (was 30 s)
                    { when = Math.Max(now, entry - rateAirLead); why = rateAirLead + " s before the craft enters " + Places.Name(v.mainBody) + "'s atmosphere; into_atmosphere=true warps on"; }
                }
                if (rails && !grounded)
                {
                    double impact = ImpactUT(v.orbit, now, now + window, out double ground, out double lat, out double lon);
                    if (!double.IsNaN(impact) && (double.IsNaN(when) || impact - GroundLead < when))
                    {
                        // a bridge "warp to" that ends before the ground needs nothing
                        bool autoEndsFirst = !rateArmed && !double.IsNaN(autoTarget) && autoTarget < impact - GroundLead + 10;
                        if (!autoEndsFirst) { when = Math.Max(now, impact - GroundLead); why = GroundText(v, impact, ground, lat, lon, now) + ": stopped " + GroundLead + " s before"; }
                    }
                }
                if (why != null && (stopWhy == null || when < stopUT - 1))
                {
                    bool first = stopWhy == null;
                    stopUT = when; stopWhy = why; stopIsCharge = false;
                    // (an automatic warp-to would set the rate back each frame: the watch flies the rate itself from here)
                    if (!rateArmed) { try { TimeWarp.fetch.CancelAutoWarp(); } catch { } autoTarget = double.NaN; rateArmed = false; }
                    if (first && !why.StartsWith("reached the end")) Autopilot.I.Log.Add("warp: slowing down, " + why, true);   // (quiet: the stop itself ends a wait)
                }
            }

            if (stopWhy == null) return;
            // Slow down as the stop comes, one rate step at a time, so the warp ends at it rather than past it
            double left = stopUT - now;
            int index = TimeWarp.CurrentRateIndex;
            if (left <= 0.5 || index <= 0) { End("warp stopped: " + stopWhy); return; }
            double perRealSecond = Math.Max(1.0, TimeWarp.CurrentRate);
            if (left < perRealSecond * 1.5 && index > 0)
            {
                int down = index - 1;
                try { TimeWarp.SetRate(down, true, false); } catch { }
                if (down == 0) End("warp stopped: " + stopWhy);
            }
        }
    }
}
