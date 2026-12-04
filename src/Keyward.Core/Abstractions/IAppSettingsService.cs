using Keyward.Core.Models;

namespace Keyward.Core.Abstractions;

/// <summary>Reads and persists user preferences.</summary>
public interface IAppSettingsService
{
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
