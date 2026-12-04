using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Security;

/// <summary>Reports which authentication methods this machine and account support.</summary>
public sealed class AuthMethodProbe(IEnumerable<IAuthenticationStrategy> strategies) : IAuthMethodProbe
{
    private readonly Dictionary<VaultAuthMode, IAuthenticationStrategy> strategies =
        strategies.ToDictionary(strategy => strategy.Mode);

    public async Task<AuthMethodAvailability> DetectAsync(CancellationToken cancellationToken = default)
    {
        bool password = await IsAvailableAsync(VaultAuthMode.WindowsPassword, cancellationToken)
            .ConfigureAwait(false);
        bool hello = await IsAvailableAsync(VaultAuthMode.WindowsHello, cancellationToken)
            .ConfigureAwait(false);

        return new AuthMethodAvailability(password, hello);
    }

    private async Task<bool> IsAvailableAsync(VaultAuthMode mode, CancellationToken cancellationToken) =>
        strategies.TryGetValue(mode, out IAuthenticationStrategy? strategy)
        && await strategy.IsAvailableAsync(cancellationToken).ConfigureAwait(false);
}
