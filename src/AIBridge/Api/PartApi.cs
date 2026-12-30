using System;
using System.Collections.Generic;
using System.Globalization;
using KSP.Localization;
using UnityEngine;

namespace AIBridge.Api
{
    /// <summary>
    /// The parts of the vessel in flight and the right-click menu each one offers. Every button a player
    /// could press on a part ("Extend Solar Panel", "Deploy Chute", "Toggle Engine"...) is reachable here.
    /// </summary>
    public static class PartApi
    {
        static BridgeHost host;

        public static void Register(BridgeHost h)
        {
            host = h;
            Rpc.Sync("vessel_parts", "Parts of the active vessel (or of the craft in the editor) with their state. params: {search, kind, limit}", VesselParts).AlwaysAllowed = true;
            // FORK: R4-431 (r5) -- Async: in flight the part's menu is opened for a few frames before the readouts are read; upstream: Rpc.Sync
            Rpc.Async("part_menu", "Buttons, actions and readouts a part offers. In flight the part's menu is opened on the screen for a few frames first, because the game brings some readouts up to date only while the menu is open (a lab's crew count); a menu that was not open before is closed again. params: {part, refresh: false reads without opening the menu}", PartMenuFresh).AlwaysAllowed = true;
            // FORK: R4-149 (r4) -- Async: in flight a press is checked after a few frames; upstream: Rpc.Sync
            Rpc.Async("part_do", "Press a part's button or run its action. params: {part, do (or 'action', for flight plans where 'do' names the command), module, type}", PartDo);
            Rpc.Sync("part_set", "Set a tweakable value on a part. params: {part, field, value}", PartSet);
            // FORK: R4-217 (r4) -- the part's own menu opened on the screen, so that its buttons can be pressed as a player's click does
            // (ksp_ui buttons / click): a press by part_do from an EVA kerbal changed nothing on a Goo canister's Collect Data, silently
            Rpc.Sync("part_menu_open", "Open a part's menu on the screen (in flight; from EVA also a part of a craft near the kerbal), so ksp_ui buttons/click can press its buttons as a player does. params: {part, close: true closes the open menus}", PartMenuOpen);
            // FORK: R4-217 (r4) -- ksp_ui did not see the menu's buttons (an engineer's "Collect Data" showed on the screen, not in its list)
            Rpc.Async("part_menu_press", "Press a button in a part's menu as a player's click does (in flight; from EVA also a part of a craft near the kerbal): opens the menu on the screen, finds the label among its texts and clicks it. The reply lists the menu's texts, what took the click, what the game said and what changed. params: {part, label}", PartMenuPress);
        }

        /// <summary>
        /// FORK: R4-217 (r4) -- part_menu_press: a button in a part's menu pressed as a player's click does. The menu is opened on the
        /// screen, the label looked for among the window's texts, and the user interface's own click given to the nearest thing above
        /// it that takes clicks. An engineer's "Collect Data" on a Goo canister pressed through part_do (the button's event run
        /// directly) changed nothing, and ksp_ui's button list did not show the menu's buttons although the game drew them.
        /// </summary>
        static System.Collections.IEnumerator PartMenuPress(Call c)
        {
            Args a = c.Args;
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || UIPartActionController.Instance == null) throw new ApiException("part_menu_press works in flight.");
            string want = Plain(a.Require("label"));
            Vessel kerbal = FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.isEVA ? FlightGlobals.ActiveVessel : null;
            List<Part> parts = null;
            try { parts = Select(Scope(out string _), a.Require("part")); }
            catch (ApiException) when (kerbal != null) { }
            bool outside = parts == null;
            if (outside) parts = NearParts(kerbal, a.Require("part"));
            Part p = parts[0];
            string title = p.partInfo != null ? p.partInfo.title : p.name;
            var before = new Dictionary<PartModule, Seen>();
            foreach (PartModule m in p.Modules) before[m] = See(m);
            var shown = ShownMessages();
            var buttonsBefore = new HashSet<string>();
            foreach (KeyValuePair<string, UnityEngine.UI.Button> kv in DialogApi.VisibleButtons()) buttonsBefore.Add(kv.Key);

            UIPartActionController.Instance.SpawnPartActionWindow(p);
            // (the window fills over a frame or two: 3 drawn frames, then each frame for up to 2 s of real time until the label shows)
            float start = Time.realtimeSinceStartup;
            int startFrame = Time.frameCount;
            UIPartActionWindow w = null;
            TMPro.TMP_Text hit = null;
            while (true)
            {
                if (Time.frameCount - startFrame >= 3)
                {
                    w = WindowOf(p);
                    if (w != null) hit = LabelIn(w, want);
                    if (hit != null) break;
                }
                if (Time.realtimeSinceStartup - start >= 2f) break;
                yield return null;
            }
            if (w == null) throw new ApiException("The menu of " + title + " did not open on the screen within 2 s (the interface hidden with F2?). Nothing was pressed.");
            List<string> texts = MenuTexts(w);
            if (hit == null) throw new ApiException("The menu of " + title + " shows no '" + want + "'. Its texts: " + string.Join(" | ", texts.ToArray()) + ". Nothing was pressed.");
            string label = Plain(hit.text);
            // FORK: R4-217 (r4) RS3e -- the click is taken by something above the label, else by something in the label's menu row (a Button
            // beside it, any Selectable, anything that takes a click or a press: the engineer's "Collect Data" had nothing above its text)
            GameObject taker = UnityEngine.EventSystems.ExecuteEvents.GetEventHandler<UnityEngine.EventSystems.IPointerClickHandler>(hit.gameObject);
            GameObject inRow = RowTaker(hit, out UnityEngine.UI.Button rowButton, out string row);
            if (taker == null) taker = inRow;
            if (taker == null) throw new ApiException("'" + label + "' in the menu of " + title + " is a text, and nothing above it or in its row takes a click or a press (" + row + "). Its texts: " + string.Join(" | ", texts.ToArray()) + ". Nothing was pressed.");
            var takers = new List<string>();
            foreach (Component h in taker.GetComponents<Component>())
                if (h is UnityEngine.EventSystems.IPointerClickHandler || h is UnityEngine.EventSystems.IPointerDownHandler || h is UnityEngine.UI.Selectable) takers.Add(h.GetType().Name);
            UnityEngine.UI.Selectable selectable = taker.GetComponent<UnityEngine.UI.Selectable>();
            // FORK: R4-250 (r4) -- read before the press: a press that takes the row away (the kerbal's "Pickup <rock>") rebuilds the menu,
            // the clicked button is destroyed with it, and its name read afterwards threw NullReferenceException after a good press
            string takerName = taker.name;
            bool greyed = selectable != null && !selectable.IsInteractable();
            // FORK: R4-266 (r4) -- the rock a kerbal's "Pickup" row takes: the small one nearest the kerbal, read before the press
            ROC rock = null;
            double rockM = double.NaN;
            if (kerbal != null && label.StartsWith("Pickup", StringComparison.OrdinalIgnoreCase)) rock = RockApi.NearestSmall(kerbal, 3.0, out rockM);
            int rockId = rock != null ? rock.rocID : 0;
            // FORK: R4-266 (r4) -- and where it lies, read before the press too (the game's ids repeat; the rock is matched by place)
            CelestialBody rockBody = kerbal != null ? kerbal.mainBody : null;
            double rockLat = rock != null && rockBody != null ? rockBody.GetLatitude(rock.transform.position) : double.NaN;
            double rockLon = rock != null && rockBody != null ? rockBody.GetLongitude(rock.transform.position) : double.NaN;
            string rockName = rock != null ? (string.IsNullOrEmpty(rock.displayName) ? rock.name : KSP.Localization.Localizer.Format(rock.displayName)) : null;
            var click = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
            {
                button = UnityEngine.EventSystems.PointerEventData.InputButton.Left,
                clickCount = 1,
                eligibleForClick = true,
                pointerPress = taker,
                rawPointerPress = hit.gameObject,
            };
            bool taken;
            UnityEngine.UI.Button asButton = taker.GetComponent<UnityEngine.UI.Button>() ?? (taker == inRow ? rowButton : null);
            if (asButton != null && asButton.IsInteractable()) { asButton.onClick.Invoke(); taken = true; takers.Add("onClick"); }
            else
            {
                // (a press as the pointer makes it: down, up, then the click)
                bool down = UnityEngine.EventSystems.ExecuteEvents.Execute(taker, click, UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler);
                bool up = UnityEngine.EventSystems.ExecuteEvents.Execute(taker, click, UnityEngine.EventSystems.ExecuteEvents.pointerUpHandler);
                taken = UnityEngine.EventSystems.ExecuteEvents.Execute(taker, click, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler) || down || up;
            }
            BridgeHost.Log("part menu press: '" + label + "' on " + title + " (" + (p.vessel != null ? p.vessel.vesselName : "?") + ")" + (kerbal != null ? ", by " + kerbal.vesselName + (outside ? " (outside)" : "") : "")
                + ", click to " + taker.name + " (" + string.Join(", ", takers.ToArray()) + (selectable != null ? ", interactable " + selectable.IsInteractable() : "") + "), taken " + taken);

