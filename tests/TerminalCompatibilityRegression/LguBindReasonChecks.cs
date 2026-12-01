using Y4NGZCompany.ShipSystems.Store;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    // When Lategame Upgrades is loaded but its catalogue API is reshaped, the bind fails and says which member is missing.
    internal static class LguBindReasonChecks
    {
        internal static void Run()
        {
            AbsentTypeReasonNamesTheApiType();
            ReshapedNodeReasonNamesTheMissingMember();
            SupportedShapeHasNoReason();
        }

        private static void AbsentTypeReasonNamesTheApiType()
        {
            const string row = "[1955-C6 LguBindAbsentType]";
            Assert(LguUpgradeSource.TryBind(_ => null, out string reason) == null, row + " no API type fails the bind");
            Assert(reason != null && reason.Contains(LguUpgradeSource.ApiTypeName), row + " the reason names the API type; was [" + reason + "]");
        }

        private static void ReshapedNodeReasonNamesTheMissingMember()
        {
            const string row = "[1955-C6 LguBindMissingMember]";
            Assert(LguUpgradeSource.TryBind(_ => typeof(MissingPriceUpgradeApi), out string reason) == null,
                row + " a node without GetCurrentPrice fails the bind");
            Assert(reason != null && reason.Contains("GetCurrentPrice") && reason.Contains(nameof(FakeUpgradeFacts)),
                row + " the reason names the node type and GetCurrentPrice; was [" + reason + "]");
        }

        private static void SupportedShapeHasNoReason()
        {
            const string row = "[1955-C6 LguBindSupportedShape]";
            LguUpgradeSource source = LguUpgradeSource.TryBind(name => name == LguUpgradeSource.ApiTypeName ? typeof(FakeUpgradeApi) : null, out string reason);
            Assert(source != null && reason == null, row + " a supported API binds without a reason; was [" + reason + "]");
        }
    }
}
