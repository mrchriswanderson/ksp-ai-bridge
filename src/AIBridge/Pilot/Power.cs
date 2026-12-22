using System;
using System.Collections.Generic;

namespace AIBridge.Pilot
{
    /// <summary>
    /// FORK: R4-174 (r4) -- electric charge for engines that burn it (the ion engine: 8.7 EC/s at full thrust). Upstream had no
    /// check: a test bot's IX-6315 Dawn drained 1,010 EC in each burn, flamed out, and execute_node failed "ran out of propellant"
    /// with the xenon still there; the engine then stayed flamed out until it was shut down and activated by hand.
    /// FORK: R4-176 (r4) -- and which engines are not lit, for "no engine is running".
    /// </summary>
    public static class Power
    {
        const string EC = "ElectricCharge";

        /// <summary>EC/s that one engine draws at full throttle (its thrust limiter applied); 0 when it burns no charge.</summary>
        public static double EngineDraw(ModuleEngines e)
        {
            if (e == null || e.propellants == null) return 0;
            double mix = 0, ecRatio = 0;
            foreach (Propellant pr in e.propellants)
            {
                PartResourceDefinition d = PartResourceLibrary.Instance != null ? PartResourceLibrary.Instance.GetDefinition(pr.name) : null;
                if (d == null) continue;
                mix += pr.ratio * d.density;
                if (pr.name == EC) ecRatio += pr.ratio;
            }
            if (ecRatio <= 0 || mix <= 0) return 0;
            // units per second of each propellant = the mass flow over the mixture's mass per unit of ratio, times its ratio
            // (Dawn: 4.86e-5 t/s over 0.1 x 0.0001 t, times 1.8 = 8.7 EC/s)
            return e.maxFuelFlow * (e.thrustPercentage / 100.0) / mix * ecRatio;
        }

        /// <summary>The charge stored on the craft and its capacity.</summary>
        public static void Stored(Vessel v, out double amount, out double capacity)
        {
            amount = capacity = 0;
            foreach (Part p in v.parts)
            {
                if (!p.Resources.Contains(EC)) continue;
                PartResource r = p.Resources[EC];
                if (!r.flowState) continue;
                amount += r.amount;
                capacity += r.maxAmount;
            }
        }

        /// <summary>FORK: R4-190 (r4) test note (P5) -- the legs of a way down to the air, each with its own draw.</summary>
        public enum Leg { Warped, Held, Air }

        /// <summary>
        /// FORK: R4-190 (r4) test note (P5) -- seconds before the air from which the attitude is held when the coast is warped: ksp_land's
        /// warp-to asks for 25 s before it, but KSP's warp came off 215-240 s before the air in both runs of a test, and the program held
        /// retrograde from there; ksp_warp's own stop is 180 s before it (WarpWatch.AirLead).
        /// </summary>
        public const double HoldLead = 240;

        /// <summary>
        /// FORK: R4-189 (r4); R4-190 (r4) test note (P5) -- EC/s the parts draw on one leg of the way down. The command modules always draw
        /// (a probe core awake: an OKTO2 0.02 EC/s), at their hibernation multiplier (0.01) in a warp when set to hibernate in warp or
        /// hibernating, as the game does (ModuleCommand.IsHibernating: on rails). The reaction wheels draw nothing in a warp (nothing is
        /// held on rails) and only a little holding a steady attitude: a capsule with an OKTO2 and an Advanced Inline Stabilizer (0.48 EC/s
        /// of wheels at full torque) drew 0.0002 EC/s in a 1,000x warp, 0.020 holding retrograde in the coast, 0.023 in the air; another
        /// drew 0.021 and 0.028. A twentieth of the wheels' full draw (R4-189) made it 0.044 and the charge 'ran out' 2,800 s early.
        /// </summary>
        public static double LegDraw(IEnumerable<Part> parts, Leg leg)
        {
            double cores = 0, wheels = 0;
            foreach (Part p in parts)
                foreach (PartModule m in p.Modules)
                {
                    if (m is ModuleCommand c)
                    {
                        double r = EcInput(m);
                        bool asleep = c.hibernation || (leg == Leg.Warped && c.hibernateOnWarp);
                        cores += asleep ? r * c.hibernationMultiplier : r;
                    }
                    else if (m is ModuleReactionWheel w && w.wheelState == ModuleReactionWheel.WheelState.Active) wheels += EcInput(m);
                }
            if (leg == Leg.Warped) return cores;
            return cores + (leg == Leg.Held ? Math.Min(0.01 * wheels, 0.001) : Math.Min(0.05 * wheels, 0.006));
        }

