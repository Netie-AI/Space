using NetieSpace.Helpers;
using Xunit;

namespace NetieSpace.Tests;

/// <summary>
/// Honest gates: these fail if masking leaks a secret or if the sealed
/// store path reverts to plaintext user.env. Not a product-green stamp.
/// </summary>
public class EnvLoaderTests
{
    [Fact]
    public void MaskSecret_empty_is_empty()
    {
        Assert.Equal("", EnvLoader.MaskSecret(null));
        Assert.Equal("", EnvLoader.MaskSecret(""));
        Assert.Equal("", EnvLoader.MaskSecret("   "));
    }

    [Fact]
    public void MaskSecret_short_is_bullets_not_plaintext()
    {
        const string secret = "abcd1234";
        var masked = EnvLoader.MaskSecret(secret);
        Assert.Equal(new string('\u2022', 8), masked);
        Assert.DoesNotContain("abcd", masked, StringComparison.Ordinal);
    }

    [Fact]
    public void MaskSecret_long_keeps_prefix_suffix_hides_middle()
    {
        const string secret = "sk-live-secret-xyz9";
        var masked = EnvLoader.MaskSecret(secret);
        Assert.Equal("sk-l\u2026xyz9", masked);
        Assert.DoesNotContain("secret", masked, StringComparison.Ordinal);
        Assert.NotEqual(secret, masked);
    }

    [Fact]
    public void Sealed_store_is_user_secrets_not_plaintext_env()
    {
        Assert.EndsWith("user.secrets", EnvLoader.UserSecretsPath, StringComparison.Ordinal);
        Assert.EndsWith("user.env", EnvLoader.UserEnvPath, StringComparison.Ordinal);
        Assert.NotEqual(EnvLoader.UserSecretsPath, EnvLoader.UserEnvPath);
    }
}
