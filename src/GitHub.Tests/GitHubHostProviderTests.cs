using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GitCredentialManager;
using GitCredentialManager.Authentication.OAuth;
using GitCredentialManager.Tests.Objects;
using Moq;
using Xunit;

namespace GitHub.Tests
{
    public class GitHubHostProviderTests
    {
        [Theory]
        [InlineData("https://github.com", true)]
        [InlineData("https://gitHUB.CoM", true)]
        [InlineData("https://GITHUB.COM", true)]
        [InlineData("https://gist.github.com", true)]
        [InlineData("https://foogithub.com", false)]
        [InlineData("https://api.github.com", false)]
        [InlineData("https://api.gist.github.com", false)]
        [InlineData("https://foogist.github.com", false)]
        public void GitHubHostProvider_IsGitHubDotCom(string request, bool expected)
        {
            Assert.Equal(expected, GitHubHostProvider.IsGitHubDotCom(new Uri(request)));
        }

        [Theory]
        [InlineData("https://ghe.com", false)]
        [InlineData("https://ocToCoRp.gHe.CoM", true)]
        [InlineData("https://OCTOCORP.GHE.COM", true)]
        [InlineData("https://fooghe.com", false)]
        public void GitHubHostProvider_IsGitHubProxima(string request, bool expected)
        {
            Assert.Equal(expected, GitHubHostProvider.IsGitHubProxima(new Uri(request)));
        }

        [Theory]
        [InlineData("https://ghe.com", false, null)]
        [InlineData("https://ocToCoRp.gHe.CoM", true, "octocorp")]
        [InlineData("https://OCTOCORP.GHE.COM", true, "octocorp")]
        [InlineData("https://fooghe.com", false, null)]
        public void GitHubHostProvider_IsGitHubProxima_ReturnsSubdomain(string request, bool expected, string expectedSubdomain)
        {
            Assert.Equal(expected, GitHubHostProvider.IsGitHubProxima(new Uri(request), out string subdomain));
            Assert.Equal(expectedSubdomain, subdomain);
        }

        [Theory]
        // We report that we support unencrypted HTTP here so that we can fail and
        // show a helpful error message in the call to `GenerateCredentialAsync` instead.
        [InlineData("http", "github.com", true)]
        [InlineData("http", "gist.github.com", true)]
        [InlineData("ssh", "github.com", false)]
        [InlineData("https", "example.com", false)]

        [InlineData("https", "github.com", true)]
        [InlineData("https", "github.con", false)] // No support of phony similar tld.
        [InlineData("https", "gist.github.con", false)] // No support of phony similar tld.
        [InlineData("https", "foogithub.com", false)] // No support of non github.com domains.
        [InlineData("https", "api.github.com", false)] // No support of github.com subdomains.
        [InlineData("https", "gist.github.com", true)] // Except gists.
        [InlineData("https", "GiST.GitHub.Com", true)]
        [InlineData("https", "GitHub.Com", true)]

        [InlineData("https", "octocorp.ghe.com", true)] // Proxima
        [InlineData("https", "octocorp.GhE.cOm", true)]
        [InlineData("https", "octocorpghe.cOm", false)] // Not a proper Proxima subdomain

        [InlineData("http", "github.my-company-server.com", true)]
        [InlineData("http", "gist.github.my-company-server.com", true)]
        [InlineData("https", "github.my-company-server.com", true)]
        [InlineData("https", "gist.github.my-company-server.com", true)]
        [InlineData("https", "gist.my-company-server.com", false)]
        [InlineData("https", "my-company-server.com", false)]
        [InlineData("https", "github.my.company.server.com", true)]
        [InlineData("https", "foogithub.my-company-server.com", false)]
        [InlineData("https", "api.github.my-company-server.com", false)]
        [InlineData("https", "gist.github.my.company.server.com", true)]
        [InlineData("https", "GitHub.My-Company-Server.Com", true)]
        [InlineData("https", "GiST.GitHub.My-Company-Server.com", true)]
        public void GitHubHostProvider_IsSupported(string protocol, string host, bool expected)
        {
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = protocol,
                ["host"] = host,
            });

