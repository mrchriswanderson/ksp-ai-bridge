using System;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: R4-260 (r4) -- how hard the RCS thrusters really move the craft, for docking and the Klaw. Upstream both programs sized
    /// their speeds on the thrusters' rated push alone, and far out the chosen speed was only the lowest of them: a 9 t craft with four
    /// RV-105 blocks off its centre of mass was rated 0.44 m/s², moved at 0.07 (the blocks holding the attitude against each other's
    /// turn), ran to 5.4 m/s on speed=1 from 300 m, overshot the port and went dry at 133 m. Here the push is measured from each
    /// 2 s spell of firm thrust in one direction, and the speeds and the braking follow the measured push (never above 1.25 x the rated
    /// one, so a single fast reading does not raise them); the monopropellant rate is measured too, for the warning and for stopping
    /// while there is still enough to stop with.
    /// </summary>
    public sealed class RcsPush
    {
        /// <summary>m/s² at full translation input, from the thrusters' rated power and the craft's mass.</summary>
        public double Rated = 0.2;
        /// <summary>m/s² at full translation input, from the craft's response; -1 before the first reading.</summary>
        public double Measured = -1;
        /// <summary>+1, or -1 on a craft whose thrusters are mounted the other way round from the usual.</summary>
        public double Sign = 1;
        /// <summary>Monopropellant left (units), its use over the last 5 s and the highest such rate seen (units a second; -1 not yet).</summary>
        public double MonoLeft, MonoRate = -1, MonoPeak = -1;
        /// <summary>FORK: R4-292 (r4) -- monopropellant units per m/s of speed change, from the test pulses (what they used for the speed
        /// they gained and gave back, turning and holding the attitude meanwhile included); -1 when not read.</summary>
        public double UnitsPerMs = -1;

        /// <summary>The push the speeds are sized on.</summary>
        public double Accel => Measured < 0 ? Rated : OrbitMath.Clamp(Measured, 0.005, Math.Max(Rated * 1.25, 0.02));

        double checkUT = -1, effort, lastUT = -1, monoUT = -1, monoAt;
        Vector3d checkVelocity, checkCommand;
        bool weakLogged, monoLogged;

        // FORK: R4-268 (r4) -- the test pulses at rest. Each of the three axes of the controlling part's frame (KSP's RCS keys: left-right,
        // fore-aft, up-down) is pushed one way until the craft has gained 6 cm/s (at most 1.5 s), then as long the other way, back to rest;
        // what each gained says which way that axis pushes and how hard, before any speed builds. Until then the sign was found on the
        // way, from 2 s of firm input, and every reversal it made in the recorded docks was a wrong one, taken while the craft was still
        // turning to face the port (the port swinging round with the turn read as speed) and reversed back 4-6 s later; 1.5-1.6 m/s
        // was read near the target at speed=0.5 three times on 2026-12-13.
        static readonly string[] AxisNames = { "left-right", "fore-aft", "up-down" };
        readonly double[] axisPush = { -1, -1, -1 };
        readonly double[] axisSign = { 1, 1, 1 };
        /// <summary>The test pulses are over (done, or left out because the craft was already moving).</summary>
        public bool Pulsed;
        int pulseAxis = -1, pulseHalf;
        double pulseStart = -1, pulseLength, pulseFirst, pulseBeganUT, pulseMono, pulseDv;
        Vector3d pulseVelocity, pulseBeganVelocity;
        Vector3d pulseNoseFirst, pulseNoseLast;   // FORK: R4-279 (r4) -- how far the craft turned during the pulses
        string pulseNote;

        /// <summary>The world direction of one axis of the controlling part's frame, as the translation input maps it (Autopilot.OnFlyByWire).</summary>
        static Vector3d Axis(Transform t, int i) => i == 0 ? (Vector3d)t.right : i == 1 ? (Vector3d)t.up : (Vector3d)t.forward;

        /// <summary>A wanted push (world) turned into the input for it: the overall sign, then each axis's own.</summary>
        Vector3d Signed(Vector3d command, Vessel v)
        {
            command *= Sign;
            Transform t = v.ReferenceTransform;
            if (t == null || (axisSign[0] > 0 && axisSign[1] > 0 && axisSign[2] > 0)) return command;
            Vector3d input = Vector3d.zero;
            for (int i = 0; i < 3; i++) { Vector3d a = Axis(t, i); input += a * (Vector3d.Dot(command, a) * axisSign[i]); }
            return input;
        }

        /// <summary>What the test pulses are doing, for the phase line.</summary>
        public string PulsePhase => pulseAxis < 0 || pulseAxis > 2 ? "starting" : AxisNames[pulseAxis] + (pulseHalf == 0 ? " out" : " back");

        /// <summary>
        /// One tick of the test pulses: the input to give (full, raw: the pulse itself finds the sign), or null when they are over.
        /// <paramref name="relative"/> is this craft's centre of mass against the target, as the programs measure it.
        /// </summary>
        public Vector3d? Pulse(Autopilot ap, double ut, Vector3d relative, Vessel v)
        {
            Transform t = v.ReferenceTransform;
            if (Pulsed || t == null) { Pulsed = true; return null; }
            UpdateMono(ap, ut, v);
            pulseNoseLast = t.up;
            if (pulseAxis < 0)
            {
                pulseNoseFirst = t.up;
                pulseAxis = 0; pulseHalf = 0; pulseBeganUT = ut; pulseMono = MonoLeft; pulseDv = 0;
                pulseStart = ut; pulseVelocity = pulseBeganVelocity = relative;
                return Axis(t, 0);
            }
            // A drift the craft had already does not spoil a reading (each half reads the speed it GAINED); a change of more than 0.3 m/s does.
            double changed = (relative - pulseBeganVelocity).magnitude;
            if (changed > 0.3 || ut - pulseBeganUT > 20) return EndPulses(ap, ut, "stopped early: speed changed by " + Math.Round(changed, 2) + " m/s in " + Math.Round(ut - pulseBeganUT, 1) + " s");
            Vector3d dir = Axis(t, pulseAxis) * (pulseHalf == 0 ? 1.0 : -1.0);
            double elapsed = ut - pulseStart, gained = Vector3d.Dot(relative - pulseVelocity, dir);
            // FORK: R4-268 (r4) follow-up -- 0.2 s at least (was 0.4: on a strong craft, hub C pushing 0.45-0.51 m/s², each half gained
            // about 0.2 m/s and the pulses stopped early on the 0.3 m/s change; ten physics frames still read the push to about 10 %)
            bool over = pulseHalf == 0 ? elapsed >= 1.5 || (elapsed >= 0.2 && Math.Abs(gained) >= 0.06) : elapsed >= pulseLength;
            if (!over) return dir;
            pulseDv += Math.Abs(gained);   // FORK: R4-292 (r4)
            double reading = gained / Math.Max(0.02, elapsed);
            pulseStart = ut; pulseVelocity = relative;
            if (pulseHalf == 0) { pulseFirst = reading; pulseLength = elapsed; pulseHalf = 1; return -dir; }

            // Both halves read: positive pushes as asked. Two readings that disagree in sign (or near nothing) leave that axis's sign as it was.
            double push = (pulseFirst + reading) / 2;
            axisPush[pulseAxis] = Math.Abs(push);
            if (push < -0.004 && pulseFirst < 0 && reading < 0) axisSign[pulseAxis] = -1;
            pulseAxis++; pulseHalf = 0;
            if (pulseAxis > 2) return EndPulses(ap, ut, null);
            return Axis(t, pulseAxis);
        }

        Vector3d? EndPulses(Autopilot ap, double ut, string early)
        {
            Pulsed = true;
            checkUT = -1;
            double weakest = double.MaxValue;
            var reads = new System.Collections.Generic.List<string>();
            var reversed = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 3; i++)
            {
                if (axisPush[i] < 0) continue;
                weakest = Math.Min(weakest, Math.Max(axisPush[i], 0.004));
                reads.Add(AxisNames[i] + " " + Math.Round(axisPush[i], 3));
                if (axisSign[i] < 0) reversed.Add(AxisNames[i]);
            }
            if (weakest < double.MaxValue && early == null) Measured = weakest;
            if (reads.Count > 0) Sign = 1;   // the pulses read the raw input: each axis's sign replaces any overall reversal made before them
            double used = Math.Max(0, pulseMono - MonoLeft);
            if (early == null && pulseDv > 0.05 && used > 0.01) UnitsPerMs = used / pulseDv;   // FORK: R4-292 (r4)
            // FORK: R4-279 (r4) -- the turn during the pulses (recorded pulses ran 0.8-1 deg/s into a turn: whether that lowers the readings is open)
            double turned = Vector3d.Angle(pulseNoseFirst, pulseNoseLast), turnRate = turned / Math.Max(0.1, ut - pulseBeganUT);
            pulseNote = (early != null ? early + "; " : "") + (reads.Count > 0 ? string.Join(", ", reads.ToArray()) + " m/s²" : "nothing read");
            ap.Log.Add("test pulses at rest (" + Math.Round(ut - pulseBeganUT, 1) + " s, " + Math.Round(used, 1) + " units of monopropellant): the thrusters move this craft "
                + (reads.Count > 0 ? string.Join(", ", reads.ToArray()) + " m/s²" : "by nothing measurable") + " where their rated thrust gives " + Math.Round(Rated, 3)
                + (reversed.Count > 0 ? "; the " + string.Join(" and ", reversed.ToArray()) + " push is the other way round from the usual: reversed on that axis" : "")
                + (early != null ? " (" + early + "; the rest is measured on the way)" : "")
                + "; the craft turned " + Math.Round(turnRate, 2) + " deg/s meanwhile" + (turnRate > 0.3 ? " (still turning toward the port: the readings may be low)" : ""));
            if (early == null) WeakNote(ap);
            return null;
        }

        /// <summary>
        /// FORK: R4-279 (r4) -- the nozzles a thruster part shows: its model carries every variant's nozzles, and the hidden ones were
        /// counted too. The RV-105 on its usual Angled look shows 4 of its 9 (the Orthogonal look's 5 are hidden): every recorded craft
        /// with four of them was rated 9.0 kN, 2.25 times what they push, and the push it measured read as a third of that.
        /// </summary>
        static int ShownNozzles(ModuleRCS r)
        {
            if (r.thrusterTransforms == null) return 0;
            int shown = 0;
            foreach (Transform t in r.thrusterTransforms) if (t != null && t.gameObject.activeInHierarchy) shown++;
            return shown > 0 ? shown : r.thrusterTransforms.Count;
        }

        /// <summary>No test pulses (the craft was moving too fast for the room it had when lined up): the sign and push are found on the way, as before.</summary>
        public void NoPulses(Autopilot ap, double speed)
        {
            if (Pulsed) return;
            Pulsed = true;
            pulseNote = "left out: moving at " + Math.Round(speed, 2) + " m/s when lined up";
            ap.Log.Add("no test pulses: moving at " + Math.Round(speed, 2) + " m/s when lined up; which way and how hard the thrusters push is measured on the way");
        }

        public void Begin(Vessel v)
        {
            double thrust = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleRCS r && r.rcsEnabled && r.isEnabled) thrust += r.thrusterPower * Math.Max(1, ShownNozzles(r)) / 4.0;
            Rated = OrbitMath.Clamp(thrust / Math.Max(0.01, v.totalMass), 0.02, 3.0);
            MonoLeft = Monoprop(v);
        }

        /// <summary>The speed from which the measured push stops the craft in this many metres (with a margin).</summary>
        public double BrakeSpeed(double metres) => Math.Sqrt(2.0 * 0.4 * Accel * Math.Max(0, metres));

        /// <summary>The velocity to fly toward a point: at most cap, slower as it nears, and never faster than the push can stop from.</summary>
        public Vector3d Toward(Vector3d gap, double cap)
        {
            double distance = gap.magnitude;
            if (distance < 0.05) return Vector3d.zero;
            return gap / distance * Math.Min(cap, Math.Min(distance * 0.12, BrakeSpeed(distance)) + 0.03);
        }

        /// <summary>Monopropellant to keep for stopping from this speed at the highest rate seen (0 before a rate is known).</summary>
        public double StopReserve(double speed) => MonoPeak > 0 ? MonoPeak * (speed / Accel) * 1.5 + 0.5 : 0;

        /// <summary>
        /// The thruster input for a wanted relative velocity (full input when the error is what a second and a half of the measured
        /// push would fix; a firm minimum, as thrusters ignore a feather-light touch), with the sign self-check and the measuring.
        /// </summary>
        /// <remarks>FORK: R4-268 (r4) -- <paramref name="steady"/>: this craft is not turning against the target (the sign check and the
        /// measuring wait for that: thrusters firing to turn the craft also move it, and read wrong).</remarks>
        public Vector3d Command(Autopilot ap, double ut, Vector3d wanted, Vector3d relative, Vessel v, bool steady)
        {
            Vector3d error = wanted - relative;
            Vector3d command = error / (Accel * 1.5);
            if (error.magnitude < 0.015) command = Vector3d.zero;
            else if (command.magnitude < 0.2) command = command.normalized * 0.2;
            if (command.magnitude > 1) command = command.normalized;
            Observe(ap, ut, relative, command, v, steady);
            return Signed(command, v);
        }

        void Observe(Autopilot ap, double ut, Vector3d relative, Vector3d command, Vessel v, bool steady)
        {
            double dt = lastUT < 0 ? 0 : Math.Max(0, ut - lastUT);
            lastUT = ut;

            // A spell of firm input in one direction: what it gained along that direction tells which way the thrusters push, and how hard.
            if (steady && command.magnitude > 0.5 && (checkUT < 0 || Vector3d.Dot(command.normalized, checkCommand) > 0.7))
            {
                if (checkUT < 0) { checkUT = ut; checkVelocity = relative; checkCommand = command.normalized; effort = 0; }
                else
                {
                    effort += Vector3d.Dot(command, checkCommand) * dt;
                    if (ut - checkUT > 2.0)
                    {
                        double gained = Vector3d.Dot(relative - checkVelocity, checkCommand);
                        // Backwards by 15% of the push or more, and at least 2 cm/s (a craft whose push is near nothing is not flipped on noise).
                        if (gained < -Math.Max(0.15 * Accel * effort, 0.02)) { Sign = -Sign; ap.Log.Add("RCS pushes the opposite way on this vessel; reversed the commands"); }
                        else if (effort > 0.8) Measure(ap, gained / effort);
                        checkUT = -1;
                    }
                }
            }
            else checkUT = -1;
            UpdateMono(ap, ut, v);
        }

        void UpdateMono(Autopilot ap, double ut, Vessel v)
        {
            MonoLeft = Monoprop(v);
            if (monoUT < 0) { monoUT = ut; monoAt = MonoLeft; }
            else if (ut - monoUT >= 5.0)
            {
                MonoRate = Math.Max(0, (monoAt - MonoLeft) / (ut - monoUT));
                MonoPeak = Math.Max(MonoPeak, MonoRate);
                monoUT = ut; monoAt = MonoLeft;
                if (!monoLogged && MonoRate > 0.001 && MonoLeft / MonoRate < 120)
                {
                    monoLogged = true;
                    ap.Log.Add("monopropellant: " + Math.Round(MonoLeft, 1) + " units left at " + Math.Round(MonoRate, 2) + " a second, about " + Math.Round(MonoLeft / MonoRate) + " s at this rate");
                }
            }
        }

        void Measure(Autopilot ap, double reading)
        {
            // Down at once (a weak push is the danger), up slowly.
            if (Measured < 0) Measured = reading;
            else Measured = reading < Measured ? reading * 0.6 + Measured * 0.4 : Measured * 0.7 + reading * 0.3;
            WeakNote(ap);
        }

        void WeakNote(Autopilot ap)
        {
            if (!weakLogged && Measured >= 0 && Measured < 0.5 * Rated)
            {
                weakLogged = true;
                ap.Log.Add("the thrusters move this craft at " + Math.Round(Math.Max(0, Measured), 3) + " m/s² where their rated thrust gives " + Math.Round(Rated, 3)
                    + ": speeds and braking now follow the measured push. Likely cause: thrusters off the centre of mass, holding the attitude against each other"
                    + " (blocks spread ahead of and behind the centre of mass push straight)");
            }
        }

        public static double Monoprop(Vessel v)
        {
            double total = 0;
            foreach (Part p in v.parts)
                foreach (PartResource r in p.Resources)
                    if (r.resourceName == "MonoPropellant" && r.flowState) total += r.amount;
            return total;
        }

        public JObj Detail(JObj o) => o.Add("push_m_s2", Math.Round(Accel, 3)).Add("push_rated_m_s2", Math.Round(Rated, 3)).Add("push_measured", Measured >= 0)
            .Add("mono_left", Math.Round(MonoLeft, 1)).Add("mono_per_s", MonoRate < 0 ? (object)null : Math.Round(MonoRate, 3))
            .Add("test_pulses", Pulsed ? (pulseNote ?? "done") : pulseAxis >= 0 ? "running: " + PulsePhase : "not yet");   // FORK: R4-268 (r4)
    }
}
