using System.Collections.Generic;

namespace Y4NGZCompany.Facility.Interior.Placement.Authored
{
    /// <summary>
    /// Immutable view of the three signals that gate host-side facility consumers.
    /// Kept independent of Unity state so timeout/recovery policy can be tested directly.
    /// </summary>
    public readonly struct HostFacilityPlacementReadiness
    {
        public HostFacilityPlacementReadiness(
            bool hostPeer,
            bool cameraPassComplete,
            bool hostFixturePassComplete)
        {
            HostPeer = hostPeer;
            CameraPassComplete = cameraPassComplete;
            HostFixturePassComplete = hostFixturePassComplete;
        }

        public bool HostPeer { get; }

        public bool CameraPassComplete { get; }

        public bool HostFixturePassComplete { get; }

        public bool IsReady => HostPeer && CameraPassComplete && HostFixturePassComplete;

        public string OutstandingPrerequisites
        {
            get
            {
                var outstanding = new List<string>(3);
                if (!HostPeer)
                    outstanding.Add("host-peer");
                if (!CameraPassComplete)
                    outstanding.Add("CCTV");
                if (!HostFixturePassComplete)
                    outstanding.Add("Mainframe/Stash");
                return outstanding.Count == 0 ? "none" : string.Join(",", outstanding);
            }
        }

        public string ToDiagnosticString()
        {
            return $"hostPeer={HostPeer} cameraPass={CameraPassComplete} " +
                   $"hostFixtures={HostFixturePassComplete} outstanding=[{OutstandingPrerequisites}]";
        }
    }
}