        static double EcInput(PartModule m)
        {
            double r = 0;
            try
            {
                if (m.resHandler != null && m.resHandler.inputResources != null)
                    foreach (ModuleResource res in m.resHandler.inputResources) if (res.name == EC) r += res.rate;
            }
            catch { }
            return r;
        }

        static double StoredIn(IEnumerable<Part> parts)
        {
            double amount = 0;
            foreach (Part p in parts)
            {
                if (!p.Resources.Contains(EC)) continue;
                PartResource r = p.Resources[EC];
                if (r.flowState) amount += r.amount;
            }
            return amount;
        }

        /// <summary>
        /// FORK: R4-189 (r4) -- whether the charge holds the attitude to the parachutes on an entry that reaches the air at
        /// <paramref name="entryUT"/> and opens its parachutes at <paramref name="chutesUT"/> (R4-190: from the prediction; 30 s
        /// before the ground when it has none), the parts in
        /// <paramref name="kept"/> going on alone from the top of the air (the stages before the parachutes dropped there, their
        /// batteries with them). Null when it does; else the warning. A 10 EC capsule ran flat at 35-44 km: not held tail-first
        /// from there, it came down 6-9 km from its predicted spot in both of two aimed landings.
        /// FORK: R4-190 (r4) test note (P5) -- counted leg by leg as the game drains it (LegDraw): with <paramref name="warped"/> the coast
        /// is warped with nothing held until HoldLead s before the air (as ksp_land flies it), then held; without, held from now. A
        /// 10 EC capsule told 'runs out 223 s from now, 2786 s before the parachutes open' (the hold counted from now) ran out 16 s
        /// after its parachutes opened.
        /// </summary>
        public static string EntryChargeText(Vessel v, List<Part> kept, double entryUT, double chutesUT, double now, bool warped = true)
        {
            if (v == null || kept == null || double.IsNaN(chutesUT) || chutesUT <= now) return null;
            Stored(v, out double all, out double capacity);
            if (capacity <= 0) return null;
            double making = Making(v, out int _);
            double chutes = chutesUT;   // FORK: R4-190 (r4) -- was landUT - 30
            bool drops = kept.Count < v.parts.Count;
            double entry = double.IsNaN(entryUT) ? now : Math.Max(now, entryUT);
            double sep = drops ? entry : chutes;
            double hold = warped ? Math.Max(now, entry - HoldLead) : now;
            // (the legs: to the hold, to the air, in the air; the whole craft on all its batteries and what it makes now to the
            // separation, the kept parts on their own charge from there)
            var cuts = new List<double> { now, chutes };
            foreach (double t in new[] { hold, entry, sep }) if (t > now && t < chutes && !cuts.Contains(t)) cuts.Add(t);
            cuts.Sort();
            double ec = all, outUT = double.NaN;
            bool split = false;
            Leg outLeg = Leg.Air;
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                double a = cuts[i], b = cuts[i + 1];
                if (drops && !split && a >= sep)
                {
                    // (what the whole craft's use before has left in the parts that go on: the others' batteries first)
                    double keptNow = StoredIn(kept), others = all - keptNow, used = all - ec;
                    ec = used <= others ? keptNow : Math.Max(0, Math.Min(keptNow, ec));
                    split = true;
                }
                Leg leg = a < hold ? Leg.Warped : a < entry ? Leg.Held : Leg.Air;
                double net = LegDraw(split ? kept : (IEnumerable<Part>)v.parts, leg) - (split ? 0 : making);
                if (net > 1e-5 && a + ec / net < b) { outUT = a + ec / net; outLeg = leg; break; }
                ec = Math.Min(capacity, ec - net * (b - a));
            }
            if (double.IsNaN(outUT)) return null;
            string where = outLeg == Leg.Warped ? ", in the warp on the way to the air" : outLeg == Leg.Held ? ", before the air (the attitude held)" : ", in the air";
            IEnumerable<Part> after = drops ? kept : (IEnumerable<Part>)v.parts;
            string awake = outLeg == Leg.Warped ? WarpWatch.AwakeCores(v) : null;
            return "The charge runs out about " + Math.Round(outUT - now) + " s from now, " + Math.Round(chutes - outUT) + " s before the parachutes open" + where
                + " (" + Math.Round(all, 1) + " of " + Math.Round(capacity, 1) + " EC now" + (drops ? ", " + Math.Round(StoredIn(kept), 1) + " of it in the parts that go on alone" : "")
                + "; drawing about " + (warped && hold > now ? Math.Round(LegDraw(v.parts, Leg.Warped), 4) + " EC/s in the warp, " : "")
                + Math.Round(LegDraw(v.parts, Leg.Held), 3) + " EC/s holding the attitude before the air, " + Math.Round(LegDraw(after, Leg.Air), 3) + " EC/s in the air"
                + (warped ? "; counted with the coast warped and nothing held until about " + Math.Round(HoldLead / 60) + " min before the air, as ksp_land flies it" : "; held from now") + ")."
                + (outLeg == Leg.Warped
                    ? " The warp stops itself at 5 % of the charge, but the craft then still has to reach the air: "
                      + (awake != null ? "set " + awake + " to hibernate in warp (ksp_part_action action=set field=hibernateOnWarp value=true), " : "")
                      + "extend the solar panels in the sunlight, or add a battery."
                    : " From then the craft is not held tail-first: an aimed landing scatters by kilometres (a 10 EC capsule ran flat at 35-44 km and came down 6-9 km off),"
                      + " and a heat shield can turn out of the wind. Add a battery to the capsule, or charge first (panels out in the sunlight)"
                      + (WarpWatch.AwakeCores(v) != null && warped && hold > now ? "; hibernating the probe core in warps (ksp_part_action field=hibernateOnWarp) saves the charge of the coast" : "") + ".");
        }

