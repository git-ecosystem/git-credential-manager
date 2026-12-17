using System;
using System.Collections.Generic;
using GitCredentialManager.Authentication.OAuth;
using GitCredentialManager.Tests.Objects;
using Xunit;

namespace GitCredentialManager.Tests
{
    public class GenericOAuthConfigTests
    {
        [Fact]
        public void GenericOAuthConfig_TryGet_Valid_ReturnsTrue()
        {
            var protocol = "https";
            var host = "example.com";
            var remoteUri = new Uri($"{protocol}://{host}");
            const string expectedClientId = "115845b0-77f8-4c06-a3dc-7d277381fad1";
            const string expectedClientSecret = "4D35385D9F24";
            const string expectedUserName = "TEST_USER";
            const string authzEndpoint = "/oauth/authorize";
            const string tokenEndpoint = "/oauth/token";
            const string deviceEndpoint = "/oauth/device";
            string[] expectedScopes = { "scope1", "scope2" };
            var expectedRedirectUri = new Uri("http://localhost:12345");
            var expectedAuthzEndpoint = new Uri(remoteUri, authzEndpoint);
            var expectedTokenEndpoint = new Uri(remoteUri, tokenEndpoint);
            var expectedDeviceEndpoint = new Uri(remoteUri, deviceEndpoint);

            string GetKey(string name) => $"{Constants.GitConfiguration.Credential.SectionName}.https://example.com.{name}";

            var trace = new NullTrace();
            var settings = new TestSettings
            {
                GitConfiguration = new TestGitConfiguration
                {
                    Global =
                    {
                        [GetKey(Constants.GitConfiguration.Credential.OAuthClientId)] = new[] { expectedClientId },
                        [GetKey(Constants.GitConfiguration.Credential.OAuthClientSecret)] = new[] { expectedClientSecret },
                        [GetKey(Constants.GitConfiguration.Credential.OAuthRedirectUri)] = new[] { expectedRedirectUri.ToString() },
                        [GetKey(Constants.GitConfiguration.Credential.OAuthScopes)] = new[] { string.Join(' ', expectedScopes) },
                        [GetKey(Constants.GitConfiguration.Credential.OAuthAuthzEndpoint)] = new[] { authzEndpoint },
                        [GetKey(Constants.GitConfiguration.Credential.OAuthTokenEndpoint)] = new[] { tokenEndpoint },
                        [GetKey(Constants.GitConfiguration.Credential.OAuthDeviceEndpoint)] = new[] { deviceEndpoint },
                        [GetKey(Constants.GitConfiguration.Credential.OAuthDefaultUserName)] = new[] { expectedUserName },
                    }
                },
                RemoteUri = remoteUri
            };

            var request = new GitRequest(new Dictionary<string, string> {
                {"protocol", protocol},
                {"host", host}, 
            });

            bool result = GenericOAuthConfig.TryGet(trace, settings, request, out GenericOAuthConfig config);

            Assert.True(result);
            Assert.Equal(expectedClientId, config.ClientId);
            Assert.Equal(expectedClientSecret, config.ClientSecret);
            Assert.Equal(expectedRedirectUri, config.RedirectUri);
            Assert.Equal(expectedScopes, config.Scopes);
            Assert.Equal(expectedAuthzEndpoint, config.Endpoints.AuthorizationEndpoint);
            Assert.Equal(expectedTokenEndpoint, config.Endpoints.TokenEndpoint);
            Assert.Equal(expectedDeviceEndpoint, config.Endpoints.DeviceAuthorizationEndpoint);
            Assert.Equal(expectedUserName, config.DefaultUserName);
            Assert.True(config.UseAuthHeader);
        }

        [Fact]
        public void GenericOAuthConfig_TryGet_ManualEndpointsWithoutClientId_ReportsMissingSetting()
        {
            var settings = new TestSettings
            {
                RemoteUri = new Uri("https://example.com"),
                GitConfiguration = new TestGitConfiguration
                {
                    Global =
                    {
                        ["credential.https://example.com.oauthAuthorizeEndpoint"] = ["/code/login/oauth/authorize"],
                        ["credential.https://example.com.oauthTokenEndpoint"] = ["/code/login/oauth/access_token"],
                    }
                }
            };
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https",
                ["host"] = "example.com"
            });

            var error = Assert.Throws<InvalidOperationException>(() =>
                GenericOAuthConfig.TryGet(new NullTrace(), settings, request, out _));

