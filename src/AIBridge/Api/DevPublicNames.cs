#if DEV
using System;
using System.Reflection;
using System.Text;

namespace AIBridge.Api
{
    /// <summary>
    /// (Development build.) Through dev_call: Members("SpaceTracking") lists a game type's public members as the runtime shows them
    /// (names and signatures only); Discovery("Ast. ABC-123") the public values of a craft's DiscoveryInfo.
    /// </summary>
    public static class DevPublicNames
    {
        public static string Members(string typeName)
        {
            Type t = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    foreach (Type x in asm.GetTypes())
                        if (x.Name == typeName || x.FullName == typeName) { t = x; break; }
                }
                catch (Exception) { }
                if (t != null) break;
            }
            if (t == null) return "no type " + typeName;
            var sb = new StringBuilder(t.FullName).Append('\n');
            foreach (MemberInfo m in t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (m is MethodInfo mi)
                {
                    if (mi.IsSpecialName) continue;
                    sb.Append(mi.IsStatic ? "static " : "").Append(mi.ReturnType.Name).Append(' ').Append(mi.Name).Append('(');
                    ParameterInfo[] ps = mi.GetParameters();
                    for (int i = 0; i < ps.Length; i++) sb.Append(i > 0 ? ", " : "").Append(ps[i].ParameterType.Name).Append(' ').Append(ps[i].Name);
                    sb.Append(")\n");
                }
                else if (m is FieldInfo fi) sb.Append(fi.IsStatic ? "static " : "").Append("field ").Append(fi.FieldType.Name).Append(' ').Append(fi.Name).Append('\n');
                else if (m is PropertyInfo pi) sb.Append("prop ").Append(pi.PropertyType.Name).Append(' ').Append(pi.Name).Append('\n');
                else if (m is Type nt) sb.Append("type ").Append(nt.Name).Append('\n');
            }
            if (t.IsEnum) sb.Append("enum: ").Append(string.Join(", ", Enum.GetNames(t))).Append('\n');
            return sb.ToString();
        }

        public static string Discovery(string name)
        {
            Vessel v = NavApi.FindVessel(name);
            if (v == null) return "no vessel " + name;
            object d = v.DiscoveryInfo;
            if (d == null) return "no DiscoveryInfo";
            var sb = new StringBuilder(v.vesselName).Append(" type ").Append(v.vesselType).Append(" loaded ").Append(v.loaded).Append('\n');
            double ut = Planetarium.GetUniversalTime();
            sb.Append("ut ").Append(ut.ToString("F0")).Append('\n');
            Type t = d.GetType();
            foreach (FieldInfo fi in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object val; try { val = fi.GetValue(d); } catch (Exception e) { val = "!" + e.GetType().Name; }
                sb.Append("field ").Append(fi.Name).Append('=').Append(val).Append('\n');
            }
            foreach (PropertyInfo pi in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (pi.GetIndexParameters().Length > 0) continue;
                object val; try { val = pi.GetValue(d, null); } catch (Exception e) { val = "!" + e.GetType().Name; }
                sb.Append("prop ").Append(pi.Name).Append('=').Append(val).Append('\n');
            }
            try
            {
                foreach (ProtoPartSnapshot pp in v.protoVessel.protoPartSnapshots)
                    foreach (ProtoPartModuleSnapshot pm in pp.modules) sb.Append("module ").Append(pm.moduleName).Append('\n');
            }
            catch (Exception e) { sb.Append("modules !").Append(e.Message).Append('\n'); }
            return sb.ToString();
        }
    }
}
#endif
