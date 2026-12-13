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

        /// <summary>The push the speeds are sized on.</summary>
        public double Accel => Measured < 0 ? Rated : OrbitMath.Clamp(Measured, 0.005, Math.Max(Rated * 1.25, 0.02));

        double checkUT = -1, effort, lastUT = -1, monoUT = -1, monoAt;
        Vector3d checkVelocity, checkCommand;
        bool weakLogged, monoLogged;

        public void Begin(Vessel v)
        {
            double thrust = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleRCS r && r.rcsEnabled && r.isEnabled) thrust += r.thrusterPower * Math.Max(1, r.thrusterTransforms.Count) / 4.0;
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
        public Vector3d Command(Autopilot ap, double ut, Vector3d wanted, Vector3d relative, Vessel v)
        {
            Vector3d error = wanted - relative;
            Vector3d command = error / (Accel * 1.5);
            if (error.magnitude < 0.015) command = Vector3d.zero;
            else if (command.magnitude < 0.2) command = command.normalized * 0.2;
            if (command.magnitude > 1) command = command.normalized;
            Observe(ap, ut, relative, command, v);
            return command * Sign;
        }

        void Observe(Autopilot ap, double ut, Vector3d relative, Vector3d command, Vessel v)
        {
            double dt = lastUT < 0 ? 0 : Math.Max(0, ut - lastUT);
            lastUT = ut;

            // A spell of firm input in one direction: what it gained along that direction tells which way the thrusters push, and how hard.
            if (command.magnitude > 0.5 && (checkUT < 0 || Vector3d.Dot(command.normalized, checkCommand) > 0.7))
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
            if (!weakLogged && Measured < 0.5 * Rated)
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
            .Add("mono_left", Math.Round(MonoLeft, 1)).Add("mono_per_s", MonoRate < 0 ? (object)null : Math.Round(MonoRate, 3));
    }
}