            Assert.Contains("oauthClientId", error.Message);
        }

        [Fact]
        public void GenericOAuthConfig_TryGet_Gitea()
        {
            var protocol = "https";
            var host = "example.com";
            var remoteUri = new Uri($"{protocol}://{host}");
            const string expectedClientId = GenericOAuthConfig.WellKnown.GiteaClientId;
            string[] expectedScopes = Array.Empty<string>();
            var expectedRedirectUri = GenericOAuthConfig.WellKnown.LocalIPv4RedirectUri;
            var expectedAuthzEndpoint = new Uri(remoteUri, GenericOAuthConfig.WellKnown.GiteaAuthzEndpoint);
            var expectedTokenEndpoint = new Uri(remoteUri, GenericOAuthConfig.WellKnown.GiteaTokenEndpoint);

            var trace = new NullTrace();
            var settings = new TestSettings
            {
                RemoteUri = remoteUri
            };

            var request = new GitRequest(new Dictionary<string, string> {
                {"protocol", protocol},
                {"host", host},
                {"wwwauth", "Basic realm=\"Gitea\""}
            });

            bool result = GenericOAuthConfig.TryGet(trace, settings, request, out GenericOAuthConfig config);

            Assert.True(result);
            Assert.Equal(expectedClientId, config.ClientId);
            Assert.Equal(expectedRedirectUri, config.RedirectUri);
            Assert.Equal(expectedScopes, config.Scopes);
            Assert.Equal(expectedAuthzEndpoint, config.Endpoints.AuthorizationEndpoint);
            Assert.Equal(expectedTokenEndpoint, config.Endpoints.TokenEndpoint);
        }

        [Theory]
        [InlineData("", "/login/oauth/authorize", "/login/oauth/access_token")]
        [InlineData("/test/test.git", "/login/oauth/authorize", "/login/oauth/access_token")]
        [InlineData("/git/test/test.git", "/git/login/oauth/authorize", "/git/login/oauth/access_token")]
        [InlineData("/sub/git/test/test.git", "/sub/git/login/oauth/authorize", "/sub/git/login/oauth/access_token")]
        public void GenericOAuthConfig_TryGet_Gitea_PreservesDeploymentPrefix(
            string path, string expectedAuthzPath, string expectedTokenPath)
        {
            var protocol = "https";
            var host = "example.com";
            var remoteUri = new Uri($"{protocol}://{host}{path}");
            var expectedAuthzEndpoint = new Uri($"{protocol}://{host}{expectedAuthzPath}");
            var expectedTokenEndpoint = new Uri($"{protocol}://{host}{expectedTokenPath}");

            var trace = new NullTrace();
            var settings = new TestSettings
            {
                RemoteUri = remoteUri
            };

            var request = new GitRequest(new Dictionary<string, string> {
                {"protocol", protocol},
                {"host", host},
                {"path", path},
                {"wwwauth", "Basic realm=\"Gitea\""}
            });

            bool result = GenericOAuthConfig.TryGet(trace, settings, request, out GenericOAuthConfig config);

            Assert.True(result);
            Assert.Equal(expectedAuthzEndpoint, config.Endpoints.AuthorizationEndpoint);
            Assert.Equal(expectedTokenEndpoint, config.Endpoints.TokenEndpoint);
        }

        [Theory]
        [InlineData("query", OAuth2ResponseMode.Query)]
        [InlineData("fragment", OAuth2ResponseMode.Fragment)]
        [InlineData("form_post", OAuth2ResponseMode.FormPost)]
        [InlineData("FORM_POST", OAuth2ResponseMode.FormPost)]
        public void GenericOAuthConfig_TryGet_ParsesResponseMode(string value, OAuth2ResponseMode expected)
        {
            bool result = TryGetWithResponseMode(value, out GenericOAuthConfig config);

            Assert.True(result);
            Assert.Equal(expected, config.ResponseMode);
        }

        [Fact]
        public void GenericOAuthConfig_TryGet_InvalidResponseMode_FallsBackToDefault()
        {
            bool result = TryGetWithResponseMode("bogus", out GenericOAuthConfig config);

            Assert.True(result);
            Assert.Equal(OAuth2ResponseMode.Default, config.ResponseMode);
        }

        [Fact]
        public void GenericOAuthConfig_TryGet_ResponseModeUnset_UsesDefault()
        {
            bool result = TryGetWithResponseMode(null, out GenericOAuthConfig config);

            Assert.True(result);
            Assert.Equal(OAuth2ResponseMode.Default, config.ResponseMode);
        }

        private static bool TryGetWithResponseMode(string responseMode, out GenericOAuthConfig config)
        {
            const string protocol = "https";
            const string host = "example.com";
            var remoteUri = new Uri($"{protocol}://{host}");

            string GetKey(string name) => $"{Constants.GitConfiguration.Credential.SectionName}.https://example.com.{name}";

            var trace = new NullTrace();
            var gitConfig = new TestGitConfiguration
            {
                Global =
                {
                    [GetKey(Constants.GitConfiguration.Credential.OAuthClientId)] = new[] { "client-id" },
                    [GetKey(Constants.GitConfiguration.Credential.OAuthAuthzEndpoint)] = new[] { "/oauth/authorize" },
                    [GetKey(Constants.GitConfiguration.Credential.OAuthTokenEndpoint)] = new[] { "/oauth/token" },
                }
            };

            if (responseMode != null)
            {
                gitConfig.Global[GetKey(Constants.GitConfiguration.Credential.OAuthResponseMode)] = new[] { responseMode };
            }

            var settings = new TestSettings
            {
                GitConfiguration = gitConfig,
                RemoteUri = remoteUri
            };

            var input = new GitRequest(new Dictionary<string, string>
            {
                {"protocol", protocol},
                {"host", host},
            });

            return GenericOAuthConfig.TryGet(trace, settings, input, out config);
        }
    }
}
