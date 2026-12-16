using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
using JsonWebKey = Microsoft.IdentityModel.Tokens.JsonWebKey;

namespace IdentityServer.UnitTests.ResponseHandling;

public class DiscoveryResponseGeneratorTests
{
    private class StubKeyMaterialService : IKeyMaterialService
    {
        private readonly IEnumerable<SecurityKeyInfo> _keys;
        private readonly IEnumerable<SigningCredentials> _signingCredentials;

        public StubKeyMaterialService(
            IEnumerable<SecurityKeyInfo> keys,
            IEnumerable<SigningCredentials> signingCredentials = null)
        {
            _keys = keys;
            _signingCredentials = signingCredentials ?? Array.Empty<SigningCredentials>();
        }

        public int GetAllSigningCredentialsCallCount { get; private set; }

        public Task<IEnumerable<SecurityKeyInfo>> GetValidationKeysAsync() => Task.FromResult(_keys);
        public Task<IEnumerable<SigningCredentials>> GetAllSigningCredentialsAsync()
        {
            GetAllSigningCredentialsCallCount++;
            return Task.FromResult(_signingCredentials);
        }
        public Task<SigningCredentials> GetSigningCredentialsAsync(IEnumerable<string> allowedAlgorithms = null) => Task.FromResult(_signingCredentials.FirstOrDefault());
    }

    private class NullParametersRsa : RSA
    {
        public override RSAParameters ExportParameters(bool includePrivateParameters) => new RSAParameters();
        public override void ImportParameters(RSAParameters parameters) { }
    }

    private class NullParametersECDsa : ECDsa
    {
        public override ECParameters ExportParameters(bool includePrivateParameters) => new ECParameters { Curve = ECCurve.NamedCurves.nistP256 };
        public override void ImportParameters(ECParameters parameters) { }
        public override byte[] SignHash(byte[] hash) => throw new NotSupportedException();
        public override bool VerifyHash(byte[] hash, byte[] signature) => throw new NotSupportedException();
    }

    private static DiscoveryResponseGenerator CreateGenerator(IKeyMaterialService keys) =>
        new DiscoveryResponseGenerator(
            new IdentityServerOptions(),
            new InMemoryResourcesStore(Array.Empty<IdentityResource>(), Array.Empty<ApiResource>(), Array.Empty<ApiScope>()),
            keys,
            null,
            null,
            new DefaultResourceOwnerPasswordValidator(),
            NullLogger<DiscoveryResponseGenerator>.Instance);

