//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Core/BuildInfo.cs
// Version: 1.9.0
// Changed: 2026-12-14 05:13:43 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The fork's version, shown small at the left of the panel's title bar ("v0.11.1"), and
//   when this build was made, small at its right ("build 26-12-02 11:34"). Upstream's own number
//   stays BridgeHost.Version, untouched, and is what status reports as
//   mod_version; status reports this build's time too, as bridge_build.
//   A development build is named after the time it was built (AIBridge.Core.<stamp>);
//   an installed release build is dated by its file.
//   FORK: cs06
//-------------------------------------------------------------------------------------/
using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

namespace AIBridge
{
    /// <summary>The fork's version and this build's time.</summary>
    public static class BuildInfo
    {
        /// <summary>
        /// The fork's version, 0.Y.n: Y is upstream's minor, n goes up each time a change set (or a group) has been tried in
        /// the game and checked in, and starts again when an upstream release with a new minor is merged
        /// (2026-12-02). Upstream's own number is BridgeHost.Version.
        /// </summary>
        public const string Version = "0.11.1";

        /// <summary>
        /// The project's release, "r1", "r2" ...: the same tag in this repository and the LunaMultiplayer fork, shown beside
        /// the version ("v0.11.1 r1"), in the start line and as ksp_status's bridge_release.
        /// </summary>
        public const string Release = "r4";

        /// <summary>"v0.11.1 r1": the fork's version and the release.</summary>
        public static string Label => "v" + Version + " " + Release;

        static bool looked;
        static string built, stamp;

        /// <summary>When this build was made, "yy-MM-dd HH:mm" in this computer's time; null when it cannot be told.</summary>
        public static string Built { get { Look(); return built; } }

        /// <summary>
        /// The same time as "yyyyMMddHHmmss", as a development build is named (AIBridge.Core.&lt;stamp&gt;.bin): ksp_status's
        /// bridge_build, so a session can tell which build the game loaded. Null when it cannot be told.
        /// </summary>
        public static string Stamp { get { Look(); return stamp; } }

        // FORK: R4-318 (r4) -- the git commit build.sh stamps into the DLL
        static bool committed;
        static string commit;

        /// <summary>
        /// The git commit this build was made from, as build.sh stamps it: "c451ff7", "c451ff7+changes" when built from source files
        /// that differ from it, "unknown" when not built from a git checkout; null for a build made without the stamp.
        /// </summary>
        public static string Commit
        {
            get
            {
                if (committed) return commit;
                committed = true;
                try
                {
                    foreach (object attribute in typeof(BuildInfo).Assembly.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false))
                        if (attribute is AssemblyMetadataAttribute meta && meta.Key == "commit") commit = meta.Value;
                }
                catch (Exception ex) { BridgeHost.LogWarn("build commit: " + ex.Message); }
                return commit;
            }
        }

        // FORK: R4-1 (r4) -- the build's bytes, not its file time: a copy keeps the hash and changes the time
        static bool hashed;
        static string sha256;

        /// <summary>
        /// The first 12 hex digits of the SHA-256 of the dll the game loaded (ksp_status's bridge_sha256): the same
        /// build in two games shows the same value however the file was copied. Null for a build loaded from memory.
        /// </summary>
        public static string Sha256
        {
            get
            {
                if (hashed) return sha256;
                hashed = true;
                try
                {
                    string file = typeof(BuildInfo).Assembly.Location;
                    if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    using (FileStream stream = File.OpenRead(file))
                        sha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").Substring(0, 12).ToLowerInvariant();
                }
                catch (Exception ex) { BridgeHost.LogWarn("build hash: " + ex.Message); }
                return sha256;
            }
        }

        static void Look()
        {
            if (looked) return;
            looked = true;
            try
            {
                Assembly assembly = typeof(BuildInfo).Assembly;
                Match named = Regex.Match(assembly.GetName().Name ?? "", @"(\d{14})$");
                DateTime at;
                if (named.Success && DateTime.TryParseExact(named.Groups[1].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) { }
                else if (!string.IsNullOrEmpty(assembly.Location) && File.Exists(assembly.Location)) at = File.GetLastWriteTime(assembly.Location);
                else return;
                built = at.ToString("yy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                stamp = at.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            }
            catch (Exception ex) { BridgeHost.LogWarn("build time: " + ex.Message); }
        }

        static GUIStyle leftStyle, rightStyle;

        /// <summary>
        /// The panel's title bar, either side of its title: the fork's version on the left, when this build was made on the
        /// right, both small and grey, clear of the resizing corners. The build's time is left out when the panel is too
        /// narrow for it beside the title.
        /// </summary>
        public static void DrawTitleBar(float panelWidth, GUIStyle label)
        {
            if (Event.current.type != EventType.Repaint || label == null) return;
            if (leftStyle == null)
            {
                leftStyle = new GUIStyle(label) { alignment = TextAnchor.MiddleLeft, wordWrap = false, richText = true, fontSize = 0 };
                rightStyle = new GUIStyle(leftStyle) { alignment = TextAnchor.MiddleRight };
            }
            leftStyle.font = rightStyle.font = label.font;
            float bar = Mathf.Max(16f, GUI.skin.window.padding.top);
            GUI.Label(new Rect(20f, 0f, 100f, bar), "<size=10><color=#a8a8a8>" + Label + "</color></size>", leftStyle);
            if (Built != null && panelWidth >= 320f)
                GUI.Label(new Rect(panelWidth - 170f, 0f, 150f, bar), "<size=10><color=#a8a8a8>build " + Built + "</color></size>", rightStyle);
        }
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-02 - 1.0.0: First version, change set cs06: "AI Bridge v0.11.0" in the title bar
//                     and "build 26-12-02 11:34" in the footer.
// 2026-12-02 - 1.1.0: The version small and grey at the right of the title bar, the title
//                     upstream's "AI Bridge" again.
// 2026-12-02 - 1.2.0: The version at the left of the title bar, the build's time at its right
//                     in the same size, out of the footer.
// 2026-12-02 - 1.2.1: The fork's version 0.11.1: cs05 to cs07 tried in the game and checked
//                     in.
// 2026-12-04 - 1.3.0: Stamp, the build's time as its file is named, for ksp_status's
//                     bridge_build (a tester's request; for the build after cs32).
// 2026-12-06 - 1.4.0: Release ("r1") and Label ("v0.11.1 r1"), in the title bar, the start
//                     line and ksp_status, so that each of the fork's releases is seen clearly.
// 2026-12-06 - 1.5.0: Release "r2-pre" while r2 is being built and tested.
// 2026-12-07 - 1.6.0: Release "r3-pre": the bridge's r3 changes (cs51, cs52, cs17 1.4.0) are in (N16).
// 2026-12-08 - 1.7.0: Release "r4-pre": branch r4 begun from r3.
// 2026-12-22 - 1.8.0: Release "r4".
// 2026-12-08 - 1.8.0: Sha256, the loaded dll's hash for ksp_status's bridge_sha256 (R4-1: a copied file has a
//                     new time and the same bytes).
// 2026-12-14 - 1.9.0: Commit, the git commit build.sh stamps into the DLL, for the start line and ksp_status's
//                     bridge_commit (R4-318: the version check after every restart).
//-------------------------------------------------------------------------------------/
