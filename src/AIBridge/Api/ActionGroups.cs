using System;
using System.Collections.Generic;
using KSP.Localization;

namespace AIBridge.Api
{
    /// <summary>
    /// FORK: R4-215 (r4) -- a part's actions put in the craft's action groups, as the editor's Action Groups screen does it (the
    /// BaseAction's actionGroup flags), and read back for the build reply and craft info. A pod with a launch escape tower needed
    /// three hand part actions within about ten seconds to abort, because ksp_control abort fires only the stock Abort group and
    /// nothing could put the tower's engine or the decoupler in it.
    ///
    /// A build gives per part "actions": {"Abort": ["Decouple"], "Custom01": ["Activate Engine"]}: a group, then the actions (as the
    /// part's right-click menu or ksp_part_info names them; also the game's own action names such as DecoupleAction). An empty
    /// list takes the part's actions out of that group (a leg's Gear, say).
    /// </summary>
    public static class ActionGroups
    {
        static string Loc(string s) => string.IsNullOrEmpty(s) ? "" : Localizer.Format(s);
        static string Squash(string s) => (s ?? "").Replace(" ", "").Replace("_", "").Replace("-", "");

        /// <summary>The group a word names: Abort, Gear, Light(s), Brakes, RCS, SAS, Stage, Custom01..Custom10 (also Custom1, AG1, 1).</summary>
        public static bool TryParseGroup(string word, out KSPActionGroup group)
        {
            group = KSPActionGroup.None;
            string w = Squash(word).ToLowerInvariant();
            if (w.Length == 0) return false;
            switch (w)
            {
                case "abort": group = KSPActionGroup.Abort; return true;
                case "gear": group = KSPActionGroup.Gear; return true;
                case "light": case "lights": group = KSPActionGroup.Light; return true;
                case "brake": case "brakes": group = KSPActionGroup.Brakes; return true;
                case "rcs": group = KSPActionGroup.RCS; return true;
                case "sas": group = KSPActionGroup.SAS; return true;
                case "stage": group = KSPActionGroup.Stage; return true;
            }
            foreach (string prefix in new[] { "custom", "ag", "" })
            {
                if (!w.StartsWith(prefix, StringComparison.Ordinal)) continue;
                if (!int.TryParse(w.Substring(prefix.Length), out int n) || n < 1 || n > 10) continue;
                group = (KSPActionGroup)Enum.Parse(typeof(KSPActionGroup), "Custom" + n.ToString("00"));
                return true;
            }
            return false;
        }

        public static string GroupName(KSPActionGroup g) => g.ToString();

        static readonly KSPActionGroup[] Listed =
        {
            KSPActionGroup.Abort, KSPActionGroup.Stage, KSPActionGroup.Gear, KSPActionGroup.Light, KSPActionGroup.Brakes, KSPActionGroup.RCS, KSPActionGroup.SAS,
            KSPActionGroup.Custom01, KSPActionGroup.Custom02, KSPActionGroup.Custom03, KSPActionGroup.Custom04, KSPActionGroup.Custom05,
            KSPActionGroup.Custom06, KSPActionGroup.Custom07, KSPActionGroup.Custom08, KSPActionGroup.Custom09, KSPActionGroup.Custom10,
        };

        /// <summary>Every named action on the part, its modules' first, then its own. Not filtered by active or activeEditor: in the
        /// editor an engine's Activate Engine and a decoupler's Decouple read inactive there (a test: only the part's own actions were
        /// offered, Toggle Same Vessel Interactions and the like), yet the editor's Action Groups screen puts them in groups.</summary>
        static List<BaseAction> Assignable(Part part)
        {
            var all = new List<BaseAction>();
            foreach (PartModule m in part.Modules)
                if (m != null && m.Actions != null)
                    foreach (BaseAction a in m.Actions) if (a != null) all.Add(a);
            if (part.Actions != null) foreach (BaseAction a in part.Actions) if (a != null) all.Add(a);
            all.RemoveAll(a => string.IsNullOrEmpty(a.guiName));
            return all;
        }

