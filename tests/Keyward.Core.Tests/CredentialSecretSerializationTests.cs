using System.Text;
using System.Text.Json;
using Keyward.Core.Models;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// The payload format has to stay readable by every version that comes after it.
/// A vault written months ago must open without the newer fields coming back null:
/// the editor reads them straight from a binding, long before any code could repair
/// them.
/// </summary>
public sealed class CredentialSecretSerializationTests
{
    /// <summary>A payload exactly as version 1.0 wrote it: none of the later fields.</summary>
    private const string LegacyPayload = """
        {
          "title": "Router",
          "username": "admin",
          "password": "hunter2",
          "url": "192.168.1.1",
          "notes": "",
          "totpSecret": ""
        }
        """;

    [Fact]
    public void Legacy_payload_keeps_its_values()
    {
        CredentialSecret secret = Deserialize(LegacyPayload);

        Assert.Equal("Router", secret.Title);
        Assert.Equal("admin", secret.Username);
        Assert.Equal("hunter2", secret.Password);
        Assert.Equal("192.168.1.1", secret.Url);
    }

    [Fact]
    public void Legacy_payload_gets_the_defaults_of_fields_added_later()
    {
        CredentialSecret secret = Deserialize(LegacyPayload);

        Assert.Equal(CredentialKind.Login, secret.Kind);
        Assert.Equal(DeploymentEnvironment.Unspecified, secret.Environment);
        Assert.Equal(string.Empty, secret.Scopes);
        Assert.Null(secret.IssuedAt);
    }

    /// <summary>
    /// Regression: with init-only accessors the generated deserializer assigned these
    /// even when absent from the JSON, so every entry written before they existed came
    /// back with null collections and editing it threw.
    /// </summary>
    [Fact]
    public void Collections_are_never_null_on_a_payload_that_predates_them()
    {
        CredentialSecret secret = Deserialize(LegacyPayload);

        Assert.NotNull(secret.RotationHistory);
        Assert.Empty(secret.RotationHistory);
        Assert.NotNull(secret.CustomFields);
        Assert.Empty(secret.CustomFields);
    }

    [Fact]
    public void Expiry_defaults_to_inheriting_the_global_threshold()
    {
        CredentialSecret secret = Deserialize(LegacyPayload);

        Assert.NotNull(secret.Expiry);
        Assert.Equal(ExpiryMode.Inherit, secret.Expiry.Mode);
        Assert.False(secret.Expiry.SuppressesAgeWarnings);
    }

    [Fact]
    public void Round_trip_preserves_the_fields_added_in_1_2()
    {
        var original = new CredentialSecret
        {
            Kind = CredentialKind.ApiKey,
            Title = "Stripe",
            Password = "sk_live_abc",
            Environment = DeploymentEnvironment.Production,
            Scopes = "charges:write",
            Expiry = ExpiryPolicy.Perpetual,
        };

        original.RotationHistory.Add(new ApiKeyRotation
        {
            RetiredAt = DateTimeOffset.UnixEpoch,
            PreviousValue = "sk_live_old",
            Reason = "manual",
        });

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(
            original,
            VaultJsonContext.Default.CredentialSecret);

        CredentialSecret restored = Deserialize(Encoding.UTF8.GetString(json));

        Assert.Equal(CredentialKind.ApiKey, restored.Kind);
        Assert.Equal(DeploymentEnvironment.Production, restored.Environment);
        Assert.Equal("charges:write", restored.Scopes);
        Assert.Equal(ExpiryMode.Never, restored.Expiry.Mode);
        Assert.Single(restored.RotationHistory);
        Assert.Equal("sk_live_old", restored.RotationHistory[0].PreviousValue);
    }

    private static CredentialSecret Deserialize(string json) =>
        JsonSerializer.Deserialize(
            Encoding.UTF8.GetBytes(json),
            VaultJsonContext.Default.CredentialSecret)!;
}
