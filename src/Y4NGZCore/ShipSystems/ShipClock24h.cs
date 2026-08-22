namespace Y4NGZCompany.ShipSystems
{
    /// <summary>
    /// The 24-hour ship clock string, shared by every Y4NGZ screen that shows one.
    ///
    /// The arithmetic is vanilla <c>HUDManager.SetClock</c>'s, verbatim:
    /// <code>
    ///     int num  = (int)(timeNormalized * (60f * numberOfHours)) + 360;
    ///     int num2 = (int)Mathf.Floor(num / 60);   // hour, 24h
    ///     int num3 = num % 60;                     // minute
    /// </code>
    /// The <c>+ 360</c> is a 06:00 origin, and <c>TimeOfDay.Update</c> feeds it
    /// <c>normalizedTimeOfDay</c> and <c>numberOfHours</c> - the same two fields read
    /// below. Vanilla renders that as 12-hour + AM/PM; the Y4NGZ feeds render 24-hour
    /// HH:MM, which is what a security DVR timestamp looks like.
    ///
    /// This lives in Y4NGZCore because two plugins read it since #393 - LethalCCTV's
    /// monitor feeds and Y4NGZCompany's ship monitor row - and a second copy of the
    /// formula is a second chance for the two screens to disagree by a minute.
    /// </summary>
    public static class ShipClock24h
    {
        /// <summary>Shown before landing, after leaving, and whenever TimeOfDay is unavailable.</summary>
        public const string UnavailableText = "--:--";

        /// <summary>
        /// Current ship time as 24-hour <c>HH:MM</c>, or <see cref="UnavailableText"/>
        /// when there is no clock to show (no TimeOfDay yet, or the ship is in orbit
        /// rather than landed - the vanilla HUD clock is meaningless in both cases).
        /// </summary>
        public static string GetShipTime24h()
        {
            TimeOfDay time = TimeOfDay.Instance;
            if (time == null)
                return UnavailableText;

            StartOfRound round = StartOfRound.Instance;
            if (round != null && round.inShipPhase)
                return UnavailableText;

            int totalMinutes = (int)(time.normalizedTimeOfDay * (60f * time.numberOfHours)) + 360;
            if (totalMinutes < 0)
                return UnavailableText;

            int hour = totalMinutes / 60;
            int minute = totalMinutes % 60;
            // Vanilla pins anything past the 24th hour to "12:00 AM" and drops the
            // minutes; the 24-hour equivalent is 00:00.
            if (hour >= 24)
                return "00:00";

            return $"{hour:00}:{minute:00}";
        }
    }
}
