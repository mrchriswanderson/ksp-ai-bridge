using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIBridge.Pilot
{
    /// <summary>
    /// How much drag the vessel will have on the way down: the game's own drag-cube figures for the parts
    /// that will still be attached at entry, tail-first, tabulated against Mach number.
    /// </summary>
    public sealed class EntryModel
    {
        const int Steps = 33;
        const double MachStep = 0.25;

        public double Mass;
        public int Parts;
        /// <summary>FORK: R4-190 (r4) -- the stages before the parachutes are left out (they drop at entry).</summary>
        public bool Dropped;
        /// <summary>FORK: R4-437 (r5) -- packed parachutes left out of the model because the landing keeps them packed.</summary>
        public int KeptPacked;
        /// <summary>FORK: R4-190 (r4) -- the tail-first drag area at Mach 3 from the parts' figures as they stood, before they were worked out again.</summary>
        public double AsFoundMach3 = double.NaN;
        /// <summary>FORK: R4-190 (r4) -- the parts whose figures came out more than 2 % different when worked out again (Mach 3, tail-first).</summary>
        public readonly List<object> Changed = new List<object>();
        /// <summary>FORK: R4-190 (r4) -- every kept part's tail-first drag area at Mach 3 as worked out, largest first, with its cube weights (ksp_land predict=true).</summary>
        public readonly List<KeyValuePair<double, object>> PartAreas = new List<KeyValuePair<double, object>>();
        /// <summary>
        /// FORK: R4-190 (r4) -- a kept part with a shroud (its drag cubes "Fairing" and "Clean", ModuleJettison) reads "Clean" while it
        /// would have read "Fairing" after a separation in flight: the case after a quickload of a craft already separated. The game
        /// flies what it reads, and the two differ by about 17 % of drag area on a 1.25 m capsule; flights from that state came down
        /// between the two predictions (7.4 and 14.1 km short of this one), and those after a separation in flight 0.4 to 1.8 km off.
        /// </summary>
        public string CleanShroud;
        /// <summary>FORK: R4-190 (r4) -- the parachutes still packed, as the game opens them.</summary>
        public readonly List<Chute> Chutes = new List<Chute>();
        /// <summary>FORK: R4-190 (r4) -- parachutes held until this height above the ground (an aimed landing: 3,500 m); NaN: opened when the game calls it safe.</summary>
        public double ChutesHeldTo = double.NaN;
        readonly double[] area = new double[Steps];
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        static readonly System.Reflection.FieldInfo originalDrag = typeof(DragCubeList).GetField("weightedDragOrig", Any);
        static readonly System.Reflection.FieldInfo occlusionField = typeof(DragCubeList).GetField("occlusionMultiplier", Any);   // FORK: R4-190 (r4)
        static readonly System.Reflection.FieldInfo rotateField = typeof(DragCubeList).GetField("rotateDragVector", Any);         // FORK: R4-190 (r4)
        static readonly System.Reflection.FieldInfo animField = typeof(ModuleParachute).GetField("Anim", Any);                   // FORK: R4-190 (r4)

        /// <summary>
        /// FORK: R4-190 (r4) -- a packed parachute as the game opens it (ModuleParachute and FlightIntegrator, read in their IL): its drag
        /// area half and fully open, the air pressure it needs, the height it opens fully at, how hot the air may be, how long it takes.
        /// </summary>
        public sealed class Chute
        {
            public string Name;
            public double MinPressureAtm, DeployHeight, SafeTemperature, HeatBase, HeatPower, HeatScalar, HeatFade, SemiSeconds, FullSeconds, Curve;
            public readonly double[] Semi = new double[Steps], Full = new double[Steps];
            /// <summary>FORK: R4-190 (r4) test note (P8) -- the open cube read across (Z) and along (Y) the chute at Mach 0, for the touchdown range.</summary>
            public double FullAcross0 = double.NaN, FullAlong0 = double.NaN;
            /// <summary>FORK: R4-190 (r4) test note (P8) -- the open area at Mach 0 with <paramref name="share"/> of the along-the-chute reading.</summary>
            public double OpenAt(double share) => FullAcross0 + share * (FullAlong0 - FullAcross0);

            /// <summary>
            /// Whether the game calls it safe to open (deploymentSafeState SAFE, which the landing program waits for): ModuleParachute.DeploySafe
            /// compares the shock temperature SetConvectiveStats(vessel.atmDensity, vessel.externalTemperature, vessel.mach, ...) sets with
            /// chuteMaxTemp * safeMult; externalTemperature is FlightIntegrator's, the larger of the air's temperature and CalculateShockTemperature.
            /// </summary>
            public bool Safe(CelestialBody body, double density, double speed, double mach, double airTemperature)
            {
                if (density <= 0) return true;
                double lerp = Math.Pow(Clamp01((mach - PhysicsGlobals.NewtonianMachTempLerpStartMach) / (PhysicsGlobals.NewtonianMachTempLerpEndMach - PhysicsGlobals.NewtonianMachTempLerpStartMach)),
                                       PhysicsGlobals.NewtonianMachTempLerpExponent);
                double shock = speed * PhysicsGlobals.NewtonianTemperatureFactor;
                if (lerp > 0) shock += (PhysicsGlobals.MachTemperatureScalar * Math.Pow(speed, PhysicsGlobals.MachTemperatureVelocityExponent) - shock) * lerp;
                double scale = 1.0;
                try { scale = HighLogic.CurrentGame.Parameters.Difficulty.ReentryHeatScale; } catch { }
                double external = Math.Max(airTemperature, shock * scale * body.shockTemperatureMultiplier);
                double start = PhysicsGlobals.FullToCrossSectionLerpStart;
                double mult = Math.Pow(HeatBase + mach, HeatPower);
                mult = 1.0 + (mult - 1.0) * Clamp01((mach * HeatScalar - start) / (PhysicsGlobals.FullToCrossSectionLerpEnd - start));
                mult = 1.0 + (mult - 1.0) * Clamp01(density * HeatFade);
                return external * mult <= SafeTemperature;
            }

            /// <summary>Its drag area <paramref name="seconds"/> after it began to open half way (semi) or fully (full), the game's weights of the two cubes.</summary>
            public double Area(double mach, double semiFor, double fullFor)
            {
                if (double.IsNaN(semiFor)) return 0;
                double semi = Lookup(Semi, mach);
                if (double.IsNaN(fullFor)) return semi * Opened(semiFor, SemiSeconds);
                double w = Opened(fullFor, FullSeconds);
                return semi * (1 - w) + Lookup(Full, mach) * w;
            }

            double Opened(double seconds, double length) => length <= 1e-3 ? 1.0 : Math.Pow(Clamp01(seconds / length), Curve);
        }

        static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;

        static double Lookup(double[] table, double mach)
        {
            double x = Math.Max(0, mach) / MachStep;
            int i = (int)x;
            if (i >= Steps - 1) return table[Steps - 1];
            return table[i] + (table[i + 1] - table[i]) * (x - i);
        }

        /// <summary>The parts left after every decoupler staged before the parachutes has fired.</summary>
        public static List<Part> KeptParts(Vessel v, bool dropStages)
        {
            var kept = new List<Part>(v.parts);
            if (!dropStages) return kept;
            int chuteStage = -1;
            foreach (Part p in v.parts)
                if (ChuteKeep.Usable(p) && p.inverseStage > chuteStage) chuteStage = p.inverseStage;   // FORK: R4-437 (r5)
            if (chuteStage < 0) return kept;
            var gone = new HashSet<Part>();
            foreach (Part p in v.parts)
            {
                ModuleDecouplerBase d = p.FindModuleImplementing<ModuleDecouplerBase>();
                if (d == null || !d.stagingEnabled || d.isDecoupled || p.inverseStage <= chuteStage || p == v.rootPart) continue;
                Collect(p, gone);
            }
            if (gone.Count == 0) return kept;
            kept.RemoveAll(gone.Contains);
            bool chuteKept = false;
            foreach (Part p in kept) if (ChuteKeep.Usable(p)) chuteKept = true;   // FORK: R4-437 (r5)
            return chuteKept ? kept : new List<Part>(v.parts);
        }

        static void Collect(Part p, HashSet<Part> into)
        {
            if (!into.Add(p)) return;
            foreach (Part child in p.children) Collect(child, into);
        }

        public static EntryModel For(Vessel v, bool dropStages)
        {
            List<Part> kept = KeptParts(v, dropStages);
            var m = new EntryModel { Parts = kept.Count, Dropped = kept.Count < v.parts.Count };
            foreach (Part p in kept) m.Mass += p.mass + p.GetResourceMass();
            Vector3 nose = v.ReferenceTransform.up;
            // FORK: R4-190 (r4) -- every kept part's figures worked out again by the game's own rules, as FlightIntegrator.Setup does
            // after a load (weights, then what the neighbours hide), not taken as they stand. Two readings of the same coasting capsule,
            // 8 s after a separation in flight and again after a quickload of the save made there, came down 21 km apart (a test,
            // 2026-12-12: 7.7 km short and 14.1 km long of the landing; about 17 % of drag area, by a replay of the flight record), while
            // aimed landings, whose figures came from this refresh on the stack, landed 0.9 to 1.6 km off. As found and as worked out
            // are both kept, per part where they differ (Changed), to tell which part's figures were off.
            var asFound = new Dictionary<Part, double>();
            double asFoundSum = 0;
            foreach (Part p in kept) { double x = AreaAt(p, nose, 3f); asFound[p] = x; asFoundSum += x; }
            m.AsFoundMach3 = asFoundSum;
            foreach (Part p in kept)
                if (p.DragCubes != null && !p.DragCubes.None) { p.DragCubes.ForceUpdate(true, true); p.DragCubes.SetDragWeights(); }
            foreach (Part p in kept)
                if (p.DragCubes != null && !p.DragCubes.None) { p.DragCubes.RequestOcclusionUpdate(); p.DragCubes.SetPartOcclusion(); }
            // The drag figures have to be the ones the vessel will have after separation. They differ from
            // today's in that a face a dropped part is bolted to (the heat shield's underside) is hidden
            // now, and its drag coefficient is cut down with it. Uncover those faces, read the figures, and
            // let the game put everything back. (Checked against the game after a real separation: the
            // figures agree to three decimals. The shroud's own drag cube stays in use, so it is left alone.)
            var keptSet = new HashSet<Part>(kept);
            var touched = new List<Part>();
            try
            {
                // (the faces uncovered inside the try: the finally puts back every part touched, an exception halfway included)
                foreach (Part p in kept)
                {
                    if (p.DragCubes == null || p.DragCubes.None) continue;
                    bool borders = false;
                    foreach (AttachNode node in p.attachNodes) if (node.attachedPart != null && !keptSet.Contains(node.attachedPart)) borders = true;
                    if (!borders) continue;
                    touched.Add(p);
                    float[] exposed = p.DragCubes.AreaOccluded, full = p.DragCubes.WeightedArea, drag = p.DragCubes.WeightedDrag;
                    float[] own = originalDrag != null ? originalDrag.GetValue(p.DragCubes) as float[] : null;
                    foreach (AttachNode node in p.attachNodes)
                    {
                        if (node.attachedPart == null || keptSet.Contains(node.attachedPart)) continue;
                        int face = FaceToward(node.orientation);
                        exposed[face] = full[face];
                        if (own != null) drag[face] = own[face];
                    }
                }
                // Tail-first: the air arrives from the direction the nose points away from.
                for (int n = 0; n < Steps; n++)
                {
                    double sum = 0;
                    foreach (Part p in kept) sum += AreaAt(p, nose, (float)(n * MachStep));
                    m.area[n] = sum;
                }
                // FORK: R4-190 (r4) -- the parts whose figures the refresh changed (a separation face uncovered is said as such)
                foreach (Part p in kept)
                {
                    double now = AreaAt(p, nose, 3f), was = asFound[p];
                    if (p.DragCubes != null && !p.DragCubes.None && m.CleanShroud == null && HasCube(p, "Fairing") && HasCube(p, "Clean") && Weight(p, "Clean") > 0.5f)
                        m.CleanShroud = p.partInfo != null ? p.partInfo.title : p.name;   // FORK: R4-190 (r4)
                    if (p.DragCubes != null && !p.DragCubes.None)
                        m.PartAreas.Add(new KeyValuePair<double, object>(now, new JObj().Add("part", p.partInfo != null ? p.partInfo.title : p.name).Add("mach3", Math.Round(now, 3)).Add("cubes", CubeWeights(p))));
                    if (Math.Abs(now - was) > Math.Max(0.01, 0.02 * Math.Abs(was)))
                        m.Changed.Add(new JObj().Add("part", p.partInfo != null ? p.partInfo.title : p.name).Add("as_found", Math.Round(was, 3)).Add("worked_out", Math.Round(now, 3))
                            .Add("separation_face", touched.Contains(p)).Add("cubes", CubeWeights(p)));
                }
            }
            finally
            {
                foreach (Part p in touched) Refresh(p);
            }
            // FORK: R4-190 (r4) -- the parachutes still packed, as the game opens them
            foreach (Part p in kept)
            {
                ModuleParachute c = p.FindModuleImplementing<ModuleParachute>();
                if (c == null || p.DragCubes == null || p.DragCubes.None) continue;
                if (c.deploymentState != ModuleParachute.deploymentStates.STOWED && c.deploymentState != ModuleParachute.deploymentStates.ACTIVE) continue;
                if (ChuteKeep.Is(p)) { m.KeptPacked++; continue; }   // FORK: R4-437 (r5) -- a parachute the landing leaves packed is no drag
                var chute = new Chute
                {
                    Name = p.partInfo != null ? p.partInfo.title : p.name,
                    // (as the part has it; the landing program's lower figure for thin air is taken in OpenChutes, for the world landed on)
                    MinPressureAtm = c.minAirPressureToOpen,
                    DeployHeight = c.deployAltitude, SafeTemperature = c.chuteMaxTemp * c.safeMult,
                    HeatBase = c.machHeatMultBase, HeatPower = c.machHeatMultPow, HeatScalar = c.machHeatMultScalar, HeatFade = c.machHeatDensityFadeoutMult,
                    SemiSeconds = OpeningSeconds(c, c.semiDeployedAnimation, c.semiDeploymentSpeed), FullSeconds = OpeningSeconds(c, c.fullyDeployedAnimation, c.deploymentSpeed),
                    Curve = c.deploymentCurve
                };
                try
                {
                    if (ChuteTable(p, "SEMIDEPLOYED", chute.Semi) && ChuteTable(p, "DEPLOYED", chute.Full, chute)) m.Chutes.Add(chute);
                }
                catch (Exception e) { BridgeHost.LogWarn("entry model: parachute " + chute.Name + ": " + e.Message); }
            }
            return m;
        }

        /// <summary>FORK: R4-190 (r4) -- one part's tail-first drag area at a Mach number, as its figures stand (0 when shielded from the air).</summary>
        static double AreaAt(Part p, Vector3 nose, float mach)
        {
            if (p.ShieldedFromAirstream || p.DragCubes == null || p.DragCubes.None) return 0;
            p.DragCubes.SetDrag(p.partTransform.InverseTransformDirection(nose), mach);
            return p.DragCubes.AreaDrag;
        }

        static string CubeWeights(Part p)
        {
            var cubes = new List<string>();
            foreach (DragCube c in p.DragCubes.Cubes) cubes.Add(c.Name + "=" + Math.Round(c.Weight, 2));
            return string.Join(" ", cubes.ToArray()) + (p.ShieldedFromAirstream ? " (shielded)" : "");
        }

        /// <summary>FORK: R4-190 (r4) -- seconds the opening animation takes at the module's speed (normalised time 0 to 1, as the module plays it).</summary>
        static double OpeningSeconds(ModuleParachute c, string clip, float speed)
        {
            double length = 1.0;
            try { if (animField != null && animField.GetValue(c) is Animation a && !string.IsNullOrEmpty(clip) && a[clip] != null) length = a[clip].length; } catch { }
            return speed > 1e-4f ? length / speed : 0.0;
        }

        /// <summary>
        /// FORK: R4-190 (r4) -- a packed parachute's drag area Mach by Mach as it would be in the open state named by <paramref name="cube"/>
        /// (SEMIDEPLOYED, DEPLOYED): that cube alone weighted, nothing hidden by neighbours (the module sets the occlusion multiplier 0 when
        /// open), the air across and along the chute blended by AlongShare (how the game reads it depends on how the capsule hangs). The
        /// weights, occlusion and drag-vector rotation are put back as they were. False when the part has no such cube.
        /// </summary>
        /// <summary>
        /// FORK: R4-190 (r4) -- a check of the parachute model in flight: the drag area the entry model gives this part fully open at
        /// this Mach number (ChuteTable's DEPLOYED figure), to set beside the area the game applies (DragCubes.AreaDrag after its own
        /// SetDrag). NaN when it has no such cube. A test descent under four radial chutes came down at 3.5 m/s against 2.7 modelled.
        /// </summary>
        public static double ModelledOpenArea(Part p, float mach)
        {
            if (p == null || p.DragCubes == null || p.DragCubes.None) return double.NaN;
            var table = new double[Steps];
            try { return ChuteTable(p, "DEPLOYED", table) ? Lookup(table, mach) : double.NaN; }
            catch { return double.NaN; }
        }

        /// <summary>
        /// FORK: R4-190 (r4) test note (P8) -- the share of the along-the-chute (Y) reading in the open area. ModuleParachute points the canopy
        /// along the air (7 deg outward for a symmetric pair, a +-5 deg wobble), then DragCubes.SetDragVectorRotation(LookRotation(the canopy
        /// in the part's frame)), and FlightIntegrator reads the cube along that rotation applied to the air: for a radial chute whose Y axis
        /// lies along the craft's (one capsule recipe, three craft) LookRotation is near its singular case, and the faces read depend on
        /// how far the canopy leans from the chute's axis, that is on how the capsule hangs. Fourteen readings in six descents
        /// (the flight log's 'as the game flies it'): Y share 0.16-0.31 held lying nearly flat (orbital retrograde hold, pitch 6),
        /// 0.37-0.45, and 0.49-0.60 under SAS at pitch 79; the mean 0.37 is taken. Read along Z alone (2e0a971) the model was 2.1-2.4x
        /// low (touchdown 7 m/s on paper against 4.2 flown); along Y alone (before) 1.4-2.4x high.
        /// </summary>
        public const double AlongShare = 0.37, AlongShareLow = 0.16, AlongShareHigh = 0.60;

        static bool ChuteTable(Part p, string cube, double[] into, Chute keep = null)
        {
            DragCubeList d = p.DragCubes;
            var saved = new List<KeyValuePair<string, float>>();
            bool has = false;
            foreach (DragCube c in d.Cubes) { saved.Add(new KeyValuePair<string, float>(c.Name, c.Weight)); if (c.Name == cube) has = true; }
            if (!has) return false;
            object occlusion = occlusionField != null ? occlusionField.GetValue(d) : null;
            bool rotate = rotateField != null && rotateField.GetValue(d) is bool r && r;
            try
            {
                foreach (KeyValuePair<string, float> w in saved) d.SetCubeWeight(w.Key, w.Key == cube ? 1f : 0f);
                d.SetOcclusionMultiplier(0f);
                if (rotate) d.SetDragVectorRotation(false);
                Refresh(p);
                // FORK: R4-190 (r4) -- across the chute (Z) and along it (Y), blended by AlongShare (test note P8). Read along Y alone
                // the model was 1.4-2.4x the game's open drag; along Z alone (2e0a971, which took the Z reading for 2.13x smaller than Y:
                // it is 3.28x, 17.6 against 57.8 for the drogue) 2.1-2.4x below it.
                for (int n = 0; n < Steps; n++)
                {
                    d.SetDrag(Vector3.forward, (float)(n * MachStep));
                    double across = d.AreaDrag;
                    d.SetDrag(Vector3.up, (float)(n * MachStep));   // FORK: R4-190 (r4) test note (P8) -- and along the chute, blended
                    double along = d.AreaDrag;
                    into[n] = across + AlongShare * (along - across);
                    if (n == 0 && keep != null) { keep.FullAcross0 = across; keep.FullAlong0 = along; }
                }
                return true;
            }
            finally
            {
                foreach (KeyValuePair<string, float> w in saved) d.SetCubeWeight(w.Key, w.Value);
                if (occlusion is float f) d.SetOcclusionMultiplier(f);
                if (rotate) d.SetDragVectorRotation(true);
                Refresh(p);
            }
        }

        /// <summary>Per-part drag figures at one Mach number, tail-first, as the parts are right now (for checking the model).</summary>
        public static List<object> Breakdown(Vessel v, List<Part> parts, float mach)
        {
            var rows = new List<object>();
            Vector3 nose = v.ReferenceTransform.up;
            foreach (Part p in parts)
            {
                if (p.DragCubes == null || p.DragCubes.None) continue;
                p.DragCubes.SetDrag(p.partTransform.InverseTransformDirection(nose), mach);
                var cubes = new List<string>();
                foreach (DragCube c in p.DragCubes.Cubes) cubes.Add(c.Name + "=" + c.Weight);
                rows.Add(new JObj().Add("part", p.partInfo.name).Add("area_drag", Math.Round(p.DragCubes.AreaDrag, 3)).Add("cubes", string.Join(" ", cubes.ToArray()))
                    .Add("exposed", string.Join(" ", Array.ConvertAll(p.DragCubes.AreaOccluded, x => Math.Round(x, 2).ToString())))
                    .Add("full", string.Join(" ", Array.ConvertAll(p.DragCubes.WeightedArea, x => Math.Round(x, 2).ToString())))
                    .Add("cd", string.Join(" ", Array.ConvertAll(p.DragCubes.WeightedDrag, x => Math.Round(x, 2).ToString()))));
            }
            return rows;
        }

        static float Weight(Part p, string name)
        {
            foreach (DragCube cube in p.DragCubes.Cubes) if (cube.Name == name) return cube.Weight;
            return 0f;
        }

        static bool HasCube(Part p, string name)
        {
            foreach (DragCube cube in p.DragCubes.Cubes) if (cube.Name == name) return true;
            return false;
        }

        /// <summary>Have the game recompute a part's combined drag cube and what its neighbours hide.</summary>
        static void Refresh(Part p)
        {
            p.DragCubes.ForceUpdate(true, true);
            p.DragCubes.SetDragWeights();
            p.DragCubes.RequestOcclusionUpdate();
            p.DragCubes.SetPartOcclusion();
        }

        /// <summary>Index of the drag-cube face (+X, -X, +Y, -Y, +Z, -Z) that looks most nearly along a direction.</summary>
        static int FaceToward(Vector3 direction)
        {
            Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            int best = 0;
            float bestDot = float.NegativeInfinity;
            for (int n = 0; n < 6; n++)
            {
                float d = Vector3.Dot(direction.normalized, faces[n]);
                if (d > bestDot) { bestDot = d; best = n; }
            }
            return best;
        }

        public double Area(double mach)
        {
            double x = Math.Max(0, mach) / MachStep;
            int i = (int)x;
            if (i >= Steps - 1) return area[Steps - 1];
            return area[i] + (area[i + 1] - area[i]) * (x - i);
        }
    }

    /// <summary>
    /// Flies a vessel down through the atmosphere on paper: gravity plus the game's drag law, in air that
    /// turns with the planet, from the top of the atmosphere to the ground.
    /// </summary>
    public static class EntryPredictor
    {
        /// <summary>
        /// Where an orbit that dips into the atmosphere ends. The result is the landing point as a direction
        /// from the body's centre fixed to the ground, expressed in today's axes (so it can be compared with
        /// any other ground point directly), and the time of landing.
        /// </summary>
        /// <summary>Why the last prediction failed, when it did.</summary>
        public static string Why;

        /// <summary>
        /// How much warmer or colder than the standard curve the air is at a place right now: the game
        /// shifts it with latitude and with the sun (peaking mid-afternoon), which changes the density.
        /// </summary>
        public static double TemperatureOffset(CelestialBody body, double lat, double lon)
        {
            try
            {
                // FORK: R4-180 (r4) -- the game's own offset: CelestialBody.GetAtmoThermalStats, called as FlightIntegrator.CalculateSunBodyFlux
                // calls it (sun vector normalised from the place, sun dot against the up axis; the flux part, getBodyFlux, is not needed).
                // Upstream re-implemented it with the raw day/night share (1 + dot) / 2: the game stretches that share to 0..1 at every
                // latitude (between the sun's highest and lowest there) and adds the season terms (axialTemperatureSunBiasCurve and
                // axialTemperatureSunMultCurve on the sun's angle to the axis). Equal at the equator; at latitude phi upstream's day/night
                // swing in air temperature, and so in density, was narrowed by about cos phi (0.7 at 45 deg).
                Vector3d up = body.GetSurfaceNVector(lat, lon);
                CelestialBody sun = Planetarium.fetch.Sun;
                Vector3d sunVector = (sun.position - (body.position + up * body.Radius)).normalized;
                body.GetAtmoThermalStats(false, sun, sunVector, Vector3d.Dot(sunVector, up), up, 0.0, out double offset, out double _, out double _);
                return double.IsNaN(offset) ? 0 : offset;
            }
            catch { return 0; }
        }

        // FORK: R4-180 (r4) -- the game's own: CelestialBody.GetFullTemperature(altitude, offset) is this same sum (read in its IL)
        public static double Temperature(CelestialBody body, double altitude, double offset) => body.GetFullTemperature(altitude, offset);

        /// <summary>
        /// FORK: R4-188 (r4) -- the game's temperature offset over a point given relative to the body's centre (in the axes Land works in):
        /// the sun's angle there and the day's lag, as GetAtmoThermalStats takes them from a vessel's up axis.
        /// </summary>
        static double OffsetAbove(CelestialBody body, Vector3d relative)
        {
            try
            {
                Vector3d up = relative.normalized;
                CelestialBody sun = Planetarium.fetch.Sun;
                Vector3d sunVector = (sun.position - (body.position + relative)).normalized;
                body.GetAtmoThermalStats(false, sun, sunVector, Vector3d.Dot(sunVector, up), up, relative.magnitude - body.Radius, out double offset, out double _, out double _);
                return double.IsNaN(offset) ? 0 : offset;
            }
            catch { return 0; }
        }

        /// <summary>FORK: R4-188 (r4) -- latitude and longitude (-180..180) of a ground direction in today's axes.</summary>
        public static void LatLon(CelestialBody body, Vector3d direction, out double lat, out double lon)
        {
            Vector3d p = body.position + direction.normalized * body.Radius;
            lat = body.GetLatitude(p);
            lon = body.GetLongitude(p);
            lon = ((lon + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
        }

        /// <summary>FORK: R4-188 (r4) -- where a path through the air comes down.</summary>
        public sealed class Landing
        {
            public CelestialBody Body;
            public double Lat, Lon, LandUT, EntryUT, PeakG, Speed, Terrain;
            public bool Water;
            public string Biome;
            /// <summary>From a landing on land: the nearest water along the track ahead and behind (km), NaN when none within 1,000 km.</summary>
            public double WaterAheadKm = double.NaN, WaterBackKm = double.NaN;
            public Vector3d Direction;
            /// <summary>FORK: R4-190 (r4) -- when and how high the first parachute opens (NaN: none modelled or none opens).</summary>
            public double ChuteUT = double.NaN, ChuteAltitude = double.NaN;
            /// <summary>FORK: R4-190 (r4) -- until when the attitude matters (Power.EntryChargeText): the first parachute's opening, else 30 s before the ground.</summary>
            public double ChutesUT => !double.IsNaN(ChuteUT) ? ChuteUT : LandUT - 30.0;
        }

        /// <summary>
        /// FORK: R4-188 (r4) -- the landing of a craft on <paramref name="path"/> (a patch round a body with air, its periapsis in the air)
        /// from <paramref name="fromUT"/> on: flown on paper as an aimed de-orbit is, with the air's warmth along the way, then again with
        /// the ground's height where the first try came down. A capsule coasting home from a moon had no prediction at all: its
        /// splashdown point was unknown until it landed. Null when it does not come down (Why says why).
        /// </summary>
        public static Landing Predict(Orbit path, double fromUT, EntryModel model)
        {
            CelestialBody body = path.referenceBody;
            // FORK: R4-190 (r4) -- with the parachutes opening on the way down (chutes: true)
            if (!Land(path, fromUT, model, 0, double.NaN, out Vector3d dir, out double landUT, out double g, true)) return null;
            LatLon(body, dir, out double lat, out double lon);
            double ground = Math.Max(0, body.TerrainAltitude(lat, lon, true));
            if (ground > 1.0)
            {
                if (!Land(path, fromUT, model, ground, double.NaN, out dir, out landUT, out g, true)) return null;
                LatLon(body, dir, out lat, out lon);
            }
            double terrain = body.TerrainAltitude(lat, lon, true);
            var l = new Landing { Body = body, Lat = lat, Lon = lon, LandUT = landUT, PeakG = g, Speed = FinalSpeed, Terrain = terrain, Water = body.ocean && terrain < 0, Direction = dir,
                                  ChuteUT = ChuteUT, ChuteAltitude = ChuteAltitude };
            l.EntryUT = EntryUT;
            try { l.Biome = ScienceUtil.GetExperimentBiome(body, lat, lon); } catch { }
            if (body.ocean && !l.Water) WaterAlong(body, path, dir, l);
            return l;
        }

        /// <summary>FORK: R4-188 (r4) -- when the last Land came down through the top of the air.</summary>
        public static double EntryUT { get; private set; }

        /// <summary>FORK: R4-188 (r4) -- the nearest water along the ground track through a landing on land, each way, in 10 km steps up to 1,000 km.</summary>
        static void WaterAlong(CelestialBody body, Orbit path, Vector3d dir, Landing l)
        {
            // (the track's direction where the craft comes down, at the moment it does, in the fixed plane of its path; then turned back
            // with the ground to today's axes, where dir is; ahead is the way the craft travels, along its velocity at the top of the air)
            double later = l.LandUT - Planetarium.GetUniversalTime();
            Vector3d then = LandingPlanner.GroundDirectionAfter(body, dir.normalized, later);
            Vector3d along = Vector3d.Cross(OrbitMath.Normal(path), then).normalized;
            if (along.sqrMagnitude < 0.5) return;
            if (Vector3d.Dot(along, path.getOrbitalVelocityAtUT(EntryUT).xzy) < 0) along = -along;
            along = LandingPlanner.GroundDirectionAfter(body, along, -later).normalized;
            for (int sign = 1; sign >= -1; sign -= 2)
                for (int k = 1; k <= 100; k++)
                {
                    double a = k * 10000.0 / body.Radius;
                    Vector3d d = dir.normalized * Math.Cos(a) + along * (sign * Math.Sin(a));
                    LatLon(body, d, out double la, out double lo);
                    if (body.TerrainAltitude(la, lo, true) < 0)
                    {
                        if (sign > 0) l.WaterAheadKm = k * 10; else l.WaterBackKm = k * 10;
                        break;
                    }
                }
        }

        /// <summary>FORK: R4-190 (r4) -- when and how high the last Land opened the first parachute (NaN: none opened, or not modelled).</summary>
        public static double ChuteUT { get; private set; } = double.NaN;
        public static double ChuteAltitude { get; private set; } = double.NaN;

        /// <param name="chutes">FORK: R4-190 (r4) -- open the model's packed parachutes on the way down as the landing program and the game do.</param>
        public static bool Land(Orbit orbit, double fromUT, EntryModel model, double groundAltitude, double temperatureOffset, out Vector3d groundDirection, out double landUT, out double peakG, bool chutes = false)
        {
            groundDirection = Vector3d.zero;
            landUT = fromUT;
            peakG = 0;
            ChuteUT = double.NaN;
            ChuteAltitude = double.NaN;
            CelestialBody body = orbit.referenceBody;
            double radius = body.Radius, top = body.atmosphereDepth, now = Planetarium.GetUniversalTime();
            Why = null;
            if (!body.atmosphere || double.IsNaN(orbit.semiMajorAxis) || orbit.PeA > top - 2000) { Why = "the orbit after the burn does not dip into the atmosphere (periapsis " + Math.Round(orbit.PeA / 1000.0, 1) + " km)"; return false; }

            // Find the moment the orbit comes down through the top of the atmosphere.
            // FORK: R4-188 (r4) -- between the last high point (or fromUT, on the way down) and the next low point the height only falls,
            // so the crossing is found by halving that span. Upstream stepped a 400th of the period ahead (7,200 s / 400 on a hyperbola,
            // at most 800 steps): a capsule coasting home from a moon, a day or more out, or one whose pass through the air is shorter
            // than a step, was not found.
            double t = fromUT;
            if (orbit.getRelativePositionAtUT(t).magnitude - radius > top)
            {
                bool rising = Vector3d.Dot(orbit.getRelativePositionAtUT(t), orbit.getOrbitalVelocityAtUT(t)) > 0;
                double tPe;
                if (orbit.eccentricity < 1.0) tPe = orbit.GetNextPeriapsisTime(t);
                else if (rising) { Why = "the path climbs away from " + body.bodyName + " on a hyperbola and does not come down"; return false; }
                else tPe = t + Math.Abs(orbit.getObtAtUT(t));
                double lo = t, hi = tPe;
                if (rising && orbit.eccentricity < 1.0) lo = Math.Max(t, tPe - orbit.period / 2.0);
                if (double.IsNaN(hi) || orbit.getRelativePositionAtUT(hi).magnitude - radius > top) { Why = "could not find where the orbit meets the atmosphere"; return false; }
                for (int n = 0; n < 60; n++)
                {
                    double mid = (lo + hi) / 2.0;
                    if (orbit.getRelativePositionAtUT(mid).magnitude - radius > top) lo = mid; else hi = mid;
                }
                t = hi;
            }
            EntryUT = t;   // FORK: R4-188 (r4)

            Vector3d r = orbit.getRelativePositionAtUT(t).xzy, vel = orbit.getOrbitalVelocityAtUT(t).xzy;
            Vector3d spin = body.angularVelocity;
            double mu = body.gravParameter;
            float cube = PhysicsGlobals.DragCubeMultiplier * PhysicsGlobals.DragMultiplier;
            FloatCurve reynolds = PhysicsGlobals.DragCurvePseudoReynolds;
            // FORK: R4-188 (r4) -- temperatureOffset NaN: the air's warmth where the craft is along the way, as the game takes it (the
            // vessel's own up axis, FlightIntegrator.CalculateSunBodyFlux), read again every 10 s of the flight; upstream took the spot's
            // warmth as it stood when the plan was made, for the whole entry (the ground turns 1 deg a minute on Kerbin: a landing 40 min
            // out comes down in air 40 deg further round its day)
            bool along = double.IsNaN(temperatureOffset);
            double warmth = along ? 0 : temperatureOffset, warmthUT = double.NegativeInfinity;
            // FORK: R4-190 (r4) -- the parachutes: each opens half way (semi) where the landing program deploys it (the game calls it safe,
            // the pressure is up to its minimum, the craft is coming down; aimed: also no higher than ChutesHeldTo above the ground), and
            // fully at its deploy height above the ground, its area growing as the game weights its cubes over the opening animation.
            // Checked on a test flight's record (drogues at 14 km, 270 m/s): the parachutes moved the landing point under 0.1 km; they set when
            // the craft lands (minutes later) and how fast, and when the attitude stops mattering.
            int chuteCount = chutes && model.Chutes.Count > 0 ? model.Chutes.Count : 0;
            double[] semiAt = new double[chuteCount], fullAt = new double[chuteCount];
            for (int i = 0; i < chuteCount; i++) { semiAt[i] = double.NaN; fullAt[i] = double.NaN; }

            Func<Vector3d, Vector3d, double, Vector3d> accel = (pos, v, time) =>
            {
                double d = pos.magnitude;
                Vector3d a = -pos * (mu / (d * d * d));
                double altitude = d - radius;
                if (altitude >= top) return a;
                double pressure = body.GetPressure(altitude);
                if (pressure <= 0) return a;
                double density = body.GetDensity(pressure, Temperature(body, altitude, warmth));
                Vector3d air = v - Vector3d.Cross(spin, pos);
                double speed = air.magnitude;
                if (speed < 0.01 || density <= 0) return a;
                double mach = speed / Math.Max(1.0, body.GetSpeedOfSound(pressure, density));
                double drag = model.Area(mach);
                for (int i = 0; i < chuteCount; i++)
                    if (!double.IsNaN(semiAt[i])) drag += model.Chutes[i].Area(mach, time - semiAt[i], double.IsNaN(fullAt[i]) ? double.NaN : time - fullAt[i]);   // FORK: R4-190 (r4)
                double force = 0.0005 * density * speed * speed * drag * cube * reynolds.Evaluate((float)(density * speed));
                return a - air * (force / (model.Mass * speed));
            };

            for (int n = 0; n < 60000; n++)
            {
                double altitude = r.magnitude - radius;
                if (altitude <= groundAltitude) break;
                if (along && t - warmthUT >= 10.0) { warmth = OffsetAbove(body, r); warmthUT = t; }   // FORK: R4-188 (r4)
                if (altitude > top + 500 && Vector3d.Dot(r, vel) > 0) { Why = "the vessel would skip back out of the atmosphere"; return false; }
                if (chuteCount > 0 && altitude < top) OpenChutes(body, model, r, vel, spin, altitude, altitude - Math.Max(0, groundAltitude), warmth, t, semiAt, fullAt);   // FORK: R4-190 (r4)
                double dt = altitude > 45000 ? 2.0 : altitude > 3000 ? 0.5 : 0.25;
                Vector3d a1 = accel(r, vel, t);
                if (chuteCount > 0)
                {
                    // FORK: R4-190 (r4) -- an opening canopy slows the craft within a fraction of a second: a step short against the drag keeps the sum steady
                    Vector3d airNow = vel - Vector3d.Cross(spin, r);
                    double dragAccel = (a1 + r * (mu / Math.Pow(r.magnitude, 3))).magnitude;
                    if (dragAccel > 1e-6) dt = Math.Min(dt, Math.Max(0.01, 0.2 * airNow.magnitude / dragAccel));
                }
                Vector3d midR = r + vel * (dt * 0.5), midV = vel + a1 * (dt * 0.5);
                Vector3d a2 = accel(midR, midV, t + dt * 0.5);
                double felt = (a2 + midR * (mu / Math.Pow(midR.magnitude, 3))).magnitude / 9.80665;
                if (felt > peakG) peakG = felt;
                r += midV * dt;
                vel += a2 * dt;
                t += dt;
            }
            landUT = t;
            FinalSpeed = (vel - Vector3d.Cross(spin, r)).magnitude;
            groundDirection = LandingPlanner.GroundDirectionAfter(body, r.normalized, -(t - now));
            return true;
        }

        /// <summary>
        /// FORK: R4-190 (r4) -- the parachutes that open at this point of a descent on paper (Land): half way where the landing program
        /// deploys them (ReentryProgram.DeployChutes: safe, the pressure up to the minimum, coming down; aimed: not above ChutesHeldTo),
        /// fully at the deploy height above the ground (ModuleParachute.ShouldDeploy).
        /// </summary>
        static void OpenChutes(CelestialBody body, EntryModel model, Vector3d r, Vector3d vel, Vector3d spin, double altitude, double height, double warmth, double t, double[] semiAt, double[] fullAt)
        {
            double pressure = body.GetPressure(altitude);
            if (pressure <= 0) return;
            double temperature = Temperature(body, altitude, warmth);
            double density = body.GetDensity(pressure, temperature);
            Vector3d air = vel - Vector3d.Cross(spin, r);
            double speed = air.magnitude;
            double mach = speed / Math.Max(1.0, body.GetSpeedOfSound(pressure, density));
            double atm = pressure * PhysicsGlobals.KpaToAtmospheres;
            // (the landing program opens them at 0.01 atm where the air at the ground is under 0.25 atm: ReentryProgram; this world's
            // air, not that of the world the craft is at when the prediction is made)
            bool thinAir = body.GetPressure(0) * PhysicsGlobals.KpaToAtmospheres < 0.25;
            bool falling = Vector3d.Dot(r, air) < 0;
            bool held = !double.IsNaN(model.ChutesHeldTo) && height > model.ChutesHeldTo;
            for (int i = 0; i < semiAt.Length; i++)
            {
                EntryModel.Chute c = model.Chutes[i];
                if (double.IsNaN(semiAt[i]))
                {
                    double minimum = thinAir ? Math.Min(c.MinPressureAtm, 0.01) : c.MinPressureAtm;
                    if (held || !falling || atm < minimum || !c.Safe(body, density, speed, mach, temperature)) continue;
                    semiAt[i] = t;
                    if (double.IsNaN(ChuteUT)) { ChuteUT = t; ChuteAltitude = altitude; }
                }
                if (double.IsNaN(fullAt[i]) && height <= c.DeployHeight) fullAt[i] = t;
            }
        }

        public sealed class Plan
        {
            public double UT, LandUT, MissDistance, PeakG, Tilt, ArrivalSpeed;
            public Vector3d WorldDv;
        }

        static Vector3d BurnFor(Orbit current, double ut, double periapsisRadius, double tiltDeg)
        {
            double r = OrbitMath.Radius(current, ut);
            double speed = OrbitMath.SpeedAt(current.referenceBody, r, (r + periapsisRadius) / 2.0);
            double tilt = tiltDeg * Math.PI / 180.0;
            Vector3d level = OrbitMath.Horizontal(current, ut), normal = OrbitMath.Normal(current);
            return (level * Math.Cos(tilt) + normal * Math.Sin(tilt)) * speed - OrbitMath.Velocity(current, ut);
        }

        static Orbit After(Orbit current, double ut, Vector3d worldDv)
        {
            var o = new Orbit();
            o.UpdateFromStateVectors(current.getRelativePositionAtUT(ut), current.getOrbitalVelocityAtUT(ut) + worldDv.xzy, current.referenceBody, ut);
            return o;
        }

        /// <summary>
        /// Time the de-orbit burn (and tilt it slightly) so that the predicted landing point is the target.
        /// The landing point slides along the ground as the burn is delayed, so two predictions give the
        /// rate, and a few corrections on time and tilt finish the job.
        /// </summary>
        /// <summary>Speed through the air at the end of the last descent that <see cref="Land"/> worked out.</summary>
        public static double FinalSpeed { get; private set; }

        /// <param name="above">Aim for a point this far above the ground at the spot instead of the ground itself.</param>
        public static Plan Aim(Vessel v, EntryModel model, double lat, double lon, double periapsisAltitude, double above = 0)
        {
            Orbit current = v.orbit;
            CelestialBody body = current.referenceBody;
            double now = Planetarium.GetUniversalTime(), rPe = body.Radius + periapsisAltitude;
            Vector3d target = LandingPlanner.SurfaceDirection(body, lat, lon);
            double ground = Math.Max(0, body.TerrainAltitude(lat, lon, true)) + above;
            Vector3d normal = OrbitMath.Normal(current);

            double warmth = double.NaN;   // FORK: R4-188 (r4) -- the air's warmth along the way (Land), not the spot's as it stands now
            Func<double, double, Vector3d?> land = (ut, tilt) =>
                Land(After(current, ut, BurnFor(current, ut, rPe, tilt)), ut, model, ground, warmth, out Vector3d where, out double _, out double _) ? where : (Vector3d?)null;
            // Miss split into "along the track" and "across it", as angles seen from the body's centre.
            Func<Vector3d, double[]> miss = where =>
            {
                Vector3d along = Vector3d.Cross(normal, where).normalized;      // direction of travel over the ground (either sense; consistent)
                Vector3d across = Vector3d.Cross(where, along).normalized;
                Vector3d gap = target - where;
                return new[] { Vector3d.Dot(gap, along), Vector3d.Dot(gap, across) };
            };

            double ut0 = now + 90;
            Vector3d? first = land(ut0, 0), second = land(ut0 + 60, 0);
            if (!first.HasValue || !second.HasValue) throw new ApiException("Cannot predict the entry: " + (Why ?? "unknown reason") + " (entry mass " + Math.Round(model.Mass, 3) + " t, drag area at Mach 1: " + Math.Round(model.Area(1), 2) + ").");
            // Positions along the ground track as angles about the orbit's axis, measured from the first
            // predicted landing point. Delaying the burn slides the landing point round at a steady rate.
            Vector3d e1 = Vector3d.Exclude(normal, first.Value).normalized, e2 = Vector3d.Cross(normal, e1).normalized;
            Func<Vector3d, double> along = x => Math.Atan2(Vector3d.Dot(x, e2), Vector3d.Dot(x, e1));
            double rate = along(second.Value) / 60.0;
            if (Math.Abs(rate) < 1e-7) throw new ApiException("Cannot aim: delaying the burn does not move the predicted landing point.");
            double toTarget = along(target);
            double turn = rate > 0 ? toTarget : -toTarget;
            if (turn < 0) turn += 2.0 * Math.PI;
            double ut = ut0 + turn / Math.Abs(rate), tilt = 0;

            Vector3d? best = land(ut, tilt);
            if (!best.HasValue) throw new ApiException("Cannot predict the entry for the chosen burn time: " + (Why ?? "unknown reason") + ".");
            for (int iteration = 0; iteration < 7; iteration++)
            {
                double[] m = miss(best.Value);
                if (Math.Sqrt(m[0] * m[0] + m[1] * m[1]) * body.Radius < 150) break;
                Vector3d? dT = land(ut + 4, tilt), dN = land(ut, tilt + 0.4);
                if (!dT.HasValue || !dN.HasValue) break;
                double[] mT = miss(dT.Value), mN = miss(dN.Value);
                // Two equations, two unknowns: how the miss changes with time and with tilt.
                double a = (mT[0] - m[0]) / 4.0, b = (mN[0] - m[0]) / 0.4, c = (mT[1] - m[1]) / 4.0, d = (mN[1] - m[1]) / 0.4;
                double det = a * d - b * c;
                if (Math.Abs(det) < 1e-18) break;
                double stepT = (-m[0] * d + m[1] * b) / det, stepN = (-m[1] * a + m[0] * c) / det;
                stepT = OrbitMath.Clamp(stepT, -600, 600);
                stepN = OrbitMath.Clamp(stepN, -6, 6);
                double tryUT = Math.Max(now + 45, ut + stepT), tryTilt = OrbitMath.Clamp(tilt + stepN, -35, 35);
                Vector3d? next = land(tryUT, tryTilt);
                if (!next.HasValue) break;
                ut = tryUT;
                tilt = tryTilt;
                best = next;
            }

            Vector3d dv = BurnFor(current, ut, rPe, tilt);
            Land(After(current, ut, dv), ut, model, ground, warmth, out Vector3d final, out double landUT, out double peak);
            return new Plan { UT = ut, LandUT = landUT, Tilt = tilt, WorldDv = dv, PeakG = peak, ArrivalSpeed = FinalSpeed, MissDistance = Vector3d.Angle(final, target) * Math.PI / 180.0 * body.Radius };
        }
    }
}