            var provider = new GitHubHostProvider(new TestCommandContext());
            Assert.Equal(expected, provider.IsSupported(request));
        }

        [Theory]
        [InlineData("https", "github.com", "https://github.com")]
        [InlineData("https", "GitHub.Com", "https://github.com")]
        [InlineData("https", "gist.github.com", "https://github.com")]
        [InlineData("https", "GiST.GitHub.Com", "https://github.com")]
        [InlineData("https", "github.my-company-server.com", "https://github.my-company-server.com")]
        [InlineData("https", "GitHub.My-Company-Server.Com", "https://github.my-company-server.com")]
        [InlineData("https", "gist.github.my-company-server.com", "https://github.my-company-server.com")]
        [InlineData("https", "GiST.GitHub.My-Company-Server.Com", "https://github.my-company-server.com")]
        [InlineData("https", "github.my.company.server.com", "https://github.my.company.server.com")]
        [InlineData("https", "GitHub.My.Company.Server.Com", "https://github.my.company.server.com")]
        [InlineData("https", "gist.github.my.company.server.com", "https://github.my.company.server.com")]
        [InlineData("https", "GiST.GitHub.My.Company.Server.Com", "https://github.my.company.server.com")]
        public void GitHubHostProvider_GetCredentialServiceUrl(string protocol, string host, string expectedService)
        {
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = protocol,
                ["host"] = host,
            });

            var provider = new GitHubHostProvider(new TestCommandContext());
            Assert.Equal(expectedService, provider.GetServiceName(request));
        }

        [Theory]
        [InlineData(null, 2, "token-a", 1)]
        [InlineData("false", 2, "token-a", 1)]
        [InlineData("true", 1, "token-b", 0)]
        public async Task GitHubHostProvider_UseHostCache_StoreGetErase(
            string value, int storedCount, string expectedToken, int remainingCount)
        {
            var context = new TestCommandContext();
            if (value is not null)
            {
                context.Git.Configuration.Global["credential.gitHubUseHostCache"] = new[] {value};
            }

            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));
            var requestA = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/a.git",
                ["username"] = "alice", ["password"] = "token-a",
            });
            var requestB = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/b.git",
                ["username"] = "alice", ["password"] = "token-b",
            });

            await provider.StoreCredentialAsync(requestA);
            await provider.StoreCredentialAsync(requestB);
            Assert.Equal(storedCount, context.CredentialStore.Count);

            GitResponse response = await provider.GetCredentialAsync(requestA);
            Assert.Equal("alice", response.Credential.Account);
            Assert.Equal(expectedToken, response.Credential.Password);

            await provider.EraseCredentialAsync(requestA);
            Assert.Equal(remainingCount, context.CredentialStore.Count);
        }

        [Fact]
        public async Task GitHubHostProvider_UseHostCache_EnumeratesSharedAccountsWithOriginalRemote()
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubUseHostCache"] = new[] {"true"};
            var remoteUri = new Uri("https://github.com/org/a.git");
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);
            ghAuthMock.Setup(x => x.SelectAccountAsync(remoteUri, new[] {"alice", "bob"}))
                .ReturnsAsync("bob");
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict), ghAuthMock.Object);
            context.CredentialStore.Add("https://github.com", "alice", "token-a");
            context.CredentialStore.Add("https://github.com", "bob", "token-b");

            var response = await provider.GetCredentialAsync(new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/a.git",
            }));

            Assert.Equal("bob", response.Credential.Account);
            Assert.Equal("token-b", response.Credential.Password);
            ghAuthMock.VerifyAll();
        }

        [Theory]
        [InlineData("")]
        [InlineData("invalid")]
        public void GitHubHostProvider_UseHostCache_RejectsInvalidBoolean(string value)
        {
            var context = new TestCommandContext();
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.UseHostCache] = value;
            var provider = new GitHubHostProvider(context);
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
            });

            Assert.Throws<ArgumentException>(() => provider.GetServiceName(request));
        }

        [Theory]
        [InlineData("false", "true", null, "https://github.com")]
        [InlineData("true", "false", null, "https://github.com/org/repo.git")]
        [InlineData("false", "false", "true", "https://github.com")]
        [InlineData("true", "true", "false", "https://github.com/org/repo.git")]
        public void GitHubHostProvider_UseHostCache_RespectsSettingPrecedence(
            string configuredValue, string scopedValue, string environmentValue, string expectedService)
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubUseHostCache"] = new[] {configuredValue};
            context.Git.Configuration.Global["credential.https://github.com/org.gitHubUseHostCache"] = new[] {scopedValue};
            if (environmentValue is not null)
            {
                context.Environment.Variables[GitHubConstants.EnvironmentVariables.UseHostCache] = environmentValue;
            }
            var provider = new GitHubHostProvider(context);
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
            });
            context.Settings.RemoteUri = request.GetRemoteUri();

            Assert.Equal(expectedService, provider.GetServiceName(request));
        }

        [Theory]
        [InlineData("https", "github.com", "https://github.com")]
        [InlineData("https", "github.example.com:8443", "https://github.example.com:8443")]
        [InlineData("http", "github.example.com:8080", "http://github.example.com:8080")]
        public void GitHubHostProvider_UseHostCache_PreservesAuthority(
            string protocol, string host, string service)
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubUseHostCache"] = new[] {"true"};
            var provider = new GitHubHostProvider(context);
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = protocol, ["host"] = host, ["path"] = "org/repo.git",
            });

            Assert.Equal(service, provider.GetServiceName(request));
        }

        [Fact]
        public async Task GitHubHostProvider_UseHostCache_EarlyPatStorageUsesHost()
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubUseHostCache"] = new[] {"true"};
            var remoteUri = new Uri("https://github.com/org/repo.git");
            var authMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);
            authMock.Setup(x => x.GetAuthenticationAsync(remoteUri, "alice", It.IsAny<AuthenticationModes>()))
                .ReturnsAsync(new AuthenticationPromptResult(
                    AuthenticationModes.Basic, new GitCredential("alice", "dummy-password")));
            var apiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            apiMock.Setup(x => x.CreatePersonalAccessTokenAsync(
                    remoteUri, "alice", "dummy-password", null, It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync(new AuthenticationResult(GitHubAuthenticationResultType.Success, "dummy-pat"));
            apiMock.Setup(x => x.GetUserInfoAsync(remoteUri, "dummy-pat"))
                .ReturnsAsync(new GitHubUserInfo {Login = "alice"});
            var provider = new GitHubHostProvider(context, apiMock.Object, authMock.Object);

            await provider.GetCredentialAsync(new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
                ["username"] = "alice",
            }));

            Assert.True(context.CredentialStore.TryGet("https://github.com", "alice", out TestCredential credential));
            Assert.Equal("dummy-pat", credential.Password);
            Assert.Equal(1, context.CredentialStore.Count);
            authMock.VerifyAll();
            apiMock.VerifyAll();
        }


        [Theory]
        [InlineData("https://example.com", "browser", AuthenticationModes.Browser)]
        [InlineData("https://github.com", "NOT-A-REAL-VALUE", GitHubConstants.DotComAuthenticationModes)]
        [InlineData("https://GitHub.Com", "NOT-A-REAL-VALUE", GitHubConstants.DotComAuthenticationModes)]
        [InlineData("https://github.com", "none", GitHubConstants.DotComAuthenticationModes)]
        [InlineData("https://GitHub.Com", "none", GitHubConstants.DotComAuthenticationModes)]
        [InlineData("https://github.com", null, GitHubConstants.DotComAuthenticationModes)]
        [InlineData("https://GitHub.Com", null, GitHubConstants.DotComAuthenticationModes)]
        [InlineData("https://gist.github.com", null, GitHubConstants.DotComAuthenticationModes)]
        [InlineData("https://GIST.GITHUB.COM", null, GitHubConstants.DotComAuthenticationModes)]
        public async Task GitHubHostProvider_GetSupportedAuthenticationModes(string uriString, string gitHubAuthModes, AuthenticationModes expectedModes)
        {
            var targetUri = new Uri(uriString);

            var context = new TestCommandContext { };
            if (gitHubAuthModes != null)
                context.Environment.Variables.Add(GitHubConstants.EnvironmentVariables.AuthenticationModes, gitHubAuthModes);

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            AuthenticationModes actualModes = await provider.GetSupportedAuthenticationModesAsync(targetUri);

            Assert.Equal(expectedModes, actualModes);
        }

        [Theory]
        [InlineData("https://example.com", null, "0.1", false, AuthenticationModes.Pat)]
        [InlineData("https://example.com", null, "0.1", true, AuthenticationModes.Basic | AuthenticationModes.Pat)]
        [InlineData("https://example.com", null, "100.0", false, AuthenticationModes.OAuth | AuthenticationModes.Pat)]
        [InlineData("https://example.com", null, "100.0", true, AuthenticationModes.All)]
        [InlineData("https://example.com", null, null, false, AuthenticationModes.OAuth | AuthenticationModes.Pat)]
        [InlineData("https://example.com", null, "", false, AuthenticationModes.OAuth | AuthenticationModes.Pat)]
        [InlineData("https://example.com", null, " ", false, AuthenticationModes.OAuth | AuthenticationModes.Pat)]
        public async Task GitHubHostProvider_GetSupportedAuthenticationModes_WithMetadata(string uriString, string gitHubAuthModes,
            string installedVersion, bool verifiablePasswordAuthentication, AuthenticationModes expectedModes)
        {
            var targetUri = new Uri(uriString);

            var context = new TestCommandContext { };
            if (gitHubAuthModes != null)
                context.Environment.Variables.Add(GitHubConstants.EnvironmentVariables.AuthenticationModes, gitHubAuthModes);

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);

            var metaInfo = new GitHubMetaInfo
            {
                InstalledVersion = installedVersion,
                VerifiablePasswordAuthentication = verifiablePasswordAuthentication
            };
            ghApiMock.Setup(x => x.GetMetaInfoAsync(targetUri)).ReturnsAsync(metaInfo);

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            AuthenticationModes actualModes = await provider.GetSupportedAuthenticationModesAsync(targetUri);

            Assert.Equal(expectedModes, actualModes);
        }

        [Fact]
        public async Task GitHubHostProvider_GetCredentialAsync_NoCredentials_NoUserNoHeaders_PromptsUser()
        {
            var request = new GitRequest(
                new Dictionary<string, string>
                {
                    ["protocol"] = "https",
                    ["host"] = "github.com",
                }
            );

            var newCredential = new GitCredential("alice", "password");

            var context = new TestCommandContext();
            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);
            ghAuthMock.Setup(x => x.GetAuthenticationAsync(
                    It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<AuthenticationModes>()))
                .ReturnsAsync(new AuthenticationPromptResult(AuthenticationModes.Pat, newCredential));

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            var result = await provider.GetCredentialAsync(request);
            ICredential credential = result.Credential;

            Assert.Equal(credential.Account, newCredential.Account);
            Assert.Equal(credential.Password, newCredential.Password);
            ghAuthMock.Verify(x => x.GetAuthenticationAsync(
                new Uri("https://github.com"), null, It.IsAny<AuthenticationModes>()),
                Times.Once);
        }

        [Fact]
        public async Task GitHubHostProvider_GetCredentialAsync_InputUser_ReturnsCredentialForUser()
        {
            var request = new GitRequest(
                new Dictionary<string, string>
                {
                    ["protocol"] = "https",
                    ["host"]     = "github.com",
                    ["username"] = "alice"
                }
            );

            var context = new TestCommandContext();
            context.CredentialStore.Add("https://github.com", "alice", "letmein123");
            context.CredentialStore.Add("https://github.com", "bob", "secret123");

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            var result = await provider.GetCredentialAsync(request);
            ICredential credential = result.Credential;

            Assert.NotNull(result);
            Assert.Equal("alice", credential.Account);
            Assert.Equal("letmein123", credential.Password);
        }

        [Fact]
        public async Task GitHubHostProvider_GetCredentialAsync_OneDomainAccount_ReturnsCredentialForRealmAccount()
        {
            var request = new GitRequest(
                new Dictionary<string, string>
                {
                    ["protocol"] = "https",
                    ["host"]     = "github.com",
                    ["wwwauth"]  = "Basic realm=\"GitHub\" domain_hint=\"contoso\"",
                }
            );

            var context = new TestCommandContext();
            context.CredentialStore.Add("https://github.com", "alice", "letmein123");
            context.CredentialStore.Add("https://github.com", "bob_contoso", "secret123");
            context.CredentialStore.Add("https://github.com", "test_fabrikam", "hidden_value");

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            var result = await provider.GetCredentialAsync(request);
            ICredential credential = result.Credential;

            Assert.NotNull(result);
            Assert.Equal("bob_contoso", credential.Account);
            Assert.Equal("secret123", credential.Password);
        }

        [Fact]
        public async Task GitHubHostProvider_GetCredentialAsync_MultipleDomainAccounts_PromptForAccountAndReturnCredentialForAccount()
        {
            var request = new GitRequest(
                new Dictionary<string, string>
                {
                    ["protocol"] = "https",
                    ["host"]     = "github.com",
                    ["wwwauth"]  = "Basic realm=\"GitHub\" domain_hint=\"contoso\"",
                }
            );

            var context = new TestCommandContext();
            context.CredentialStore.Add("https://github.com", "alice", "letmein123");
            context.CredentialStore.Add("https://github.com", "bob_contoso", "secret123");
            context.CredentialStore.Add("https://github.com", "john_contoso", "who_knows");

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);

            ghAuthMock.Setup(x => x.SelectAccountAsync(It.IsAny<Uri>(), It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync("john_contoso");

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            var result = await provider.GetCredentialAsync(request);
            ICredential credential = result.Credential;

            Assert.NotNull(result);
            Assert.Equal("john_contoso", credential.Account);
            Assert.Equal("who_knows", credential.Password);

            ghAuthMock.Verify(x => x.SelectAccountAsync(
                    new Uri("https://github.com"), new[] { "bob_contoso", "john_contoso" }),
                Times.Once
            );
        }

        [Fact]
        public async Task GitHubHostProvider_GetCredentialAsync_MultipleDomainAccounts_PromptForAccountNewAccount()
        {
            var request = new GitRequest(
                new Dictionary<string, string>
                {
                    ["protocol"] = "https",
                    ["host"]     = "github.com",
                    ["wwwauth"]  = "Basic realm=\"GitHub\" domain_hint=\"contoso\"",
                }
            );

            var newCredential = new GitCredential("alice", "password");

            var context = new TestCommandContext();
            context.CredentialStore.Add("https://github.com", "alice", "letmein123");
            context.CredentialStore.Add("https://github.com", "bob_contoso", "secret123");
            context.CredentialStore.Add("https://github.com", "john_contoso", "who_knows");

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);

            ghAuthMock.Setup(x => x.SelectAccountAsync(It.IsAny<Uri>(), It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync((string)null);

            ghAuthMock.Setup(x => x.GetAuthenticationAsync(
                    It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<AuthenticationModes>()))
                .ReturnsAsync(new AuthenticationPromptResult(AuthenticationModes.Pat, newCredential));

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            var result = await provider.GetCredentialAsync(request);
            ICredential credential = result.Credential;

            Assert.Equal(newCredential.Account, credential.Account);
            Assert.Equal(newCredential.Password, credential.Password);

            ghAuthMock.Verify(x => x.GetAuthenticationAsync(
                    new Uri("https://github.com"), null, It.IsAny<AuthenticationModes>()),
                Times.Once);
            ghAuthMock.Verify(x => x.SelectAccountAsync(
                    new Uri("https://github.com"), new[] { "bob_contoso", "john_contoso" }),
                Times.Once
            );
        }

        [Fact]
        public async Task GitHubHostProvider_GenerateCredentialAsync_UnencryptedHttp_ThrowsException()
        {
            var remoteUri = new Uri("http://github.com");

            var context = new TestCommandContext();
            var ghApi = Mock.Of<IGitHubRestApi>();
            var ghAuth = Mock.Of<IGitHubAuthentication>();

            var provider = new GitHubHostProvider(context, ghApi, ghAuth);

            await Assert.ThrowsAsync<Exception>(() => provider.GenerateCredentialAsync(remoteUri, null));
        }

        [Fact]
        public async Task GitHubHostProvider_GenerateCredentialAsync_Browser_ReturnsCredential()
        {
            var remoteUri = new Uri("https://github.com");
            var expectedTargetUri = new Uri("https://github.com/");
            IEnumerable<string> expectedOAuthScopes = new[]
            {
                GitHubConstants.OAuthScopes.Repo,
                GitHubConstants.OAuthScopes.Gist,
                GitHubConstants.OAuthScopes.Workflow,
            };

            var expectedUserName = "john.doe";
            var tokenValue = "OAUTH-TOKEN";
            var response = new OAuth2TokenResult(tokenValue, "bearer");

            var context = new TestCommandContext();

            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);
            ghAuthMock.Setup(x => x.GetAuthenticationAsync(expectedTargetUri, null, It.IsAny<AuthenticationModes>()))
                      .ReturnsAsync(new AuthenticationPromptResult(AuthenticationModes.Browser));

            ghAuthMock.Setup(x => x.GetOAuthTokenViaBrowserAsync(expectedTargetUri, It.IsAny<IEnumerable<string>>(), It.IsAny<string>()))
                      .ReturnsAsync(response);

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            ghApiMock.Setup(x => x.GetUserInfoAsync(expectedTargetUri, tokenValue))
                     .ReturnsAsync(new GitHubUserInfo{Login = expectedUserName});

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            ICredential credential = await provider.GenerateCredentialAsync(remoteUri, null);

            Assert.NotNull(credential);
            Assert.Equal(expectedUserName, credential.Account);
            Assert.Equal(tokenValue, credential.Password);

            ghAuthMock.Verify(
                x => x.GetOAuthTokenViaBrowserAsync(
                    expectedTargetUri, expectedOAuthScopes, null),
                Times.Once);
        }

        [Fact]
        public async Task GitHubHostProvider_GenerateCredentialAsync_Browser_LoginHint_IncludesHintAndReturnsCredential()
        {
            var expectedTargetUri = new Uri("https://github.com/");
            IEnumerable<string> expectedOAuthScopes = new[]
            {
                GitHubConstants.OAuthScopes.Repo,
                GitHubConstants.OAuthScopes.Gist,
                GitHubConstants.OAuthScopes.Workflow,
            };

            var expectedUserName = "john.doe";
            var tokenValue = "OAUTH-TOKEN";
            var response = new OAuth2TokenResult(tokenValue, "bearer");

            var context = new TestCommandContext();

            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);
            ghAuthMock.Setup(x => x.GetAuthenticationAsync(expectedTargetUri, expectedUserName, It.IsAny<AuthenticationModes>()))
                      .ReturnsAsync(new AuthenticationPromptResult(AuthenticationModes.Browser));

            ghAuthMock.Setup(x => x.GetOAuthTokenViaBrowserAsync(expectedTargetUri, It.IsAny<IEnumerable<string>>(), It.IsAny<string>()))
                      .ReturnsAsync(response);

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            ghApiMock.Setup(x => x.GetUserInfoAsync(expectedTargetUri, tokenValue))
                     .ReturnsAsync(new GitHubUserInfo{Login = expectedUserName});

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            ICredential credential = await provider.GenerateCredentialAsync(expectedTargetUri, expectedUserName);

            Assert.NotNull(credential);
            Assert.Equal(expectedUserName, credential.Account);
            Assert.Equal(tokenValue, credential.Password);

            ghAuthMock.Verify(
                x => x.GetOAuthTokenViaBrowserAsync(
                    expectedTargetUri, expectedOAuthScopes, expectedUserName),
                Times.Once);
        }

        [Fact]
        public async Task GitHubHostProvider_GenerateCredentialAsync_Basic_1FAOnly_ReturnsCredential()
        {
            var remoteUri = new Uri("https://github.com");
            var expectedTargetUri = new Uri("https://github.com/");
            var expectedUserName = "john.doe";
            var expectedPassword = "letmein123"; // [SuppressMessage("Microsoft.Security", "CS001:SecretInline", Justification="Fake credential")]
            IEnumerable<string> expectedPatScopes = new[]
            {
                GitHubConstants.TokenScopes.Gist,
                GitHubConstants.TokenScopes.Repo,
            };

            var patValue = "PERSONAL-ACCESS-TOKEN";
            var response = new AuthenticationResult(GitHubAuthenticationResultType.Success, patValue);

            var context = new TestCommandContext();

            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);
            ghAuthMock.Setup(x => x.GetAuthenticationAsync(expectedTargetUri, null, It.IsAny<AuthenticationModes>()))
                      .ReturnsAsync(new AuthenticationPromptResult(
                          AuthenticationModes.Basic, new GitCredential(expectedUserName, expectedPassword)));

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            ghApiMock.Setup(x => x.CreatePersonalAccessTokenAsync(expectedTargetUri, expectedUserName, expectedPassword, null, It.IsAny<IEnumerable<string>>()))
                     .ReturnsAsync(response);
            ghApiMock.Setup(x => x.GetUserInfoAsync(expectedTargetUri, patValue))
                     .ReturnsAsync(new GitHubUserInfo{Login = expectedUserName});

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            ICredential credential = await provider.GenerateCredentialAsync(remoteUri, null);

            Assert.NotNull(credential);
            Assert.Equal(expectedUserName, credential.Account);
            Assert.Equal(patValue, credential.Password);

            ghApiMock.Verify(
                x => x.CreatePersonalAccessTokenAsync(
                    expectedTargetUri, expectedUserName, expectedPassword, null, expectedPatScopes),
                Times.Once);
        }

        [Fact]
        public async Task GitHubHostProvider_GenerateCredentialAsync_Basic_2FARequired_ReturnsCredential()
        {
            var remoteUri = new Uri("https://github.com");
            var expectedTargetUri = new Uri("https://github.com/");
            var expectedUserName = "john.doe";
            var expectedPassword = "letmein123";  // [SuppressMessage("Microsoft.Security", "CS001:SecretInline", Justification="Fake credential")]
            var expectedAuthCode = "123456";
            IEnumerable<string> expectedPatScopes = new[]
            {
                GitHubConstants.TokenScopes.Gist,
                GitHubConstants.TokenScopes.Repo,
            };

            var patValue = "PERSONAL-ACCESS-TOKEN";
            var response1 = new AuthenticationResult(GitHubAuthenticationResultType.TwoFactorApp);
            var response2 = new AuthenticationResult(GitHubAuthenticationResultType.Success, patValue);

            var context = new TestCommandContext();

            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);
            ghAuthMock.Setup(x => x.GetAuthenticationAsync(expectedTargetUri, null, It.IsAny<AuthenticationModes>()))
                      .ReturnsAsync(new AuthenticationPromptResult(
                          AuthenticationModes.Basic, new GitCredential(expectedUserName, expectedPassword)));
            ghAuthMock.Setup(x => x.GetTwoFactorCodeAsync(expectedTargetUri, false))
                      .ReturnsAsync(expectedAuthCode);

            var ghApiMock = new Mock<IGitHubRestApi>(MockBehavior.Strict);
            ghApiMock.Setup(x => x.CreatePersonalAccessTokenAsync(expectedTargetUri, expectedUserName, expectedPassword, null, It.IsAny<IEnumerable<string>>()))
                        .ReturnsAsync(response1);
            ghApiMock.Setup(x => x.CreatePersonalAccessTokenAsync(expectedTargetUri, expectedUserName, expectedPassword, expectedAuthCode, It.IsAny<IEnumerable<string>>()))
                        .ReturnsAsync(response2);
            ghApiMock.Setup(x => x.GetUserInfoAsync(expectedTargetUri, patValue))
                     .ReturnsAsync(new GitHubUserInfo{Login = expectedUserName});

            var provider = new GitHubHostProvider(context, ghApiMock.Object, ghAuthMock.Object);

            ICredential credential = await provider.GenerateCredentialAsync(remoteUri, null);

            Assert.NotNull(credential);
            Assert.Equal(expectedUserName, credential.Account);
            Assert.Equal(patValue, credential.Password);

            ghApiMock.Verify(
                x => x.CreatePersonalAccessTokenAsync(
                    expectedTargetUri, expectedUserName, expectedPassword, null, expectedPatScopes),
                Times.Once);
            ghApiMock.Verify(
                x => x.CreatePersonalAccessTokenAsync(
                    expectedTargetUri, expectedUserName, expectedPassword, expectedAuthCode, expectedPatScopes),
                Times.Once);
        }
    }
}
