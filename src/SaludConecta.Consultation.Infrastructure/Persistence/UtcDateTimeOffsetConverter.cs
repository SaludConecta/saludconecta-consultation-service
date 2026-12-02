using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SaludConecta.Consultation.Infrastructure.Persistence;

/// <summary>Converts any DateTimeOffset to UTC before it is written to PostgreSQL.</summary>
public sealed class UtcDateTimeOffsetConverter : ValueConverter<DateTimeOffset, DateTimeOffset>
{
    public UtcDateTimeOffsetConverter()
        : base(value => value.ToUniversalTime(), value => value)
    {
    }
}
