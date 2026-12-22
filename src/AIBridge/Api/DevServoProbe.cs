#if DEV
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// (Development build: R4-375, a hinge's pose after an editor reload.) Through dev_call:
    /// Pose() lists every robotic part of the craft in the editor (or the active vessel): its module fields, and where each
    /// child part sits in the robotic part's own frame; PawSet("persistentId|field|value") changes a field the way the part's
    /// menu does in the scene it is in (value, the control's onFieldChanged, the field's value-modified event, and the part's
    /// symmetry counterparts in the editor); Members("type name") lists a type's public names. (R4-353) Servos() lists every
    /// robotic servo on the craft being flown with its module's public values, so servos that lock and those that do not can be compared.
    /// </summary>
    public static class DevServoProbe
    {
        static List<Part> Parts()
        {
            if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null && EditorLogic.fetch.ship != null) return EditorLogic.fetch.ship.parts;
            if (FlightGlobals.ActiveVessel != null) return FlightGlobals.ActiveVessel.parts;
            return new List<Part>();
        }

        static string F(float x) => x.ToString("0.###", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => F(v.x) + "," + F(v.y) + "," + F(v.z);

        public static string Pose()
        {
            var sb = new StringBuilder();
            sb.Append("scene ").Append(HighLogic.LoadedScene).Append('\n');
            foreach (Part p in Parts())
            {
                PartModule m = null;
                foreach (PartModule pm in p.Modules) if (pm != null && pm.moduleName.StartsWith("ModuleRobotic", StringComparison.Ordinal)) { m = pm; break; }
                if (m == null) continue;
                sb.Append(p.name).Append(' ').Append(p.persistentId).Append(" pos ").Append(V(p.transform.position)).Append('\n');
                sb.Append("  ");
                foreach (BaseField f in m.Fields)
                {
                    string n = f.name;
                    if (!(n.Contains("Angle") || n.Contains("servo") || n.Contains("launch") || n.Contains("Position") || n.Contains("Rotation") || n.Contains("Locked") || n.Contains("motor"))) continue;
                    object v = null;
                    try { v = f.GetValue(m); } catch { }
                    sb.Append(n).Append('=').Append(v is float fl ? F(fl) : Convert.ToString(v, CultureInfo.InvariantCulture)).Append("  ");
                }
                sb.Append('\n');
                foreach (Part c in p.children)
                {
                    Vector3 local = p.transform.InverseTransformPoint(c.transform.position);
                    Quaternion rel = Quaternion.Inverse(p.transform.rotation) * c.transform.rotation;
                    sb.Append("  child ").Append(c.name).Append(' ').Append(c.persistentId).Append(" local ").Append(V(local))
                      .Append(" relrot ").Append(V(rel.eulerAngles)).Append(" parentT ").Append(c.transform.parent != null ? c.transform.parent.name : "-").Append('\n');
                }
            }
            return sb.ToString();
        }

        public static string PawSet(string arg)
        {
            string[] a = (arg ?? "").Split('|');
            if (a.Length < 3) return "give persistentId|field|value";
            uint id = uint.Parse(a[0], CultureInfo.InvariantCulture);
            Part part = Parts().Find(x => x.persistentId == id);
            if (part == null) return "no part " + id;
            var sb = new StringBuilder();
            var targets = new List<Part> { part };
            if (HighLogic.LoadedSceneIsEditor) targets.AddRange(part.symmetryCounterparts);
            foreach (Part p in targets)
            {
                foreach (PartModule m in p.Modules)
                {
                    BaseField f = m.Fields[a[1]];
                    if (f == null) continue;
                    object old = f.GetValue(m);
                    Type t = f.FieldInfo != null ? f.FieldInfo.FieldType : typeof(float);
                    object val = Convert.ChangeType(a[2], t, CultureInfo.InvariantCulture);
                    f.SetValue(val, m);
                    if ((a.Length > 3 ? a[3] : "").Contains("setonly")) { sb.Append(p.persistentId).Append(" SetValue only\n"); break; }
                    UI_Control c = HighLogic.LoadedSceneIsEditor ? f.uiControlEditor : f.uiControlFlight;
                    string called = "";
                    if (c != null)
                    {
                        FieldInfo cb = c.GetType().GetField("onFieldChanged", BindingFlags.Public | BindingFlags.Instance);
                        if (cb != null && cb.GetValue(c) is Delegate d) { d.DynamicInvoke(f, old); called += " onFieldChanged"; }
                    }
                    MethodInfo fire = typeof(BaseField).GetMethod("FireValueModified", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (fire != null) { try { fire.Invoke(f, new object[] { val }); called += " FireValueModified"; } catch (Exception e) { called += " fire threw " + e.GetBaseException().Message; } }
                    sb.Append(p.persistentId).Append(' ').Append(m.moduleName).Append(' ').Append(a[1]).Append(' ').Append(Convert.ToString(old, CultureInfo.InvariantCulture))
                      .Append(" -> ").Append(Convert.ToString(f.GetValue(m), CultureInfo.InvariantCulture)).Append(" called:").Append(called).Append('\n');
                    break;
                }
            }
            string flags = a.Length > 3 ? a[3] : "";
            if (HighLogic.LoadedSceneIsEditor && !flags.Contains("quiet")) GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            if (flags.Contains("pose")) sb.Append("same frame:\n").Append(Pose());
            return sb.ToString();
        }

        public static string Servos() => Servos(null);

        /// <summary>(R4-353: servos that refuse a lock) every robotic servo on the craft being flown with its module's public values; with arg, only those whose name contains it.</summary>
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

        /// <summary>Each robotic part's moving object as the game has it now, against the part's catalog copy (the prefab).</summary>
        public static string Angles()
        {
            var sb = new StringBuilder();
            foreach (Part p in Parts())
                foreach (PartModule m in p.Modules)
                {
                    if (!(m is Expansions.Serenity.BaseServo s)) continue;
                    object mo = null;
                    try { mo = s.MovingObject(); } catch (Exception e) { sb.Append("MovingObject threw ").Append(e.Message).Append('\n'); }
                    Transform t = mo is GameObject go ? go.transform : mo as Transform;
                    PartModule pm = p.partInfo.partPrefab.Modules[p.Modules.IndexOf(m)];
                    object pmo = null;
                    try { pmo = (pm as Expansions.Serenity.BaseServo).MovingObject(); } catch { }
                    Transform pt = pmo is GameObject pgo ? pgo.transform : pmo as Transform;
                    sb.Append(p.persistentId).Append(' ').Append(m.moduleName).Append(" type ").Append(mo != null ? mo.GetType().Name : "null")
                      .Append(" name ").Append(t != null ? t.name : "-")
                      .Append(" localRot ").Append(t != null ? V(t.localRotation.eulerAngles) : "-").Append(" localPos ").Append(t != null ? V(t.localPosition) : "-")
                      .Append(" prefabRot ").Append(pt != null ? V(pt.localRotation.eulerAngles) : "-").Append(" prefabPos ").Append(pt != null ? V(pt.localPosition) : "-")
                      .Append(" angleFromPrefab ").Append(t != null && pt != null ? F(Quaternion.Angle(pt.localRotation, t.localRotation)) : "-")
                      .Append(" prevTA ").Append(Convert.ToString(m.Fields["previousTargetAngle"]?.GetValue(m), CultureInfo.InvariantCulture))
                      .Append(" target ").Append(Convert.ToString((m.Fields["targetAngle"] ?? m.Fields["targetExtension"])?.GetValue(m), CultureInfo.InvariantCulture))
                      .Append(" mainAxis ").Append(s.mainAxis).Append('\n');
                }
            return sb.ToString();
        }

        /// <summary>Each robotic part's attach nodes and its children's: where they are and which way they point, in the world.</summary>
        public static string Nodes()
        {
            var sb = new StringBuilder();
            foreach (Part p in Parts())
            {
                if (!(p.Modules.GetModule<Expansions.Serenity.BaseServo>() is Expansions.Serenity.BaseServo s)) continue;
                object mo = s.MovingObject();
                Transform mt = mo is GameObject go ? go.transform : mo as Transform;
                sb.Append(p.persistentId).Append(" moving ").Append(mt != null ? V(mt.localRotation.eulerAngles) : "-").Append('\n');
                foreach (Part c in p.children)
                {
                    AttachNode hn = p.FindAttachNodeByPart(c), cn = c.FindAttachNodeByPart(p);
                    if (hn == null || cn == null) { sb.Append("  child ").Append(c.name).Append(" (surface or no node)\n"); continue; }
                    Vector3 hPos = hn.nodeTransform != null ? hn.nodeTransform.position : p.transform.TransformPoint(hn.position);
                    Vector3 hDir = hn.nodeTransform != null ? hn.nodeTransform.forward : p.transform.TransformDirection(hn.orientation);
                    Vector3 cPos = c.transform.TransformPoint(cn.position), cDir = c.transform.TransformDirection(cn.orientation);
                    Vector3 hDirM = mt != null ? mt.TransformDirection(hn.orientation) : Vector3.zero;
                    Vector3 hPosM = mt != null ? mt.TransformPoint(hn.position) : Vector3.zero;
                    sb.Append("  child ").Append(c.name).Append(" hNode ").Append(hn.id).Append(" pos ").Append(V(hn.position)).Append(" ori ").Append(V(hn.orientation))
                      .Append(" nodeT ").Append(hn.nodeTransform != null ? hn.nodeTransform.name : "-")
                      .Append(" | cNode ").Append(cn.id).Append(" gap ").Append(F((hPos - cPos).magnitude)).Append(" angle(hDir,-cDir) ").Append(F(Vector3.Angle(hDir, -cDir)))
                      .Append(" | via moving: gap ").Append(F((hPosM - cPos).magnitude)).Append(" angle ").Append(F(Vector3.Angle(hDirM, -cDir))).Append('\n');
                }
            }
            return sb.ToString();
        }

        public static string Members(string typeName)
        {
            Type t = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { t = asm.GetType(typeName); } catch { }
                if (t != null) break;
            }
            if (t == null) return "no type " + typeName;
            var sb = new StringBuilder();
            const BindingFlags fl = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            for (Type x = t; x != null && x != typeof(PartModule); x = x.BaseType)
            {
                sb.Append("== ").Append(x.FullName).Append('\n');
                foreach (MethodInfo mi in x.GetMethods(fl)) if (!mi.IsSpecialName) sb.Append("  m ").Append(mi.Name).Append('(').Append(mi.GetParameters().Length).Append(")\n");
                foreach (FieldInfo fi in x.GetFields(fl)) sb.Append("  f ").Append(fi.FieldType.Name).Append(' ').Append(fi.Name).Append('\n');
                foreach (PropertyInfo pi in x.GetProperties(fl)) sb.Append("  p ").Append(pi.PropertyType.Name).Append(' ').Append(pi.Name).Append('\n');
            }
            return sb.ToString();
        }
    }
}
#endif
