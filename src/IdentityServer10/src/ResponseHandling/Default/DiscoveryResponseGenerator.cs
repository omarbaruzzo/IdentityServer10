/*
 Copyright (c) 2024 OmarBaruzzo, Omar Baruzzo - https://github.com/omarbaruzzo/ 

 Copyright (c) 2018, Brock Allen & Dominick Baier. All rights reserved.

 Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information. 
 Source code and license this software can be found 

 The above copyright notice and this permission notice shall be included in all
 copies or substantial portions of the Software.
*/

using Microsoft.IdentityModel.Tokens;
using JsonWebKey = Microsoft.IdentityModel.Tokens.JsonWebKey;

namespace IdentityServer10.ResponseHandling;

/// <summary>
/// Default implementation of the discovery endpoint response generator
/// </summary>
/// <seealso cref="IdentityServer10.ResponseHandling.IDiscoveryResponseGenerator" />
public class DiscoveryResponseGenerator : IDiscoveryResponseGenerator
{
    /// <summary>
    /// The options
    /// </summary>
    protected readonly IdentityServerOptions Options;

    /// <summary>
    /// The extension grants validator
    /// </summary>
    protected readonly ExtensionGrantValidator ExtensionGrants;

    /// <summary>
    /// The key material service
    /// </summary>
    protected readonly IKeyMaterialService Keys;

    /// <summary>
    /// The resource owner validator
    /// </summary>
    protected readonly IResourceOwnerPasswordValidator ResourceOwnerValidator;

    /// <summary>
    /// The resource store
    /// </summary>
    protected readonly IResourceStore ResourceStore;

    /// <summary>
    /// The secret parsers
    /// </summary>
    protected readonly ISecretsListParser SecretParsers;

    /// <summary>
    /// The logger
    /// </summary>
    protected readonly ILogger Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscoveryResponseGenerator"/> class.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="resourceStore">The resource store.</param>
    /// <param name="keys">The keys.</param>
    /// <param name="extensionGrants">The extension grants.</param>
    /// <param name="secretParsers">The secret parsers.</param>
    /// <param name="resourceOwnerValidator">The resource owner validator.</param>
    /// <param name="logger">The logger.</param>
    public DiscoveryResponseGenerator(
        IdentityServerOptions options,
        IResourceStore resourceStore,
        IKeyMaterialService keys,
        ExtensionGrantValidator extensionGrants,
        ISecretsListParser secretParsers,
        IResourceOwnerPasswordValidator resourceOwnerValidator,
        ILogger<DiscoveryResponseGenerator> logger)
    {
        Options = options;
        ResourceStore = resourceStore;
        Keys = keys;
        ExtensionGrants = extensionGrants;
        SecretParsers = secretParsers;
        ResourceOwnerValidator = resourceOwnerValidator;
        Logger = logger;
    }

