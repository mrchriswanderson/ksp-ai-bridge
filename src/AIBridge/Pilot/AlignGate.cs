using System;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: R4-167 (r4) -- one alignment gate for every burn that waits for the craft to point. Upstream each program held the
    /// throttle at 0 beyond its own angle (execute node 20/45 deg, the ascent's circularisation 12, braking for the parachutes 20,
    /// the airless brake 8) with no time limit and no word of it: a craft that turns only under thrust (no reaction wheel, or one too
    /// weak for its mass, and no RCS) then never turned back, and the phase said "burning" or "circularising" at throttle 0 (R4-161:
    /// 88 s stuck at 36 deg until the bot aborted; 242 s on another probe).
    ///
    /// The gate gives a share of the throttle the program wants: all of it within FullDeg; beyond, for a braking burn the cosine of
    /// the error (the part of the push that goes where it should, as R4-142's landing did), for a precise burn nothing while the craft
    /// turns towards the direction by itself. When the craft is off and NOT turning back for 2 s, a small steering throttle is opened
    /// (SteerThrottle, when a lit engine has a free gimbal) so the gimbal can turn it, as the ascent's coast does (R4-90). It counts
    /// how long the craft has been off (TimedOut against LimitS) and words it for the program's WaitingFor.
    /// </summary>
    public sealed class AlignGate
    {
        /// <summary>What the craft points at, for the text: "the burn", "retrograde".</summary>
        public string What = "the burn";
        /// <summary>Full thrust within this many degrees.</summary>
        public double FullDeg = 5;
        /// <summary>Beyond FullDeg: thrust by the cosine of the error (braking), or none while the craft turns (a precise burn).</summary>
        public bool Proportional;
        /// <summary>The throttle that lets a lit engine's gimbal turn a craft that does not turn back by itself.</summary>
        public double SteerThrottle = 0.1;
        /// <summary>Seconds the craft may stay off before TimedOut (0: no limit).</summary>
        public double LimitS = 60;
        /// <summary>
        /// FORK: R4-257 (r4) -- the program may forbid the steering throttle (SteerAllowed false: its share of the burn is used up) or
        /// forbid it beyond SteerMaxDeg (the push goes the wrong way there); SteerOffReason says why, for the texts. A 1.9 m/s node
        /// was steered at 103-121 deg off for 45 s: the push moved the node, and 17 m/s were burned before the program's cap stopped it.
        /// </summary>
        public bool SteerAllowed = true;
        public double SteerMaxDeg = 180;
        public string SteerOffReason;

        double offSince = -1, stuckSince = -1, lastError = double.NaN, lastUT = -1, rate, notTurningSince = -1, gimbalCheckedUT = -100;
        bool gimbal;

        /// <summary>True while the steering throttle is open (the craft was off and not turning back).</summary>
        public bool Steering { get; private set; }
        /// <summary>The largest error seen while the gate held the throttle back, and the longest single time off.</summary>
        public double PeakOffError { get; private set; }
        public double LongestOffS { get; private set; }
        /// <summary>The error now (degrees), as last given to Share.</summary>
        public double Error { get; private set; } = double.NaN;

        public bool IsOff => offSince >= 0;
        public double OffFor(double ut) => offSince < 0 ? 0 : ut - offSince;
        /// <summary>
        /// The time limit counts the time off beyond FullDeg; for a braking burn only beyond 45 deg, since it still brakes with most of
        /// its thrust closer in (a craft held 30 deg off by the air braked at 87%).
        /// </summary>
        double StuckDeg => Proportional ? Math.Max(FullDeg, 45.0) : FullDeg;
        public double StuckFor(double ut) => stuckSince < 0 ? 0 : ut - stuckSince;
        public bool TimedOut(double ut) => LimitS > 0 && StuckFor(ut) > LimitS;

        /// <summary>Forget the time off (a new burn, or the program moved on).</summary>
        public void Reset()
        {
            offSince = -1; stuckSince = -1; notTurningSince = -1; Steering = false; lastError = double.NaN; lastUT = -1; rate = 0;
        }

        /// <summary>The share (0..1) of the throttle the program wants that may be given now.</summary>
        public double Share(Vessel v, double errorDeg, double ut)
        {
            Error = errorDeg;
            // (no direction to compare with: the programs counted that as aligned before, and so does the gate)
            if (double.IsNaN(errorDeg)) { Reset(); return 1.0; }

            // How fast the error closes, smoothed over about a second (deg/s; positive: turning towards the direction)
            if (lastUT >= 0 && ut > lastUT && !double.IsNaN(lastError))
            {
                double dt = ut - lastUT, now = (lastError - errorDeg) / dt;
                double k = Math.Min(1.0, dt / 1.0);
                rate += (now - rate) * k;
            }
            lastError = errorDeg; lastUT = ut;

            if (errorDeg <= FullDeg)
            {
                if (offSince >= 0) LongestOffS = Math.Max(LongestOffS, ut - offSince);
                offSince = -1; stuckSince = -1; notTurningSince = -1; Steering = false;
                return 1.0;
            }
            if (offSince < 0) offSince = ut;
            if (errorDeg > StuckDeg) { if (stuckSince < 0) stuckSince = ut; }
            else stuckSince = -1;
            PeakOffError = Math.Max(PeakOffError, errorDeg);
            LongestOffS = Math.Max(LongestOffS, ut - offSince);

            // Turning back when the error closes by half a degree a second or more (or it is closing and nearly there)
            bool turning = rate > 0.5 || (rate > 0.1 && errorDeg < FullDeg * 2);
            if (turning) notTurningSince = -1;
            else if (notTurningSince < 0) notTurningSince = ut;
            if (ut - gimbalCheckedUT > 2.0) { gimbal = HasFreeGimbal(v); gimbalCheckedUT = ut; }
            // FORK: R4-167 (r4) test fix (check c-1) -- once steering, it stays on until the craft is within FullDeg: a craft swinging
            // round the direction (+-40 deg) counted as "turning back" half the time, and the steering never held
            // FORK: R4-257 (r4) -- no steering where the program forbids it (the latch above is dropped too)
            bool steerOk = SteerAllowed && errorDeg <= SteerMaxDeg;
            Steering = gimbal && steerOk && (Steering || (notTurningSince >= 0 && ut - notTurningSince > 2.0));

            double share = Proportional ? Math.Max(0.0, Math.Cos(errorDeg * Math.PI / 180.0)) : 0.0;
            // (beyond 90 degrees the steering push goes partly the wrong way: half of it, for the gimbal only)
            if (Steering) share = Math.Max(share, errorDeg < 90 ? SteerThrottle : SteerThrottle * 0.5);
            return share;
        }

        /// <summary>
        /// FORK: R4-167 (r4) test fix (check c-1) -- the throttle the steering needs, as a throttle of its own (0 when not steering): a
        /// program's throttle times the share gave a 40 m/s node 0.04, too little for the gimbal to turn the craft. At most a second
        /// of the burn left (dvLeft over the craft's full-throttle acceleration), so the steering never overshoots a short burn.
        /// </summary>
        public double SteerFloor(double dvLeft, double accel)
        {
            if (!Steering || double.IsNaN(Error)) return 0;
            double steer = Error < 90 ? SteerThrottle : SteerThrottle * 0.5;
            return accel > 0 ? Math.Min(steer, dvLeft / accel) : steer;
        }

        /// <summary>The WaitingFor text while the craft is off ("waiting to turn: 34° off the burn for 12 s"); null when it is on.</summary>
        public string Waiting(double ut)
        {
            if (offSince < 0) return null;
            string off = Math.Round(Error) + "° off " + What + " for " + Math.Round(ut - offSince) + " s";
            if (Steering) return "steering with the engine's gimbal at a small throttle: " + off + ", not turning back by itself";
            bool noSteer = gimbal && SteerOffReason != null && (!SteerAllowed || Error > SteerMaxDeg);   // FORK: R4-257 (r4)
            return (Proportional ? "thrust cut while turning: " : "throttle 0 while turning: ") + off
                + (noSteer && rate <= 0.1 && ut - offSince > 3 ? " (not turning back; no steering throttle: " + SteerOffReason + ")"
                   : rate <= 0.1 && !gimbal && ut - offSince > 3 ? " (not turning back, and no lit engine with a free gimbal to steer with)" : "");
        }

        /// <summary>The reason given when the gate times out.</summary>
        public string TimedOutText(double ut)
        {
            return Math.Round(Error) + "° off " + What + ", more than " + Math.Round(StuckDeg) + "° for " + Math.Round(StuckFor(ut)) + " s (the limit is " + Math.Round(LimitS) + " s)"
                + (Steering ? "; the engine's gimbal at " + Math.Round(SteerThrottle * 100) + "% throttle did not turn it back"
                   : gimbal && SteerOffReason != null && (!SteerAllowed || Error > SteerMaxDeg) ? "; no steering throttle: " + SteerOffReason   // FORK: R4-257 (r4)
                   : gimbal ? "" : "; it did not turn back and no lit engine has a free gimbal to steer with")
                + ". The craft cannot turn well enough: give it a reaction wheel or RCS (with monopropellant), unlock the gimbal, or move heavy parts onto its axis";
        }

        /// <summary>A lit, enabled engine with a gimbal that is not locked: its thrust can turn the craft.</summary>
        public static bool HasFreeGimbal(Vessel v)
        {
            if (v == null) return false;
            foreach (Part p in v.parts)
            {
                ModuleEngines e = p.FindModuleImplementing<ModuleEngines>();
                if (e == null || !e.EngineIgnited || !e.isEnabled || e.flameout) continue;
                ModuleGimbal g = p.FindModuleImplementing<ModuleGimbal>();
                if (g != null && !g.gimbalLock && g.gimbalRange > 0.05f) return true;
            }
            return false;
        }
    }
}
