using System;
using System.Collections.Generic;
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
    public async Task CreateJwkDocumentAsync_with_missing_rsa_key_parameters_should_throw()
    {
        using var rsa = new NullParametersRsa();
        var invalidKey = new RsaSecurityKey(rsa) { KeyId = "bad-key" };
        var keys = new StubKeyMaterialService(new[]
        {
            new SecurityKeyInfo { Key = invalidKey, SigningAlgorithm = "RS256" }
        });

        var generator = new DiscoveryResponseGenerator(
            new IdentityServerOptions(),
            new InMemoryResourcesStore(Array.Empty<IdentityResource>(), Array.Empty<ApiResource>(), Array.Empty<ApiScope>()),
            keys,
            null,
            null,
            new DefaultResourceOwnerPasswordValidator(),
            NullLogger<DiscoveryResponseGenerator>.Instance);

        Func<Task> act = () => generator.CreateJwkDocumentAsync();

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_empty_rsa_key_parameters_should_throw()
    {
        var invalidKey = new RsaSecurityKey(new RSAParameters { Exponent = Array.Empty<byte>(), Modulus = new byte[] { 1, 2, 3 } }) { KeyId = "empty-key" };
        var keys = new StubKeyMaterialService(new[]
        {
            new SecurityKeyInfo { Key = invalidKey, SigningAlgorithm = "RS256" }
        });

        var generator = new DiscoveryResponseGenerator(
            new IdentityServerOptions(),
            new InMemoryResourcesStore(Array.Empty<IdentityResource>(), Array.Empty<ApiResource>(), Array.Empty<ApiScope>()),
            keys,
            null,
            null,
            new DefaultResourceOwnerPasswordValidator(),
            NullLogger<DiscoveryResponseGenerator>.Instance);

        Func<Task> act = () => generator.CreateJwkDocumentAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private class DefaultResourceOwnerPasswordValidator : IResourceOwnerPasswordValidator
    {
        public Task ValidateAsync(ResourceOwnerPasswordValidationContext context) => Task.CompletedTask;
    }
}
