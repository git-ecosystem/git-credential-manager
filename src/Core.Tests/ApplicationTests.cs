using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using GitCredentialManager.Tests.Objects;
using GitCredentialManager.UI;
using Moq;
using Xunit;

namespace GitCredentialManager.Tests
{
    public class ApplicationTests
    {
        [Fact]
        public async Task Application_ConfigureAsync_NoHelpers_AddsEmptyAndGcm()
        {
            const string emptyHelper = "";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);
            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(2, actualValues.Count);
            Assert.Equal(emptyHelper, actualValues[0]);
            Assert.Equal(executablePath, actualValues[1]);
        }

        [Fact]
        public async Task Application_ConfigureAsync_Gcm_AddsEmptyBeforeGcm()
        {
            const string emptyHelper = "";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string> {executablePath};

            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(2, actualValues.Count);
            Assert.Equal(emptyHelper, actualValues[0]);
            Assert.Equal(executablePath, actualValues[1]);
        }

        [Fact]
        public async Task Application_ConfigureAsync_EmptyAndGcm_DoesNothing()
        {
            const string emptyHelper = "";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                emptyHelper, executablePath
            };

            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(2, actualValues.Count);
            Assert.Equal(emptyHelper, actualValues[0]);
            Assert.Equal(executablePath, actualValues[1]);
        }

        [Fact]
        public async Task Application_ConfigureAsync_EmptyAndGcmWithOthersBefore_DoesNothing()
        {
            const string emptyHelper = "";
            const string beforeHelper = "foo";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                beforeHelper, emptyHelper, executablePath
            };

            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(3, actualValues.Count);
            Assert.Equal(beforeHelper, actualValues[0]);
            Assert.Equal(emptyHelper, actualValues[1]);
            Assert.Equal(executablePath, actualValues[2]);
        }

        [Fact]
        public async Task Application_ConfigureAsync_EmptyAndGcmWithOthersAfter_DoesNothing()
        {
            const string emptyHelper = "";
            const string afterHelper = "foo";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                emptyHelper, executablePath, afterHelper
            };

            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(3, actualValues.Count);
            Assert.Equal(emptyHelper, actualValues[0]);
            Assert.Equal(executablePath, actualValues[1]);
            Assert.Equal(afterHelper, actualValues[2]);
        }

        [Fact]
        public async Task Application_ConfigureAsync_EmptyAndGcmWithOthersBeforeAndAfter_DoesNothing()
        {
            const string emptyHelper = "";
            const string beforeHelper = "foo";
            const string afterHelper = "bar";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                beforeHelper, emptyHelper, executablePath, afterHelper
            };

            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(4, actualValues.Count);
            Assert.Equal(beforeHelper, actualValues[0]);
            Assert.Equal(emptyHelper, actualValues[1]);
            Assert.Equal(executablePath, actualValues[2]);
            Assert.Equal(afterHelper, actualValues[3]);
        }

        [Fact]
        public async Task Application_ConfigureAsync_EmptyAndGcmWithEmptyAfter_RemovesExistingGcmAndAddsEmptyAndGcm()
        {
            const string emptyHelper = "";
            const string afterHelper = "foo";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                emptyHelper, executablePath, emptyHelper, afterHelper
            };

            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(5, actualValues.Count);
            Assert.Equal(emptyHelper, actualValues[0]);
            Assert.Equal(emptyHelper, actualValues[1]);
            Assert.Equal(afterHelper, actualValues[2]);
            Assert.Equal(emptyHelper, actualValues[3]);
            Assert.Equal(executablePath, actualValues[4]);
        }

        [Fact]
        public async Task Application_ConfigureAsync_MultiGcmWithValidEmpty_DoesNothing()
        {
            const string emptyHelper = "";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext { AppPath = executablePath };
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                executablePath, emptyHelper, executablePath
            };

            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(3, actualValues.Count);
            Assert.Equal(executablePath, actualValues[0]);
            Assert.Equal(emptyHelper, actualValues[1]);
            Assert.Equal(executablePath, actualValues[2]);
        }

        [Fact]
        public async Task Application_ConfigureAsync_EmptyOnly_AddsGcmOnly()
        {
            const string emptyHelper = "";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext { AppPath = executablePath };
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                emptyHelper
            };

            await application.ConfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(2, actualValues.Count);
            Assert.Equal(emptyHelper, actualValues[0]);
            Assert.Equal(executablePath, actualValues[1]);
        }

        [Fact]
        public async Task Application_UnconfigureAsync_NoHelpers_DoesNothing()
        {
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);
            await application.UnconfigureAsync(ConfigurationTarget.User);

            Assert.Empty(context.Git.Configuration.Global);
        }

        [Fact]
        public async Task Application_UnconfigureAsync_Gcm_RemovesGcm()
        {
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string> {executablePath};

            await application.UnconfigureAsync(ConfigurationTarget.User);

            Assert.Empty(context.Git.Configuration.Global);
        }

        [Fact]
        public async Task Application_UnconfigureAsync_EmptyAndGcm_RemovesEmptyAndGcm()
        {
            const string emptyHelper = "";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string> {emptyHelper, executablePath};

            await application.UnconfigureAsync(ConfigurationTarget.User);

            Assert.Empty(context.Git.Configuration.Global);
        }

        [Fact]
        public async Task Application_UnconfigureAsync_EmptyAndGcmWithOthersBefore_RemovesEmptyAndGcm()
        {
            const string emptyHelper = "";
            const string beforeHelper = "foo";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                beforeHelper, emptyHelper, executablePath
            };

            await application.UnconfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Single(actualValues);
            Assert.Equal(beforeHelper, actualValues[0]);
        }

        [Fact]
        public async Task Application_UnconfigureAsync_EmptyAndGcmWithOthersAfterBefore_RemovesGcmOnly()
        {
            const string emptyHelper = "";
            const string afterHelper = "bar";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                emptyHelper, executablePath, afterHelper
            };

            await application.UnconfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(2, actualValues.Count);
            Assert.Equal(emptyHelper, actualValues[0]);
            Assert.Equal(afterHelper, actualValues[1]);
        }

        [Fact]
        public async Task Application_UnconfigureAsync_EmptyAndGcmWithOthersBeforeAndAfter_RemovesGcmOnly()
        {
            const string emptyHelper = "";
            const string beforeHelper = "foo";
            const string afterHelper = "bar";
            const string executablePath = "/usr/local/share/gcm-core/git-credential-manager";
            string key = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";

            var context = new TestCommandContext {AppPath = executablePath};
            IConfigurableComponent application = new Application(context);

            context.Git.Configuration.Global[key] = new List<string>
            {
                beforeHelper, emptyHelper, executablePath, afterHelper
            };

            await application.UnconfigureAsync(ConfigurationTarget.User);

            Assert.Single(context.Git.Configuration.Global);
            Assert.True(context.Git.Configuration.Global.TryGetValue(key, out var actualValues));
            Assert.Equal(3, actualValues.Count);
            Assert.Equal(beforeHelper, actualValues[0]);
            Assert.Equal(emptyHelper, actualValues[1]);
            Assert.Equal(afterHelper, actualValues[2]);
        }

        [Fact]
        public async Task Application_RunAsync_GitConfigurationReadFails_WritesFatalAndReturnsError()
        {
            var context = new BrokenGitContext(CreateGitWithUnreadableConfiguration());
            using var application = new Application(context);

            int exitCode = await application.RunAsync(new[] {"--version"});

            Assert.Equal(-1, exitCode);
            Assert.Equal("fatal: config failed [128]", context.Streams.Error.ToString().TrimEnd());
        }

        [Fact]
        public async Task Application_RunAsync_GitCannotStart_WritesFatalAndReturnsError()
        {
            var git = new Mock<IGit>();
            git.Setup(x => x.GetConfiguration()).Throws(new Win32Exception(5, "cannot start git"));

            var context = new BrokenGitContext(git.Object);
            using var application = new Application(context);

            int exitCode = await application.RunAsync(new[] {"--version"});

            Assert.Equal(-1, exitCode);
            Assert.Equal("fatal: cannot start git", context.Streams.Error.ToString().TrimEnd());
        }

        [Fact]
        public async Task HelperApplication_RunAsync_GitConfigurationReadFails_WritesErrorAndReturnsError()
        {
            var context = new BrokenGitContext(CreateGitWithUnreadableConfiguration());
            using var application = new HelperApplication(context);

            int exitCode = await application.RunAsync(new[] {"--version"});

            Assert.Equal(-1, exitCode);
            Assert.Contains("error=config failed", context.Streams.Out.ToString());
        }

        [Fact]
        public void Application_ContainsInterrupt_Direct_True()
        {
            Assert.True(Application.ContainsInterrupt(new InterruptedException()));
        }

        [Fact]
        public void Application_ContainsInterrupt_WrappedInInner_True()
        {
            var ex = new System.InvalidOperationException("outer",
                new System.Exception("mid", new InterruptedException()));
            Assert.True(Application.ContainsInterrupt(ex));
        }

        [Fact]
        public void Application_ContainsInterrupt_InsideAggregate_True()
        {
            var ex = new System.AggregateException(
                new System.Exception("a"),
                new InterruptedException());
            Assert.True(Application.ContainsInterrupt(ex));
        }

        [Fact]
        public void Application_ContainsInterrupt_NestedAggregate_True()
        {
            var ex = new System.AggregateException(
                new System.AggregateException(new InterruptedException()));
            Assert.True(Application.ContainsInterrupt(ex));
        }

        [Fact]
        public void Application_ContainsInterrupt_NotPresent_False()
        {
            var ex = new System.InvalidOperationException("outer",
                new System.Exception("inner"));
            Assert.False(Application.ContainsInterrupt(ex));
        }

        [Fact]
        public void Application_ContainsInterrupt_AggregateWithoutInterrupt_False()
        {
            var ex = new System.AggregateException(
                new System.Exception("a"),
                new System.InvalidOperationException("b"));
            Assert.False(Application.ContainsInterrupt(ex));
        }

        private static IGit CreateGitWithUnreadableConfiguration()
        {
            // The error message from Git is null because stderr is not redirected for this command
            var config = new Mock<IGitConfiguration>();
            config.Setup(x => x.Enumerate(It.IsAny<GitConfigurationLevel>(), It.IsAny<GitConfigurationEnumerationCallback>()))
                .Throws(new GitException("config failed", null, 128));

            var git = new Mock<IGit>();
            git.Setup(x => x.GetConfiguration()).Returns(config.Object);

            return git.Object;
        }

        /// <summary>
        /// Command context that uses the real settings and console, with the given Git.
        /// </summary>
        private class BrokenGitContext : TestCommandContext, ICommandContext
        {
            private readonly ISettings _settings;
            private readonly IConsoleService _console;

            public BrokenGitContext(IGit git)
            {
                _settings = new Settings(Environment, git);
                _console = new ConsoleService(Streams);
            }

            ISettings ICommandContext.Settings => _settings;

            IConsoleService ICommandContext.Console => _console;
        }
    }
}
