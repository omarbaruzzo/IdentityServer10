using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using FluentAssertions;
using IdentityServer10.Configuration;
using IdentityServer10.Models;
using IdentityServer10.ResponseHandling;
using IdentityServer10.Services;
using IdentityServer10.Stores;
using IdentityServer10.Validation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace IdentityServer.UnitTests.ResponseHandling;

public class DiscoveryResponseGeneratorTests
{
    private class StubKeyMaterialService : IKeyMaterialService
    {
        private readonly IEnumerable<SecurityKeyInfo> _keys;

        public StubKeyMaterialService(IEnumerable<SecurityKeyInfo> keys)
        {
            _keys = keys;
        }

        public Task<IEnumerable<SecurityKeyInfo>> GetValidationKeysAsync() => Task.FromResult(_keys);
        public Task<IEnumerable<SigningCredentials>> GetAllSigningCredentialsAsync() => Task.FromResult<IEnumerable<SigningCredentials>>(Array.Empty<SigningCredentials>());
        public Task<SigningCredentials> GetSigningCredentialsAsync(IEnumerable<string> allowedAlgorithms = null) => Task.FromResult<SigningCredentials>(null);
    }

    private class NullParametersRsa : RSA
    {
        public override RSAParameters ExportParameters(bool includePrivateParameters) => new RSAParameters();
        public override void ImportParameters(RSAParameters parameters) { }
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_missing_rsa_key_parameters_should_skip_bad_key_and_keep_valid_keys()
    {
        using var badRsa = new NullParametersRsa();
        using var validRsa = RSA.Create(2048);
        var badKey = new RsaSecurityKey(badRsa) { KeyId = "bad-key" };
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(new[]
        {
            new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "RS256" },
            new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
        });

        var generator = new DiscoveryResponseGenerator(
            new IdentityServerOptions(),
            new InMemoryResourcesStore(Array.Empty<IdentityResource>(), Array.Empty<ApiResource>(), Array.Empty<ApiScope>()),
            keys,
            null,
            null,
            new DefaultResourceOwnerPasswordValidator(),
            NullLogger<DiscoveryResponseGenerator>.Instance);

        var result = (await generator.CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kid.Should().Be("valid-key");
        result[0].e.Should().NotBeNullOrEmpty();
        result[0].n.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_empty_rsa_key_parameters_should_skip_bad_key_and_keep_valid_keys()
    {
        using var validRsa = RSA.Create(2048);
        var badKey = new RsaSecurityKey(new RSAParameters { Exponent = Array.Empty<byte>(), Modulus = new byte[] { 1, 2, 3 } }) { KeyId = "empty-key" };
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(new[]
        {
            new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "RS256" },
            new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
        });

        var generator = new DiscoveryResponseGenerator(
            new IdentityServerOptions(),
            new InMemoryResourcesStore(Array.Empty<IdentityResource>(), Array.Empty<ApiResource>(), Array.Empty<ApiScope>()),
            keys,
            null,
            null,
            new DefaultResourceOwnerPasswordValidator(),
            NullLogger<DiscoveryResponseGenerator>.Instance);

        var result = (await generator.CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kid.Should().Be("valid-key");
        result[0].e.Should().NotBeNullOrEmpty();
        result[0].n.Should().NotBeNullOrEmpty();
    }

    private class DefaultResourceOwnerPasswordValidator : IResourceOwnerPasswordValidator
    {
        public Task ValidateAsync(ResourceOwnerPasswordValidationContext context) => Task.CompletedTask;
    }
}
