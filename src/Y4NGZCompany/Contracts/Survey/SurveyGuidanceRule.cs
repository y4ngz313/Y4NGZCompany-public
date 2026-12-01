namespace Y4NGZCompany.Contracts.Survey
{
    /// <summary>What a survey beacon guides toward.</summary>
    internal enum SurveyGuide
    {
        /// <summary>No target: the arrow is off and the ring breathes.</summary>
        None,
        /// <summary>The exterior main entrance, while the beacon is outside.</summary>
        Entrance,
        /// <summary>The site the beacon holds, else the nearest open site while the beacon is inside.</summary>
        Site,
    }

    /// <summary>
    /// The survey beacon's guidance decision, read from the beacon's placed state and vanilla's
    /// per-item inside flag, and where a client's copy takes that flag from instead of vanilla. Pure,
    /// so a test can run it without the game.
    /// </summary>
    internal static class SurveyGuidanceRule
    {
        /// <summary>A grounded beacon shows the site arrow out to this multiple of the site radius.</summary>
        private const float GroundedSiteArrowRadiusScale = 1.35f;

        /// <summary>
        /// A placed beacon keeps its own site. Outside, the beacon guides to the main entrance, also
        /// after every site is planted, and never to a site. Inside, it guides to an open site.
        /// </summary>
        internal static SurveyGuide Choose(bool placed, bool inFactory, bool entranceKnown, bool openSiteAvailable)
        {
            if (placed)
                return SurveyGuide.Site;
            if (!inFactory)
                return entranceKnown ? SurveyGuide.Entrance : SurveyGuide.None;
            return openSiteAvailable ? SurveyGuide.Site : SurveyGuide.None;
        }

        /// <summary>
        /// The entrance arrow shows at any distance, held or grounded. The site arrow shows while
        /// anyone holds the beacon, or on the floor near the site.
        /// </summary>
        internal static bool ShowArrow(SurveyGuide guide, bool anyHeld, float flatDistance, float radius)
        {
            switch (guide)
            {
                case SurveyGuide.Entrance:
                    return true;
                case SurveyGuide.Site:
                    return anyHeld || flatDistance <= radius * GroundedSiteArrowRadiusScale;
                default:
                    return false;
            }
        }

        /// <summary>
        /// The inside flag a beacon copy this peer met on joining takes, once this peer's survey sites
        /// exist. Vanilla gives that copy none: it keeps the prefab's outside, and vanilla's sync of a
        /// copy already in a player's hands runs no grab. The holder's own flag cannot stand in, since
        /// a joiner learns a remote player's flag only when that player next uses an entrance. So the
        /// flag is where the beacon is: a carried copy is where its carrier holds it, else where it lies.
        /// </summary>
        internal static bool JoinedCopyInFactory(bool carried, bool carrierInside, bool liesInside)
        {
            return carried ? carrierInside : liesInside;
        }

        /// <summary>
        /// Whether a beacon another player grabs takes its inside flag from where that player holds it,
        /// rather than vanilla's copy of the grabber's own flag. Only a client: the host knows every
        /// player's flag, a joiner never learns it for a player already indoors. Never the grabber's own
        /// peer, whose flag is its own. Only once this peer's survey sites, and so its dungeon, exist.
        /// </summary>
        internal static bool RemoteGrabTakesWhereItIs(bool isServer, bool grabberIsLocal, bool sitesReady)
        {
            return !isServer && !grabberIsLocal && sitesReady;
        }
    }
}
