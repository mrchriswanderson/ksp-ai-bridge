namespace AIBridge.Api
{
    public static class Registry
    {
        public static void RegisterAll(BridgeHost host)
        {
            SceneWatch.Hook();
            Pilot.GroundSettle.Hook();   // FORK: R4-336 (r4)
            GameApi.Register(host);
            DialogApi.Register(host);
            EditorApi.Register(host);
            FlightApi.Register(host);
            CameraApi.Register(host);
            NavApi.Register(host);
            PlannerApi.Register(host);
            PartApi.Register(host);
            ScienceApi.Register(host);
            // FORK: cs02
            ContractApi.Register(host);
            // FORK: cs03
            ResearchApi.Register(host);
            MilestoneApi.Register(host);
            // FORK: cs04
            DiagnosticsApi.Register(host);
            // FORK: cs09
            CrewApi.Register(host);
            // FORK: cs10
            SpaceCenterApi.Register(host);
            // FORK: cs12
            TrackingApi.Register(host);
            // FORK: cs48
            VesselRemoveApi.Register(host);
            SpaceObjectApi.Register(host);   // FORK: R4-366 (r4)
            WarpCheck.Register(host);   // FORK: R4-314 (r4)
            // FORK: cs13
            ScienceArchiveApi.Register(host);
            // FORK: cs15 -- Realtime AI and AI Freeze
            RealtimeAi.Register(host);
            // FORK: cs17 -- the flight recorder, AI Freeze %, flight_data
            FlightRecorder.Register(host);
            // FORK: cs27 -- ksp_multiplayer: each player's time, LunaMultiplayer's Sync
            Multiplayer.Register(host);
            // FORK: cs42 -- ksp_universe: everything in the game, snapshots, the delta
            UniverseApi.Register(host);
            // FORK: cs30 -- rename_vessel: a craft's name and type
            VesselNameApi.Register(host);
            // FORK: cs34 -- resources, resource_transfer, resource_stop: refueling between a craft's tanks
            ResourceApi.Register(host);
            // FORK: cs05
            PanelLook.Register();
            // FORK: cs08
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
            RockApi.Register(host);   // FORK: R4-250 (r4) -- surface features near the craft (rocks)
            WeatherApi.Register(host);
            // FORK: cs62 -- ui_windows: the interface, the panel, LMP's window
            WindowsApi.Register(host);
            // FORK: cs67 (r4) -- sim: Simulation mode (the switch, place, time), offline only
            SimulationApi.Register(host);
#if DEV
            DevRecorder.Register(host);
#endif
        }
    }
}
