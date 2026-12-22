#if DEV
using System;
using System.Reflection;
using System.Text;
using Expansions.Serenity.DeployedScience.Runtime;

namespace AIBridge.Api
{
    /// <summary>
    /// (Development build: R4-321, a Breaking Ground station's link home while its craft is unloaded.) Through dev_call:
    /// Clusters() lists each station's public state and its control station craft's: loaded or not, the craft's CommNet
    /// connection, and the canComm its saved control-station module holds; SetCanComm("partId=True|False") changes that saved
    /// value in the game's memory (not in a file).
    /// </summary>
    public static class DevCommProbe
    {
        public static string Clusters()
        {
            var sb = new StringBuilder();
            DeployedScience ds = DeployedScience.Instance;
            if (ds == null || ds.DeployedScienceClusters == null) return "no DeployedScience";
            sb.Append("UT ").Append(Planetarium.GetUniversalTime().ToString("F0")).Append('\n');
            for (int i = 0; i < ds.DeployedScienceClusters.Count; i++)
            {
                DeployedScienceCluster cl = ds.DeployedScienceClusters.At(i);
                if (cl == null) continue;
                sb.Append("cluster ").Append(i).Append(":\n");
                Dump(sb, cl, "  ");
                Vessel v = Station(cl.ControlModulePartId, out ProtoPartSnapshot pps, out ProtoPartModuleSnapshot m);
                if (v == null) { sb.Append("  (no craft holds part ").Append(cl.ControlModulePartId).Append(")\n"); continue; }
                sb.Append("  craft '").Append(v.vesselName).Append("' ").Append(v.id).Append(" loaded=").Append(v.loaded).Append(" packed=").Append(v.packed)
                  .Append(" situation=").Append(v.situation).Append('\n');
                sb.Append("  saved canComm=").Append(m != null ? m.moduleValues.GetValue("canComm") : "(no module)").Append('\n');
                // what the part's own antenna says of that saved module (the game's CommNet asks this of an unloaded craft's parts)
                PartModule prefab = pps != null && pps.partInfo != null && pps.partInfo.partPrefab != null ? pps.partInfo.partPrefab.Modules["ModuleGroundExpControl"] : null;
                if (prefab is ICommAntenna ant && m != null)
                {
                    try { sb.Append("  prefab ICommAntenna: CanCommUnloaded=").Append(ant.CanCommUnloaded(m)).Append(" CommPowerUnloaded=").Append(ant.CommPowerUnloaded(m)).Append('\n'); }
                    catch (Exception e) { sb.Append("  prefab ICommAntenna threw ").Append(e.Message).Append('\n'); }
                }
                else sb.Append("  prefab module is ").Append(prefab == null ? "missing" : "not an ICommAntenna").Append('\n');
                if (v.connection == null) sb.Append("  connection: null\n");
                else
                {
                    sb.Append("  connection: ").Append(v.connection.GetType().Name).Append('\n');
                    Dump(sb, v.connection, "    ");
                    if (v.connection.Comm != null)
                    {
                        sb.Append("    Comm node:\n"); Dump(sb, v.connection.Comm, "      ");
                        sb.Append("      antennaTransmit:\n"); Dump(sb, v.connection.Comm.antennaTransmit, "        ");
                        sb.Append("      antennaRelay:\n"); Dump(sb, v.connection.Comm.antennaRelay, "        ");
                    }
                }
                if (v.loaded)
                    foreach (Part part in v.parts)
                    {
                        if (part.persistentId != cl.ControlModulePartId) continue;
                        PartModule live = part.Modules["ModuleGroundExpControl"];
                        if (live == null) { sb.Append("  live part has no ModuleGroundExpControl\n"); break; }
                        sb.Append("  live module:\n"); Dump(sb, live, "    ", true);
                        if (live is ICommAntenna la) sb.Append("    live CanComm()=").Append(la.CanComm()).Append(" CommPower=").Append(la.CommPower).Append('\n');
                        var saved = new ConfigNode("MODULE");
                        live.Save(saved);
                        sb.Append("    Save(): canComm=").Append(saved.GetValue("canComm")).Append(" beingDeployed=").Append(saved.GetValue("beingDeployed"))
                          .Append(" beingSettled=").Append(saved.GetValue("beingSettled")).Append(" deployedOnGround=").Append(saved.GetValue("deployedOnGround"))
                          .Append(" PowerState=").Append(live.Fields["PowerState"]?.GetValue(live)).Append(" ConnectionState=").Append(live.Fields["ConnectionState"]?.GetValue(live))
                          .Append(" moduleEnabled=").Append(live.Fields["moduleEnabled"]?.GetValue(live)).Append('\n');
                        BaseField cf = live.Fields["canComm"];
                        sb.Append("    Fields[\"canComm\"] ").Append(cf == null ? "is null" : "= " + cf.GetValue(live)).Append("; all fields:");
                        foreach (BaseField bf in live.Fields) sb.Append(' ').Append(bf.name);
                        sb.Append('\n');
                    }
            }
            return sb.ToString();
        }

