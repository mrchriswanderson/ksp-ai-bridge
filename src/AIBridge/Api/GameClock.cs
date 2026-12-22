//=====================================================================================\
// Project: KSP AI Bridge (fork)
//    Repo: ksp-ai-bridge
//    File: src/AIBridge/Api/GameClock.cs
// Version: 1.0.0
// Changed: 2026-12-08 03:13:16 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   R4-38 (r4): how fast the game's clock runs against real time. KSP moves game time on by
//   at most PHYSICS_FRAME_DT_LIMIT (settings.cfg, stock 0.04 s) a frame, so below 25 fps
//   game time falls behind real time: at 15 fps, 0.6 game seconds a real second. In
//   multiplayer LunaMultiplayer then steps the clock forward every few seconds to catch up
//   (the jumps Multiplayer.WatchClock reports), and the craft is off its physics for each.
//   Measured each frame in flight, at the Space Center and in the Tracking Station (the
//   editors stop the clock), over 10 real seconds, leaving out time warp (and half a
//   second after it), a paused game, the AI's own pause or slow motion, AI Freeze, frames
//   over a second (a load), and the clock's jumps (2 s or more: a sync, a quickload).
//   LunaMultiplayer's own clock skew (0.85 to 1.2) is counted: it is part of how fast the
//   game runs. ksp_status gives the last reading ("clock"); 30 s below 0.95 is a flight
//   event (it ends a ksp_wait, like any event), once, and a panel line; back at 0.98 or
//   more is a panel line.
//-------------------------------------------------------------------------------------/
using System;
using AIBridge.Pilot;
using UnityEngine;

namespace AIBridge.Api
{
    public static class GameClock
    {
        const double WindowS = 10;       // real seconds a reading covers
        const double SlowBelow = 0.95;   // a reading below this is slow
        const double BackAt = 0.98;      // and this or more is real time again
        const int SlowReadings = 3;      // readings in a row before it is told (30 s)

        static double lastUT = double.NaN;
        static float lastReal, warpSettledAt, readAt, slowSince;
        static double sumUT, sumReal;
        static int frames, slowRun;
        static double rate = double.NaN, fps = double.NaN;
        static bool toldSlow, warned;
        static GameScenes lastScene = GameScenes.LOADING;

        /// <summary>Each frame (BridgeHost.Update).</summary>
        public static void Tick()
        {
            try { Watch(); }
            catch (Exception ex) { if (!warned) { warned = true; BridgeHost.LogWarn("game clock watch: " + ex); } }
        }

        static void Watch()
        {
            float real = Time.realtimeSinceStartup;
            GameScenes scene = HighLogic.LoadedScene;
            if (scene != lastScene) { lastScene = scene; Restart(); }   // (a scene load is not a slow clock)
            bool measured = scene == GameScenes.FLIGHT || scene == GameScenes.SPACECENTER || scene == GameScenes.TRACKSTATION;
            if (!measured || Planetarium.fetch == null || !SceneWatch.Ready) { lastUT = double.NaN; return; }
            double ut = Planetarium.GetUniversalTime();
            if (TimeWarp.fetch != null && TimeWarp.CurrentRate > 1.01f) warpSettledAt = real + 0.5f;
            double was = lastUT, dUT = ut - lastUT, dReal = real - lastReal;
            lastUT = ut;
            lastReal = real;
            if (double.IsNaN(was) || real < warpSettledAt) return;
            if (Time.timeScale < 0.01f || RealtimeAi.Holding || RealtimeAi.Slow < 0.999f) return;
            if (dReal <= 0 || dReal > 1.0 || Math.Abs(dUT - dReal) >= 2.0) return;
            sumUT += dUT;
            sumReal += dReal;
            frames++;
            if (sumReal < WindowS) return;
            rate = sumUT / sumReal;
            fps = frames / sumReal;
            readAt = real;
            sumUT = sumReal = 0;
            frames = 0;
            Judge(real);
        }

        static void Restart()
        {
            lastUT = double.NaN;
            sumUT = sumReal = 0;
            frames = 0;
        }

        static void Judge(float real)
        {
            if (rate < SlowBelow) { if (slowRun++ == 0) slowSince = real - (float)WindowS; }
            else if (rate >= BackAt) slowRun = 0;   // (between the two: neither slow nor back yet)
            if (!toldSlow && slowRun >= SlowReadings)
            {
                toldSlow = true;
                string line = "the game's clock runs slow: " + Words() + " for " + Math.Round(real - slowSince) + " s. KSP moves game time on by at most "
                              + Limit() + " s a frame, so below " + Math.Round(1.0 / GameSettings.PHYSICS_FRAME_DT_LIMIT) + " fps it falls behind real time"
                              + (Multiplayer.Connected ? " and LunaMultiplayer steps the clock forward to catch up (the craft is off its physics for each step)" : "")
                              + ". Real-time waits and timeouts cover less game time; a burn or event planned by game time comes later in real time";
                Autopilot.I?.Log.Add(line);
                BridgeHost.Instance?.Note("clock: " + line);
            }
            else if (toldSlow && slowRun == 0)
            {
                toldSlow = false;
                BridgeHost.Instance?.Note("clock: the game's clock keeps real time again (" + Words() + ")");
            }
        }

        static string Words() => Math.Round(rate, 2) + " game s per real s at " + Math.Round(fps, 1) + " fps";
        static double Limit() => Math.Round(GameSettings.PHYSICS_FRAME_DT_LIMIT, 3);

        /// <summary>For ksp_status: the last reading, the frame cap and the physics limit.</summary>
        public static JObj Status()
        {
            var o = new JObj();
            float real = Time.realtimeSinceStartup;
            if (!double.IsNaN(rate) && real - readAt < 60)
            {
                o.Add("game_time_rate", Math.Round(rate, 2)).Add("fps", Math.Round(fps, 1));
                if (real - readAt > 15) o.Add("measured_s_ago", Math.Round(real - readAt));
                if (toldSlow) o.Add("slow", "below " + SlowBelow + " for " + Math.Round(real - slowSince) + " s: the game cannot keep real time at this frame rate");
            }
            o.Add("frame_cap", GameSettings.FRAMERATE_LIMIT).Add("physics_frame_dt_limit", Limit());
            return o;
        }
    }
}
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-08 - 1.0.0: R4-38, the game-time rate in ksp_status and a flight event when it
//                     stays below 0.95 for 30 s.
//-------------------------------------------------------------------------------------/