    /// <summary>
    /// Creates the discovery document.
    /// </summary>
    /// <param name="baseUrl">The base URL.</param>
    /// <param name="issuerUri">The issuer URI.</param>
    public virtual async Task<Dictionary<string, object>> CreateDiscoveryDocumentAsync(string baseUrl, string issuerUri)
    {
        var entries = new Dictionary<string, object>
        {
            { OidcConstants.Discovery.Issuer, issuerUri }
        };

        // jwks
        if (Options.Discovery.ShowKeySet)
        {
            if ((await Keys.GetValidationKeysAsync()).Any())
            {
                entries.Add(OidcConstants.Discovery.JwksUri, baseUrl + Constants.ProtocolRoutePaths.DiscoveryWebKeys);
            }
        }

        // endpoints
        if (Options.Discovery.ShowEndpoints)
        {
            if (Options.Endpoints.EnableAuthorizeEndpoint)
            {
                entries.Add(OidcConstants.Discovery.AuthorizationEndpoint, baseUrl + Constants.ProtocolRoutePaths.Authorize);
            }

            if (Options.Endpoints.EnableTokenEndpoint)
            {
                entries.Add(OidcConstants.Discovery.TokenEndpoint, baseUrl + Constants.ProtocolRoutePaths.Token);
            }

            if (Options.Endpoints.EnableUserInfoEndpoint)
            {
                entries.Add(OidcConstants.Discovery.UserInfoEndpoint, baseUrl + Constants.ProtocolRoutePaths.UserInfo);
            }

            if (Options.Endpoints.EnableEndSessionEndpoint)
            {
                entries.Add(OidcConstants.Discovery.EndSessionEndpoint, baseUrl + Constants.ProtocolRoutePaths.EndSession);
            }

            if (Options.Endpoints.EnableCheckSessionEndpoint)
            {
                entries.Add(OidcConstants.Discovery.CheckSessionIframe, baseUrl + Constants.ProtocolRoutePaths.CheckSession);
            }

            if (Options.Endpoints.EnableTokenRevocationEndpoint)
            {
                entries.Add(OidcConstants.Discovery.RevocationEndpoint, baseUrl + Constants.ProtocolRoutePaths.Revocation);
            }

            if (Options.Endpoints.EnableIntrospectionEndpoint)
            {
                entries.Add(OidcConstants.Discovery.IntrospectionEndpoint, baseUrl + Constants.ProtocolRoutePaths.Introspection);
            }

            if (Options.Endpoints.EnableDeviceAuthorizationEndpoint)
            {
                entries.Add(OidcConstants.Discovery.DeviceAuthorizationEndpoint, baseUrl + Constants.ProtocolRoutePaths.DeviceAuthorization);
            }

            if (Options.MutualTls.Enabled)
            {
                var mtlsEndpoints = new Dictionary<string, string>();

                if (Options.Endpoints.EnableTokenEndpoint)
                {
                    mtlsEndpoints.Add(OidcConstants.Discovery.TokenEndpoint, ConstructMtlsEndpoint(Constants.ProtocolRoutePaths.Token));
                }
                if (Options.Endpoints.EnableTokenRevocationEndpoint)
                {
                    mtlsEndpoints.Add(OidcConstants.Discovery.RevocationEndpoint, ConstructMtlsEndpoint(Constants.ProtocolRoutePaths.Revocation));
                }
                if (Options.Endpoints.EnableIntrospectionEndpoint)
                {
                    mtlsEndpoints.Add(OidcConstants.Discovery.IntrospectionEndpoint, ConstructMtlsEndpoint(Constants.ProtocolRoutePaths.Introspection));
                }
                if (Options.Endpoints.EnableDeviceAuthorizationEndpoint)
                {
                    mtlsEndpoints.Add(OidcConstants.Discovery.DeviceAuthorizationEndpoint, ConstructMtlsEndpoint(Constants.ProtocolRoutePaths.DeviceAuthorization));
                }

                if (mtlsEndpoints.Any())
                {
                    entries.Add(OidcConstants.Discovery.MtlsEndpointAliases, mtlsEndpoints);
                }

                string ConstructMtlsEndpoint(string endpoint)
                {
                    // path based
                    if (Options.MutualTls.DomainName.IsMissing())
                    {
                        return baseUrl + endpoint.Replace(Constants.ProtocolRoutePaths.ConnectPathPrefix, Constants.ProtocolRoutePaths.MtlsPathPrefix);
                    }

                    // domain based
                    if (Options.MutualTls.DomainName.Contains("."))
                    {
                        return $"https://{Options.MutualTls.DomainName}/{endpoint}";
                    }
                    // sub-domain based
                    else
                    {
                        var parts = baseUrl.Split("://");
                        return $"https://{Options.MutualTls.DomainName}.{parts[1]}{endpoint}";
                    }
                }
            }
        }

        // logout
        if (Options.Endpoints.EnableEndSessionEndpoint)
        {
            entries.Add(OidcConstants.Discovery.FrontChannelLogoutSupported, true);
            entries.Add(OidcConstants.Discovery.FrontChannelLogoutSessionSupported, true);
            entries.Add(OidcConstants.Discovery.BackChannelLogoutSupported, true);
            entries.Add(OidcConstants.Discovery.BackChannelLogoutSessionSupported, true);
        }

        // scopes and claims
        if (Options.Discovery.ShowIdentityScopes ||
            Options.Discovery.ShowApiScopes ||
            Options.Discovery.ShowClaims)
        {
            var resources = await ResourceStore.GetAllEnabledResourcesAsync();
            var scopes = new List<string>();

            // scopes
            if (Options.Discovery.ShowIdentityScopes)
            {
                scopes.AddRange(resources.IdentityResources.Where(x => x.ShowInDiscoveryDocument).Select(x => x.Name));
            }

            if (Options.Discovery.ShowApiScopes)
            {
                var apiScopes = from scope in resources.ApiScopes
                                where scope.ShowInDiscoveryDocument
                                select scope.Name;

                scopes.AddRange(apiScopes);
                scopes.Add(IdentityServerConstants.StandardScopes.OfflineAccess);
            }

            if (scopes.Any())
            {
                entries.Add(OidcConstants.Discovery.ScopesSupported, scopes.ToArray());
            }

            // claims
            if (Options.Discovery.ShowClaims)
            {
                var claims = new List<string>();

                // add non-hidden identity scopes related claims
                claims.AddRange(resources.IdentityResources.Where(x => x.ShowInDiscoveryDocument).SelectMany(x => x.UserClaims));
                claims.AddRange(resources.ApiResources.Where(x => x.ShowInDiscoveryDocument).SelectMany(x => x.UserClaims));
                claims.AddRange(resources.ApiScopes.Where(x => x.ShowInDiscoveryDocument).SelectMany(x => x.UserClaims));

                entries.Add(OidcConstants.Discovery.ClaimsSupported, claims.Distinct().ToArray());
            }
        }

        // grant types
        if (Options.Discovery.ShowGrantTypes)
        {
            var standardGrantTypes = new List<string>
            {
                OidcConstants.GrantTypes.AuthorizationCode,
                OidcConstants.GrantTypes.ClientCredentials,
                OidcConstants.GrantTypes.RefreshToken,
                OidcConstants.GrantTypes.Implicit
            };

            if (!(ResourceOwnerValidator is NotSupportedResourceOwnerPasswordValidator))
            {
                standardGrantTypes.Add(OidcConstants.GrantTypes.Password);
            }

            if (Options.Endpoints.EnableDeviceAuthorizationEndpoint)
            {
                standardGrantTypes.Add(OidcConstants.GrantTypes.DeviceCode);
            }

            var showGrantTypes = new List<string>(standardGrantTypes);

            if (Options.Discovery.ShowExtensionGrantTypes)
            {
                showGrantTypes.AddRange(ExtensionGrants.GetAvailableGrantTypes());
            }

            entries.Add(OidcConstants.Discovery.GrantTypesSupported, showGrantTypes.ToArray());
        }

        // response types
        if (Options.Discovery.ShowResponseTypes)
        {
            entries.Add(OidcConstants.Discovery.ResponseTypesSupported, Constants.SupportedResponseTypes.ToArray());
        }

        // response modes
        if (Options.Discovery.ShowResponseModes)
        {
            entries.Add(OidcConstants.Discovery.ResponseModesSupported, Constants.SupportedResponseModes.ToArray());
        }

        // misc
        if (Options.Discovery.ShowTokenEndpointAuthenticationMethods)
        {
            var types = SecretParsers.GetAvailableAuthenticationMethods().ToList();
            if (Options.MutualTls.Enabled)
            {
                types.Add(OidcConstants.EndpointAuthenticationMethods.TlsClientAuth);
                types.Add(OidcConstants.EndpointAuthenticationMethods.SelfSignedTlsClientAuth);
            }

            entries.Add(OidcConstants.Discovery.TokenEndpointAuthenticationMethodsSupported, types);
        }

        var signingCredentials = await Keys.GetAllSigningCredentialsAsync();
        if (signingCredentials.Any())
        {
            var signingAlgorithms = signingCredentials.Select(c => c.Algorithm).Distinct();
            entries.Add(OidcConstants.Discovery.IdTokenSigningAlgorithmsSupported, signingAlgorithms);
        }

        entries.Add(OidcConstants.Discovery.SubjectTypesSupported, new[] { "public" });
        entries.Add(OidcConstants.Discovery.CodeChallengeMethodsSupported, new[] { OidcConstants.CodeChallengeMethods.Plain, OidcConstants.CodeChallengeMethods.Sha256 });

        if (Options.Endpoints.EnableAuthorizeEndpoint)
        {
            entries.Add(OidcConstants.Discovery.RequestParameterSupported, true);

            if (Options.Endpoints.EnableJwtRequestUri)
            {
                entries.Add(OidcConstants.Discovery.RequestUriParameterSupported, true);
            }
        }

        if (Options.MutualTls.Enabled)
        {
            entries.Add(OidcConstants.Discovery.TlsClientCertificateBoundAccessTokens, true);
        }

        // custom entries
        if (!Options.Discovery.CustomEntries.EnumerableIsNullOrEmpty())
        {
            foreach ((string key, object value) in Options.Discovery.CustomEntries)
            {
                if (entries.ContainsKey(key))
                {
                    Logger.LogError("Discovery custom entry {key} cannot be added, because it already exists.", key);
                }
                else
                {
                    if (value is string customValueString)
                    {
                        if (customValueString.StartsWith("~/") && Options.Discovery.ExpandRelativePathsInCustomEntries)
                        {
                            entries.Add(key, baseUrl + customValueString.Substring(2));
                            continue;
                        }
                    }

                    entries.Add(key, value);
                }
            }
        }

        return entries;
    }