        /// <summary>A loaded station craft's record made afresh from the live craft (as a save does), and the canComm it now holds.</summary>
        public static string Backup(string arg)
        {
            if (!uint.TryParse(arg ?? "", out uint id)) return "arg: <control part persistentId>";
            Vessel v = Station(id, out ProtoPartSnapshot _, out ProtoPartModuleSnapshot _);
            if (v == null || !v.loaded) return "not loaded";
            v.BackupVessel();
            Station(id, out ProtoPartSnapshot _, out ProtoPartModuleSnapshot m);
            return "backed up; saved canComm=" + (m != null ? m.moduleValues.GetValue("canComm") : "(no module)") + " connected home " + v.connection.IsConnectedHome;
        }

        /// <summary>Each station part loaded now: its modules' events (visible ones), and with arg "partId=EventName" that event invoked.</summary>
        public static string Events(string arg)
        {
            var sb = new StringBuilder();
            string[] kv = (arg ?? "").Split('=');
            uint.TryParse(kv[0], out uint want);
            DeployedScience ds = DeployedScience.Instance;
            if (ds == null) return "no DeployedScience";
            for (int i = 0; i < ds.DeployedScienceClusters.Count; i++)
                foreach (DeployedSciencePart dp in ds.DeployedScienceClusters.At(i).DeployedScienceParts)
                {
                    Part part = null;
                    foreach (Vessel lv in FlightGlobals.VesselsLoaded) foreach (Part lp in lv.parts) if (lp.persistentId == dp.PartId) part = lp;
                    if (part == null) { sb.Append(dp.PartId).Append(": not loaded\n"); continue; }
                    sb.Append(dp.PartId).Append(' ').Append(part.partInfo.title).Append(" produced ").Append(dp.ActualPowerUnitsProduced).Append(" enabled ").Append(dp.Enabled).Append(':');
                    foreach (PartModule pm in part.Modules)
                        foreach (BaseEvent ev in pm.Events)
                        {
                            if (!ev.guiActive || !ev.active) continue;
                            sb.Append(' ').Append(pm.moduleName).Append('.').Append(ev.name);
                            if (dp.PartId == want && kv.Length == 2 && ev.name == kv[1]) { ev.Invoke(); sb.Append("(INVOKED)"); }
                        }
                    sb.Append('\n');
                }
            return sb.ToString();
        }

        /// <summary>The game's CommNet range multiplier, in this run only ("0.0001" leaves no link anywhere; "1" as stock); without arg, read.</summary>
        public static string Range(string arg)
        {
            CommNet.CommNetParams cp = HighLogic.CurrentGame.Parameters.CustomParams<CommNet.CommNetParams>();
            float was = cp.rangeModifier;
            if (float.TryParse(arg ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float to)) cp.rangeModifier = to;
            return "rangeModifier " + was + " -> " + cp.rangeModifier;
        }

