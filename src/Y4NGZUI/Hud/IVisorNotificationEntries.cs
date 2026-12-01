namespace Y4NGZUI
{
    /// <summary>
    /// What a notification view implements beyond Core's <c>IHudNotificationView</c> to see the queue's entries themselves: the
    /// replay hands it each card's entry beside the <c>SetCard</c> call, so it keys cards by queue sequence and reads their
    /// tier, raw text and expiry. Entries are pooled: a view reads what it needs inside the call and never keeps the entry.
    /// </summary>
    internal interface IVisorNotificationEntries
    {
        /// <summary>
        /// Slot <paramref name="index"/> of <paramref name="lane"/> shows <paramref name="entry"/> this replay; null for an empty
        /// slot. Called for every slot of every lane on each replay, before that slot's cues.
        /// </summary>
        void SetEntry(Y4NGZCompany.Experience.UITheme.HudNotificationLane lane, int index, NotificationEntry entry);
    }
}