    [Fact]
    public async Task CreateJwkDocumentAsync_with_missing_rsa_key_parameters_should_skip_bad_key_and_keep_valid_keys()
    {
        using var badRsa = new NullParametersRsa();
        using var validRsa = RSA.Create(2048);
        var badKey = new RsaSecurityKey(badRsa) { KeyId = "bad-key" };
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "RS256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
            },
            new[] { new SigningCredentials(validKey, "RS256") });

        var result = (await CreateGenerator(keys).CreateJwkDocumentAsync()).ToList();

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

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "RS256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
            },
            new[] { new SigningCredentials(validKey, "RS256") });

        var result = (await CreateGenerator(keys).CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kid.Should().Be("valid-key");
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_missing_ecdsa_key_parameters_should_skip_bad_key_and_keep_valid_keys()
    {
        using var badEc = new NullParametersECDsa();
        using var validEc = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var badKey = new ECDsaSecurityKey(badEc) { KeyId = "bad-ec" };
        var validKey = new ECDsaSecurityKey(validEc) { KeyId = "valid-ec" };

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "ES256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "ES256" }
            },
            new[] { new SigningCredentials(validKey, "ES256") });

        var result = (await CreateGenerator(keys).CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kid.Should().Be("valid-ec");
        result[0].x.Should().NotBeNullOrEmpty();
        result[0].y.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_incomplete_json_web_key_should_skip_bad_key_and_keep_valid_keys()
    {
        using var validRsa = RSA.Create(2048);
        var badJwk = new JsonWebKey { Kty = "RSA", Kid = "bad-jwk", E = null, N = "abc" };
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badJwk, SigningAlgorithm = "RS256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
            },
            new[] { new SigningCredentials(validKey, "RS256") });

        var result = (await CreateGenerator(keys).CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kid.Should().Be("valid-key");
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_broken_active_signing_key_should_throw()
    {
        using var badRsa = new NullParametersRsa();
        using var validRsa = RSA.Create(2048);
        var badKey = new RsaSecurityKey(badRsa) { KeyId = "active-bad-key" };
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "RS256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
            },
            new[] { new SigningCredentials(badKey, "RS256") });

        Func<Task> act = () => CreateGenerator(keys).CreateJwkDocumentAsync();

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*active-bad-key*");
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_when_every_validation_key_is_skipped_should_throw()
    {
        using var badRsa = new NullParametersRsa();
        var badKey = new RsaSecurityKey(badRsa) { KeyId = "only-key" };

        var keys = new StubKeyMaterialService(new[]
        {
            new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "RS256" }
        });

        Func<Task> act = () => CreateGenerator(keys).CreateJwkDocumentAsync();

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*All configured validation keys*");
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_x509_rsa_certificate_should_publish_valid_jwk()
    {
        using var rsa = RSA.Create(2048);
        var rsaReq = new CertificateRequest("CN=rsa-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var rsaCert = rsaReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));

        var rsaKey = new X509SecurityKey(rsaCert);

        var keys = new StubKeyMaterialService(new[]
        {
            new SecurityKeyInfo { Key = rsaKey, SigningAlgorithm = "RS256" }
        });

        var result = (await CreateGenerator(keys).CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kty.Should().Be("RSA");
        result[0].x5t.Should().NotBeNullOrEmpty();
        result[0].e.Should().NotBeNullOrEmpty();
        result[0].n.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_null_signing_credential_entries_should_not_throw()
    {
        using var badRsa = new NullParametersRsa();
        using var validRsa = RSA.Create(2048);
        var badKey = new RsaSecurityKey(badRsa) { KeyId = "bad-key" };
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "RS256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
            },
            new SigningCredentials[] { null });

        var result = (await CreateGenerator(keys).CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kid.Should().Be("valid-key");
        keys.GetAllSigningCredentialsCallCount.Should().Be(1);
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_valid_keys_should_not_query_signing_credentials()
    {
        using var validRsa = RSA.Create(2048);
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(
            new[] { new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" } },
            new[] { new SigningCredentials(validKey, "RS256") });

        var result = (await CreateGenerator(keys).CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kid.Should().Be("valid-key");
        keys.GetAllSigningCredentialsCallCount.Should().Be(0);
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_broken_active_signing_key_without_key_id_should_throw()
    {
        using var badRsa = new NullParametersRsa();
        using var validRsa = RSA.Create(2048);
        var badKey = new RsaSecurityKey(badRsa);
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badKey, SigningAlgorithm = "RS256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
            },
            new[] { new SigningCredentials(badKey, "RS256") });

        Func<Task> act = () => CreateGenerator(keys).CreateJwkDocumentAsync();

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*(no kid)*'e'*");
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_ec_json_web_key_missing_crv_should_skip_bad_key_and_keep_valid_keys()
    {
        using var validRsa = RSA.Create(2048);
        var badEcJwk = new JsonWebKey { Kty = "EC", Kid = "bad-ec-jwk", Crv = null, X = "abc", Y = "def" };
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badEcJwk, SigningAlgorithm = "ES256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
            },
            new[] { new SigningCredentials(validKey, "RS256") });

        var result = (await CreateGenerator(keys).CreateJwkDocumentAsync()).ToList();

        result.Should().ContainSingle();
        result[0].kid.Should().Be("valid-key");
    }

    [Fact]
    public async Task CreateJwkDocumentAsync_with_active_ec_json_web_key_missing_crv_should_throw()
    {
        using var validRsa = RSA.Create(2048);
        var badEcJwk = new JsonWebKey { Kty = "EC", Kid = "active-ec-jwk", Crv = null, X = "abc", Y = "def" };
        var validKey = new RsaSecurityKey(validRsa) { KeyId = "valid-key" };

        var keys = new StubKeyMaterialService(
            new[]
            {
                new SecurityKeyInfo { Key = badEcJwk, SigningAlgorithm = "ES256" },
                new SecurityKeyInfo { Key = validKey, SigningAlgorithm = "RS256" }
            },
            new[] { new SigningCredentials(badEcJwk, "ES256") });

        Func<Task> act = () => CreateGenerator(keys).CreateJwkDocumentAsync();

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*active-ec-jwk*'crv'*");
    }

    private class DefaultResourceOwnerPasswordValidator : IResourceOwnerPasswordValidator
    {
        public Task ValidateAsync(ResourceOwnerPasswordValidationContext context) => Task.CompletedTask;
    }
}
