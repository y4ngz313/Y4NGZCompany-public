using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    // No Unity references: copied at delayedAcceptanceOfItems creation, before the desk clears.
    internal readonly struct DeskSaleItem
    {
        internal readonly int TypeKey;
        internal readonly int ItemId;
        internal readonly string Name;
        internal readonly bool IsScrap;
        internal readonly int Value;

        internal DeskSaleItem(int typeKey, int itemId, string name, bool isScrap, int value)
        {
            TypeKey = typeKey;
            ItemId = itemId;
            Name = name ?? string.Empty;
            IsScrap = isScrap;
            Value = value;
        }

        internal bool EarnsCredits => IsScrap || ItemId == 14;
    }

    internal readonly struct DeskSaleLine
    {
        internal readonly int TypeKey;
        internal readonly string Name;
        internal readonly bool EarnsCredits;
        internal readonly int Count;
        internal readonly long Value;

        internal DeskSaleLine(DeskSaleItem item, int count, long value)
        {
            TypeKey = item.TypeKey;
            Name = item.Name;
            EarnsCredits = item.EarnsCredits;
            Count = count;
            Value = value;
        }
    }

    internal sealed class DeskSaleSnapshot
    {
        private readonly DeskSaleLine[] _lines;
        internal int LineCount => _lines.Length;
        internal int ItemCount { get; }
        internal long EligibleValue { get; }
        internal float BuyingRate { get; }
        internal DeskSaleLine GetLine(int index) => _lines[index];

        internal DeskSaleSnapshot(IReadOnlyList<DeskSaleItem> items, float buyingRate)
        {
            BuyingRate = buyingRate;
            ItemCount = items.Count;
            var lines = new List<DeskSaleLine>();
            long eligibleValue = 0;
            for (int i = 0; i < items.Count; i++)
            {
                DeskSaleItem item = items[i];
                if (item.EarnsCredits)
                    eligibleValue += item.Value;
                int match = -1;
                for (int j = 0; j < lines.Count; j++)
                {
                    if (lines[j].TypeKey == item.TypeKey && lines[j].EarnsCredits == item.EarnsCredits)
                    {
                        match = j;
                        break;
                    }
                }
                if (match < 0)
                    lines.Add(new DeskSaleLine(item, 1, item.Value));
                else
                    lines[match] = new DeskSaleLine(item, lines[match].Count + 1, lines[match].Value + item.Value);
            }
            EligibleValue = eligibleValue;
            _lines = lines.ToArray();
        }

        internal string FormatItems()
        {
            var text = new StringBuilder();
            for (int i = 0; i < _lines.Length; i++)
            {
                DeskSaleLine line = _lines[i];
                if (i > 0)
                    text.Append('\n');
                text.Append(line.Name.Replace('\r', ' ').Replace('\n', ' '));
                text.Append(" (x").Append(line.Count.ToString(CultureInfo.InvariantCulture));
                text.Append(") : $").Append(line.Value.ToString(CultureInfo.InvariantCulture));
                if (!line.EarnsCredits)
                    text.Append(" (not credited)");
            }
            return text.ToString();
        }

        /// <summary>
        /// The prefab receipt's rows: the lines as they are while they fit the prefab's row pool. A receipt of
        /// more distinct lines than the pool lists the first <c>RowCount - 1</c>, then one <c>+N MORE</c> row
        /// (N the lines left over) carrying their summed value; the total is never touched.
        /// </summary>
        internal HudDeskSaleRow[] FormatRows()
        {
            int capacity = HudPrefabContract.DeskSalePath.RowCount;
            bool overflow = _lines.Length > capacity;
            int listed = overflow ? capacity - 1 : _lines.Length;
            var rows = new HudDeskSaleRow[overflow ? capacity : listed];
            for (int i = 0; i < listed; i++)
                rows[i] = new HudDeskSaleRow(LineName(_lines[i]), LineValue(_lines[i]));
            if (overflow)
            {
                long remainder = 0;
                for (int i = listed; i < _lines.Length; i++)
                    remainder += _lines[i].Value;
                rows[listed] = new HudDeskSaleRow(
                    "+" + (_lines.Length - listed).ToString(CultureInfo.InvariantCulture) + " MORE",
                    "$" + remainder.ToString(CultureInfo.InvariantCulture));
            }
            return rows;
        }

        private static string LineName(DeskSaleLine line) =>
            line.Name.Replace('\r', ' ').Replace('\n', ' ')
            + " (x" + line.Count.ToString(CultureInfo.InvariantCulture) + ")";

        private static string LineValue(DeskSaleLine line) =>
            "$" + line.Value.ToString(CultureInfo.InvariantCulture) + (line.EarnsCredits ? string.Empty : " (not credited)");

        // The formula and the earned credits: the last number is the HUD writer's authoritative input,
        // never our value * rate.
        internal string FormatTotalLabel() =>
            "$" + EligibleValue.ToString(CultureInfo.InvariantCulture) + " × "
            + (BuyingRate * 100f).ToString("0.##", CultureInfo.InvariantCulture) + "% =";

        internal static string FormatTotalValue(int creditsEarned) =>
            "$" + creditsEarned.ToString(CultureInfo.InvariantCulture);

        internal string FormatTotal(int creditsEarned) => FormatTotalLabel() + " " + FormatTotalValue(creditsEarned);
    }

    internal sealed class DeskSalePending
    {
        internal readonly int DeskId;
        internal readonly long Sequence;
        internal readonly DeskSaleSnapshot Snapshot;

        internal DeskSalePending(int deskId, long sequence, DeskSaleSnapshot snapshot)
        {
            DeskId = deskId;
            Sequence = sequence;
            Snapshot = snapshot;
        }
    }

    internal sealed class DeskSaleReceipt
    {
        // The prefab's Rows window shows this many rows whole (274 px at a 24 px pitch, G3c); a longer list scrolls.
        private const int RowsInWindow = 11;
        internal readonly DeskSaleSnapshot Snapshot;
        internal readonly int CreditsEarned;
        internal readonly float StartedAt;
        internal readonly string ItemsText;
        internal readonly string TotalText;
        internal readonly HudDeskSaleRow[] Rows;
        internal readonly string TotalLabelText;
        internal readonly string TotalValueText;
        internal readonly string ScrollHintText;

        internal DeskSaleReceipt(DeskSaleSnapshot snapshot, int creditsEarned, float startedAt)
        {
            Snapshot = snapshot;
            CreditsEarned = creditsEarned;
            StartedAt = startedAt;
            ItemsText = snapshot.FormatItems();
            TotalText = snapshot.FormatTotal(creditsEarned);
            Rows = snapshot.FormatRows();
            TotalLabelText = snapshot.FormatTotalLabel();
            TotalValueText = DeskSaleSnapshot.FormatTotalValue(creditsEarned);
            ScrollHintText = Rows.Length > RowsInWindow
                ? snapshot.LineCount.ToString(CultureInfo.InvariantCulture) + " item types · scrolling"
                : string.Empty;
        }
    }

    /// <summary>Presentation-only sale association and lifetime; link directly in GlobalUiToggleRegression.</summary>
    internal sealed class DeskSaleReceiptModel
    {
        // MoneyRewards.anim ends its root-alpha curve at 6.1666665; controller speed is one.
        internal const float LifetimeSeconds = 6.1666665f;
        // The DeskSale prefab's Hide clip is 0.2 s (G3c); it starts that long before the lifetime ends so the fade
        // finishes with the receipt.
        internal const float HideLeadSeconds = 0.2f;
        private readonly Dictionary<int, long> _latestByDesk = new Dictionary<int, long>();
        private long _sequence;
        internal DeskSaleReceipt Active { get; private set; }

        internal DeskSalePending Begin(int deskId, DeskSaleSnapshot snapshot)
        {
            long sequence = ++_sequence;
            _latestByDesk[deskId] = sequence;
            return new DeskSalePending(deskId, sequence, snapshot);
        }

        internal bool Present(DeskSalePending pending, int creditsEarned, float now)
        {
            // Vanilla cancels the previous acceptance coroutine when this desk starts another sale.
            // Reject it even if two sales have identical totals or the old coroutine is invoked later.
            Active = null;
            if (pending == null || !_latestByDesk.TryGetValue(pending.DeskId, out long latest)
                || latest != pending.Sequence)
                return false;
            _latestByDesk.Remove(pending.DeskId);
            Active = new DeskSaleReceipt(pending.Snapshot, creditsEarned, now);
            return true;
        }

        internal bool IsActive(float now) => Active != null && now >= Active.StartedAt
            && now < Active.StartedAt + LifetimeSeconds;

        internal bool IsHideDue(float now) => IsActive(now) && now >= Active.StartedAt + LifetimeSeconds - HideLeadSeconds;

        internal bool CanPresent(bool owned, bool viable, bool visible, bool suppressed, float now) =>
            owned && viable && visible && !suppressed && IsActive(now);

        internal float ScrollFraction(float now)
        {
            if (Active == null)
                return 0f;
            // First and last entries each get a reading pause; every intermediate entry scrolls past.
            return Math.Max(0f, Math.Min(1f, (now - Active.StartedAt - 0.4f) / (LifetimeSeconds - 1.2f)));
        }

        internal void Expire(float now)
        {
            if (Active != null && !IsActive(now))
                Active = null;
        }

        internal void Reset()
        {
            Active = null;
            _latestByDesk.Clear();
            // Do not recycle sequence numbers: an already-created coroutine may outlive a reset.
        }
    }
}
