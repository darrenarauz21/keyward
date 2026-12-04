using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Keyward.Core.Data;

/// <summary>Shared conversions between SQLite storage types and domain types.</summary>
internal static class SqliteValueReader
{
    private const string TimestampFormat = "O";

    internal static string ToStorage(DateTimeOffset value) =>
        value.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);

    internal static DateTimeOffset ReadTimestamp(SqliteDataReader reader, int ordinal) =>
        DateTimeOffset.Parse(
            reader.GetString(ordinal),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind);

    internal static DateTimeOffset? ReadNullableTimestamp(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ReadTimestamp(reader, ordinal);

    internal static Guid ReadGuid(SqliteDataReader reader, int ordinal) =>
        Guid.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture);

    internal static Guid? ReadNullableGuid(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ReadGuid(reader, ordinal);

    internal static byte[] ReadBlob(SqliteDataReader reader, int ordinal) =>
        (byte[])reader.GetValue(ordinal);

    internal static string ToStorage(Guid value) => value.ToString("D", CultureInfo.InvariantCulture);
}
