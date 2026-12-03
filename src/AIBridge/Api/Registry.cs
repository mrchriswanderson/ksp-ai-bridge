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
#if DEV
            DevRecorder.Register(host);
#endif
        }
    }
}