        /// <summary>The part's actions a name picks out: those it names exactly (as shown, or the game's name, spaces ignored); else the
        /// one whose name holds it. Several that only hold it: none, and 'ambiguous' lists them.</summary>
        static List<BaseAction> Find(List<BaseAction> actions, string want, out List<string> ambiguous)
        {
            ambiguous = null;
            string w = Squash(want);
            var exact = actions.FindAll(a => Squash(Loc(a.guiName)).Equals(w, StringComparison.OrdinalIgnoreCase) || Squash(a.name).Equals(w, StringComparison.OrdinalIgnoreCase));
            if (exact.Count > 0) return exact;
            var near = actions.FindAll(a => Squash(Loc(a.guiName)).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0 || Squash(a.name).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            var labels = new List<string>();
            foreach (BaseAction a in near) if (!labels.Contains(Loc(a.guiName))) labels.Add(Loc(a.guiName));
            if (labels.Count > 1) { ambiguous = labels; return new List<BaseAction>(); }
            return near;
        }

        static string Offered(List<BaseAction> actions)
        {
            var labels = new List<string>();
            foreach (BaseAction a in actions) if (!labels.Contains(Loc(a.guiName))) labels.Add(Loc(a.guiName));
            return labels.Count == 0 ? "it has no actions a group can hold" : "its actions: " + string.Join(", ", labels.ToArray());
        }

        /// <summary>Put the part's named actions in the groups the spec gives; what cannot be done goes to 'warnings'.
        /// Returns how many actions were put in (or taken out of) a group.</summary>
        public static int Apply(Part part, string id, Args spec, List<string> warnings)
        {
            int changed = 0;
            List<BaseAction> actions = Assignable(part);
            foreach (KeyValuePair<string, object> kv in spec.Map)
            {
                if (!TryParseGroup(kv.Key, out KSPActionGroup group))
                {
                    warnings.Add("'" + id + "' actions: no action group '" + kv.Key + "' (Abort, Gear, Light, Brakes, RCS, SAS, Stage, Custom01 .. Custom10).");
                    continue;
                }
                var names = new List<string>();
                if (kv.Value is string one) names.Add(one);
                else if (kv.Value is List<object> many) { foreach (object o in many) if (o != null) names.Add(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture)); }
                else { warnings.Add("'" + id + "' actions: '" + kv.Key + "' needs a list of action names, e.g. [\"Decouple\"]."); continue; }
                if (names.Count == 0)
                {
                    // (an empty list: the part's actions leave that group)
                    foreach (BaseAction a in actions)
                        if ((a.actionGroup & group) != 0) { a.actionGroup &= ~group; changed++; }
                    continue;
                }
                foreach (string name in names)
                {
                    List<BaseAction> found = Find(actions, name, out List<string> ambiguous);
                    if (ambiguous != null) { warnings.Add("'" + id + "' actions: '" + name + "' could be any of " + string.Join(", ", ambiguous.ToArray()) + ": name one."); continue; }
                    if (found.Count == 0) { warnings.Add("'" + id + "' (" + part.partInfo.title + ") has no action '" + name + "' for " + GroupName(group) + "; " + Offered(actions) + "."); continue; }
                    foreach (BaseAction a in found)
                        if ((a.actionGroup & group) == 0) { a.actionGroup |= group; changed++; }
                }
            }
            return changed;
        }

        /// <summary>What every group of the craft does, group by group: "id: action" (a part in several copies once, "x2"), the groups
        /// that hold nothing left out. Stock defaults count too (a leg's Gear, a light's Light). Null when no part is in any group.</summary>
        public static JObj Report(IEnumerable<Part> parts, Func<Part, string> idOf)
        {
            var o = new JObj();
            var perGroup = new Dictionary<KSPActionGroup, List<string>>();
            var counts = new Dictionary<string, int>();
            foreach (Part p in parts)
            {
                if (p == null) continue;
                string who = (idOf != null ? idOf(p) : null) ?? p.partInfo.title;
                foreach (BaseAction a in Assignable(p))
                    foreach (KSPActionGroup g in Listed)
                    {
                        if ((a.actionGroup & g) == 0) continue;
                        string line = who + ": " + Loc(a.guiName);
                        string key = GroupName(g) + "|" + line;
                        if (counts.ContainsKey(key)) { counts[key]++; continue; }
                        counts[key] = 1;
                        if (!perGroup.TryGetValue(g, out List<string> lines)) perGroup[g] = lines = new List<string>();
                        lines.Add(line);
                    }
            }
            foreach (KSPActionGroup g in Listed)
            {
                if (!perGroup.TryGetValue(g, out List<string> lines)) continue;
                var shown = new List<string>();
                foreach (string line in lines)
                {
                    int n = counts[GroupName(g) + "|" + line];
                    shown.Add(n > 1 ? line + " x" + n : line);
                }
                o.Add(GroupName(g), shown);
            }
            return o.Count == 0 ? null : o;
        }
    }
}