        /// <summary>
        /// FORK: R4-153, R4-107 (r4) test note -- before a warp of <paramref name="seconds"/> (execute_node's warp to its burn): null when the
        /// charge lasts it, else the warning. The draw in a warp is the cores' (LegDraw: asleep when set to hibernate in warp), against half
        /// of what the panels make now (an orbit spends up to half of its time in a shadow). A probe in Minmus orbit warped 26,000 s to a
        /// circularisation burn with its core awake (0.020 EC/s), ran its 610 EC flat and was lost.
        /// </summary>
        public static string WarpChargeText(Vessel v, double seconds)
        {
            if (v == null || double.IsNaN(seconds) || seconds < 60) return null;
            Stored(v, out double all, out double capacity);
            if (capacity <= 0) return null;
            double draw = LegDraw(v.parts, Leg.Warped), making = Making(v, out int retracted);
            double net = draw - 0.5 * making;
            if (net <= 1e-5 || all - 0.05 * capacity > net * seconds) return null;
            string awake = WarpWatch.AwakeCores(v);
            return "The warp to the burn (" + Math.Round(seconds) + " s) needs about " + Math.Round(net * seconds) + " EC at " + Math.Round(net, 4) + " EC/s"
                + (awake != null ? " (" + awake + " awake in warp)" : "") + ", more than the " + Math.Round(all, 1) + " of " + Math.Round(capacity, 1) + " EC stored:"
                + " the warp stops at 5 % of the charge, short of the burn, and a craft at 0 EC cannot turn to burn."
                + (awake != null ? " Set the probe core to hibernate in warp (ksp_part_action action=set field=hibernateOnWarp value=true; it still flies the craft at 1x)," : "")
                + (retracted > 0 ? " extend the solar panels (" + retracted + " retracted)," : " turn the solar panels to the sun,") + " or warp in steps that end in sunlight.";
        }

