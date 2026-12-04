using Keyward.Core.Abstractions;

namespace Keyward.Core.Services;

/// <summary>Default <see cref="IClock"/> backed by the operating system.</summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
