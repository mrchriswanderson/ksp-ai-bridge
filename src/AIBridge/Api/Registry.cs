namespace AIBridge.Api
{
    public static class Registry
    {
        public static void RegisterAll(BridgeHost host)
        {
            SceneWatch.Hook();
            GameApi.Register(host);
            DialogApi.Register(host);
            EditorApi.Register(host);
            FlightApi.Register(host);
            CameraApi.Register(host);
            NavApi.Register(host);
            PlannerApi.Register(host);
            PartApi.Register(host);
            ScienceApi.Register(host);
            // FORK: cs02 -- CustomCodeDoc/change-sets/cs02-contracts.md
            ContractApi.Register(host);
            // FORK: cs03 -- CustomCodeDoc/change-sets/cs03-research-and-milestones.md
            ResearchApi.Register(host);
            MilestoneApi.Register(host);
            // FORK: cs04 -- CustomCodeDoc/change-sets/cs04-input-locks-and-game-log.md
            DiagnosticsApi.Register(host);
            // FORK: cs09 -- CustomCodeDoc/change-sets/cs09-crew-roster-and-hiring.md
            CrewApi.Register(host);
            // FORK: cs10 -- CustomCodeDoc/change-sets/cs10-space-center-buildings-and-strategies.md
            SpaceCenterApi.Register(host);
            // FORK: cs12 -- CustomCodeDoc/change-sets/cs12-tracking-station-and-map.md
            TrackingApi.Register(host);
            // FORK: cs48 -- CustomCodeDoc/change-sets/cs48-terminate-and-recover.md
            VesselRemoveApi.Register(host);
            // FORK: cs13 -- CustomCodeDoc/change-sets/cs13-science-archive.md
            ScienceArchiveApi.Register(host);
            // FORK: cs15 -- CustomCodeDoc/change-sets/cs15-realtime-ai.md (Realtime AI and AI Freeze)
            RealtimeAi.Register(host);
            // FORK: cs17 -- CustomCodeDoc/change-sets/cs17-flight-recorder-and-stats.md (the flight recorder, AI Freeze %, flight_data)
            FlightRecorder.Register(host);
            // FORK: cs27 -- CustomCodeDoc/change-sets/cs27-multiplayer-lmp.md (ksp_multiplayer: each player's time, LunaMultiplayer's Sync)
            Multiplayer.Register(host);
            // FORK: cs42 -- CustomCodeDoc/change-sets/cs42-universe-inventory.md (ksp_universe: everything in the game, snapshots, the delta)
            UniverseApi.Register(host);
            // FORK: cs30 -- CustomCodeDoc/change-sets/cs30-vessel-name-and-type.md (rename_vessel: a craft's name and type)
            VesselNameApi.Register(host);
            // FORK: cs34 -- CustomCodeDoc/change-sets/cs34-resource-transfer.md (resources, resource_transfer, resource_stop: refueling between a craft's tanks)
            ResourceApi.Register(host);
            // FORK: cs05 -- CustomCodeDoc/change-sets/cs05-panel-font-and-chat-box.md
            PanelLook.Register();
            // FORK: cs08 -- CustomCodeDoc/change-sets/cs08-ai-still-here.md
            AiStatus.Register();
            SequenceApi.Register(host);
            SurfaceApi.Register(host);
            DockApi.Register(host);
            EvaApi.Register(host);
            VoiceApi.Register(host);
            ChatApi.Register(host);
            Company.Register(host);
            StructureApi.Register(host);
            AirApi.Register(host);
            WeatherApi.Register(host);
            // FORK: cs62 -- CustomCodeDoc/change-sets/cs62-screen-windows.md (ui_windows: the interface, the panel, LMP's window)
            WindowsApi.Register(host);
#if DEV
            DevRecorder.Register(host);
#endif
        }
    }
}
