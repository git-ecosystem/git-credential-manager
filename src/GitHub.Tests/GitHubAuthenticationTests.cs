using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Animation;
using GitCredentialManager;
using GitCredentialManager.Tests.Objects;
using GitHub.UI.Commands;
using GitHub.UI.ViewModels;
using Moq;
using Moq.Protected;
using Xunit;

namespace GitHub.Tests
{
    public class GitHubAuthenticationTests
    {
        [Fact]
        public async Task GitHubAuthentication_GetAuthenticationAsync_AuthenticationModesNone_ThrowsException()
        {
            var context = new TestCommandContext();
            var auth = new GitHubAuthentication(context);
            await Assert.ThrowsAsync<ArgumentException>("modes",
                () => auth.GetAuthenticationAsync(null, null, AuthenticationModes.None)
            );
        }

        [Theory]
        [InlineData(AuthenticationModes.Browser)]
        [InlineData(AuthenticationModes.Device)]
        public async Task GitHubAuthentication_GetAuthenticationAsync_SingleChoice_TerminalAndInteractionNotRequired(GitHub.AuthenticationModes modes)
        {
            var context = new TestCommandContext();
            context.Settings.IsTerminalPromptsEnabled = false;
            context.Settings.IsInteractionAllowed = false;
            context.SessionManager.IsDesktopSession = true; // necessary for browser
            context.FileSystem.Files["/usr/local/bin/GitHub.UI"] = new byte[0];
            context.FileSystem.Files[@"C:\Program Files\Git Credential Manager Core\GitHub.UI.exe"] = new byte[0];
            var auth = new GitHubAuthentication(context);
            var result = await auth.GetAuthenticationAsync(null, null, modes);
            Assert.Equal(modes, result.AuthenticationMode);
        }

        [Fact]
        public async Task GitHubAuthentication_GetAuthenticationAsync_TerminalPromptsDisabled_Throws()
        {
            var context = new TestCommandContext();
            context.Settings.IsTerminalPromptsEnabled = false;
            var auth = new GitHubAuthentication(context);
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => auth.GetAuthenticationAsync(null, null, AuthenticationModes.All)
            );
            Assert.Equal("Cannot prompt because terminal prompts have been disabled.", exception.Message);
        }

        // reproduces https://github.com/git-ecosystem/git-credential-manager/issues/453
        [Fact]
        public async Task GitHubAuthentication_GetAuthenticationAsync_Terminal()
        {
            var context = new TestCommandContext();
            context.FileSystem.Files["/usr/local/bin/GitHub.UI"] = new byte[0];
            context.FileSystem.Files[@"C:\Program Files\Git Credential Manager Core\GitHub.UI.exe"] = new byte[0];
            var auth = new GitHubAuthentication(context);
            context.Console.PushSelection(0);
            var result = await auth.GetAuthenticationAsync(null, null, AuthenticationModes.All);
            Assert.Equal(AuthenticationModes.Device, result.AuthenticationMode);
        }

        [Fact]
        public async Task GitHubAuthentication_GetAuthenticationAsync_Pat_DoesNotEchoToken()
        {
            const string token = "secret-token";
            var context = new TestCommandContext();
            context.Console.PushText(token);
            var auth = new GitHubAuthentication(context);

            AuthenticationPromptResult result = await auth.GetAuthenticationAsync(
                new Uri("https://github.com"), "octocat", AuthenticationModes.Pat);

            Assert.Equal(AuthenticationModes.Pat, result.AuthenticationMode);
            Assert.Equal(token, result.Credential.Password);
            Assert.DoesNotContain(token, context.Console.TtyConsole.Output);
        }

