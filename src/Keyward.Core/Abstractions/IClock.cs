namespace Keyward.Core.Abstractions;

/// <summary>Time source. Injected so time dependent behaviour stays testable.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
