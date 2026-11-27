using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Riva.Api.Data;

/// <summary>
/// Stores instants as UTC in SQLite's TEXT format, which has no notion of <see cref="DateTimeKind"/>, and
/// stamps <see cref="DateTimeKind.Utc"/> when materialising. Offsets are never written: SQLite compares the
/// stored text lexically, so values carrying different offsets would sort and compare incorrectly. A value
/// arriving with <see cref="DateTimeKind.Unspecified"/> is treated as local time, matching
/// <see cref="DateTime.ToUniversalTime"/>; rejecting zone-less input is the API layer's job.
/// </summary>
public sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(
            instant => instant.Kind == DateTimeKind.Utc ? instant : instant.ToUniversalTime(),
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
    {
    }
}
