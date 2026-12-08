using System;
using System.IO;
using System.Reflection;

namespace AIBridge.Api
{
    // FORK: cs62 -- CustomCodeDoc/change-sets/cs62-screen-windows.md (the whole file; upstream: no such command)
    /// <summary>
    /// Clean views: hide or show the game's whole interface (the game's own F2), the AI Bridge panel and
    /// LunaMultiplayer's window, from an AI. LunaMultiplayer does not follow F2, so putting the interface away
    /// puts its window away too, and bringing the interface back brings it back. A player (or a bot) can ask for
    /// LunaMultiplayer's window to start hidden: PluginData/lmp_window.txt holding "hidden" (remember=true writes it).
    /// </summary>
    public static class WindowsApi
    {
        const string StartFile = "lmp_window.txt";
        const BindingFlags StaticPublic = BindingFlags.Public | BindingFlags.Static;
        static bool lmpPutAwayWithInterface;   // the interface hide also hid LMP's window: the interface show brings it back
        static bool startApplied;              // the start-hidden setting is applied once per connection

        public static void Register(BridgeHost h)
        {
            Rpc.Sync("ui_windows", "Hide or show what is on the screen, for clean views and pictures. params: {interface: hide|show (the game's whole interface, as the game's F2; LunaMultiplayer's window goes with it), panel: hide|show|minimize|expand (the AI Bridge panel; hidden stays hidden in later runs), lmp: hide|show (LunaMultiplayer's window), remember: bool (with lmp: start every later run with LunaMultiplayer's window that way)}. With no params, reports what is shown.", Windows).AlwaysAllowed = true;
        }

        static object Windows(Args a)
        {
            BridgeHost host = BridgeHost.Instance;
            string iface = Word(a, "interface", "hide", "show");
            string panel = Word(a, "panel", "hide", "show", "minimize", "expand");
            string lmp = Word(a, "lmp", "hide", "show");
            if (lmp != null && LmpShown() == null) throw new ApiException("LunaMultiplayer is not loaded in this game: there is no window of it to " + lmp + ".");

            if (iface == "hide" && !BridgeHost.InterfaceIsHidden)
            {
                if (LmpShown() == true) { SetLmpShown(false); lmpPutAwayWithInterface = true; }
                GameEvents.onHideUI.Fire();
            }
            else if (iface == "show" && BridgeHost.InterfaceIsHidden)
            {
                GameEvents.onShowUI.Fire();
                if (lmpPutAwayWithInterface) { SetLmpShown(true); lmpPutAwayWithInterface = false; }
            }

            if (host != null && panel != null)
            {
                if (panel == "hide") host.ShowPanel(false);
                else if (panel == "show") host.ShowPanel(true);
                else host.SetCollapsed(panel == "minimize");
            }

            if (lmp != null)
            {
                SetLmpShown(lmp == "show");
                lmpPutAwayWithInterface = false;
                if (a.Bool("remember", false))
                {
                    try { File.WriteAllText(BridgeHost.DataDir + StartFile, lmp == "show" ? "shown" : "hidden"); }
                    catch (Exception ex) { throw new ApiException("LunaMultiplayer's window is " + (lmp == "show" ? "shown" : "hidden") + " now, but the setting for later runs could not be written: " + ex.Message); }
                }
            }
            return Describe();
        }

        static JObj Describe()
        {
            BridgeHost host = BridgeHost.Instance;
            bool? lmp = LmpShown();
            return new JObj()
                .Add("interface", BridgeHost.InterfaceIsHidden ? "hidden" : "shown")
                .Add("panel", host == null ? "unknown" : !host.PanelShown ? "hidden" : host.Collapsed ? "minimized" : "shown")
                .Add("lmp_window", lmp == null ? "no LunaMultiplayer" : lmp.Value ? "shown" : "hidden")
                .Add("lmp_window_at_start", StartsHidden() ? "hidden" : "shown")
                .AddIf(lmp == false && BridgeHost.InterfaceIsHidden && lmpPutAwayWithInterface, "note", "LunaMultiplayer's window comes back when the interface does.");
        }

        static string Word(Args a, string key, params string[] allowed)
        {
            string v = a.Str(key);
            if (string.IsNullOrEmpty(v)) return null;
            v = v.Trim().ToLowerInvariant();
            if (Array.IndexOf(allowed, v) < 0) throw new ApiException(key + " takes " + string.Join(", ", allowed) + "; not '" + v + "'.");
            return v;
        }

        /// <summary>Each scene: once connected, a game set to start with LunaMultiplayer's window hidden puts it away (once per connection).</summary>
        /// (Called from SceneWatch's scene-loaded listener: hooking the game event here at start-up failed.)
        internal static void SceneReady(GameScenes scene)
        {
            try
            {
                if (scene == GameScenes.MAINMENU || !Multiplayer.Connected) { startApplied = false; return; }
                if (startApplied || scene < GameScenes.SPACECENTER) return;
                startApplied = true;
                if (StartsHidden() && LmpShown() == true) SetLmpShown(false);
            }
            catch (Exception ex) { BridgeHost.LogWarn("ui_windows: " + ex.Message); }
        }

        static bool StartsHidden()
        {
            try { return File.Exists(BridgeHost.DataDir + StartFile) && File.ReadAllText(BridgeHost.DataDir + StartFile).Trim() == "hidden"; }
            catch (Exception) { return false; }
        }

        /// <summary>LunaMultiplayer's main window: shown while its static MainSystem.ToolbarShowGui is true (its toolbar button flips it). Null without LMP.</summary>
        static PropertyInfo ShowGui()
        {
            Assembly lmp = Multiplayer.LmpAssembly;
            Type main = lmp != null ? lmp.GetType("LmpClient.MainSystem") : null;
            return main != null ? main.GetProperty("ToolbarShowGui", StaticPublic) : null;
        }

        static bool? LmpShown()
        {
            try { PropertyInfo p = ShowGui(); return p != null ? (bool?)(bool)p.GetValue(null, null) : null; }
            catch (Exception) { return null; }
        }

        static void SetLmpShown(bool shown)
        {
            PropertyInfo p = ShowGui();
            if (p != null) p.SetValue(null, shown, null);
        }
    }
}
