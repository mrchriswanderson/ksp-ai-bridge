#if DEV
namespace AIBridge.Api
{
    /// <summary>
    /// (Development build: R4-421, a warp left in the game's physics mode with no craft in focus.) Through dev_call:
    /// Get() says the game's warp mode and rate; Set("low") puts the game into its physics-warp mode as a physics warp
    /// leaves it, Set("high") back to rails.
    /// </summary>
    public static class DevWarpMode
    {
        public static string Get() =>
            TimeWarp.fetch == null ? "no TimeWarp" :
            (TimeWarp.WarpMode == TimeWarp.Modes.LOW ? "low (physics)" : "high (rails)") + ", rate index " + TimeWarp.CurrentRateIndex +
            ", active vessel " + (FlightGlobals.ActiveVessel == null ? "none" : FlightGlobals.ActiveVessel.vesselName);

        public static string Set(string mode)
        {
            if (TimeWarp.fetch == null) return "no TimeWarp";
            if (TimeWarp.CurrentRateIndex != 0) TimeWarp.SetRate(0, true, false);
            TimeWarp.fetch.Mode = mode == "low" ? TimeWarp.Modes.LOW : TimeWarp.Modes.HIGH;
            return Get();
        }
    }
}
#endif