    /// <summary>
    /// Creates the JWK document.
    /// </summary>
    public virtual async Task<IEnumerable<Models.JsonWebKey>> CreateJwkDocumentAsync()
    {
        var validationKeys = (await Keys.GetValidationKeysAsync()).ToList();
        var activeSigningKeys = new ActiveSigningKeyLookup(Keys);

        var webKeys = new List<Models.JsonWebKey>();
        var skippedKeys = 0;

        foreach (var key in validationKeys)
        {
            if (key.Key is X509SecurityKey x509Key)
            {
                var cert64 = Convert.ToBase64String(x509Key.Certificate.RawData);
                var thumbprint = await TryEncodeKeyParameterAsync(x509Key.Certificate.GetCertHash(), "x5t", x509Key, x509Key.KeyId, activeSigningKeys);
                if (thumbprint is null)
                {
                    skippedKeys++;
                    continue;
                }

                if (x509Key.PublicKey is RSA rsa)
                {
                    var parameters = rsa.ExportParameters(false);
                    var exponent = await TryEncodeKeyParameterAsync(parameters.Exponent, "e", x509Key, x509Key.KeyId, activeSigningKeys);
                    if (exponent is null)
                    {
                        skippedKeys++;
                        continue;
                    }

                    var modulus = await TryEncodeKeyParameterAsync(parameters.Modulus, "n", x509Key, x509Key.KeyId, activeSigningKeys);
                    if (modulus is null)
                    {
                        skippedKeys++;
                        continue;
                    }

                    var rsaJsonWebKey = new Models.JsonWebKey
                    {
                        kty = "RSA",
                        use = "sig",
                        kid = x509Key.KeyId,
                        x5t = thumbprint,
                        e = exponent,
                        n = modulus,
                        x5c = new[] { cert64 },
                        alg = key.SigningAlgorithm
                    };
                    webKeys.Add(rsaJsonWebKey);
                }
                else if (x509Key.PublicKey is ECDsa ecdsa)
                {
                    var parameters = ecdsa.ExportParameters(false);
                    var x = await TryEncodeKeyParameterAsync(parameters.Q.X, "x", x509Key, x509Key.KeyId, activeSigningKeys);
                    if (x is null)
                    {
                        skippedKeys++;
                        continue;
                    }

                    var y = await TryEncodeKeyParameterAsync(parameters.Q.Y, "y", x509Key, x509Key.KeyId, activeSigningKeys);
                    if (y is null)
                    {
                        skippedKeys++;
                        continue;
                    }

                    var ecdsaJsonWebKey = new Models.JsonWebKey
                    {
                        kty = "EC",
                        use = "sig",
                        kid = x509Key.KeyId,
                        x5t = thumbprint,
                        x = x,
                        y = y,
                        crv = CryptoHelper.GetCrvValueFromCurve(parameters.Curve),
                        x5c = new[] { cert64 },
                        alg = key.SigningAlgorithm
                    };
                    webKeys.Add(ecdsaJsonWebKey);
                }
                else
                {
                    throw new InvalidOperationException($"key type: {x509Key.PublicKey.GetType().Name} not supported.");
                }
            }
            else if (key.Key is RsaSecurityKey rsaKey)
            {
                var parameters = rsaKey.Rsa?.ExportParameters(false) ?? rsaKey.Parameters;
                var exponent = await TryEncodeKeyParameterAsync(parameters.Exponent, "e", rsaKey, rsaKey.KeyId, activeSigningKeys);
                if (exponent is null)
                {
                    skippedKeys++;
                    continue;
                }

                var modulus = await TryEncodeKeyParameterAsync(parameters.Modulus, "n", rsaKey, rsaKey.KeyId, activeSigningKeys);
                if (modulus is null)
                {
                    skippedKeys++;
                    continue;
                }

                var webKey = new Models.JsonWebKey
                {
                    kty = "RSA",
                    use = "sig",
                    kid = rsaKey.KeyId,
                    e = exponent,
                    n = modulus,
                    alg = key.SigningAlgorithm
                };

                webKeys.Add(webKey);
            }
            else if (key.Key is ECDsaSecurityKey ecdsaKey)
            {
                var parameters = ecdsaKey.ECDsa.ExportParameters(false);
                var x = await TryEncodeKeyParameterAsync(parameters.Q.X, "x", ecdsaKey, ecdsaKey.KeyId, activeSigningKeys);
                if (x is null)
                {
                    skippedKeys++;
                    continue;
                }

                var y = await TryEncodeKeyParameterAsync(parameters.Q.Y, "y", ecdsaKey, ecdsaKey.KeyId, activeSigningKeys);
                if (y is null)
                {
                    skippedKeys++;
                    continue;
                }

                var ecdsaJsonWebKey = new Models.JsonWebKey
                {
                    kty = "EC",
                    use = "sig",
                    kid = ecdsaKey.KeyId,
                    x = x,
                    y = y,
                    crv = CryptoHelper.GetCrvValueFromCurve(parameters.Curve),
                    alg = key.SigningAlgorithm
                };
                webKeys.Add(ecdsaJsonWebKey);
            }
            else if (key.Key is JsonWebKey jsonWebKey)
            {
                if (!await ValidateJsonWebKeyAsync(jsonWebKey, activeSigningKeys))
                {
                    skippedKeys++;
                    continue;
                }

                var webKey = new Models.JsonWebKey
                {
                    kty = jsonWebKey.Kty,
                    use = jsonWebKey.Use ?? "sig",
                    kid = jsonWebKey.Kid,
                    x5t = jsonWebKey.X5t,
                    e = jsonWebKey.E,
                    n = jsonWebKey.N,
                    x5c = jsonWebKey.X5c?.Count == 0 ? null : jsonWebKey.X5c.ToArray(),
                    alg = jsonWebKey.Alg,
                    crv = jsonWebKey.Crv,
                    x = jsonWebKey.X,
                    y = jsonWebKey.Y
                };

                webKeys.Add(webKey);
            }
        }

        if (skippedKeys > 0 && webKeys.Count == 0)
        {
            throw new InvalidOperationException("All configured validation keys have missing or empty JWK parameters; cannot publish an empty JWKS.");
        }

        return webKeys;
    }

