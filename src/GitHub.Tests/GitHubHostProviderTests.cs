using System;
using System.Collections.Generic;
using System.CommandLine;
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
        [InlineData("", 1, "token-b", 0)]
        [InlineData("work", 1, "token-b", 0)]
        public async Task GitHubHostProvider_CachePathOverride_StoreGetErase(
            string cachePath, int storedCount, string expectedToken, int remainingCount)
        {
            var context = new TestCommandContext();
            if (cachePath is not null)
            {
                context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {cachePath};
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

        [Theory]
        [InlineData("")]
        [InlineData("work")]
        public async Task GitHubHostProvider_CachePathOverride_EnumeratesSharedAccountsWithOriginalRemote(string cachePath)
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {cachePath};
            var remoteUri = new Uri("https://github.com/org/a.git");
            var ghAuthMock = new Mock<IGitHubAuthentication>(MockBehavior.Strict);
            ghAuthMock.Setup(x => x.SelectAccountAsync(remoteUri, new[] {"alice", "bob"}))
                .ReturnsAsync("bob");
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict), ghAuthMock.Object);

            await provider.StoreCredentialAsync(new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/a.git",
                ["username"] = "alice", ["password"] = "token-a",
            }));
            await provider.StoreCredentialAsync(new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/b.git",
                ["username"] = "bob", ["password"] = "token-b",
            }));

            var response = await provider.GetCredentialAsync(new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/a.git",
            }));

            Assert.Equal("bob", response.Credential.Account);
            Assert.Equal("token-b", response.Credential.Password);
            ghAuthMock.VerifyAll();
        }

        [Fact]
        public async Task GitHubHostProvider_CachePathOverride_EmptyReusesHostCredentialAndHonorsUser()
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {string.Empty};
            context.CredentialStore.Add("https://github.com", "alice", "token-a");
            context.CredentialStore.Add("https://github.com", "bob", "token-b");
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));

            var response = await provider.GetCredentialAsync(new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
                ["username"] = "bob",
            }));

            Assert.Equal("bob", response.Credential.Account);
            Assert.Equal("token-b", response.Credential.Password);
        }

        [Theory]
        [InlineData("org/repo.git", "org/repo.git")]
        [InlineData("org/repo..name.git", "org/repo..name.git")]
        [InlineData("org/caf%C3%A9.git", "org/caf\u00e9.git")]
        public async Task GitHubHostProvider_CachePathOverride_ReusesImplicitPath(string cachePath, string path)
        {
            var context = new TestCommandContext();
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));
            var implicitRequest = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = path,
                ["username"] = "alice", ["password"] = "existing-token",
            });
            var explicitRequest = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "other/repo.git",
                ["username"] = "alice", ["password"] = "updated-token",
            });

            await provider.StoreCredentialAsync(implicitRequest);
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = cachePath;
            Assert.Equal("existing-token", (await provider.GetCredentialAsync(explicitRequest)).Credential.Password);

            await provider.StoreCredentialAsync(explicitRequest);
            Assert.Equal(1, context.CredentialStore.Count);
            context.Environment.Variables.Remove(GitHubConstants.EnvironmentVariables.CachePathOverride);
            Assert.Equal("updated-token", (await provider.GetCredentialAsync(implicitRequest)).Credential.Password);

            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = cachePath;
            await provider.EraseCredentialAsync(explicitRequest);
            Assert.Equal(0, context.CredentialStore.Count);
        }

        [Theory]
        [InlineData("/org/repo.git")]
        [InlineData("//github.com/org/repo.git")]
        [InlineData("https://github.com/org/repo.git")]
        [InlineData("C:/org/repo.git")]
        [InlineData("org\\repo.git")]
        [InlineData("..")]
        [InlineData("../repo.git")]
        [InlineData("org/../repo.git")]
        [InlineData("org/%2e%2e/repo.git")]
        [InlineData("org/.%2E/repo.git")]
        [InlineData("%2Froot")]
        [InlineData("org%5c..%5crepo.git")]
        [InlineData("org/%2e%2e%2Frepo.git")]
        [InlineData("org/repo.git?query")]
        [InlineData("org/repo.git#fragment")]
        [InlineData("org/%00repo.git")]
        [InlineData(".")]
        [InlineData("org/./repo.git")]
        [InlineData("org/%2e")]
        [InlineData("org/repo/extra")]
        [InlineData("org/repo%2Fextra")]
        [InlineData("org//repo.git")]
        [InlineData("org/")]
        [InlineData(" ")]
        public async Task GitHubHostProvider_CachePathOverride_RejectsInvalidPaths(string cachePath)
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {cachePath};
            context.CredentialStore.Add("https://github.com", "alice", "existing-token");
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
                ["username"] = "alice", ["password"] = "new-token",
            });

            await Assert.ThrowsAsync<ArgumentException>(() => provider.GetCredentialAsync(request));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.StoreCredentialAsync(request));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.EraseCredentialAsync(request));
            Assert.True(context.CredentialStore.TryGet("https://github.com", "alice", out TestCredential credential));
            Assert.Equal("existing-token", credential.Password);
            Assert.Equal(1, context.CredentialStore.Count);
        }

        [Theory]
        [InlineData("work", "personal", "github.com", "https")]
        [InlineData("work", "work", "github.example.com", "https")]
        [InlineData("work", "work", "github.com:8443", "https")]
        [InlineData("work", "work", "github.com", "http")]
        [InlineData("work", "", "github.com", "https")]
        [InlineData("work", null, "github.com", "https")]
        public async Task GitHubHostProvider_CachePathOverride_PreservesPathAndAuthoritySeparation(
            string firstCachePath, string secondCachePath, string secondHost, string secondProtocol)
        {
            var context = new TestCommandContext();
            var provider = new GitHubHostProvider(context);
            var first = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
                ["username"] = "alice", ["password"] = "first-token",
            });
            var second = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = secondProtocol, ["host"] = secondHost, ["path"] = "org/repo.git",
                ["username"] = "alice", ["password"] = "second-token",
            });
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = firstCachePath;
            await provider.StoreCredentialAsync(first);
            if (secondCachePath is null)
            {
                context.Environment.Variables.Remove(GitHubConstants.EnvironmentVariables.CachePathOverride);
            }
            else
            {
                context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = secondCachePath;
            }
            await provider.StoreCredentialAsync(second);
            await provider.EraseCredentialAsync(second);
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = firstCachePath;

            var response = await provider.GetCredentialAsync(first);
            Assert.Equal("first-token", response.Credential.Password);
            Assert.Equal(1, context.CredentialStore.Count);
        }

        [Theory]
        [InlineData("")]
        [InlineData("work")]
        public async Task GitHubHostProvider_CachePathOverride_CommandsHonorUrlScope(string cachePath)
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {"personal"};
            context.Git.Configuration.Global["credential.https://github.com/org.gitHubCachePathOverride"] = new[] {cachePath};
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));

            Assert.Equal(0, await provider.CreateCommand().InvokeAsync(
                "login --url https://github.com/org/a.git --username alice --pat dummy-token"));
            Assert.Equal(0, await provider.CreateCommand().InvokeAsync(
                "list --url https://github.com/org/b.git"));
            Assert.Contains("alice", context.Console.WrittenMessages);

            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/b.git",
                ["username"] = "alice",
            });
            context.Settings.RemoteUri = request.GetRemoteUri();
            Assert.Equal("dummy-token", (await provider.GetCredentialAsync(request)).Credential.Password);

            Assert.Equal(0, await provider.CreateCommand().InvokeAsync(
                "logout alice --url https://github.com/org/b.git"));
            Assert.Equal(0, context.CredentialStore.Count);
        }

        [Fact]
        public async Task GitHubHostProvider_CachePathOverride_UnsetPreservesAccountCommandHostScope()
        {
            var context = new TestCommandContext();
            context.CredentialStore.Add("https://github.com", "alice", "host-token");
            context.CredentialStore.Add("https://github.com/org/repo.git", "bob", "repo-token");
            var provider = new GitHubHostProvider(context);

            Assert.Equal(0, await provider.CreateCommand().InvokeAsync(
                "list --url https://github.com/org/repo.git"));
            Assert.Contains("alice", context.Console.WrittenMessages);
            Assert.DoesNotContain("bob", context.Console.WrittenMessages);
            Assert.Equal(0, await provider.CreateCommand().InvokeAsync(
                "logout alice --url https://github.com/org/repo.git"));
            Assert.True(context.CredentialStore.Contains("https://github.com/org/repo.git", "bob"));
        }

        [Fact]
        public async Task GitHubHostProvider_CachePathOverride_EmptyEnvironmentOverridesNamedConfiguration()
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {"work"};
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = string.Empty;
            context.CredentialStore.Add("https://github.com", "alice", "host-token");
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));

            var response = await provider.GetCredentialAsync(new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
            }));

            Assert.Equal("host-token", response.Credential.Password);
        }

        [Theory]
        [InlineData("1", null, null)]
        [InlineData("true", "configured", null)]
        [InlineData("1", "configured", "work")]
        [InlineData("1", "../invalid-config", "../invalid-env")]
        public async Task GitHubHostProvider_CachePathOverride_HostFlagOverridesOtherSources(
            string hostFlag, string configuredPath, string environmentPath)
        {
            var context = new TestCommandContext();
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverrideHost] = hostFlag;
            if (configuredPath is not null)
            {
                context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {configuredPath};
            }
            if (environmentPath is not null)
            {
                context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = environmentPath;
            }
            context.CredentialStore.Add("https://github.com", "alice", "host-token");
            context.CredentialStore.Add("https://github.com/configured", "alice", "config-token");
            context.CredentialStore.Add("https://github.com/work", "alice", "env-token");
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
                ["username"] = "alice", ["password"] = "updated-host-token",
            });

            Assert.Equal("host-token", (await provider.GetCredentialAsync(request)).Credential.Password);
            await provider.StoreCredentialAsync(request);
            Assert.Equal("updated-host-token", (await provider.GetCredentialAsync(request)).Credential.Password);
            await provider.EraseCredentialAsync(request);
            Assert.False(context.CredentialStore.Contains("https://github.com", "alice"));
            Assert.True(context.CredentialStore.Contains("https://github.com/configured", "alice"));
            Assert.True(context.CredentialStore.Contains("https://github.com/work", "alice"));
        }

        [Theory]
        [InlineData(null, null, null, "https://github.com/org/repo.git")]
        [InlineData("0", "configured", null, "https://github.com/configured")]
        [InlineData("false", "configured", "work", "https://github.com/work")]
        public async Task GitHubHostProvider_CachePathOverride_HostFlagDisabledPreservesPathSelection(
            string hostFlag, string configuredPath, string environmentPath, string service)
        {
            var context = new TestCommandContext();
            if (hostFlag is not null)
            {
                context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverrideHost] = hostFlag;
            }
            if (configuredPath is not null)
            {
                context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {configuredPath};
            }
            if (environmentPath is not null)
            {
                context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = environmentPath;
            }
            context.CredentialStore.Add(service, "alice", "path-token");
            context.CredentialStore.Add("https://github.com", "alice", "host-token");
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
                ["username"] = "alice",
            });

            Assert.Equal("path-token", (await provider.GetCredentialAsync(request)).Credential.Password);
        }

        [Fact]
        public async Task GitHubHostProvider_CachePathOverride_HostFlagAppliesToAccountCommands()
        {
            var context = new TestCommandContext();
            context.Git.Configuration.Global["credential.gitHubCachePathOverride"] = new[] {"configured"};
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverride] = "work";
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverrideHost] = "1";
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));

            Assert.Equal(0, await provider.CreateCommand().InvokeAsync(
                "login --url https://github.com/org/a.git --username alice --pat dummy-token"));
            Assert.True(context.CredentialStore.Contains("https://github.com", "alice"));
            Assert.Equal(0, await provider.CreateCommand().InvokeAsync(
                "list --url https://github.com/org/b.git"));
            Assert.Contains("alice", context.Console.WrittenMessages);
            Assert.Equal(0, await provider.CreateCommand().InvokeAsync(
                "logout alice --url https://github.com/org/b.git"));
            Assert.Equal(0, context.CredentialStore.Count);
        }

        [Theory]
        [InlineData("")]
        [InlineData("invalid")]
        public async Task GitHubHostProvider_CachePathOverride_HostFlagRejectsInvalidBoolean(string value)
        {
            var context = new TestCommandContext();
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.CachePathOverrideHost] = value;
            var provider = new GitHubHostProvider(context,
                Mock.Of<IGitHubRestApi>(MockBehavior.Strict),
                Mock.Of<IGitHubAuthentication>(MockBehavior.Strict));
            var request = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "https", ["host"] = "github.com", ["path"] = "org/repo.git",
                ["username"] = "alice", ["password"] = "new-token",
            });

            await Assert.ThrowsAsync<ArgumentException>(() => provider.GetCredentialAsync(request));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.StoreCredentialAsync(request));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.EraseCredentialAsync(request));
            Assert.Equal(0, context.CredentialStore.Count);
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
