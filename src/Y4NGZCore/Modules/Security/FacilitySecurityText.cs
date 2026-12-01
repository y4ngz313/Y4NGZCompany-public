using System;

namespace Y4NGZCore.Modules.Security
{
    /// <summary>The shared stock-card suffix and separate themed-card stamp.</summary>
    public static class FacilitySecurityText
    {
        public const string Active = "FACILITY SECURITY: ACTIVE";
        public const string Inactive = "FACILITY SECURITY: INACTIVE";

        public static string Current => FacilitySecurityStatus.TryGetStatus(out bool known, out bool active) && known
            ? (active ? Active : Inactive) : string.Empty;

        /// <summary>Removes our status line, preserving description text before and after it.</summary>
        public static string WithoutStatus(string summary)
        {
            summary = summary ?? string.Empty;
            for (int start = 0; start < summary.Length;)
            {
                int end = summary.IndexOf('\n', start);
                if (end < 0)
                    end = summary.Length;
                int length = end - start;
                if (end < summary.Length && length > 0 && summary[end - 1] == '\r')
                    length--;
                if ((length == Active.Length && string.CompareOrdinal(summary, start, Active, 0, length) == 0)
                    || (length == Inactive.Length && string.CompareOrdinal(summary, start, Inactive, 0, length) == 0))
                {
                    if (end < summary.Length)
                        return summary.Remove(start, end - start + 1);
                    int descriptionEnd = start == 0 ? 0 : start - 1;
                    if (descriptionEnd > 0 && summary[descriptionEnd - 1] == '\r')
                        descriptionEnd--;
                    return summary.Substring(0, descriptionEnd);
                }
                start = end + 1;
            }
            return summary;
        }

        public static string WithStatus(string summary, string status)
        {
            string description = WithoutStatus(summary);
            return string.IsNullOrEmpty(status) ? description
                : description.Length == 0 ? status : description + "\n" + status;
        }
    }
}