    private async Task<string> TryEncodeKeyParameterAsync(
        byte[] value,
        string jwkFieldName,
        SecurityKey securityKey,
        string keyId,
        ActiveSigningKeyLookup activeSigningKeys)
    {
        if (value is null || value.Length == 0)
        {
            await HandleInvalidKeyParameterAsync(securityKey, keyId, jwkFieldName, activeSigningKeys);
            return null;
        }

        return System.Buffers.Text.Base64Url.EncodeToString(value);
    }

    private async Task<bool> ValidateJsonWebKeyAsync(JsonWebKey jsonWebKey, ActiveSigningKeyLookup activeSigningKeys)
    {
        if (string.IsNullOrEmpty(jsonWebKey.Kty))
        {
            await HandleInvalidKeyParameterAsync(jsonWebKey, jsonWebKey.Kid, "kty", activeSigningKeys);
            return false;
        }

        if (string.Equals(jsonWebKey.Kty, "RSA", StringComparison.Ordinal))
        {
            if (string.IsNullOrEmpty(jsonWebKey.E))
            {
                await HandleInvalidKeyParameterAsync(jsonWebKey, jsonWebKey.Kid, "e", activeSigningKeys);
                return false;
            }

            if (string.IsNullOrEmpty(jsonWebKey.N))
            {
                await HandleInvalidKeyParameterAsync(jsonWebKey, jsonWebKey.Kid, "n", activeSigningKeys);
                return false;
            }
        }
        else if (string.Equals(jsonWebKey.Kty, "EC", StringComparison.Ordinal))
        {
            if (string.IsNullOrEmpty(jsonWebKey.Crv))
            {
                await HandleInvalidKeyParameterAsync(jsonWebKey, jsonWebKey.Kid, "crv", activeSigningKeys);
                return false;
            }

            if (string.IsNullOrEmpty(jsonWebKey.X))
            {
                await HandleInvalidKeyParameterAsync(jsonWebKey, jsonWebKey.Kid, "x", activeSigningKeys);
                return false;
            }

            if (string.IsNullOrEmpty(jsonWebKey.Y))
            {
                await HandleInvalidKeyParameterAsync(jsonWebKey, jsonWebKey.Kid, "y", activeSigningKeys);
                return false;
            }
        }

        return true;
    }

