namespace Y4NGZCore.Modules.Security
{
    /// <summary>The optional facility-security capability; never invents an inactive answer.</summary>
    public static class FacilitySecurityStatus
    {
        public static bool TryGetStatus(out bool known, out bool active)
        {
            known = false;
            active = false;
            return ModuleCapabilityRegistry.TryGet(ModuleCapabilities.FacilitySecurity, out IFacilitySecurityStatus service)
                && service.TryGetStatus(out known, out active);
        }
    }
}
