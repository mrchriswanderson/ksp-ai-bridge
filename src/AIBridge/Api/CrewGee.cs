using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-310 (r4) -- how near each kerbal came to losing consciousness from g ("G-LOC"), as a number with a margin.
    ///
    /// The game's rule (its Physics.cfg, read through PhysicsGlobals): every second a kerbal's "g experienced" grows by
    /// min(g, kerbalGClamp)^kerbalGPower - kerbalGOffset (20, 4 and 900: it grows above about 5.5 g and shrinks below), the kerbal
    /// loses consciousness at kerbalGThresholdLOC (60,000) and is warned at kerbalGThresholdWarn (30,000). The game applies it only
    /// when the difficulty's Kerbal G-limits are on (a LunaMultiplayer server's GKerbalLimits sets it); with them off no kerbal ever
    /// passes out, and a clean log proves nothing. So the bridge keeps its own count, the same rule for a PLAIN kerbal (no credit
    /// for the class's GeeForceTolerance, courage or badS, tolerance multiplier 1): the budget a crew safety bar can be read
    /// against whether the game enforces it or not. The game's own figure (ProtoCrewMember.gExperienced) and whether it has
    /// knocked the kerbal out (outDueToG) are shown beside it.
    ///
    /// Read each physics frame for every crew member of every loaded craft off rails; the first half second after a craft comes
    /// off rails is left out (its g jumps there for a frame or two, as for the peak g of a mark). On rails the count is 0.
    /// </summary>
    public static class CrewGee
    {
        public sealed class Kerbal
        {
            public string Name, Craft;
            public uint CraftId;   // the craft's persistent id: several craft can share a name (pads of the same design)
            public double Budget, ExcursionPeak, ExcursionPeakUt, ExcursionPeakG;
            public bool Warned, OverLoc, GameOut;
            public double LastUt;
        }

        static readonly Dictionary<string, Kerbal> kerbals = new Dictionary<string, Kerbal>();
        static readonly Dictionary<Guid, int> settling = new Dictionary<Guid, int>();
        const int SettleFrames = 25;
        static int errors;

        public static double Clamp => PhysicsGlobals.KerbalGClamp;
        public static double Power => PhysicsGlobals.KerbalGPower;
        public static double Offset => PhysicsGlobals.KerbalGOffset;
        public static double Warn => PhysicsGlobals.KerbalGThresholdWarn;
        public static double Loc => PhysicsGlobals.KerbalGThresholdLOC;

        /// <summary>The growth a second at this g: positive above about 5.5 g.</summary>
        public static double Rate(double g) => Math.Pow(Math.Min(Math.Max(g, 0), Clamp), Power) - Offset;

        /// <summary>How fast the count falls below ~5.5 g, a second: the shortfall to the power kerbalGDecayPower (2), times this. Fitted
        /// in the dev game with Kerbal G-limits on (2026-12-14, a pad abort at 17.5 g): the game's own count rose as this budget does
        /// (within 4 %, on the craft's smoothed g) and fell at 0.139 x shortfall^2 for a level 5 pilot (class tolerance 2.0) and
        /// 0.094 for a level 5 scientist (1.5), about 0.063 x the class tolerance; a plain kerbal (1.0) is taken at 0.06, a little
        /// slower than that, so the budget never falls faster than the game's.</summary>
        const double DecayFactor = 0.06;

        /// <summary>The change a second at this g: the growth above ~5.5 g, the fitted fall below it.</summary>
        public static double Change(double g)
        {
            double r = Rate(g);
            return r >= 0 ? r : -DecayFactor * Math.Pow(-r, PhysicsGlobals.KerbalGDecayPower);
        }

        /// <summary>Whether the game knocks kerbals out (the difficulty's Kerbal G-limits; a LunaMultiplayer server sets it).</summary>
        public static bool? LimitsOn()
        {
            try { return HighLogic.CurrentGame?.Parameters?.CustomParams<GameParameters.AdvancedParams>()?.GKerbalLimits; }
            catch (Exception) { return null; }
        }

        public static string LimitsText()
        {
            bool? on = LimitsOn();
            return on == null ? "not known" : on.Value ? "on: a kerbal past the line loses consciousness" : "off: no kerbal loses consciousness in this game (the budget says what would happen with them on)";
        }

        public static Kerbal Of(string name) => name != null && kerbals.TryGetValue(name, out Kerbal k) ? k : null;

        /// <summary>One physics frame (FlightRecorder.FixedUpdate, in flight only); the highest budget now.</summary>
        internal static double Frame(FlightRecorder.PeakMark mark)
        {
            double most = 0;
            try
            {
                double dt = TimeWarp.fixedDeltaTime;
                double ut = Planetarium.GetUniversalTime();
                List<Vessel> loaded = FlightGlobals.VesselsLoaded;
                if (loaded == null) return 0;
                for (int i = 0; i < loaded.Count; i++)
                {
                    Vessel v = loaded[i];
                    if (v == null || v.state == Vessel.State.DEAD || Others(v)) continue;
                    List<ProtoCrewMember> crew = v.GetVesselCrew();
                    if (crew == null || crew.Count == 0) continue;
                    bool settle = false;
                    if (v.packed) settling[v.id] = SettleFrames;
                    else if (settling.TryGetValue(v.id, out int left) && left > 0) { settling[v.id] = left - 1; settle = true; }
                    double g = v.geeForce;
                    foreach (ProtoCrewMember pcm in crew)
                    {
                        if (pcm == null) continue;
                        if (!kerbals.TryGetValue(pcm.name, out Kerbal k)) kerbals[pcm.name] = k = new Kerbal { Name = pcm.name };
                        k.Craft = v.GetDisplayName();
                        k.CraftId = v.persistentId;
                        k.LastUt = ut;
                        GameOut(k, pcm);
                        if (v.packed) { End(k, ut); k.Budget = 0; continue; }
                        if (settle) continue;
                        k.Budget = Math.Max(0, k.Budget + Change(g) * dt);
                        if (k.Budget > k.ExcursionPeak) { k.ExcursionPeak = k.Budget; k.ExcursionPeakUt = ut; k.ExcursionPeakG = g; }
                        if (!k.Warned && k.Budget >= Warn)
                        {
                            k.Warned = true;
                            Say(pcm.name + " passed the warning line: g budget " + N(k.Budget) + " of the " + N(Loc) + " at which a plain kerbal loses consciousness (" + Math.Round(g, 1) + " g now, on " + k.Craft + ")");
                        }
                        if (!k.OverLoc && k.Budget >= Loc)
                        {
                            k.OverLoc = true;
                            bool? on = LimitsOn();
                            Say(pcm.name + " reached the line: g budget " + N(k.Budget) + " of " + N(Loc) + ", " + (on == true ? "the game knocks a plain kerbal out here" : "a plain kerbal would lose consciousness here if Kerbal G-limits were on (they are off)") + " (" + Math.Round(g, 1) + " g, on " + k.Craft + ")");
                        }
                        if (k.Budget <= 0) End(k, ut);
                        if (k.Budget > most) most = k.Budget;
                        if (mark != null) mark.Crew(pcm, k, g, ut);
                    }
#if DEV
                    DevRow(v, crew, dt, ut);
#endif
                }
            }
            catch (Exception ex) { if (errors++ < 5) BridgeHost.LogWarn("crew g: " + ex); }
            return most;
        }

        static readonly Dictionary<Guid, KeyValuePair<float, bool>> others = new Dictionary<Guid, KeyValuePair<float, bool>>();

        /// <summary>Another LunaMultiplayer player's craft (its Control lock elsewhere): its g in this game comes from the positions the
        /// server relays, not from its flight, so its crew are not counted here. Asked once in 2 s a craft (the lock is read by
        /// reflection); the craft flown is always counted.</summary>
        static bool Others(Vessel v)
        {
            if (v == FlightGlobals.ActiveVessel) return false;
            float now = Time.realtimeSinceStartup;
            if (others.TryGetValue(v.id, out KeyValuePair<float, bool> c) && now - c.Key < 2f) return c.Value;
            bool other = Multiplayer.Connected && Multiplayer.ControlHeldByOther(v.id) != null;
            others[v.id] = new KeyValuePair<float, bool>(now, other);
            return other;
        }

        /// <summary>The count is back at 0: an excursion that came near the warning line is told with its peak.</summary>
        static void End(Kerbal k, double ut)
        {
            if (k.ExcursionPeak >= Warn / 2)
                Say(k.Name + "'s g budget is back to 0; it peaked at " + N(k.ExcursionPeak) + " (" + Math.Round(k.ExcursionPeak / Loc * 100) + "% of the " + N(Loc) + " line, margin "
                    + Math.Round((Loc - k.ExcursionPeak) / Loc * 100) + "%) at UT " + Math.Round(k.ExcursionPeakUt, 1) + ", as the g fell back under ~" + Math.Round(Math.Pow(Offset, 1.0 / Power), 1) + " g");
            k.ExcursionPeak = 0; k.Warned = false; k.OverLoc = false;
        }

        static void GameOut(Kerbal k, ProtoCrewMember pcm)
        {
            bool now = pcm.outDueToG;
            if (now == k.GameOut) return;
            k.GameOut = now;
            Say(now ? pcm.name + " lost consciousness (the game: Kerbal G-limits on; its g experienced " + N(pcm.gExperienced) + ")" : pcm.name + " is conscious again", false);
        }

        /// <summary>A "crew g:" line in the flight log. The budget's lines are quiet (listed among the events, they end no wait: an
        /// abort or a staging jolt must not cut a ksp_wait short); the game knocking a kerbal out, or the kerbal waking, is loud.</summary>
        static void Say(string text, bool quiet = true)
        {
            try { Autopilot.I.Log.Add("crew g: " + text, quiet); } catch (Exception) { }
        }

        static string N(double x) => Math.Round(x).ToString("#,0", CultureInfo.InvariantCulture);

        /// <summary>The kerbal's line for ksp_crew (null when the bridge has not seen the kerbal in a loaded craft in this flight).</summary>
        public static JObj Describe(ProtoCrewMember pcm)
        {
            if (pcm == null || HighLogic.LoadedScene != GameScenes.FLIGHT) return null;
            Kerbal k = Of(pcm.name);
            var o = new JObj();
            if (k != null)
                o.Add("budget", Math.Round(k.Budget)).Add("loses_consciousness_at", Math.Round(Loc)).Add("used_pct", Math.Round(k.Budget / Loc * 100, 1))
                    .Add("craft", k.Craft);
            o.Add("game_g_experienced", Math.Round(pcm.gExperienced));
            if (pcm.outDueToG) o.Add("unconscious", true);
            o.Add("kerbal_g_limits", LimitsText());
            return o;
        }

        public static string Rule() =>
            "plain kerbal: grows by min(g," + N(Clamp) + ")^" + N(Power) + " - " + N(Offset) + " a second on the craft's smoothed g (falls below ~" + Math.Round(Math.Pow(Offset, 1.0 / Power), 1) + " g), loses consciousness at " + N(Loc)
            + ", warned at " + N(Warn) + " (the game's Physics.cfg; in a 17.5 g pad abort with the limits on it read 3-4 % above the game's own count); no credit for class, courage or badS; Kerbal G-limits " + LimitsText();

        internal static void Clear() { kerbals.Clear(); settling.Clear(); others.Clear(); }

#if DEV
        // ------------------------------------------------------------------ development: each frame, the game's figure beside the budget

        static bool devOn;
        static readonly StringBuilder dev = new StringBuilder();
        static int devRows;

        static void DevRow(Vessel v, List<ProtoCrewMember> crew, double dt, double ut)
        {
            if (!devOn || devRows > 200000) return;
            foreach (ProtoCrewMember pcm in crew)
            {
                Kerbal k = Of(pcm.name);
                dev.Append(ut.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(dt.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                   .Append(v.packed ? 1 : 0).Append(',').Append(v.geeForce.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                   .Append(v.geeForce_immediate.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(pcm.name).Append(',')
                   .Append(pcm.experienceTrait != null ? pcm.experienceTrait.TypeName : "").Append(',').Append(pcm.experienceLevel).Append(',')
                   .Append(pcm.gExperienced.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(pcm.outDueToG ? 1 : 0).Append(',')
                   .Append(k != null ? k.Budget.ToString("R", CultureInfo.InvariantCulture) : "").Append('\n');
                devRows++;
            }
        }

        /// <summary>dev_call: "on" starts recording each frame, a path writes the rows recorded since to that .csv and stops.</summary>
        public static string DevRecord(string arg)
        {
            if (arg == "on") { dev.Length = 0; devRows = 0; devOn = true; return "recording: ut, dt, packed, g, g_immediate, kerbal, trait, level, game_g_experienced, game_out, budget"; }
            devOn = false;
            System.IO.File.WriteAllText(arg, "ut,dt,packed,g,g_immediate,kerbal,trait,level,game_g_experienced,game_out,budget\n" + dev);
            return devRows + " rows to " + arg + "; G-limits " + LimitsText() + "; " + Rule();
        }

        /// <summary>dev_call: "on"/"off" (or "on:0.3", with the difficulty's g tolerance multiplier) switches the difficulty's Kerbal
        /// G-limits in the loaded game (the dev game's positive control).</summary>
        public static string DevLimits(string arg)
        {
            GameParameters.AdvancedParams p = HighLogic.CurrentGame.Parameters.CustomParams<GameParameters.AdvancedParams>();
            string[] bits = (arg ?? "").Split(':');
            p.GKerbalLimits = bits[0] == "on";
            if (bits.Length > 1) p.KerbalGToleranceMult = float.Parse(bits[1], CultureInfo.InvariantCulture);
            return "Kerbal G-limits " + LimitsText() + "; tolerance x" + p.KerbalGToleranceMult;
        }
#endif
    }
}