        public static string SetCanComm(string arg)
        {
            string[] kv = (arg ?? "").Split('=');
            if (kv.Length != 2 || !uint.TryParse(kv[0], out uint id)) return "arg: <control part persistentId>=True|False";
            Vessel v = Station(id, out ProtoPartSnapshot _, out ProtoPartModuleSnapshot m);
            if (m == null) return "no saved ModuleGroundExpControl for part " + id;
            string was = m.moduleValues.GetValue("canComm");
            m.moduleValues.SetValue("canComm", kv[1], true);
            return "craft '" + v.vesselName + "' saved canComm " + was + " -> " + m.moduleValues.GetValue("canComm") + " (loaded=" + v.loaded + ")";
        }

        /// <summary>The public instance methods (declared on it and its bases up to VesselModule) of the station craft's connection.</summary>
        public static string Methods(string arg)
        {
            if (!uint.TryParse(arg ?? "", out uint id)) return "arg: <control part persistentId>";
            Vessel v = Station(id, out ProtoPartSnapshot _, out ProtoPartModuleSnapshot _);
            if (v == null || v.connection == null) return "no craft or no connection";
            var sb = new StringBuilder();
            for (Type t = v.connection.GetType(); t != null && t != typeof(UnityEngine.MonoBehaviour); t = t.BaseType)
            {
                sb.Append(t.FullName).Append(":");
                foreach (MethodInfo mi in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                    if (!mi.IsSpecialName) sb.Append(' ').Append(mi.Name).Append('(').Append(mi.GetParameters().Length).Append(')');
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>Calls one public no-argument method of the station craft's connection by name ("partId=Method"), then reports the node.</summary>
        public static string Call(string arg)
        {
            string[] kv = (arg ?? "").Split('=');
            if (kv.Length != 2 || !uint.TryParse(kv[0], out uint id)) return "arg: <control part persistentId>=<method>";
            Vessel v = Station(id, out ProtoPartSnapshot _, out ProtoPartModuleSnapshot _);
            if (v == null || v.connection == null) return "no craft or no connection";
            MethodInfo mi = v.connection.GetType().GetMethod(kv[1], BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            if (mi == null) return "no public no-argument method " + kv[1];
            try { mi.Invoke(v.connection, null); } catch (Exception e) { return kv[1] + " threw " + (e.InnerException ?? e).Message; }
            return kv[1] + " called; node now: " + v.connection.Comm + " connected home " + v.connection.IsConnectedHome;
        }

        static Vessel Station(uint partId, out ProtoPartSnapshot found, out ProtoPartModuleSnapshot module)
        {
            found = null; module = null;
            foreach (Vessel v in FlightGlobals.Vessels)
            {
                if (v == null || v.protoVessel == null) continue;
                foreach (ProtoPartSnapshot pps in v.protoVessel.protoPartSnapshots)
                {
                    if (pps.persistentId != partId) continue;
                    found = pps;
                    foreach (ProtoPartModuleSnapshot pm in pps.modules)
                        if (pm.moduleName == "ModuleGroundExpControl") module = pm;
                    return v;
                }
            }
            return null;
        }

        static void Dump(StringBuilder sb, object o, string indent, bool declaredOnly = false)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | (declaredOnly ? BindingFlags.DeclaredOnly : 0);
            foreach (PropertyInfo p in o.GetType().GetProperties(flags))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                if (typeof(UnityEngine.Object).IsAssignableFrom(p.PropertyType) && p.Name != "Comm") continue;
                object val;
                try { val = p.GetValue(o, null); } catch (Exception e) { val = "!" + e.GetType().Name; }
                sb.Append(indent).Append(p.Name).Append(" = ").Append(val).Append('\n');
            }
            foreach (FieldInfo f in o.GetType().GetFields(flags))
            {
                if (typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType)) continue;
                object val;
                try { val = f.GetValue(o); } catch (Exception e) { val = "!" + e.GetType().Name; }
                sb.Append(indent).Append('.').Append(f.Name).Append(" = ").Append(val).Append('\n');
            }
        }
    }
}
#endif