            // (2 physics frames and 3 drawn ones for the press to act, at most 1 s of real time)
            float startReal = Time.realtimeSinceStartup, startFixed = Time.fixedTime;
            int pressFrame = Time.frameCount;
            while (Time.fixedTime - startFixed < 2 * Time.fixedDeltaTime * 0.999f || Time.frameCount - pressFrame < 3)
            {
                if (Time.realtimeSinceStartup - startReal >= 1f) break;
                yield return null;
            }
            var o = new JObj().Add("pressed", label).Add("part", title).Add("craft", p.vessel != null ? p.vessel.vesselName : "");
            if (kerbal != null) o.Add("from_kerbal_m", Math.Round(Vector3d.Distance(kerbal.GetWorldPos3D(), p.transform.position), 2));
            o.Add("click_taken_by", takerName + " (" + string.Join(", ", takers.ToArray()) + ")");
            o.Add("menu_row", row);   // FORK: R4-217 (r4) RS3e -- what in the label's row takes a click or a press
            if (greyed) o.Add("warning", "the button was greyed out (not interactable): the game ignores a click on it");
            // FORK: R4-250 (r4) -- whether the pressed row is still in the menu (a one-time action such as "Pickup <rock>" leaves it)
            UIPartActionWindow after = WindowOf(p);
            bool rowGone = after != null && LabelIn(after, label) == null;
            if (rowGone) o.Add("row_gone", "'" + label + "' is no longer in the menu: the game took the action");
            // FORK: R4-266 (r4) -- the rock taken, remembered so the rocks listing leaves it out (the game's record lagged)
            if (rockName != null && (rowGone || after == null))
            {
                RockApi.RememberTaken(rockId, rockBody, rockLat, rockLon);
                o.Add("rock_taken", new JObj().Add("name", rockName).Add("id", rockId).Add("from_kerbal_m", Math.Round(rockM, 2)));
            }
            List<string> said = NewMessages(shown);
            if (said.Count > 0) o.Add("game_said", new List<object>(said.ToArray()));
            var changed = new List<object>();
            foreach (KeyValuePair<PartModule, Seen> kv in before)
            {
                var x = new Press { Part = p, Module = kv.Key, Before = kv.Value, Text = title };
                string outcome = Outcome(x, out int kind);
                if (kind > 0) changed.Add(kv.Key.moduleName + ": " + outcome);
            }
            o.Add("changed", changed.Count > 0 ? (object)changed : "nothing the part's modules show (a dialog or a screen message may still say what happened)");
            var opened = new List<object>();
            foreach (KeyValuePair<string, UnityEngine.UI.Button> kv in DialogApi.VisibleButtons()) if (!buttonsBefore.Contains(kv.Key) && !opened.Contains(kv.Key)) opened.Add(kv.Key);
            if (opened.Count > 0) o.Add("new_buttons_on_screen", opened);   // (a dialog the press opened, such as the science results' Keep / Transmit)
            o.Add("menu_texts", new List<object>(texts.ToArray()));
            host.Note("menu press '" + label + "' on " + title);
            c.Result = o.Add("next", "ksp_ui action=buttons lists a dialog the press opened; part_menu_open close=true closes the menu");
        }

        /// <summary>
        /// FORK: R4-217 (r4) RS3e -- the label's row in the menu (its UIPartActionItem, else two levels above the label): the first Button
        /// in it, else the first thing that takes a click or a press (a Selectable, a click or pointer-down handler), hidden ones too; and
        /// what it holds, named, for the reply.
        /// </summary>
        static GameObject RowTaker(TMPro.TMP_Text label, out UnityEngine.UI.Button button, out string found)
        {
            button = null;
            UIPartActionItem item = label.GetComponentInParent<UIPartActionItem>();
            Transform row = item != null ? item.transform : (label.transform.parent != null && label.transform.parent.parent != null ? label.transform.parent.parent : label.transform.parent);
            if (row == null) { found = "no row"; return null; }
            var names = new List<string>();
            GameObject first = null;
            foreach (Component c in row.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                bool sel = c is UnityEngine.UI.Selectable;
                if (!sel && !(c is UnityEngine.EventSystems.IPointerClickHandler) && !(c is UnityEngine.EventSystems.IPointerDownHandler)) continue;
                string n = c.GetType().Name + " on " + c.gameObject.name + (c.gameObject.activeInHierarchy ? "" : " (hidden)") + (sel && !((UnityEngine.UI.Selectable)c).IsInteractable() ? " (greyed)" : "");
                if (!names.Contains(n)) names.Add(n);
                if (button == null && c is UnityEngine.UI.Button b && c.gameObject.activeInHierarchy) button = b;
                if (first == null && c.gameObject.activeInHierarchy) first = c.gameObject;
            }
            found = (item != null ? item.GetType().Name : "row " + row.name) + ": " + (names.Count == 0 ? "nothing that takes a click or a press" : string.Join(", ", names.ToArray()));
            return button != null ? button.gameObject : first;
        }

        /// <summary>FORK: R4-217 (r4) -- the part's menu window on the screen, or null.</summary>
        static UIPartActionWindow WindowOf(Part p)
        {
            foreach (UIPartActionWindow w in UnityEngine.Object.FindObjectsOfType<UIPartActionWindow>())
                if (w != null && w.isActiveAndEnabled && w.part == p) return w;
            return null;
        }

