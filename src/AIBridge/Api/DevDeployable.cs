#if DEV
namespace AIBridge.Api
{
    /// <summary>
    /// (Development build: R4-423, the flight event for a deployable part that breaks.) Through dev_call: Break(part)
    /// breaks the first solar panel, antenna or radiator of the craft flown whose part name contains the text, as the
    /// game breaks one (ModuleDeployablePart.breakPanels), so the event can be tested without flying a panel into the air.
    /// </summary>
    public static class DevDeployable
    {
        public static string Break(string part)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return "no craft";
            foreach (Part p in v.parts)
            {
                if (p.partInfo == null || p.partInfo.name.IndexOf(part ?? "", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                ModuleDeployablePart d = p.FindModuleImplementing<ModuleDeployablePart>();
                if (d == null || d.deployState == ModuleDeployablePart.DeployState.BROKEN) continue;
                string was = d.deployState.ToString();
                d.breakPanels();
                return "broke " + p.partInfo.title + " [id " + p.flightID + "], it was " + was + ", now " + d.deployState;
            }
            return "no unbroken deployable part matches '" + part + "'";
        }
    }
}
#endif
