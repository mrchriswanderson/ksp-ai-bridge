#if DEV
using System.Reflection;
namespace AIBridge.Api
{
    /// <summary>
    /// (Development build: R4-436, a result handed to a lab.) Through dev_call: Members() lists the PUBLIC members (names and
    /// signatures only) of the game's lab classes, as an editor's completion list would; Value() gives the lab value the game
    /// has on each result held on the craft flown, and the reference value of its data.
    /// </summary>
    public static class DevLabProbe
    {
        public static string Members()
        {
            var sb = new System.Text.StringBuilder();
            foreach (System.Type t in new[] { typeof(ModuleScienceLab), typeof(ScienceLabSearch), typeof(ScienceData) })
            {
                sb.Append("== " + t.Name + ": ");
                foreach (MemberInfo m in t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (m is MethodInfo mi && !mi.IsSpecialName)
                    {
                        var ps = new System.Collections.Generic.List<string>();
                        foreach (ParameterInfo p in mi.GetParameters()) ps.Add(p.ParameterType.Name + " " + p.Name);
                        sb.Append((mi.IsStatic ? "static " : "") + mi.ReturnType.Name + " " + mi.Name + "(" + string.Join(", ", ps.ToArray()) + "); ");
                    }
                    else if (m is FieldInfo fi) sb.Append((fi.IsStatic ? "static " : "") + fi.FieldType.Name + " " + fi.Name + "; ");
                    else if (m is PropertyInfo pi) sb.Append(pi.PropertyType.Name + " " + pi.Name + " {prop}; ");
                }
            }
            return sb.ToString();
        }

        public static string Value()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return "no craft";
            var sb = new System.Text.StringBuilder();
            foreach (ModuleScienceExperiment exp in ScienceApi.Experiments(v, null, null))
                foreach (ScienceData d in exp.GetData())
                {
                    ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(d.subjectID);
                    float reference = subject != null ? ResearchAndDevelopment.GetReferenceDataValue(d.dataAmount, subject) : -1f;
                    sb.Append(d.title + ": labValue " + d.labValue + ", reference " + reference + ", dataAmount " + d.dataAmount + "; ");
                }
            ModuleScienceLab lab = v.FindPartModuleImplementing<ModuleScienceLab>();
            if (lab != null) sb.Append("LAB SurfaceBonus " + lab.SurfaceBonus + ", ContextBonus " + lab.ContextBonus + ", homeworldMultiplier " + lab.homeworldMultiplier + ", dataStored " + lab.dataStored + ", situation " + v.situation + " at " + v.mainBody.name + "; ");
            return sb.Length == 0 ? "no result held" : sb.ToString();
        }
    }
}
#endif