        [Fact]
        public async Task GitHubAuthentication_GetAuthenticationAsync_AuthenticationModesAll_RequiresInteraction()
        {
            var context = new TestCommandContext();
            context.Settings.IsInteractionAllowed = false;
            var auth = new GitHubAuthentication(context);
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => auth.GetAuthenticationAsync(new Uri("https://github.com"), null, AuthenticationModes.All)
            );
            Assert.Equal("Cannot prompt because user interactivity has been disabled.", exception.Message);
        }

        [Fact]
        public async Task GitHubAuthentication_GetAuthenticationAsync_Helper_Basic()
        {
            const string unixHelperPath = "/usr/local/bin/GitHub.UI";
            const string windowsHelperPath = @"C:\Program Files\Git Credential Manager\GitHub.UI.exe";
            string helperPath = PlatformUtils.IsWindows() ? windowsHelperPath : unixHelperPath;

            var context = new TestCommandContext();
            context.FileSystem.Files[helperPath] = Array.Empty<byte>();
            context.SessionManager.IsDesktopSession = true;
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.AuthenticationHelper] = helperPath;
            var auth = new Mock<GitHubAuthentication>(MockBehavior.Strict, context);
            auth.Setup(x => x.InvokeHelperAsync(It.IsAny<string>(), "prompt --all", It.IsAny<StreamReader>(), It.IsAny<System.Threading.CancellationToken>()))
            .Returns(Task.FromResult<IDictionary<string, string>>(
                new Dictionary<string, string>
                {
                    ["mode"] = "basic",
                    ["username"] = "tim",
                    ["password"] = "hunter2"
                }));
            var result = await auth.Object.GetAuthenticationAsync(new Uri("https://github.com"), null, AuthenticationModes.All);
            Assert.Equal(AuthenticationModes.Basic, result.AuthenticationMode);
            Assert.Equal("tim", result.Credential.Account);
            Assert.Equal("hunter2", result.Credential.Password);
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("https://github.com", false)]
        [InlineData("https://github.com/", false)]
        [InlineData("https://gist.github.com", false)]
        [InlineData("https://github.com/org/repo", true)]
        [InlineData("https://github.com/org/repo.git", true)]
        [InlineData("https://gist.github.com/octocat/12345", true)]
        public void GitHubAuthentication_HasUrlPath(string url, bool expected)
        {
            Uri uri = url is null ? null : new Uri(url);
            Assert.Equal(expected, GitHubAuthentication.HasUrlPath(uri));
        }

        [Theory]
        [InlineData("https://github.com", "prompt --all")]
        [InlineData("https://github.com/", "prompt --all")]
        [InlineData("https://github.com/org/repo", "prompt --all --url https://github.com/org/repo")]
        [InlineData("https://gist.github.com/octocat/12345", "prompt --all --url https://gist.github.com/octocat/12345")]
        [InlineData("https://github.example.com", "prompt --all --enterprise-url https://github.example.com/")]
        [InlineData("https://github.example.com/org/repo", "prompt --all --enterprise-url https://github.example.com/org/repo")]
        public async Task GitHubAuthentication_GetAuthenticationAsync_Helper_UrlContext(string targetUrl, string expectedArgs)
        {
            const string unixHelperPath = "/usr/local/bin/GitHub.UI";
            const string windowsHelperPath = @"C:\Program Files\Git Credential Manager\GitHub.UI.exe";
            string helperPath = PlatformUtils.IsWindows() ? windowsHelperPath : unixHelperPath;

            var context = new TestCommandContext();
            context.FileSystem.Files[helperPath] = Array.Empty<byte>();
            context.SessionManager.IsDesktopSession = true;
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.AuthenticationHelper] = helperPath;

            var auth = new Mock<GitHubAuthentication>(MockBehavior.Strict, context);
            auth.Setup(x => x.InvokeHelperAsync(It.IsAny<string>(), expectedArgs, It.IsAny<StreamReader>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, string>
                {
                    ["mode"] = "browser"
                });

            var result = await auth.Object.GetAuthenticationAsync(new Uri(targetUrl), null, AuthenticationModes.All);
            Assert.Equal(AuthenticationModes.Browser, result.AuthenticationMode);
            auth.VerifyAll();
        }

        [Theory]
        [InlineData("https://github.com", "select-account")]
        [InlineData("https://github.com/", "select-account")]
        [InlineData("https://github.com/org/repo", "select-account --url https://github.com/org/repo")]
        [InlineData("https://gist.github.com/octocat/12345", "select-account --url https://gist.github.com/octocat/12345")]
        [InlineData("https://github.example.com", "select-account --enterprise-url https://github.example.com/")]
        [InlineData("https://github.example.com/org/repo", "select-account --enterprise-url https://github.example.com/org/repo")]
        public async Task GitHubAuthentication_SelectAccountAsync_Helper_UrlContext(string targetUrl, string expectedArgs)
        {
            const string unixHelperPath = "/usr/local/bin/GitHub.UI";
            const string windowsHelperPath = @"C:\Program Files\Git Credential Manager\GitHub.UI.exe";
            string helperPath = PlatformUtils.IsWindows() ? windowsHelperPath : unixHelperPath;

            var context = new TestCommandContext();
            context.FileSystem.Files[helperPath] = Array.Empty<byte>();
            context.SessionManager.IsDesktopSession = true;
            context.Environment.Variables[GitHubConstants.EnvironmentVariables.AuthenticationHelper] = helperPath;

            var auth = new Mock<GitHubAuthentication>(MockBehavior.Strict, context);
            auth.Setup(x => x.InvokeHelperAsync(It.IsAny<string>(), expectedArgs, It.IsAny<StreamReader>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, string>
                {
                    ["account"] = "octocat"
                });

            string account = await auth.Object.SelectAccountAsync(new Uri(targetUrl), new[] { "octocat", "monalisa" });
            Assert.Equal("octocat", account);
            auth.VerifyAll();
        }

        [Theory]
        [InlineData(new[] { "--all" }, null, null)]
        [InlineData(new[] { "--all", "--url", "https://github.com/org/repo" }, null, "https://github.com/org/repo")]
        [InlineData(new[] { "--all", "--enterprise-url", "https://github.example.com/org/repo" }, "https://github.example.com/org/repo", null)]
        [InlineData(new[] { "--all", "--enterprise-url", "https://github.com" }, null, null)]
        [InlineData(new[] { "--all", "--enterprise-url", "https://github.example.com", "--url", "https://github.com/org/repo" }, "https://github.example.com", null)]
        public async Task CredentialsCommand_SetsViewModelUrls(string[] args, string expectedEnterpriseUrl, string expectedUrl)
        {
            var context = new TestCommandContext
            {
                ProcessManager = Mock.Of<IProcessManager>()
            };

            var command = new TestCredentialsCommand(context);
            int exitCode = await command.InvokeAsync(args);

            Assert.Equal(0, exitCode);
            Assert.NotNull(command.CapturedViewModel);
            Assert.Equal(expectedEnterpriseUrl, command.CapturedViewModel.EnterpriseUrl);
            Assert.Equal(expectedUrl, command.CapturedViewModel.Url);
        }

        [Theory]
        [InlineData(new string[0], null, null)]
        [InlineData(new[] { "--url", "https://github.com/org/repo" }, null, "https://github.com/org/repo")]
        [InlineData(new[] { "--enterprise-url", "https://github.example.com/org/repo" }, "https://github.example.com/org/repo", null)]
        [InlineData(new[] { "--enterprise-url", "https://github.com" }, null, null)]
        [InlineData(new[] { "--enterprise-url", "https://github.example.com", "--url", "https://github.com/org/repo" }, "https://github.example.com", null)]
        public async Task SelectAccountCommand_SetsViewModelUrls(string[] args, string expectedEnterpriseUrl, string expectedUrl)
        {
            var context = new TestCommandContext();

            var command = new TestSelectAccountCommand(context);
            int exitCode = await command.InvokeAsync(args);

            Assert.Equal(0, exitCode);
            Assert.NotNull(command.CapturedViewModel);
            Assert.Equal(expectedEnterpriseUrl, command.CapturedViewModel.EnterpriseUrl);
            Assert.Equal(expectedUrl, command.CapturedViewModel.Url);
        }

        private sealed class TestCredentialsCommand : CredentialsCommand
        {
            public TestCredentialsCommand(ICommandContext context)
                : base(context) { }

            public CredentialsViewModel CapturedViewModel { get; private set; }

            protected override Task ShowAsync(CredentialsViewModel viewModel, CancellationToken ct)
            {
                CapturedViewModel = viewModel;
                viewModel.SignInBrowserCommand.Execute(null);
                return Task.CompletedTask;
            }
        }

        private sealed class TestSelectAccountCommand : SelectAccountCommand
        {
            public TestSelectAccountCommand(ICommandContext context)
                : base(context) { }

            public SelectAccountViewModel CapturedViewModel { get; private set; }

            protected override Task ShowAsync(SelectAccountViewModel viewModel, CancellationToken ct)
            {
                CapturedViewModel = viewModel;
                viewModel.SelectedAccount = new AccountViewModel { UserName = "octocat" };
                viewModel.ContinueCommand.Execute(null);
                return Task.CompletedTask;
            }
        }
    }
}