    private async Task HandleInvalidKeyParameterAsync(
        SecurityKey securityKey,
        string keyId,
        string jwkFieldName,
        ActiveSigningKeyLookup activeSigningKeys)
    {
        if (await activeSigningKeys.IsActiveSigningKeyAsync(securityKey, keyId))
        {
            var keyDisplay = string.IsNullOrEmpty(keyId) ? "(no kid)" : keyId;
            throw new InvalidOperationException(
                $"Active signing key '{keyDisplay}' is missing required JWK field '{jwkFieldName}'.");
        }

        Logger.LogWarning(
            "Skipping validation key '{KeyId}' because required JWK field '{JwkField}' is missing or empty.",
            keyId,
            jwkFieldName);
    }

    private sealed class ActiveSigningKeyLookup
    {
        private readonly IKeyMaterialService _keys;
        private HashSet<string> _activeKeyIds;
        private HashSet<SecurityKey> _activeKeys;

        public ActiveSigningKeyLookup(IKeyMaterialService keys)
        {
            _keys = keys;
        }

        public async Task<bool> IsActiveSigningKeyAsync(SecurityKey securityKey, string keyId)
        {
            if (_activeKeys is null)
            {
                var signingCredentials = await _keys.GetAllSigningCredentialsAsync() ?? Enumerable.Empty<SigningCredentials>();
                var activeKeyIds = new HashSet<string>(StringComparer.Ordinal);
                var activeKeys = new HashSet<SecurityKey>(ReferenceEqualityComparer.Instance);

                foreach (var credential in signingCredentials)
                {
                    if (credential is null)
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(credential.Kid))
                    {
                        activeKeyIds.Add(credential.Kid);
                    }

                    if (credential.Key is not null)
                    {
                        activeKeys.Add(credential.Key);
                    }
                }

                _activeKeyIds = activeKeyIds;
                _activeKeys = activeKeys;
            }

            if (securityKey is not null && _activeKeys.Contains(securityKey))
            {
                return true;
            }

            return !string.IsNullOrEmpty(keyId) && _activeKeyIds.Contains(keyId);
        }
    }
}
