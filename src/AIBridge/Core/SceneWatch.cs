using System.Collections;
using UnityEngine;

namespace AIBridge
{
    /// <summary>Tracks scene transitions so multi-step requests can wait for the game to be usable again.</summary>
    public static class SceneWatch
    {
        static bool loading;
        static Listener listener;

        // KSP's GameEvents dereference the delegate's target, so handlers must be instance methods.
        sealed class Listener
        {
            public void OnLoadRequested(GameScenes scene)
            {
                loading = true;
                // The end-of-flight summary survives a revert or scene change started from code and would
                // sit on top of the next flight, still announcing the old crash.
                try { if (KSP.UI.Dialogs.FlightResultsDialog.isDisplaying) KSP.UI.Dialogs.FlightResultsDialog.Close(); } catch { }
            }
            public void OnLoaded(GameScenes scene)
            {
                loading = false;
                // FORK: cs62 -- LMP's window hidden at start where asked
                try { AIBridge.Api.WindowsApi.SceneReady(scene); } catch { }
            }
        }

        public static void Hook()
        {
            if (listener != null) return;
            listener = new Listener();
            GameEvents.onGameSceneLoadRequested.Add(listener.OnLoadRequested);
            GameEvents.onLevelWasLoadedGUIReady.Add(listener.OnLoaded);
        }

        public static void Unhook()
        {
            if (listener == null) return;
            GameEvents.onGameSceneLoadRequested.Remove(listener.OnLoadRequested);
            GameEvents.onLevelWasLoadedGUIReady.Remove(listener.OnLoaded);
            listener = null;
        }

        static LoadingBufferMask mask;

        /// <summary>The "Loading..." overlay stays up for a while after a scene reports loaded.</summary>
        static bool OverlayShowing
        {
            get
            {
                if (mask == null) mask = Object.FindObjectOfType<LoadingBufferMask>();
                return mask != null && mask.camera != null && mask.camera.enabled;
            }
        }

        public static bool Loading => loading || HighLogic.LoadedScene == GameScenes.LOADING || HighLogic.LoadedScene == GameScenes.LOADINGBUFFER || OverlayShowing;

        /// <summary>True once the current scene can take commands.</summary>
        public static bool Ready => NotReadyWhy == null;

        // FORK: R4-201 (r4) -- a spectator's ksp_status read scene_ready false in flight with nothing to say why; the status now names the test that failed
        /// <summary>Null once the current scene can take commands; else which test failed, in words.</summary>
        public static string NotReadyWhy
        {
            get
            {
                if (loading) return "a scene change was asked for and the game has not yet said the new scene is loaded";
                if (HighLogic.LoadedScene == GameScenes.LOADING || HighLogic.LoadedScene == GameScenes.LOADINGBUFFER) return "the game is loading";
                if (OverlayShowing) return "the game's Loading overlay is still shown";
                switch (HighLogic.LoadedScene)
                {
                    case GameScenes.FLIGHT:
                        if (!FlightGlobals.ready) return "the flight scene is not ready yet (FlightGlobals.ready false)";
                        return FlightGlobals.ActiveVessel == null ? "the flight scene has no active craft" : null;
                    case GameScenes.EDITOR:
                        return EditorLogic.fetch != null && EditorLogic.fetch.ship != null ? null : "the editor has no craft open yet";
                    default:
                        return null;
                }
            }
        }

        /// <summary>Wait until <paramref name="target"/> is loaded and ready, or throw after <paramref name="timeout"/> seconds.</summary>
        public static IEnumerator WaitFor(GameScenes target, float timeout)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            // Let the load request register before polling for completion.
            yield return null;
            yield return null;
            int settled = 0;
            while (settled < 5)
            {
                if (Time.realtimeSinceStartup > deadline)
                    throw new ApiException("Timed out waiting for the " + target + " scene (currently " + HighLogic.LoadedScene + ").");
                settled = (HighLogic.LoadedScene == target && Ready) ? settled + 1 : 0;
                yield return null;
            }
        }
    }
}
