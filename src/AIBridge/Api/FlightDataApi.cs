//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/FlightDataApi.cs
// Version: 1.1.0
// Changed: 2026-12-02 11:07:58 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The dump API, documented, so the data can be extracted when needed: flight_data reads
//   the flight recorder's missions (FlightRecorder) for the
//   loaded game: list (every mission and the game's totals), summary, samples and events
//   (inline, thinned or the last ones), export (files cut to a mission and a range of game
//   time, written only inside the save's own AIBridge/exports/ folder, their paths given:
//   the MCP tool ksp_flight_data copies them out where asked), settings (the sample
//   interval). Nothing in the game changes. Never touches PluginData/bridge.json or the
//   bridge's token, nor any file outside the save's AIBridge/ folder.
//   FORK: cs17
//-------------------------------------------------------------------------------------/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace AIBridge.Api
{
    /// <summary>flight_data: the flight recorder's missions, read and exported.</summary>
    public static class FlightDataApi
    {
        public static void Register(BridgeHost host)
        {
            Rpc.Sync("flight_data", "The flight recorder's missions for the loaded game (kept in KSP/saves/<save>/AIBridge/): each mission's AI Freeze % (flight time over real time, time warp counting as normal speed, the game frozen for the AI not, the player's own pauses left out), its time in each state, a row of data points a second, every event and the game's log lines. params: {action: list (default) | summary | samples | events | export | settings | peak, mission: a mission from list (\"12\" the latest try of launch 12, \"12-2\" its second try, after a revert to launch) or \"current\" (the mission flown now or the latest), from_ut, to_ut, columns: [names] (samples), rows: most rows, thinned evenly, event rows kept (samples, 200), kinds: [event kinds] (events), last: most events (events, 50), parts: [samples, events, summary, game_log] (export, all), every_s: 1 to 60 (settings), mark: true (peak: the highest g and q since the last mark, then a new mark)}. export writes the files into the save's AIBridge/exports/ folder and gives their paths; nothing in the game changes", Handle).AlwaysAllowed = true;
        }

        static object Handle(Args a)
        {
            if (FlightRecorder.Game == null) throw new ApiException("No game is loaded: the flight recorder keeps each game's missions in its save's folder.");
            // FORK: R4-216 (r4) -- mark=true: the peaks since the last mark, and a new mark from now; action=peak reads without a new mark
            bool newMark = a.Bool("mark", false);
            string action = (a.Str("action") ?? (newMark ? "peak" : "list")).ToLowerInvariant();
            if (newMark && action != "peak") throw new ApiException("mark=true goes with action=peak (or no action): it gives the peaks since the last mark and starts a new one.");
            switch (action)
            {
                case "peak": return Peak(newMark);
                case "list": return List();
                case "summary": return FlightRecorder.Describe(Resolve(a), true);
                case "samples": return Samples(Resolve(a), a);
                case "events": return Events(Resolve(a), a);
                case "export": return Export(Resolve(a), a);
                case "settings":
                    if (a.Has("every_s")) FlightRecorder.SetEvery((float)a.Num("every_s", FlightRecorder.EveryS));
                    return new JObj().Add("game", FlightRecorder.Game).Add("every_s", FlightRecorder.EveryS);
                default: throw new ApiException("Give action: list, summary, samples, events, export, settings or peak.");
            }
        }

        // FORK: R4-216 (r4) -- the highest g and q since a mark, and the mission's own maxima
        static JObj Peak(bool newMark)
        {
            double now = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : double.NaN;
            FlightRecorder.PeakMark m = FlightRecorder.Mark;
            var o = new JObj();
            if (m == null) o.Add("since_mark", newMark ? "no mark before this one" : "no mark set yet: ksp_flight_data mark=true starts one (before an abort, a burn, an entry)");
            else
            {
                var s = new JObj().Add("mark_ut", Math.Round(m.Ut, 1)).Add("seconds", Math.Round(now - m.Ut, 1));
                if (m.Frames == 0) s.Add("peak_g", null).Add("note", "no physics frame off rails was read since the mark (on rails, in warp or outside the flight the whole time)");
                else
                {
                    s.Add("peak_g", Math.Round(m.PeakG, 2)).Add("peak_g_ut", Math.Round(m.PeakGUt, 1)).Add("peak_g_s_after_mark", Math.Round(m.PeakGUt - m.Ut, 1));
                    s.Add("max_q_kpa", Math.Round(m.PeakQ, 2));
                    if (!double.IsNaN(m.PeakQUt)) s.Add("max_q_ut", Math.Round(m.PeakQUt, 1));
                    s.Add("physics_frames", m.Frames);
                    if (m.PackedFrames > 0) s.Add("on_rails_frames", m.PackedFrames).Add("rails_note", "part of the time was on rails (time warp): no g is read there");
                }
                s.Add("craft", m.Ships);
                CrewG(s, m);  // FORK: R4-310 (r4)
                o.Add("since_mark", s);
            }
            FlightRecorder.Mission cur = FlightRecorder.Current;
            if (cur != null) o.Add("mission_max", new JObj().Add("mission", cur.Ship).Add("g", Math.Round(cur.MaxG, 2)).Add("q_kpa", Math.Round(cur.MaxQKpa, 2)).Add("crew_g_budget", Math.Round(cur.MaxCrewG)));
            if (newMark)
            {
                Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;
                if (v == null) throw new ApiException("mark=true needs a flight: the mark is read on the craft being flown.");
                FlightRecorder.SetMark(v);
                o.Add("new_mark", new JObj().Add("ut", Math.Round(Planetarium.GetUniversalTime(), 1)).Add("craft", v.vesselName));
            }
            return o;
        }

        // FORK: R4-310 (r4) -- each kerbal's g budget peak since the mark, against the line where a plain kerbal loses consciousness
        static void CrewG(JObj s, FlightRecorder.PeakMark m)
        {
            if (m.CrewPeaks.Count == 0) { s.Add("crew_g", "no crew in a loaded craft off rails since the mark"); return; }
            double loc = CrewGee.Loc;
            var list = new List<object>();
            FlightRecorder.PeakMark.CrewPeak worst = null;
            // FORK: R4-310 (r4) -- kerbals on another loaded craft (an earlier pod of the same design still beside the pad) that took
            // no g are named in one line, not listed as if aboard; the craft id tells same-named craft apart
            Vessel flown = FlightGlobals.ActiveVessel;
            var idle = new List<string>();
            foreach (FlightRecorder.PeakMark.CrewPeak c in m.CrewPeaks.Values)
            {
                bool aboard = flown != null && c.CraftId == flown.persistentId;
                if (!aboard && c.Peak <= 0 && !c.GameOut) { idle.Add(c.Name + " (" + c.Craft + " [" + c.CraftId + "])"); continue; }
                var k = new JObj().Add("kerbal", c.Name).Add("trait", c.Trait).Add("level", c.Level).Add("craft", c.Craft).Add("craft_id", c.CraftId).Add("on_flown_craft", aboard)
                    .Add("budget_peak", Math.Round(c.Peak)).Add("margin_pct", Math.Round((loc - c.Peak) / loc * 100, 1));
                if (c.Peak > 0) k.Add("peak_ut", Math.Round(c.PeakUt, 2)).Add("peak_s_after_mark", Math.Round(c.PeakUt - m.Ut, 2));
                k.Add("game_g_experienced_peak", Math.Round(c.GamePeak));
                if (c.GameOut) k.Add("lost_consciousness", true);
                list.Add(k);
                if (worst == null || c.Peak > worst.Peak) worst = c;
            }
            if (idle.Count > 0) s.Add("crew_g_other_craft_no_g", string.Join(", ", idle.ToArray()));
            if (worst == null) { s.Add("crew_g", "no kerbal took g since the mark (only crew of other loaded craft, at 0)"); return; }
            s.Add("crew_g_worst", new JObj().Add("kerbal", worst.Name).Add("budget_peak", Math.Round(worst.Peak)).Add("loses_consciousness_at", Math.Round(loc))
                .Add("margin_pct", Math.Round((loc - worst.Peak) / loc * 100, 1)).Add("used_pct", Math.Round(worst.Peak / loc * 100, 1)));
            s.Add("crew_g", list).Add("crew_g_rule", CrewGee.Rule());
        }

        static JObj List()
        {
            var list = new List<object>();
            List<FlightRecorder.Mission> all = FlightRecorder.Missions;
            for (int i = all.Count - 1; i >= 0; i--) list.Add(FlightRecorder.Describe(all[i], false));
            string dir = SaveData.Dir;
            return new JObj().Add("game", FlightRecorder.Game).Add("folder", dir != null ? SaveData.Shown(dir) : null).Add("every_s", FlightRecorder.EveryS)
                .Add("totals", FlightRecorder.Totals()).Add("missions", list);
        }

        static FlightRecorder.Mission Resolve(Args a)
        {
            string which = a.Str("mission") ?? "current";
            FlightRecorder.Mission m;
            if (which == "current" || which == "latest") m = FlightRecorder.Current;
            else if ((m = FlightRecorder.ByKey(which)) == null && !char.IsDigit(which.Length > 0 ? which[0] : 'x'))
                throw new ApiException("mission: a mission from flight_data list (\"12\", the latest try of launch 12; \"12-2\", its second try), or \"current\".");
            if (m == null) throw new ApiException(which == "current" ? "No mission recorded in this game yet." : "No mission " + which + " in this game (flight_data list).");
            FlightRecorder.Instance?.Flush(false);
            return m;
        }

        static bool InRange(double ut, Args a) => (!a.Has("from_ut") || ut >= a.Num("from_ut")) && (!a.Has("to_ut") || ut <= a.Num("to_ut"));

        // ------------------------------------------------------------------ samples

        static JObj Samples(FlightRecorder.Mission m, Args a)
        {
            string path = FlightRecorder.FolderOf(m) + "samples.csv";
            if (!File.Exists(path)) return new JObj().Add("mission", m.Key).Add("launch_id", m.LaunchId).Add("columns", new List<object>()).Add("rows", new List<object>()).Add("total_rows", 0);
            string[] lines = File.ReadAllLines(path);
            if (lines.Length == 0) return new JObj().Add("mission", m.Key).Add("launch_id", m.LaunchId).Add("rows", new List<object>()).Add("total_rows", 0);
            List<string> header = ParseCsv(lines[0]);
            int utCol = header.IndexOf("ut_s"), evCol = header.IndexOf("event");
            var wanted = new List<int>();
            List<string> asked = a.Strings("columns");
            if (asked.Count == 0) for (int i = 0; i < header.Count; i++) wanted.Add(i);
            else foreach (string c in asked) { int i = header.IndexOf(c); if (i < 0) throw new ApiException("No column '" + c + "'. The columns: " + string.Join(", ", header.ToArray())); wanted.Add(i); }
            var rows = new List<List<string>>();
            for (int n = 1; n < lines.Length; n++)
            {
                List<string> r = ParseCsv(lines[n]);
                if (utCol >= 0 && utCol < r.Count && double.TryParse(r[utCol], NumberStyles.Float, CultureInfo.InvariantCulture, out double ut) && !InRange(ut, a)) continue;
                rows.Add(r);
            }
            int most = Math.Max(1, Math.Min(5000, a.Int("rows", 200)));
            List<List<string>> kept = Thin(rows, most, evCol);
            var outRows = new List<object>();
            foreach (List<string> r in kept)
            {
                var one = new List<object>();
                foreach (int i in wanted) one.Add(i < r.Count ? Value(r[i]) : null);
                outRows.Add(one);
            }
            var cols = new List<object>();
            foreach (int i in wanted) cols.Add(header[i]);
            return new JObj().Add("mission", m.Key).Add("launch_id", m.LaunchId).Add("ship", m.Ship).Add("columns", cols).Add("rows", outRows).Add("total_rows", rows.Count).Add("shown_rows", outRows.Count);
        }

        /// <summary>At most so many rows, spread evenly, the rows made for an event kept first.</summary>
        static List<List<string>> Thin(List<List<string>> rows, int most, int evCol)
        {
            if (rows.Count <= most) return rows;
            var keep = new bool[rows.Count];
            int count = 0;
            for (int i = 0; i < rows.Count && count < most / 2; i++)
                if (evCol >= 0 && evCol < rows[i].Count && rows[i][evCol].Length > 0) { keep[i] = true; count++; }
            int left = most - count;
            double step = (double)rows.Count / Math.Max(1, left);
            for (double x = 0; x < rows.Count && count < most; x += step) { int i = (int)x; if (!keep[i]) { keep[i] = true; count++; } }
            var result = new List<List<string>>();
            for (int i = 0; i < rows.Count; i++) if (keep[i]) result.Add(rows[i]);
            return result;
        }

        /// <summary>A CSV field as JSON: empty null, a number a number (never NaN or infinity, which JSON has not), else the text.</summary>
        static object Value(string s)
        {
            if (s.Length == 0) return null;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && !double.IsNaN(d) && !double.IsInfinity(d)) return d;
            return s;
        }

        /// <summary>One line of the recorder's CSV: fields separated by commas, a field with a comma or quote in double quotes.</summary>
        public static List<string> ParseCsv(string line)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (quoted)
                {
                    if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (ch == '"') quoted = false;
                    else sb.Append(ch);
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { fields.Add(sb.ToString()); sb.Length = 0; }
                else sb.Append(ch);
            }
            fields.Add(sb.ToString());
            return fields;
        }

        // ------------------------------------------------------------------ events

        static JObj Events(FlightRecorder.Mission m, Args a)
        {
            string path = FlightRecorder.FolderOf(m) + "events.jsonl";
            var list = new List<object>();
            List<string> kinds = a.Strings("kinds");
            int total = 0;
            if (File.Exists(path))
                foreach (string line in File.ReadAllLines(path))
                {
                    if (line.Trim().Length == 0) continue;
                    object parsed;
                    try { parsed = Json.Parse(line); } catch { continue; }
                    var e = new Args(parsed);
                    if (kinds.Count > 0 && !kinds.Contains(e.Str("kind") ?? "")) continue;
                    if (e.Has("ut_s") && !InRange(e.Num("ut_s"), a)) continue;
                    total++;
                    list.Add(parsed);
                }
            int last = Math.Max(1, Math.Min(2000, a.Int("last", 50)));
            if (list.Count > last) list.RemoveRange(0, list.Count - last);
            return new JObj().Add("mission", m.Key).Add("launch_id", m.LaunchId).Add("ship", m.Ship).Add("events", list).Add("total_events", total).Add("shown_events", list.Count);
        }

        // ------------------------------------------------------------------ export

        static JObj Export(FlightRecorder.Mission m, Args a)
        {
            string from = FlightRecorder.FolderOf(m), root = SaveData.Dir;
            if (from == null || root == null) throw new ApiException("The save's folder cannot be reached.");
            bool ranged = a.Has("from_ut") || a.Has("to_ut");
            string name = m.Folder + (ranged ? " UT " + (a.Has("from_ut") ? Math.Round(a.Num("from_ut")).ToString(CultureInfo.InvariantCulture) : "start") + "-" + (a.Has("to_ut") ? Math.Round(a.Num("to_ut")).ToString(CultureInfo.InvariantCulture) : "end") : "");
            string to = root + "exports/" + name + "/";
            Directory.CreateDirectory(to);
            List<string> parts = a.Strings("parts");
            bool all = parts.Count == 0;
            var files = new List<object>();
            if (all || parts.Contains("samples"))
            {
                var sb = new StringBuilder();
                if (File.Exists(from + "samples.csv"))
                {
                    string[] lines = File.ReadAllLines(from + "samples.csv");
                    int utCol = lines.Length > 0 ? ParseCsv(lines[0]).IndexOf("ut_s") : -1;
                    for (int n = 0; n < lines.Length; n++)
                    {
                        if (n > 0 && ranged && utCol >= 0)
                        {
                            List<string> r = ParseCsv(lines[n]);
                            if (utCol < r.Count && double.TryParse(r[utCol], NumberStyles.Float, CultureInfo.InvariantCulture, out double ut) && !InRange(ut, a)) continue;
                        }
                        sb.Append(lines[n]).Append('\n');
                    }
                }
                else sb.Append(string.Join(",", FlightRecorder.Columns)).Append('\n');
                files.Add(Write(to + "samples.csv", sb.ToString()));
            }
            if (all || parts.Contains("events"))
            {
                var sb = new StringBuilder();
                if (File.Exists(from + "events.jsonl"))
                    foreach (string line in File.ReadAllLines(from + "events.jsonl"))
                    {
                        if (line.Trim().Length == 0) continue;
                        if (ranged) { try { var e = new Args(Json.Parse(line)); if (e.Has("ut_s") && !InRange(e.Num("ut_s"), a)) continue; } catch { continue; } }
                        sb.Append(line).Append('\n');
                    }
                files.Add(Write(to + "events.jsonl", sb.ToString()));
            }
            if (all || parts.Contains("summary")) files.Add(Write(to + "summary.json", Json.Write(FlightRecorder.Describe(m, true))));
            if (all || parts.Contains("game_log"))
            {
                var sb = new StringBuilder();
                if (File.Exists(from + "game-log.txt"))
                    foreach (string line in File.ReadAllLines(from + "game-log.txt"))
                    {
                        if (ranged)
                        {
                            // (each line: local time | UT n | type | text)
                            string[] p = line.Split(new[] { " | " }, 3, StringSplitOptions.None);
                            if (p.Length >= 2 && p[1].StartsWith("UT ", StringComparison.Ordinal) && double.TryParse(p[1].Substring(3), NumberStyles.Float, CultureInfo.InvariantCulture, out double ut) && !InRange(ut, a)) continue;
                        }
                        sb.Append(line).Append('\n');
                    }
                files.Add(Write(to + "game-log.txt", sb.ToString()));
            }
            return new JObj().Add("mission", m.Key).Add("launch_id", m.LaunchId).Add("ship", m.Ship).Add("folder", SaveData.Shown(to)).Add("path", to).Add("files", files);
        }

        static JObj Write(string path, string text)
        {
            File.WriteAllText(path, text);
            return new JObj().Add("name", Path.GetFileName(path)).Add("path", path).Add("bytes", new FileInfo(path).Length);
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs17 (asked for: a documented dump API, so
//                     the data can be extracted when needed).
// 2026-12-02 - 1.1.0: A mission by its key, "12" or "12-2" (the second try of launch 12, after
//                     a revert to launch); "mission" in every reply (Flight 14).
//-------------------------------------------------------------------------------------/
