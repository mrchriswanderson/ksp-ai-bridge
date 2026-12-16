#if DEV
using System;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// (Development build: robotic servos that refuse a lock, "Cannot Lock Robotic part, Servo is moving".) Through dev_call:
    /// Servos() lists every robotic servo on the craft being flown with its module's public values (numbers, flags, vectors,
    /// text: what the game shows of it at runtime), so the servos that lock and those that do not can be compared; with arg,
    /// only those whose name contains it.
    /// </summary>
    public static class DevServoProbe
    {
        public static string Servos() => Servos(null);

        public static string Servos(string only)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return "no craft";
            var sb = new StringBuilder();
            sb.Append("UT ").Append(Planetarium.GetUniversalTime().ToString("F1")).Append(' ').Append(v.vesselName).Append(" situation ").Append(v.situation).Append('\n');
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (!m.moduleName.StartsWith("ModuleRobotic")) continue;
                    sb.Append(p.persistentId).Append(' ').Append(p.partInfo.title).Append(" (").Append(m.moduleName).Append("):");
                    for (Type t = m.GetType(); t != null && t != typeof(PartModule); t = t.BaseType)
                    {
                        foreach (PropertyInfo pi in t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                        {
                            if (pi.GetIndexParameters().Length > 0 || !Plain(pi.PropertyType)) continue;
                            if (only != null && pi.Name.IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            object val;
                            try { val = pi.GetValue(m, null); } catch (Exception e) { val = "!" + e.GetType().Name; }
                            sb.Append(' ').Append(pi.Name).Append('=').Append(Show(val));
                        }
                        foreach (FieldInfo fi in t.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                        {
                            if (!Plain(fi.FieldType)) continue;
                            if (only != null && fi.Name.IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            sb.Append(" .").Append(fi.Name).Append('=').Append(Show(fi.GetValue(m)));
                        }
                    }
                    sb.Append('\n');
                }
            return sb.ToString();
        }

        static bool Plain(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(Vector3) || t == typeof(Quaternion) || t == typeof(Vector2);

        static string Show(object o)
        {
            if (o is float f) return f.ToString("0.###");
            if (o is double d) return d.ToString("0.###");
            if (o is Vector3 v3) return "(" + v3.x.ToString("0.###") + "," + v3.y.ToString("0.###") + "," + v3.z.ToString("0.###") + ")";
            if (o is Quaternion q) return "(" + q.x.ToString("0.####") + "," + q.y.ToString("0.####") + "," + q.z.ToString("0.####") + "," + q.w.ToString("0.####") + ")";
            return o == null ? "null" : o.ToString();
        }
    }
}
#endif