        /// <summary>FORK: R4-217 (r4) -- the shown text in the window reading "want" (case aside), else the first containing it.</summary>
        static TMPro.TMP_Text LabelIn(UIPartActionWindow w, string want)
        {
            TMPro.TMP_Text[] all = w.GetComponentsInChildren<TMPro.TMP_Text>(false);
            foreach (TMPro.TMP_Text t in all) if (t != null && Plain(t.text).Equals(want, StringComparison.OrdinalIgnoreCase)) return t;
            foreach (TMPro.TMP_Text t in all) if (t != null && Plain(t.text).IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            return null;
        }

        /// <summary>FORK: R4-217 (r4) -- the window's texts, each marked when hidden or when nothing above it takes a click.</summary>
        static List<string> MenuTexts(UIPartActionWindow w)
        {
            var list = new List<string>();
            foreach (TMPro.TMP_Text t in w.GetComponentsInChildren<TMPro.TMP_Text>(true))
            {
                if (t == null) continue;
                string s = Plain(t.text);
                if (s.Length == 0) continue;
                if (s.Length > 60) s = s.Substring(0, 57) + "...";
                if (!t.gameObject.activeInHierarchy) s += " [hidden]";
                else if (UnityEngine.EventSystems.ExecuteEvents.GetEventHandler<UnityEngine.EventSystems.IPointerClickHandler>(t.gameObject) == null) s += " [text]";
                if (!list.Contains(s)) list.Add(s);
                if (list.Count >= 40) break;
            }
            return list;
        }

        static string Plain(string s) => string.IsNullOrEmpty(s) ? "" : System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>", "").Replace("\n", " ").Trim();

        /// <summary>FORK: R4-217 (r4) -- see part_menu_open.</summary>
        static object PartMenuOpen(Args a)
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || UIPartActionController.Instance == null) throw new ApiException("part_menu_open works in flight.");
            if (a.Bool("close", false))
            {
                CloseMenus();
                return new JObj().Add("closed", true);
            }
            Vessel kerbal = FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.isEVA ? FlightGlobals.ActiveVessel : null;
            List<Part> parts = null;
            try { parts = Select(Scope(out string _), a.Require("part")); }
            catch (ApiException) when (kerbal != null) { }
            bool outside = parts == null;
            if (outside) parts = NearParts(kerbal, a.Require("part"));
            Part p = parts[0];
            UIPartActionController.Instance.SpawnPartActionWindow(p);
            var o = new JObj().Add("opened", p.partInfo.title).Add("craft", p.vessel != null ? p.vessel.vesselName : "");
            if (kerbal != null) o.Add("from_kerbal_m", Math.Round(Vector3d.Distance(kerbal.GetWorldPos3D(), p.transform.position), 2));
            BridgeHost.Log("part menu opened: " + p.partInfo.title + " on " + (p.vessel != null ? p.vessel.vesselName : "?") + (kerbal != null ? ", from " + kerbal.vesselName + (outside ? " (outside)" : "") : ""));
            return o.Add("next", "ksp_ui action=buttons lists the menu's buttons; ksp_ui action=click label=<text> presses one as a player's click; part_menu_open close=true closes it");
        }

        static string Loc(string s) => string.IsNullOrEmpty(s) ? "" : Localizer.Format(s);

        // ---------------------------------------------------------------- selection

        static bool InEditor => HighLogic.LoadedScene == GameScenes.EDITOR;

        /// <summary>The parts these commands act on: the vessel being flown, or the craft open in the editor.</summary>
        static List<Part> Scope(out string name)
        {
            if (InEditor)
            {
                ShipConstruct ship = EditorLogic.fetch != null ? EditorLogic.fetch.ship : null;
                if (ship == null || ship.parts.Count == 0) throw new ApiException("The editor is empty.");
                name = ship.shipName;
                return ship.parts;
            }
            Vessel v = FlightApi.Active();
            name = v.GetDisplayName();
            return v.parts;
        }

        internal static uint IdOf(Part p) => InEditor ? p.craftID : p.flightID;

        /// <summary>Resolve "all", an id, or a name/title fragment to parts.</summary>
        public static List<Part> Select(List<Part> parts, string selector)
        {
            var result = new List<Part>();
            if (string.IsNullOrEmpty(selector)) throw new ApiException("Say which part: its id from vessel_parts, part of its name, or \"all\".");
            string s = selector.Trim();
            if (s.Equals("all", StringComparison.OrdinalIgnoreCase) || s == "*") { result.AddRange(parts); return result; }
            if (uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id))
            {
                // FORK: cs40 -- F67: in flight the part's persistent id
                // is taken too, the id LMP and the save keep when a game reloads the craft and its flight ids change
                foreach (Part p in parts) if (IdOf(p) == id || (!InEditor && p.persistentId == id)) result.Add(p);
                if (result.Count > 0) return result;
            }
            foreach (Part p in parts)
                if (p.partInfo.name.Equals(s, StringComparison.OrdinalIgnoreCase) || p.partInfo.title.Equals(s, StringComparison.OrdinalIgnoreCase)) result.Add(p);
            if (result.Count > 0) return result;
            foreach (Part p in parts)
                if (p.partInfo.name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 || p.partInfo.title.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) result.Add(p);
            if (result.Count == 0) throw new ApiException("No part matches '" + selector + "'. Use vessel_parts to list them.");
            return result;
        }

        /// <summary>FORK: R4-217 (r4) -- the parts of the loaded craft near a kerbal on EVA that match, nearest first.</summary>
        static List<Part> NearParts(Vessel kerbal, string selector)
        {
            Vector3d at = kerbal.GetWorldPos3D();
            var found = new List<Part>();
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
            {
                if (o == null || o == kerbal) continue;
                try { found.AddRange(Select(o.parts, selector)); } catch (ApiException) { }
            }
            if (found.Count == 0)
                throw new ApiException("No part matches '" + selector + "' on " + kerbal.vesselName + " or on a craft near him (only craft within the game's loading range count). Use vessel_parts to list them.");
            found.Sort((x, y) => (x.transform.position - at).sqrMagnitude.CompareTo((y.transform.position - at).sqrMagnitude));
            return found;
        }

        static List<string> Kinds(Part p)
        {
            var k = new List<string>();
            foreach (PartModule m in p.Modules)
            {
                string kind = null;
                switch (m)
                {
                    case ModuleEngines _: kind = "engine"; break;
                    case ModuleDecouplerBase d: kind = d.stagingEnabled ? "decoupler" : null; break;
                    case ModuleParachute _: kind = "parachute"; break;
                    case ModuleCommand _: kind = "command"; break;
                    case ModuleDeployableSolarPanel _: kind = "solar_panel"; break;
                    case ModuleDeployableAntenna _: kind = "antenna"; break;
                    case ModuleDeployableRadiator _: kind = "radiator"; break;
                    case ModuleDataTransmitter _: kind = "antenna"; break;
                    case ModuleScienceExperiment _: kind = "experiment"; break;
                    case ModuleDockingNode _: kind = "docking_port"; break;
                    case ModuleWheelBase wb: kind = wb.wheelType == WheelType.LEG ? "landing_leg" : "wheel"; break;
                    case ModuleRCS _: kind = "rcs"; break;
                    case ModuleReactionWheel _: kind = "reaction_wheel"; break;
                    case ModuleProceduralFairing _: kind = "fairing"; break;
                    case ModuleLight _: kind = "light"; break;
                    case ModuleControlSurface _: kind = "control_surface"; break;
                    case ModuleResourceHarvester _: kind = "drill"; break;
                    case ModuleResourceConverter _: kind = "converter"; break;
                    case LaunchClamp _: kind = "launch_clamp"; break;
                    case ModuleCargoBay _: kind = "cargo_bay"; break;
                    case ModuleAblator _: kind = "heat_shield"; break;
                }
                if (kind != null && !k.Contains(kind)) k.Add(kind);
            }
            if (p is CompoundPart) k.Add(p.partInfo.name == "fuelLine" ? "fuel_line" : "strut");
            if (p.Resources.Count > 0 && k.Count == 0) k.Add("tank");
            return k;
        }

        static JObj Describe(Part p)
        {
            var o = new JObj();
            o.Add("id", IdOf(p));
            o.Add("title", p.partInfo.title);
            List<string> kinds = Kinds(p);
            if (kinds.Count > 0) o.Add("kind", string.Join(",", kinds.ToArray()));
            if (p.inverseStage >= 0 && (p.hasStagingIcon || (p.stackIcon != null && p.stackIcon.StageIcon != null)))
            {
                o.Add("stage", p.inverseStage);
                // FORK: R4-148 (r4) -- in flight, a stage already fired: the game moves a fired stage's icons into the group of its highest
                // stage and numbers the stack again, so a fired part's stage number changes (a jettisoned fairing's base read "stage 0" in a
                // test, and was taken for one never fired); the stages fired are the current stage and those above it
                if (!InEditor && p.vessel != null && p.inverseStage >= p.vessel.currentStage) o.Add("stage_fired", true);
            }

            var state = new List<string>();
            foreach (PartModule m in p.Modules)
            {
                switch (m)
                {
                    case ModuleEngines e:
                        state.Add(!e.EngineIgnited ? "engine off" : e.flameout ? "FLAMED OUT" : "running " + Math.Round(e.finalThrust, 1) + " kN");
                        if (e.thrustPercentage < 99.5f) state.Add("thrust limit " + Math.Round(e.thrustPercentage) + "%");
                        break;
                    case ModuleParachute chute:
                        state.Add("chute " + chute.deploymentState.ToString().ToLowerInvariant() + (chute.deploymentState == ModuleParachute.deploymentStates.STOWED ? " (deploy now would be " + chute.deploymentSafeState.ToString().ToLowerInvariant() + ")" : ""));
                        break;
                    case ModuleDeployablePart dp:
                        state.Add(dp.deployState.ToString().ToLowerInvariant());
                        break;
                    case ModuleDecouplerBase d:
                        if (d.isDecoupled) state.Add("decoupled");
                        break;
                    // FORK: R4-148 (r4) -- a fairing's panels: a stock procedural fairing throws them off (they are not parts) and keeps its base
                    case ModuleProceduralFairing f:
                        if (!InEditor) state.Add(PartChanges.Look(f) == PartChanges.NoPanels ? "fairing panels gone (jettisoned, or none made; the base part stays)" : "fairing panels on");
                        break;
                    case ModuleScienceExperiment exp:
                        state.Add(exp.GetScienceCount() > 0 ? "has data" : exp.Deployed ? "used" : "ready");
                        break;
                    case ModuleDockingNode dn:
                        if (dn.fsm != null && dn.fsm.Started) state.Add(dn.fsm.currentStateName);
                        break;
                    case ModuleWheels.ModuleWheelDeployment wd:
                        state.Add(wd.stateDisplayString);
                        break;
                }
            }
            if (p is CompoundPart link)
            {
                // Struts and fuel lines: say what the far end is fixed to, or that it is hanging loose.
                state.Add(link.target != null ? "connects '" + (p.parent != null ? p.parent.partInfo.title : "?") + "' to '" + link.target.partInfo.title + "'" : "NOT CONNECTED (" + link.attachState + ")");
            }
            if (state.Count > 0) o.Add("state", string.Join("; ", state.ToArray()));
            // FORK: R4-225 (r4) -- where on the craft: which of six alike legs is gone shows as the angle missing
            object where = PartPlace.Json(p);
            if (where != null) o.Add("where", where);
            if (p.Resources.Count > 0)
            {
                var res = new JObj();
                foreach (PartResource r in p.Resources) res.Add(r.resourceName, Math.Round(r.amount, 1) + "/" + Math.Round(r.maxAmount, 1));
                o.Add("resources", res);
            }
            if (p.protoModuleCrew != null && p.protoModuleCrew.Count > 0)
            {
                var crew = new List<object>();
                foreach (ProtoCrewMember k in p.protoModuleCrew) crew.Add(k.name);
                o.Add("crew", crew);
            }
            if (p.temperature > p.maxTemp * 0.75) o.Add("hot", Math.Round(p.temperature) + " K of " + Math.Round(p.maxTemp) + " K max");
            return o;
        }

        static object VesselParts(Args a)
        {
            List<Part> all = Scope(out string scopeName);
            string search = a.Str("search");
            string kind = a.Str("kind");
            int limit = Math.Max(1, Math.Min(400, a.Int("limit", 120)));
            var list = new List<object>();
            int matched = 0;
            foreach (Part p in all)
            {
                if (!string.IsNullOrEmpty(search) && p.partInfo.title.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 && p.partInfo.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!string.IsNullOrEmpty(kind) && !Kinds(p).Contains(kind.ToLowerInvariant())) continue;
                matched++;
                if (list.Count < limit) list.Add(Describe(p));
            }
            return new JObj().Add(InEditor ? "editor_craft" : "vessel", scopeName).Add("total_parts", all.Count).Add("matched", matched).Add("parts", list);
        }

        // ---------------------------------------------------------------- menus

        static bool Usable(BaseEvent e) => e.active && (InEditor ? e.guiActiveEditor : e.guiActive || e.guiActiveUnfocused) && !string.IsNullOrEmpty(e.guiName);

        static bool Shown(BaseField f) => (InEditor ? f.guiActiveEditor : f.guiActive) && !string.IsNullOrEmpty(f.guiName);

        static void EditorChanged()
        {
            if (!InEditor || EditorLogic.fetch == null) return;
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            EditorLogic.fetch.SetBackup();
        }

        /// <summary>
        /// FORK: R4-431 (r5) -- part_menu in flight: the game brings some of a part's readouts up to date only while the part's menu is
        /// open on the screen (measured: a Mobile Processing Lab boarded from EVA read "Not Enough Crew (0/1)" with its scientist
        /// inside until its menu was opened, then "Operational", and stayed so with the menu closed). So the menu is opened as a
        /// player's right-click does, a few frames pass, the readouts are read, and a menu that was not open before is closed again.
        /// Menus the player (or part_menu_open) had open stay open. In the editor, and with refresh=false, the fields are read as
        /// they stand.
        /// </summary>
        static System.Collections.IEnumerator PartMenuFresh(Call c)
        {
            Args a = c.Args;
            List<Part> parts = Select(Scope(out string _), a.Require("part"));
            bool refresh = a.Bool("refresh", true) && HighLogic.LoadedScene == GameScenes.FLIGHT && UIPartActionController.Instance != null;
            var result = new List<object>();
            var seen = new HashSet<string>();
            var openBefore = new List<Part>();
            var openedParts = new List<Part>();
            if (refresh)
                foreach (UIPartActionWindow w in UIPartActionController.Instance.windows)
                    if (w != null && w.part != null) openBefore.Add(w.part);
            foreach (Part p in parts)
            {
                // Symmetric copies offer the same menu; show one of each kind.
                if (!seen.Add(p.partInfo.name) && parts.Count > 1) continue;
                if (result.Count >= 8) break;
                bool fresh = false;
                if (refresh && p != null)
                {
                    if (!MenuOpen(p))
                    {
                        try { UIPartActionController.Instance.SpawnPartActionWindow(p); openedParts.Add(p); } catch (Exception) { }
                    }
                    // (the window fills, and the part's modules bring their readouts up to date, over the next frames)
                    for (int i = 0; i < MenuRefreshFrames; i++) yield return null;
                    if (p == null) continue;
                    fresh = UIPartActionController.Instance != null && MenuOpen(p);
                }
                JObj o = ReadMenu(p);
                if (refresh) o.Add("readouts_refreshed", fresh);
                result.Add(o);
            }
            // (what this command opened is closed again; a menu that was open before and that the game closed for ours is put back)
            if (openedParts.Count > 0 && UIPartActionController.Instance != null)
            {
                CloseMenus();
                if (openBefore.Count > 0) yield return null;
                if (openBefore.Count > 0)
                {
                    foreach (Part was in openBefore)
                        if (was != null && !MenuOpen(was))
                            try { UIPartActionController.Instance.SpawnPartActionWindow(was); } catch (Exception) { }
                }
            }
            c.Result = result;
        }

        /// <summary>FORK: R4-431 (r5) -- whether the part's menu is among the game's open ones (a closed menu's window is kept, hidden).</summary>
        static bool MenuOpen(Part p)
        {
            foreach (UIPartActionWindow w in UIPartActionController.Instance.windows)
                if (w != null && w.part == p) return true;
            return false;
        }

        /// <summary>
        /// FORK: R4-431 (r5) -- every open part menu closed. Measured: Deselect(true) left the menu of a part that holds crew (a lab,
        /// a pod) on the screen and closed a solar panel's; Deselect(false) closed the lab's. Both are given, the second only when
        /// a menu is still open after the first.
        /// </summary>
        static void CloseMenus()
        {
            UIPartActionController ui = UIPartActionController.Instance;
            if (ui == null) return;
            try { ui.Deselect(false); } catch (Exception) { }
            try { if (ui.windows.Count > 0) ui.Deselect(true); } catch (Exception) { }
        }

        const int MenuRefreshFrames = 5;

        static JObj ReadMenu(Part p)
        {
            {
                JObj o = Describe(p);
                var modules = new List<object>();
                foreach (PartModule m in p.Modules)
                {
                    var buttons = new List<object>();
                    foreach (BaseEvent e in m.Events) if (Usable(e)) buttons.Add(Loc(e.guiName));
                    var actions = new List<object>();
                    foreach (BaseAction act in m.Actions) if (act.active && !string.IsNullOrEmpty(act.guiName)) actions.Add(Loc(act.guiName));
                    var fields = new JObj();
                    var ranges = new JObj();      // FORK: R4-140 (r4)
                    var hidden = new List<object>();
                    foreach (BaseField f in m.Fields)
                    {
                        // FORK: R4-140 (r4) -- an axis field (KSPAxisField: a leg's friction, a wheel's traction) is listed even while the
                        // menu hides it (behind its "auto" toggle): it could be set with part_set but not read
                        bool axis = f is BaseAxisField;
                        if (!Shown(f) && !axis) continue;
                        object value = null;
                        try { value = f.GetValue(m); } catch { }
                        if (value is float fl) value = Math.Round(fl, 3);
                        else if (value is double db) value = Math.Round(db, 3);
                        else if (value != null && !(value is bool) && !(value is int)) value = Loc(value.ToString());
                        string key = (string.IsNullOrEmpty(f.guiName) ? f.name : Loc(f.guiName)) + " [" + f.name + "]";
                        fields[key] = value;
                        List<object> range = Range(f);
                        if (range != null) ranges[key] = range;
                        if (!Shown(f)) hidden.Add(key);
                    }
                    if (buttons.Count == 0 && actions.Count == 0 && fields.Count == 0) continue;
                    var mo = new JObj().Add("module", m.moduleName);
                    if (buttons.Count > 0) mo.Add("buttons", buttons);
                    if (actions.Count > 0) mo.Add("actions", actions);
                    if (fields.Count > 0) mo.Add("readouts", fields);
                    if (ranges.Count > 0) mo.Add("ranges", ranges);   // FORK: R4-140 (r4)
                    if (hidden.Count > 0) mo.Add("hidden_in_menu_now", hidden);
                    modules.Add(mo);
                }
                o.Add("menu", modules);
                return o;
            }
        }

        /// <summary>FORK: R4-140 (r4) -- a field's range: its slider's (UI_FloatRange), else an axis field's own; null when it has none.</summary>
        static List<object> Range(BaseField f)
        {
            try
            {
                UI_Control ui = InEditor ? f.uiControlEditor : f.uiControlFlight;
                if (ui is UI_FloatRange r && r.maxValue > r.minValue) return new List<object> { Math.Round(r.minValue, 3), Math.Round(r.maxValue, 3) };
                if (f is BaseAxisField ax && ax.maxValue > ax.minValue) return new List<object> { Math.Round(ax.minValue, 3), Math.Round(ax.maxValue, 3) };
            }
            catch { }
            return null;
        }

        /// <summary>FORK: R4-140 (r4) -- the field part_set names (module.field or field) on a part, as EditorApi.SetField finds it.</summary>
        static BaseField FindField(Part p, string key, out PartModule module)
        {
            module = null;
            string moduleName = null, fieldName = key;
            int dot = key.IndexOf('.');
            if (dot > 0) { moduleName = key.Substring(0, dot); fieldName = key.Substring(dot + 1); }
            foreach (PartModule m in p.Modules)
            {
                if (moduleName != null && !m.moduleName.Equals(moduleName, StringComparison.OrdinalIgnoreCase)) continue;
                BaseField f = m.Fields[fieldName];
                if (f != null) { module = m; return f; }
            }
            return null;
        }

        static bool Matches(string candidateGui, string candidateName, string want, bool exact)
        {
            string gui = Loc(candidateGui);
            if (exact) return gui.Equals(want, StringComparison.OrdinalIgnoreCase) || candidateName.Equals(want, StringComparison.OrdinalIgnoreCase);
            return gui.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 || candidateName.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // FORK: R4-149 (r4) -- a coroutine: in flight each press is checked once it has had a few frames to act, and one that changed
        // nothing is answered done: false with the likely reason. In a test a fairing's Deploy answered ok and did nothing (its panels
        // had gone at its staging; the craft had no electric charge and no control). Upstream: static object PartDo(Args a)
        static System.Collections.IEnumerator PartDo(Call c)
        {
            Args a = c.Args;
            // FORK: R4-217 (r4) -- flying a kerbal on EVA: a part the kerbal does not carry is looked for on the craft near him, whose
            // buttons the game offers from outside (guiActiveUnfocused) within each button's reach (unfocusedRange). Was: refused, so a
            // kerbal beside his craft could not press its Goo canister's or Science Jr.'s buttons as the game lets him
            Vessel kerbal = !InEditor && FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.isEVA ? FlightGlobals.ActiveVessel : null;
            List<Part> parts = null;
            try { parts = Select(Scope(out string _), a.Require("part")); }
            catch (ApiException) when (kerbal != null) { }
            bool outside = parts == null;
            if (outside) parts = NearParts(kerbal, a.Require("part"));
            string far = null;   // (the nearest button out of reach, for the refusal)
            string want = (a.Str("do") ?? a.Str("action") ?? a.Require("do")).Trim();
            string moduleFilter = a.Str("module");
            KSPActionType type = KSPActionType.Activate;
            string typeName = (a.Str("type") ?? "").ToLowerInvariant();
            if (typeName == "deactivate" || typeName == "off") type = KSPActionType.Deactivate;
            else if (typeName == "toggle") type = KSPActionType.Toggle;

            // FORK: R4-149 (r4) -- in flight, the modules that may be pressed as they are before any press (a press may reach a twin)
            bool check = !InEditor;
            var before = new Dictionary<PartModule, Seen>();
            if (check)
                foreach (Part p in parts)
                    foreach (PartModule m in p.Modules)
                        if ((string.IsNullOrEmpty(moduleFilter) || m.moduleName.Equals(moduleFilter, StringComparison.OrdinalIgnoreCase)) && Offers(m, want)) before[m] = See(m);

            // FORK: R4-217 (r4) -- the game's own screen messages showing before the presses, so that those a press puts up are told
            // (a refusal, say: the reply only saw that nothing changed, and its likely reasons spoke of the kerbal's craft)
            var shown = check ? ShownMessages() : null;
            var done = new List<string>();
            var presses = new List<Press>();  // FORK: R4-149 (r4)
            var handled = new HashSet<Part>();
            foreach (bool exact in new[] { true, false })
            {
                foreach (Part p in parts)
                {
                    // In the editor a button press already reaches the part's symmetric twins.
                    if (handled.Contains(p)) { done.Add(p.partInfo.title + ": (with its symmetric twin)"); continue; }
                    foreach (PartModule m in p.Modules)
                    {
                        if (!string.IsNullOrEmpty(moduleFilter) && !m.moduleName.Equals(moduleFilter, StringComparison.OrdinalIgnoreCase)) continue;
                        bool pressed = false;
                        foreach (BaseEvent e in m.Events)
                        {
                            if (!(outside ? e.active && e.guiActiveUnfocused && !string.IsNullOrEmpty(e.guiName) : Usable(e)) || !Matches(e.guiName, e.name, want, exact)) continue;
                            // FORK: R4-217 (r4) -- from outside, only within the button's reach
                            if (outside)
                            {
                                double d = Vector3d.Distance(kerbal.GetWorldPos3D(), p.transform.position);
                                if (d > e.unfocusedRange)
                                {
                                    if (far == null) far = p.partInfo.title + " on " + p.vessel.vesselName + " is " + Math.Round(d, 1) + " m from " + kerbal.vesselName + "; the game offers its '" + Loc(e.guiName) + "' within " + Math.Round(e.unfocusedRange, 1) + " m: move closer (ksp_eva)";
                                    continue;
                                }
                            }
                            string label = Loc(e.guiName);
                            // FORK: cs27 -- under LunaMultiplayer the press reaches the other players, as a click does
                            Multiplayer.PartButton(m, e.name);
                            e.Invoke();
                            presses.Add(new Press { Part = p, Module = m, Event = e, Text = p.partInfo.title + ": " + label, At = done.Count, By = outside ? kerbal : null });  // FORK: R4-149 (r4)
                            done.Add(p.partInfo.title + ": " + label);
                            if (InEditor) foreach (Part twin in p.symmetryCounterparts) handled.Add(twin);
                            pressed = true;
                            break;
                        }
                        if (pressed) break;
                        if (outside) continue;   // FORK: R4-217 (r4) -- another craft's actions are its own action groups: not from outside
                        foreach (BaseAction act in m.Actions)
                        {
                            if (!act.active || !Matches(act.guiName, act.name, want, exact)) continue;
                            act.Invoke(new KSPActionParam(KSPActionGroup.None, type));
                            presses.Add(new Press { Part = p, Module = m, Action = act, Text = p.partInfo.title + ": " + Loc(act.guiName), At = done.Count });  // FORK: R4-149 (r4)
                            done.Add(p.partInfo.title + ": " + Loc(act.guiName));
                            pressed = true;
                            break;
                        }
                        if (pressed) break;
                    }
                }
                if (done.Count > 0) break;
            }
            if (done.Count == 0 && far != null) throw new ApiException(far + ". Nothing was pressed.");   // FORK: R4-217 (r4)
            if (done.Count == 0)
                throw new ApiException("None of the " + parts.Count + " selected part(s) has an available button or action matching '" + want + "'" + (outside ? " that the game offers from outside the craft" : "") + ". Use part_menu to see what each part offers right now.");
            EditorChanged();

            // FORK: R4-149 (r4) -- in flight, a few frames for the presses to act (2 physics frames and 3 drawn ones, at most 1 s of
            // real time), then each press checked against its module as it was before
            var o = new JObj();
            int changed = 0, notDone = 0, notChecked = 0;
            string why = null;
            if (check)
            {
                float startReal = Time.realtimeSinceStartup, startFixed = Time.fixedTime;
                int startFrame = Time.frameCount;
                bool waitedOut = false;
                while (Time.fixedTime - startFixed < 2 * Time.fixedDeltaTime * 0.999f || Time.frameCount - startFrame < 3)
                {
                    if (Time.realtimeSinceStartup - startReal >= 1f) { waitedOut = true; break; }
                    yield return null;
                }
                Vessel v = HighLogic.LoadedScene == GameScenes.FLIGHT ? FlightGlobals.ActiveVessel : null;
                List<string> said = NewMessages(shown);   // FORK: R4-217 (r4)
                foreach (Press x in presses)
                {
                    before.TryGetValue(x.Module, out x.Before);
                    string outcome = Outcome(x, out int kind);
                    if (kind > 0) changed++;
                    else if (kind < 0) notChecked++;
                    else
                    {
                        notDone++;
                        List<string> reasons = WhyNot(x, v);
                        if (said.Count > 0)
                        {
                            reasons.Remove("nothing changed (reason unknown)");   // FORK: R4-353 (r4) -- the game's own words are the reason
                            reasons.Insert(0, "the game said: " + string.Join(" / ", said.ToArray()));   // FORK: R4-217 (r4)
                        }
                        string likely = string.Join("; ", reasons.ToArray());
                        outcome += "; likely: " + likely;
                        if (why == null) why = likely;
                    }
                    done[x.At] = x.Text + ": " + outcome;
                }
                bool any = notDone == 0 || changed + notChecked > 0;
                o.Add("done", any);
                if (said.Count > 0) o.Add("game_said", new List<object>(said.ToArray()));   // FORK: R4-217 (r4)
                if (notDone > 0)
                {
                    o.Add(any ? "warning" : "why", any ? notDone + " of " + presses.Count + " presses changed nothing; likely: " + why : why);
                    if (v != null && !presses.TrueForAll(x => x.By != null))   // FORK: R4-217 (r4) -- (not the kerbal's, for a press from outside)
                    {
                        Charge(v, out double ec, out double ecMax);
                        o.Add("craft", new JObj().Add("control", v.CurrentControlLevel.ToString().ToLowerInvariant()).Add("controllable", v.IsControllable)
                            .Add("electric_charge", Math.Round(ec, 2) + " of " + Math.Round(ecMax, 1)));
                    }
                }
                if (notChecked > 0) o.Add("not_checked", notChecked == presses.Count ? "not checked: what this button does cannot be read from the part" : notChecked + " of " + presses.Count + " presses not checked (what they do cannot be read from the part)");
                // FORK: R4-163 (r4) -- a contract's Run Test on an engine ignites it: said, and one with no propellant to reach shut down
                // again (else it counted as a working engine, and the game's stage figures read 0 m/s until 'Shutdown Engine')
                var tested = new List<object>();
                foreach (Press x in presses)
                {
                    if (!(x.Module is ModuleTestSubject) || x.Part == null) continue;
                    foreach (PartModule m in x.Part.Modules)
                    {
                        if (!(m is ModuleEngines eng) || !eng.EngineIgnited) continue;
                        string dry = AIBridge.Pilot.Guidance.DryPropellant(eng);
                        if (dry == null) { tested.Add(x.Part.partInfo.title + ": the test lit the engine; it now counts as a working engine ('Shutdown Engine' puts it out)"); continue; }
                        BaseEvent off = eng.Events["Shutdown"];
                        if (off != null) { Multiplayer.PartButton(eng, off.name); off.Invoke(); }
                        tested.Add(x.Part.partInfo.title + ": the test lit the engine, which can reach no " + dry + (off != null ? ": shut down again, so it is not counted as a working engine" : "; shut it down ('Shutdown Engine')"));
                    }
                }
                if (tested.Count > 0) o.Add("engine_after_test", tested);
                // FORK: R4-182 (r4) -- a box's own Collect All leaves a result whose subject the box holds in its experiment, which then
                // refuses every run until reset: named here, with how to free it
                var refused = new List<object>();
                foreach (Press x in presses)
                    if (x.Module is ModuleScienceContainer box) foreach (object r in BiomeSurvey.Refused(v, box)) if (!refused.Contains(r)) refused.Add(r);
                if (refused.Count > 0) o.Add("refused_by_box", refused);
                if (waitedOut) o.Add("note", "the game ran fewer than 2 physics frames in the 1 s waited (paused?): a press may show only once it runs on");
            }
            host.Note("part action '" + want + "' on " + done.Count + " part(s)" + (notDone > 0 ? "; " + notDone + " changed nothing" : ""));
            var summary = new List<object>();
            for (int n = 0; n < done.Count && n < 12; n++) summary.Add(done[n]);
            c.Result = o.Add("parts_affected", done.Count).Add("did", summary);
        }

        // ---------------------------------------------------------------- FORK: R4-149 (r4) -- whether a press did anything

        /// <summary>A module as seen before or after a press: its state as PartChanges reads it (null for a module it does not read),
        /// the buttons it offers, and its readouts other than measures (floats move by themselves: a panel's flow, a tank's level).</summary>
        sealed class Seen
        {
            public string Look;
            public Vessel Vessel;
            public readonly List<string> Offered = new List<string>();
            public readonly List<string> Readouts = new List<string>();
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
            public readonly Dictionary<string, bool> Flags = new Dictionary<string, bool>();   // FORK: R4-353 (r4) -- on/off fields by their field name
            public bool ControlHere;   // FORK: R4-361 (r4) -- the craft is controlled from this part (its 'Control from Here')
        }

        /// <summary>One button pressed or action run: the line of the reply that says it (At), and its module as it was before.</summary>
        sealed class Press
        {
            public Part Part;
            public PartModule Module;
            public BaseEvent Event;
            public BaseAction Action;
            public string Text;
            public int At;
            public Seen Before;
            public Vessel By;   // FORK: R4-217 (r4) -- the kerbal on EVA who pressed it from outside its craft (null: pressed on the craft flown)
        }

        // ---------------------------------------------------------------- FORK: R4-217 (r4) -- the game's screen messages  (internal: R4-284 reads them too)

        internal static HashSet<ScreenMessage> ShownMessages()
        {
            var set = new HashSet<ScreenMessage>();
            try { if (ScreenMessages.Instance != null && ScreenMessages.Instance.ActiveMessages != null) foreach (ScreenMessage m in ScreenMessages.Instance.ActiveMessages) if (m != null) set.Add(m); }
            catch (Exception) { }
            return set;
        }

        /// <summary>The texts of the screen messages put up since <paramref name="before"/> was taken (rich-text tags taken out), oldest first.</summary>
        internal static List<string> NewMessages(HashSet<ScreenMessage> before)
        {
            var texts = new List<string>();
            if (before == null) return texts;
            foreach (ScreenMessage m in ShownMessages())
            {
                if (before.Contains(m) || string.IsNullOrEmpty(m.message)) continue;
                string t = System.Text.RegularExpressions.Regex.Replace(m.message, "<[^>]*>", "").Trim();
                if (t.Length > 0 && !texts.Contains(t)) texts.Add(t);
            }
            return texts;
        }

        static bool Offers(PartModule m, string want)
        {
            foreach (BaseEvent e in m.Events) if (Usable(e) && Matches(e.guiName, e.name, want, false)) return true;
            foreach (BaseAction act in m.Actions) if (act.active && Matches(act.guiName, act.name, want, false)) return true;
            return false;
        }

        static Seen See(PartModule m)
        {
            var s = new Seen { Look = PartChanges.Look(m, true), Vessel = m.part != null ? m.part.vessel : null };
            try { s.ControlHere = s.Vessel != null && s.Vessel.GetReferenceTransformPart() == m.part; } catch (Exception) { }   // FORK: R4-361 (r4)
            foreach (BaseEvent e in m.Events) if (Usable(e)) s.Offered.Add(Loc(e.guiName));
            foreach (BaseField f in m.Fields)
            {
                if (!Shown(f)) continue;
                object value;
                try { value = f.GetValue(m); } catch { continue; }
                if (value is float || value is double) continue;
                if (value is bool flag) s.Flags[f.name] = flag;   // FORK: R4-353 (r4)
                string name = Loc(f.guiName);
                s.Readouts.Add(name);
                s.Values[name] = value == null ? "" : Loc(value.ToString());
            }
            return s;
        }

        /// <summary>What a press did: kind 1 something changed, 0 nothing did, -1 not checked (a module whose state is not read, whose
        /// buttons and readouts stayed the same).</summary>
        static string Outcome(Press x, out int kind)
        {
            kind = 1;
            Part p = x.Part;
            PartModule m = x.Module;
            if (p == null || m == null || p.State == PartStates.DEAD || p.vessel == null) return "done (the part is gone)";
            if (x.Before == null) { kind = -1; return "not checked"; }
            if (x.Before.Vessel != null && p.vessel != x.Before.Vessel) return "done (the part is now on " + p.vessel.GetDisplayName() + ")";
            Seen now = See(m);
            // FORK: R4-361 (r4) -- 'Control from Here' changes the craft, not the part's own state or menu: it read 'NOT DONE: nothing
            // changed' (with a wrong 'only to a kerbal on EVA' reason) while the control point had moved, and a landing's check of the
            // nose passed right after
            if (now.ControlHere && !x.Before.ControlHere) return "done (the craft is now controlled from this part)";
            string pressedText = x.Action != null ? Loc(x.Action.guiName) : x.Event != null ? Loc(x.Event.guiName) : "";
            if (now.ControlHere && x.Before.ControlHere && pressedText.IndexOf("control from here", StringComparison.OrdinalIgnoreCase) >= 0)
                return "done (the craft was already controlled from this part)";
            if (now.Look != null && x.Before.Look != null && now.Look != x.Before.Look) return "done (" + PartChanges.Said(m, x.Before.Look, now.Look) + ")";
            string added = Missing(now.Offered, x.Before.Offered), gone = Missing(x.Before.Offered, now.Offered);
            if (added != null) return "done (its menu now offers " + added + ")";
            if (gone != null) return "done (its menu no longer offers " + gone + ")";
            if (x.Before.Look == null)
            {
                foreach (string name in now.Readouts)
                    if (x.Before.Values.TryGetValue(name, out string was) && was != now.Values[name]) return "done (" + name + ": " + was + " -> " + now.Values[name] + ")";
                // FORK: R4-353 (r4) -- a robotic part's lock switch that left its flag as it was: 'not checked' read as success
                // (six hinges locked on the pad: one line 'Locked: False -> True', five 'not checked', three of them still unlocked: the
                // game refused, 'Cannot Lock Robotic part, Servo is moving')
                string pressed = x.Action != null ? Loc(x.Action.guiName) : x.Event != null ? Loc(x.Event.guiName) : null;
                string robotic = RoboticSwitch(m, pressed, x.Before, out bool wanted, out bool already);
                if (robotic != null)
                {
                    if (already) return "done (" + robotic + " was already " + wanted + ")";
                    kind = 0;
                    // FORK: R4-355 (r4) -- the advice no longer said 'build it locked': a servo built locked stayed at its built angle (0)
                    // FORK: R4-375 (r4) -- now ksp_build poses every servo at its target (locked or not), so building it locked holds it there
                    return "NOT DONE: " + robotic + " stays " + !wanted + (wanted ? " (a servo holding a load often cannot lock until it is still: press it again once it has stopped, or lock it in orbit. ksp_build builds each servo at its target already, so a craft built with servoIsLocked true holds that pose from the launch)" : "");
                }
                kind = -1;
                return "not checked (what it does cannot be read from the part)";
            }
            kind = 0;
            return "NOT DONE: nothing changed (" + x.Before.Look + ")";
        }

        /// <summary>
        /// FORK: R4-353 (r4) -- for a robotic part (hinge, piston, rotation servo, rotor) pressed with a lock switch ("Engage Servo Lock",
        /// "Disengage Servo Lock", "Toggle Locked"): the flag it works on (servoIsLocked), the value it asks for, and whether the flag was
        /// at it already before the press; null for any other part or button. (Not the motor switches: "Disengage Motor Drive" turns
        /// servoMotorIsEngaged off only after the 1 s the check waits, so a NOT DONE there would be false.)
        /// </summary>
        static string RoboticSwitch(PartModule m, string pressed, Seen before, out bool wanted, out bool already)
        {
            wanted = false; already = false;
            if (m == null || before == null || string.IsNullOrEmpty(pressed) || !m.moduleName.StartsWith("ModuleRobotic", StringComparison.Ordinal)) return null;
            string text = pressed.ToLowerInvariant();
            string field = text.Contains("lock") ? "servoIsLocked" : null;
            if (field == null || !before.Flags.TryGetValue(field, out bool was)) return null;
            if (text.StartsWith("disengage")) wanted = false;
            else if (text.StartsWith("engage")) wanted = true;
            else if (text.StartsWith("toggle")) wanted = !was;
            else return null;
            already = was == wanted && !text.StartsWith("toggle");
            return "Locked";
        }

        static string Missing(List<string> these, List<string> from)
        {
            var miss = new List<string>();
            foreach (string s in these) if (!from.Contains(s)) miss.Add("\"" + s + "\"");
            return miss.Count == 0 ? null : string.Join(", ", miss.ToArray());
        }

        /// <summary>The likely reasons a press changed nothing: what the module's state says, how the game offers the button, the craft's
        /// control and its electric charge; or "reason unknown".</summary>
        static List<string> WhyNot(Press x, Vessel v)
        {
            var why = new List<string>();
            string was = x.Before != null ? x.Before.Look : null;
            if (x.Module is ModuleProceduralFairing && was == PartChanges.NoPanels)
                why.Add("the fairing has no panels left to throw off: they went before (at its staging, say, or none were made), and its base part stays on the craft");
            else if (x.Module is ModuleDeployablePart && was == "broken") why.Add("the part is broken");
            else if (x.Module is ModuleDeployablePart dr && was == "extended" && !dr.retractable) why.Add("the part cannot be retracted once extended");
            else if (x.Module is ModuleDecouplerBase && was == "fired") why.Add("the decoupler has already fired");
            BaseEvent e = x.Event;
            // FORK: R4-217 (r4) -- pressed from outside by a kerbal on EVA: his own craft's control and charge do not count, the kerbal does
            if (x.By != null)
            {
                ProtoCrewMember who = x.By.GetVesselCrew().Count > 0 ? x.By.GetVesselCrew()[0] : null;
                why.Add("pressed from outside by " + x.By.vesselName + (who != null ? " (" + who.trait + ", level " + who.experienceLevel + ")" : "")
                    + ": the game may ask for a particular kind of kerbal for this button (its own message, when it shows one, is given above)");
                return why;
            }
            // FORK: R4-361 (r4) -- only for a button offered from outside the craft: the game marks most buttons EVA-only by default, a
            // flag it reads only for buttons shown to a craft not flown ('Control from Here' got this reason from the craft flown)
            if (e != null && e.externalToEVAOnly && !e.guiActive && e.guiActiveUnfocused) why.Add("the game offers this button only to a kerbal on EVA beside the part");
            else if (e != null && !e.guiActive && e.guiActiveUnfocused) why.Add("the game offers this button only from outside the craft flown (a kerbal or another craft near the part)");
            if (v != null)
            {
                Charge(v, out double ec, out double ecMax);
                bool noCharge = ecMax <= 0 || ec < 0.01;
                bool noControl = v.CurrentControlLevel == Vessel.ControlLevel.NONE || !v.IsControllable;
                // (the game's menu leaves a button out on a craft it cannot command, unless the button says otherwise)
                bool menuNeedsControl = e != null ? !e.guiActiveUncommand || e.requireFullControl : x.Action != null && x.Action.requireFullControl;
                if (!FlightApi.HasControlSource(v)) why.Add("the craft has no control source (no kerbal in a command pod, no probe core)" + (menuNeedsControl ? ", and the game offers this button only on a craft it can command" : ""));
                else if (noControl) why.Add("the craft has no control (" + (noCharge ? "its probe core has no electric charge" : "no crew able to command it, no powered probe core, or no signal") + ")" + (menuNeedsControl ? ", and the game offers this button only on a craft it can command" : ""));
                if (noCharge) why.Add(ecMax <= 0 ? "the craft holds no electric charge (no battery)" : "no electric charge on the craft (" + Math.Round(ec, 2) + " of " + Math.Round(ecMax, 1) + ")");
            }
            if (why.Count == 0) why.Add("nothing changed (reason unknown)");
            return why;
        }

        static void Charge(Vessel v, out double ec, out double max)
        {
            ec = 0; max = 0;
            foreach (Part p in v.parts)
                foreach (PartResource r in p.Resources)
                    if (r.resourceName == "ElectricCharge") { ec += r.amount; max += r.maxAmount; }
        }

        static object PartSet(Args a)
        {
            List<Part> parts = Select(Scope(out string _), a.Require("part"));
            string field = a.Require("field");
            object value = a.Raw("value");
            if (value == null) throw new ApiException("Give 'value'.");
            // FORK: R4-140 (r4) -- a number kept inside the field's range (the menu's slider, or an axis field's own), said when moved
            // FORK: R4-359 (r4) -- each part's own range: one field name can live on parts with different ranges (part=all over hinges
            // and docking ports kept a hinge's 88 to the port's 15, the first part's range)
            double asked = 0.0;
            bool numeric = !(value is bool) && double.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out asked);
            List<object> range = null;
            var clamped = new List<string>();
            int changed = 0;
            // FORK: R4-359 (r4) -- which kinds of part took the value: one field name can live on parts that use it for different
            // things (part=all set a hinge angle and the docking ports' alignment angle together, and the reply only said the count)
            var kinds = new List<KeyValuePair<string, int>>();
            foreach (Part p in parts)
            {
                string kind = p.partInfo != null ? p.partInfo.title : p.name;
                object v = value;
                BaseField f = FindField(p, field, out PartModule _);
                List<object> r = f != null ? Range(f) : null;
                if (r != null && range == null) range = r;
                if (r != null && numeric)
                {
                    double lo = Convert.ToDouble(r[0]), hi = Convert.ToDouble(r[1]);
                    double kept = Math.Max(lo, Math.Min(hi, asked));
                    if (kept != asked)
                    {
                        v = kept;
                        string note = kind + ": asked " + asked + ", kept to the range " + lo + " to " + hi;
                        if (!clamped.Contains(note)) clamped.Add(note);
                    }
                }
                if (!EditorApi.SetField(p, field, v)) continue;
                changed++;
                int at = kinds.FindIndex(k => k.Key == kind);
                if (at < 0) kinds.Add(new KeyValuePair<string, int>(kind, 1)); else kinds[at] = new KeyValuePair<string, int>(kind, kinds[at].Value + 1);
            }
            string clampedNote = clamped.Count == 0 ? null
                : kinds.Count <= 1 ? clamped[0].Substring(clamped[0].IndexOf(": ", StringComparison.Ordinal) + 2)
                : string.Join("; ", clamped.ToArray());
            if (changed == 0) throw new ApiException("No selected part has a field named '" + field + "'. Field names appear in [brackets] in part_menu readouts.");
            EditorChanged();
            host.Note("set " + field + " = " + value + " on " + changed + " part(s)");
            var reply = new JObj().Add("parts_changed", changed);
            var byKind = new JObj();
            foreach (KeyValuePair<string, int> k in kinds) byKind.Add(k.Key, k.Value);
            reply.Add("changed_by_kind", byKind);
            if (kinds.Count > 1)
                reply.Add("warning", "'" + field + "' was set on " + kinds.Count + " kinds of part: "
                    + string.Join(", ", kinds.ConvertAll(k => k.Value + " x " + k.Key).ToArray())
                    + ". One field name can mean different things on different parts; if you meant one kind, set it back on the others and name the part (part=\"<its name>\") next time.");
            // FORK: R4-140 (r4) -- the value as the part now holds it (read back from the first part that has the field)
            // FORK: R4-359 (r4) -- and, when parts of more than one kind took it, as the first part of each kind holds it, with its range
            var nowByKind = new JObj();
            var seen = new List<string>();
            bool first = true;
            foreach (Part p in parts)
            {
                BaseField f = FindField(p, field, out PartModule m);
                if (f == null) continue;
                string kind = p.partInfo != null ? p.partInfo.title : p.name;
                if (seen.Contains(kind)) continue;
                seen.Add(kind);
                object now = null;
                try { now = f.GetValue(m); } catch { }
                if (now is float fl) now = Math.Round(fl, 3); else if (now is double db) now = Math.Round(db, 3); else if (now != null && !(now is bool) && !(now is int)) now = now.ToString();
                if (first) reply.Add("value_now", now);
                first = false;
                List<object> r = Range(f);
                nowByKind.Add(kind, r != null ? (object)new JObj().Add("value_now", now).Add("range", r) : now);
            }
            if (kinds.Count > 1) reply.Add("value_now_by_kind", nowByKind);
            if (range != null) reply.Add("range", range);
            if (clampedNote != null) reply.Add("note", clampedNote);
            return reply;
        }
    }
}
