using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenKnowledgeFormat;

/// <summary>Kind of RFC 3339 timestamp value parsed under OKF v0.3 §5.</summary>
public enum TimestampForm
{
    None = 0,
    DateTime = 1,
    DateOnly = 2,
    Invalid = 3,
}

/// <summary>
/// RFC 3339 timestamp helper per OKF v0.3 §5.
/// Supports <c>date-time</c> with explicit offset (e.g. <c>2026-06-30T14:00:00Z</c>)
/// and <c>full-date</c> (e.g. <c>2026-06-30</c>, interpreted as <c>00:00:00Z</c> UTC).
/// </summary>
public static partial class ConceptTimestamp
{
    private static readonly Regex DateTimeRegex = CreateDateTimeRegex();
    private static readonly Regex DateOnlyRegex = CreateDateOnlyRegex();

    public static TimestampForm TryParse(string? raw, out DateTimeOffset instant)
    {
        instant = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return TimestampForm.None;
        }

        var trimmed = raw.Trim();
        if (DateOnlyRegex.IsMatch(trimmed))
        {
            if (DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                instant = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), TimeSpan.Zero);
                return TimestampForm.DateOnly;
            }

            return TimestampForm.Invalid;
        }

        if (DateTimeRegex.IsMatch(trimmed))
        {
            if (DateTimeOffset.TryParse(
                    trimmed,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out instant))
            {
                return TimestampForm.DateTime;
            }

            return TimestampForm.Invalid;
        }

        return TimestampForm.Invalid;
    }

    public static DateTimeOffset? ParseOrNull(string? raw) =>
        TryParse(raw, out var instant) is TimestampForm.DateTime or TimestampForm.DateOnly
            ? instant
            : null;

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[Tt]\d{2}:\d{2}:\d{2}(\.\d+)?([Zz]|[+-]\d{2}:\d{2})$", RegexOptions.CultureInvariant)]
    private static partial Regex CreateDateTimeRegex();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CreateDateOnlyRegex();
}