        /// <summary>EC/s the craft makes now (solar panels as lit now, generators running), and how many panels are not extended.</summary>
        public static double Making(Vessel v, out int retracted)
        {
            double rate = 0;
            retracted = 0;
            foreach (Part p in v.parts)
            {
                foreach (PartModule m in p.Modules)
                {
                    try
                    {
                        if (m is ModuleDeployableSolarPanel s)
                        {
                            if (s.deployState == ModuleDeployablePart.DeployState.EXTENDED) rate += Math.Max(0, s.flowRate);
                            else if (s.deployState == ModuleDeployablePart.DeployState.RETRACTED && !string.IsNullOrEmpty(s.animationName)) retracted++;
                        }
                        else if (m is ModuleGenerator g && (g.generatorIsActive || g.isAlwaysActive) && g.resHandler != null)
                        {
                            foreach (ModuleResource r in g.resHandler.outputResources)
                                if (r.name == EC) rate += r.rate * Math.Max(0, Math.Min(1, g.efficiency));
                        }
                    }
                    catch { }
                }
            }
            return rate;
        }

        /// <summary>The lit engines that burn charge, their draw at full throttle (EC/s) and names.</summary>
        static double LitDraw(Vessel v, bool flamedOutToo, List<string> names)
        {
            double draw = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.EngineIgnited || !e.isEnabled) continue;
                    if (e.flameout && !flamedOutToo) continue;
                    double d = EngineDraw(e);
                    if (d <= 0) continue;
                    draw += d;
                    names?.Add(p.partInfo != null ? p.partInfo.title : p.name);
                }
            return draw;
        }

        /// <summary>
        /// Before a burn of burnTime seconds: null when no lit engine burns charge or the charge suffices; otherwise one sentence
        /// with the numbers (said in the events and the result; the burn still goes, and the program says it if the engine stops).
        /// </summary>
        public static string BurnCheck(Vessel v, double burnTime)
        {
            var names = new List<string>();
            double draw = LitDraw(v, false, names);
            if (draw <= 0 || burnTime <= 0) return null;
            Stored(v, out double have, out double cap);
            double make = Making(v, out int retracted);
            double need = draw * burnTime, get = have + make * burnTime;
            string panels = retracted > 0 ? " (" + retracted + " solar panel" + (retracted > 1 ? "s are" : " is") + " not extended: ksp_part_action, or the action group)" : "";
            if (need <= get * 0.95) return retracted > 0 && make <= 0 ? "electric engine: the burn needs about " + Math.Round(need) + " EC and the batteries hold " + Math.Round(have) + panels : null;
            double lasts = draw > make ? have / (draw - make) : double.PositiveInfinity;
            return "electric engine (" + string.Join(", ", names.ToArray()) + "): the burn needs about " + Math.Round(need) + " EC (" + Math.Round(burnTime) + " s at "
                + Math.Round(draw, 1) + " EC/s); the craft holds " + Math.Round(have) + " of " + Math.Round(cap) + " EC and makes " + Math.Round(make, 1) + " EC/s now" + panels
                + ", so the engine will stop for lack of charge after about " + Math.Round(lasts) + " s. Burn in parts with a recharge between, or add batteries or panels";
        }

        /// <summary>After a flame-out: the reason when an engine that burns charge stopped with the batteries (nearly) empty; else null.</summary>
        public static string OutOfChargeText(Vessel v)
        {
            double draw = LitDraw(v, true, null);
            if (draw <= 0) return null;
            Stored(v, out double have, out double cap);
            if (have > Math.Max(1.0, draw * 0.5) && have > cap * 0.02) return null;
            double make = Making(v, out int retracted);
            return "out of electric charge: " + Math.Round(have, 1) + " of " + Math.Round(cap) + " EC, the engine needs " + Math.Round(draw, 1) + " EC/s and the craft makes "
                + Math.Round(make, 1) + " EC/s now" + (retracted > 0 ? " (" + retracted + " solar panel" + (retracted > 1 ? "s" : "") + " not extended)" : "") + "; the engine stopped";
        }

        /// <summary>Light again the engines that burn charge and flamed out, once there is charge for a few seconds of thrust; what was done, or null.</summary>
        /// <summary>
        /// FORK: R4-174 (r4) test fix (check e-3) -- the electric engines flamed out for lack of charge that the charge now stored can run
        /// (5 s of their draw). They light again only with the throttle open: Shutdown and Activate at throttle 0 left the Dawn
        /// flamed out ("Electric Charge deprived" with 109.7 EC), and execute_node then failed "no engine is running".
        /// </summary>
        public static List<ModuleEngines> ToRelight(Vessel v)
        {
            Stored(v, out double have, out double _);
            var list = new List<ModuleEngines>();
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.flameout || p.inverseStage < v.currentStage) continue;
                    double d = EngineDraw(e);
                    if (d > 0 && have >= d * 5) list.Add(e);
                }
            return list;
        }

        /// <summary>R4-174 test fix: Shutdown and Activate each (to be called with the throttle already open).</summary>
        public static void Relight(List<ModuleEngines> engines)
        {
            foreach (ModuleEngines e in engines)
                if (e != null) try { e.Shutdown(); e.Activate(); } catch { }
        }

        /// <summary>R4-174 test fix: "IX-6315 'Dawn', ..." for a message.</summary>
        public static string Names(List<ModuleEngines> engines)
        {
            var names = new List<string>();
            foreach (ModuleEngines e in engines) if (e != null && e.part != null) names.Add(e.part.partInfo != null ? e.part.partInfo.title : e.part.name);
            return string.Join(", ", names.ToArray());
        }

        public static string RelightElectric(Vessel v)
        {
            Stored(v, out double have, out double _);
            var lit = new List<string>();
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e) || !e.flameout || p.inverseStage < v.currentStage) continue;
                    double d = EngineDraw(e);
                    if (d <= 0 || have < d * 5) continue;
                    try { e.Shutdown(); e.Activate(); lit.Add(p.partInfo != null ? p.partInfo.title : p.name); } catch { }
                }
            return lit.Count == 0 ? null : "lit again: " + string.Join(", ", lit.ToArray()) + " (flamed out for lack of electric charge; there is " + Math.Round(have) + " EC now)";
        }

        /// <summary>
        /// FORK: R4-176 (r4) -- for "no engine is running": engines on the craft that are in a stage already fired (or the current one)
        /// but not lit, and how to light them; "" when there are none.
        /// </summary>
        public static string UnlitEnginesText(Vessel v)
        {
            var names = new List<string>();
            var unstaged = new List<string>();
            string charge = null;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is ModuleEngines e)) continue;
                    string name = p.partInfo != null ? p.partInfo.title : p.name;
                    if (e.EngineIgnited && e.flameout && EngineDraw(e) > 0) { charge = charge ?? OutOfChargeText(v); continue; }
                    // FORK: R4-368 (r4) -- an engine with staging switched off is lit by hand only: said apart
                    if (!e.EngineIgnited && !e.stagingEnabled) { if (!unstaged.Contains(name)) unstaged.Add(name); continue; }
                    if (!e.EngineIgnited && p.inverseStage >= v.currentStage && !names.Contains(name)) names.Add(name + " (stage " + p.inverseStage + ")");
                }
            string s = "";
            if (names.Count > 0)
                s += ". Not lit, though its stage has fired: " + string.Join(", ", names.ToArray()) + ". Light it with ksp_part_action do=\"Activate Engine\" (after ksp_sim place, activate_engines=true lights the fired stages' engines)";
            if (unstaged.Count > 0)
                s += ". Not lit, staging switched off (no stage lights it): " + string.Join(", ", unstaged.ToArray()) + ". Light it with ksp_part_action do=\"Activate Engine\"";
            if (charge != null) s += ". " + charge;
            return s;
        }
    }
}
