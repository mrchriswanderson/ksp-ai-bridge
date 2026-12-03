//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Core/SaveData.cs
// Version: 1.0.0
// Changed: 2026-12-02 10:06:19 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The bridge's data kept with a game: KSP/saves/<save>/AIBridge/, beside the game's own
//   persistent.sfs, so each game keeps its own and the data goes with it (the owner: "Note for
//   the data storage we want in the saved data area"). Realtime AI's switch and log (cs15:
//   "This is off by default, but turned on for the game") and the flight recorder (cs17).
//   What the game does with the folder (read in its code, KSP 1.12.5): quicksaves,
//   quickloads and reverts never touch it; deleting the game in the Load Game dialog deletes
//   it with the save; the Load Game list ignores it. Nothing of the bridge's settings file
//   (PluginData/bridge.json) or its token is ever written here.
//   FORK: cs15 -- CustomCodeDoc/change-sets/cs15-realtime-ai.md (Realtime AI's switch and log)
//   FORK: cs17 -- CustomCodeDoc/change-sets/cs17-flight-recorder-and-stats.md (the flight recorder's missions)
//-------------------------------------------------------------------------------------/
using System;
using System.IO;

namespace AIBridge
{
    /// <summary>The bridge's folder in the loaded game's save: KSP/saves/&lt;save&gt;/AIBridge/.</summary>
    public static class SaveData
    {
        /// <summary>The loaded game's save folder's name, or null when no game is loaded (the main menu).</summary>
        public static string Save => HighLogic.CurrentGame != null && !string.IsNullOrEmpty(HighLogic.SaveFolder) ? HighLogic.SaveFolder : null;

        /// <summary>The folder, ending in "/", made when first asked for; null when no game is loaded or it cannot be made.</summary>
        public static string Dir
        {
            get
            {
                string save = Save;
                if (save == null) return null;
                string dir = KSPUtil.ApplicationRootPath + "saves/" + save + "/AIBridge/";
                try { Directory.CreateDirectory(dir); return dir; }
                catch (Exception ex) { BridgeHost.LogWarn("save data: " + ex.Message); return null; }
            }
        }

        /// <summary>A path inside the folder as the bridge tells it: from the game's own folder, "saves/&lt;save&gt;/AIBridge/...".</summary>
        public static string Shown(string path)
        {
            string root = KSPUtil.ApplicationRootPath;
            return path != null && path.StartsWith(root, StringComparison.Ordinal) ? path.Substring(root.Length) : path;
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change sets cs15 and cs17 (the owner: "This is off by
//                     default, but turned on for the game"; "we want in the saved data area").
//-------------------------------------------------------------------------------------/
