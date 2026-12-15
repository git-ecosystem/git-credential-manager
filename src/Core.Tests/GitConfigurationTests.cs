using System;
using System.Collections.Generic;
using System.IO;
using GitCredentialManager.Tests.Objects;
using Xunit;
using static GitCredentialManager.Tests.GitTestUtilities;

namespace GitCredentialManager.Tests
{
    public class GitConfigurationTests
    {
        [Theory]
        [InlineData(null, "\"\"")]
        [InlineData("", "\"\"")]
        [InlineData("hello", "hello")]
        [InlineData("hello world", "\"hello world\"")]
        [InlineData("C:\\app.exe", "C:\\app.exe")]
        [InlineData("C:\\path with space\\app.exe", "\"C:\\path with space\\app.exe\"")]
        [InlineData("''", "\"''\"")]
        [InlineData("'hello'", "\"'hello'\"")]
        [InlineData("'hello world'", "\"'hello world'\"")]
        [InlineData("'C:\\app.exe'", "\"'C:\\app.exe'\"")]
        [InlineData("'C:\\path with space\\app.exe'", "\"'C:\\path with space\\app.exe'\"")]
        [InlineData("\"\"", "\"\\\"\\\"\"")]
        [InlineData("\"hello\"", "\"\\\"hello\\\"\"")]
        [InlineData("\"hello world\"", "\"\\\"hello world\\\"\"")]
        [InlineData("\"C:\\app.exe\"", "\"\\\"C:\\app.exe\\\"\"")]
        [InlineData("\"C:\\path with space\\app.exe\"", "\"\\\"C:\\path with space\\app.exe\\\"\"")]
        [InlineData("\\", "\\")]
        [InlineData("\\\\", "\\\\")]
        [InlineData("\\\\\\", "\\\\\\")]
        [InlineData("\"", "\"\\\"\"")]
        [InlineData("\\\"", "\"\\\\\\\"\"")]
        [InlineData("\\\\\"", "\"\\\\\\\\\\\"\"")]
        [InlineData("\"\\", "\"\\\"\\\\\"")]
        [InlineData("\"\\\\", "\"\\\"\\\\\\\\\"")]
        [InlineData("ab\\", "ab\\")]
        [InlineData("a b\\", "\"a b\\\\\"")]
        public void GitConfiguration_QuoteCmdArg(string input, string expected)
        {
            string actual = GitProcessConfiguration.QuoteCmdArg(input);
            Assert.Equal(expected, actual);
        }

        [Fact]
        public void GitProcess_GetConfiguration_ReturnsConfiguration()
        {
            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath);
            var config = git.GetConfiguration();
            Assert.NotNull(config);
        }

        [Fact]
        public void GitConfiguration_Enumerate_CallbackReturnsTrue_InvokesCallbackForEachEntry()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local foo.name lancelot").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local foo.quest seek-holy-grail").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local foo.favcolor blue").AssertSuccess();

            var expectedVisitedEntries = new List<(string name, string value)>
            {
                ("foo.name", "lancelot"),
                ("foo.quest", "seek-holy-grail"),
                ("foo.favcolor", "blue")
            };

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            var actualVisitedEntries = new List<(string name, string value)>();

            bool cb(GitConfigurationEntry entry)
            {
                if (entry.Key.StartsWith("foo."))
                {
                    actualVisitedEntries.Add((entry.Key, entry.Value));
                }

                // Continue enumeration
                return true;
            }

            config.Enumerate(cb);

            Assert.Equal(expectedVisitedEntries, actualVisitedEntries);
        }

        [Fact]
        public void GitConfiguration_Enumerate_CallbackReturnsFalse_InvokesCallbackForEachEntryUntilReturnsFalse()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local foo.name lancelot").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local foo.quest seek-holy-grail").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local foo.favcolor blue").AssertSuccess();

            var expectedVisitedEntries = new List<(string name, string value)>
            {
                ("foo.name", "lancelot"),
                ("foo.quest", "seek-holy-grail")
            };

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            var actualVisitedEntries = new List<(string name, string value)>();

            bool cb(GitConfigurationEntry entry)
            {
                if (entry.Key.StartsWith("foo."))
                {
                    actualVisitedEntries.Add((entry.Key, entry.Value));
                }

                // Stop enumeration after 2 'foo' entries
                return actualVisitedEntries.Count < 2;
            }

            config.Enumerate(cb);

            Assert.Equal(expectedVisitedEntries, actualVisitedEntries);
        }

        [Fact]
        public void GitConfiguration_TryGet_Name_Exists_ReturnsTrueOutString()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local user.name john.doe").AssertSuccess();
            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            bool result = config.TryGet("user.name", false, out string value);
            Assert.True(result);
            Assert.NotNull(value);
            Assert.Equal("john.doe", value);
        }

        [Fact]
        public void GitConfiguration_TryGet_Name_DoesNotExists_ReturnsFalse()
        {
            string repoPath = CreateRepository();

            string gitPath = GetGitPath();
            var trace = new NullTrace();

            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            string randomName = $"{Guid.NewGuid():N}.{Guid.NewGuid():N}";
            bool result = config.TryGet(randomName, false, out string value);
            Assert.False(result);
            Assert.Null(value);
        }

        [Fact]
        public void GitConfiguration_TryGet_IsPath_True_ReturnsCanonicalPath()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local example.path ~/test").AssertSuccess();

            string homeDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            bool result = config.TryGet("example.path", true, out string value);
            Assert.True(result);
            Assert.NotNull(value);
            Assert.Equal(Path.GetFullPath($"{homeDirectory}/test").Replace("\\", "/"), value);
        }

        [Fact]
        public void GitConfiguration_TryGet_IsPath_False_ReturnsRawConfig()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local example.path ~/test").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            bool result = config.TryGet("example.path", false, out string value);
            Assert.True(result);
            Assert.NotNull(value);
            Assert.Equal($"~/test", value);
        }

        [Fact]
        public void GitConfiguration_TryGet_BoolType_ReturnsCanonicalBool()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local example.bool fAlSe").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            bool result = config.TryGet(GitConfigurationLevel.Local, GitConfigurationType.Bool,
                "example.bool", out string value);
            Assert.True(result);
            Assert.NotNull(value);
            Assert.Equal("false", value);
        }

        [Fact]
        public void GitConfiguration_TryGet_BoolWithoutType_ReturnsRawConfig()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local example.bool fAlSe").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            bool result = config.TryGet(GitConfigurationLevel.Local, GitConfigurationType.Raw,
                "example.bool", out string value);
            Assert.True(result);
            Assert.NotNull(value);
            Assert.Equal("fAlSe", value);
        }

        [Fact]
        public void GitConfiguration_Get_Name_Exists_ReturnsString()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local user.name john.doe").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            string value = config.Get("user.name");
            Assert.NotNull(value);
            Assert.Equal("john.doe", value);
        }

        [Fact]
        public void GitConfiguration_Get_Name_DoesNotExists_ThrowsException()
        {
            string repoPath = CreateRepository();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            string randomName = $"{Guid.NewGuid():N}.{Guid.NewGuid():N}";
            Assert.Throws<KeyNotFoundException>(() => config.Get(randomName));
        }

        [Fact]
        public void GitConfiguration_Set_Local_SetsLocalConfig()
        {
            string repoPath = CreateRepository(out string workDirPath);

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);;
            IGitConfiguration config = git.GetConfiguration();

            config.Set(GitConfigurationLevel.Local, "core.foobar", "foo123");

            GitResult localResult = ExecGit(repoPath, workDirPath, "config --local core.foobar");

            Assert.Equal("foo123", localResult.StandardOutput.Trim());
        }

        [Fact]
        public void GitConfiguration_Set_All_ThrowsException()
        {
            string repoPath = CreateRepository(out _);

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            Assert.Throws<InvalidOperationException>(() =>
                config.Set(GitConfigurationLevel.All, "core.foobar", "test123"));
        }

        [Fact]
        public void GitConfiguration_Unset_Global_UnsetsGlobalConfig()
        {
            string repoPath = CreateRepository(out string workDirPath);
            try
            {
                ExecGit(repoPath, workDirPath, "config --global core.foobar alice").AssertSuccess();
                ExecGit(repoPath, workDirPath, "config --local core.foobar bob").AssertSuccess();

                string gitPath = GetGitPath();
                var trace = new NullTrace();
                var processManager = new TestProcessManager();
                var git = new GitProcess(trace, processManager, gitPath, repoPath);
                IGitConfiguration config = git.GetConfiguration();

                config.Unset(GitConfigurationLevel.Global, "core.foobar");

                GitResult globalResult = ExecGit(repoPath, workDirPath, "config --global core.foobar");
                GitResult localResult = ExecGit(repoPath, workDirPath, "config --local core.foobar");

                Assert.Equal(string.Empty, globalResult.StandardOutput.Trim());
                Assert.Equal("bob", localResult.StandardOutput.Trim());
            }
            finally
            {
                // Cleanup global config changes
                ExecGit(repoPath, workDirPath, "config --global --unset core.foobar");
            }
        }

        [Fact]
        public void GitConfiguration_Unset_Local_UnsetsLocalConfig()
        {
            string repoPath = CreateRepository(out string workDirPath);

            try
            {
                ExecGit(repoPath, workDirPath, "config --global core.foobar alice").AssertSuccess();
                ExecGit(repoPath, workDirPath, "config --local core.foobar bob").AssertSuccess();

                string gitPath = GetGitPath();
                var trace = new NullTrace();
                var processManager = new TestProcessManager();
                var git = new GitProcess(trace, processManager, gitPath, repoPath);
                IGitConfiguration config = git.GetConfiguration();

                config.Unset(GitConfigurationLevel.Local, "core.foobar");

                GitResult globalResult = ExecGit(repoPath, workDirPath, "config --global core.foobar");
                GitResult localResult = ExecGit(repoPath, workDirPath, "config --local core.foobar");

                Assert.Equal("alice", globalResult.StandardOutput.Trim());
                Assert.Equal(string.Empty, localResult.StandardOutput.Trim());
            }
            finally
            {
                // Cleanup global config changes
                ExecGit(repoPath, workDirPath, "config --global --unset core.foobar");
            }
        }

        [Fact]
        public void GitConfiguration_Unset_All_ThrowsException()
        {
            string repoPath = CreateRepository(out _);

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            Assert.Throws<InvalidOperationException>(() => config.Unset(GitConfigurationLevel.All, "core.foobar"));
        }

        [Fact]
        public void GitConfiguration_UnsetAll_UnsetsAllConfig()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local --add core.foobar foo1").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local --add core.foobar foo2").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local --add core.foobar bar1").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            config.UnsetAll(GitConfigurationLevel.Local, "core.foobar", "foo*");

            GitResult result = ExecGit(repoPath, workDirPath, "config --local --get-all core.foobar");

            Assert.Equal("bar1", result.StandardOutput.Trim());
        }

        [Fact]
        public void GitConfiguration_UnsetAll_All_ThrowsException()
        {
            string repoPath = CreateRepository(out _);

            string gitPath = GetGitPath();
            var trace = new NullTrace();

            var processManager = new TestProcessManager();
            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            Assert.Throws<InvalidOperationException>(() =>
                config.UnsetAll(GitConfigurationLevel.All, "core.foobar", Constants.RegexPatterns.Any));
        }

        [Fact]
        public void GitConfiguration_CacheTryGet_ReturnsValueFromCache()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local user.name john.doe").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local user.email john@example.com").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            // First access loads cache
            bool result1 = config.TryGet("user.name", false, out string value1);
            Assert.True(result1);
            Assert.Equal("john.doe", value1);

            // Second access should use cache
            bool result2 = config.TryGet("user.email", false, out string value2);
            Assert.True(result2);
            Assert.Equal("john@example.com", value2);
        }

        [Fact]
        public void GitConfiguration_CacheGetAll_ReturnsAllValuesFromCache()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local --add test.multi value1").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local --add test.multi value2").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local --add test.multi value3").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            var values = new List<string>(config.GetAll("test.multi"));

            Assert.Equal(3, values.Count);
            Assert.Equal("value1", values[0]);
            Assert.Equal("value2", values[1]);
            Assert.Equal("value3", values[2]);
        }

        [Fact]
        public void GitConfiguration_CacheEnumerate_EnumeratesFromCache()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local cache.name test-value").AssertSuccess();
            ExecGit(repoPath, workDirPath, "config --local cache.enabled true").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            var cacheEntries = new List<(string key, string value)>();
            config.Enumerate(entry =>
            {
                if (entry.Key.StartsWith("cache."))
                {
                    cacheEntries.Add((entry.Key, entry.Value));
                }
                return true;
            });

            Assert.Equal(2, cacheEntries.Count);
            Assert.Contains(("cache.name", "test-value"), cacheEntries);
            Assert.Contains(("cache.enabled", "true"), cacheEntries);
        }

        [Fact]
        public void GitConfiguration_CacheInvalidation_SetInvalidatesCache()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local test.value initial").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            // Load cache with initial value
            bool result1 = config.TryGet("test.value", false, out string value1);
            Assert.True(result1);
            Assert.Equal("initial", value1);

            // Set new value (should invalidate cache)
            config.Set(GitConfigurationLevel.Local, "test.value", "updated");

            // Next read should get updated value
            bool result2 = config.TryGet("test.value", false, out string value2);
            Assert.True(result2);
            Assert.Equal("updated", value2);
        }

        [Fact]
        public void GitConfiguration_CacheInvalidation_AddInvalidatesCache()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local test.multi first").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            // Load cache
            var values1 = new List<string>(config.GetAll("test.multi"));
            Assert.Single(values1);
            Assert.Equal("first", values1[0]);

            // Add new value (should invalidate cache)
            config.Add(GitConfigurationLevel.Local, "test.multi", "second");

            // Next read should include new value
            var values2 = new List<string>(config.GetAll("test.multi"));
            Assert.Equal(2, values2.Count);
            Assert.Equal("first", values2[0]);
            Assert.Equal("second", values2[1]);
        }

        [Fact]
        public void GitConfiguration_CacheInvalidation_UnsetInvalidatesCache()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local test.value exists").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            // Load cache
            bool result1 = config.TryGet("test.value", false, out string value1);
            Assert.True(result1);
            Assert.Equal("exists", value1);

            // Unset value (should invalidate cache)
            config.Unset(GitConfigurationLevel.Local, "test.value");

            // Next read should not find value
            bool result2 = config.TryGet("test.value", false, out string value2);
            Assert.False(result2);
            Assert.Null(value2);
        }

        [Fact]
        public void GitConfiguration_CacheLevelFilter_ReturnsOnlyLocalValues()
        {
            string repoPath = CreateRepository(out string workDirPath);

            try
            {
                ExecGit(repoPath, workDirPath, "config --global test.level global-value").AssertSuccess();
                ExecGit(repoPath, workDirPath, "config --local test.level local-value").AssertSuccess();

                string gitPath = GetGitPath();
                var trace = new NullTrace();
                var processManager = new TestProcessManager();

                var git = new GitProcess(trace, processManager, gitPath, repoPath);
                IGitConfiguration config = git.GetConfiguration();

                // Get local value only
                bool result = config.TryGet(GitConfigurationLevel.Local, GitConfigurationType.Raw,
                    "test.level", out string value);
                Assert.True(result);
                Assert.Equal("local-value", value);
            }
            finally
            {
                // Cleanup global config
                ExecGit(repoPath, workDirPath, "config --global --unset test.level");
            }
        }

        [Fact]
        public void GitConfiguration_TypedQuery_CanonicalizesValues()
        {
            string repoPath = CreateRepository(out string workDirPath);
            ExecGit(repoPath, workDirPath, "config --local test.path ~/example").AssertSuccess();

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            // Path type queries use a separate cache loaded with --type=path,
            // so Git canonicalizes the values during cache load.
            bool result = config.TryGet(GitConfigurationLevel.Local, GitConfigurationType.Path,
                "test.path", out string value);
            Assert.True(result);
            Assert.NotNull(value);
            // Value should be canonicalized path, not raw "~/example"
            Assert.NotEqual("~/example", value);
        }

        [Fact]
        public void GitConfiguration_ScopedConfig_ProcessesIncludes()
        {
            const string configKey = "test.value";
            const string configTrigger = "remote.*.url:http://localhost/**";
            const string configValue = "foo123";
            string repoPath = CreateRepository(out string workDirPath);

            string gitGlobal = System.Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL");

            try {
                System.Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", repoPath + "/global.config");

                ExecGit(repoPath, workDirPath, $"config --file {workDirPath}/git.config.glob {configKey} {configValue}").AssertSuccess();
                ExecGit(repoPath, workDirPath, $"config --global includeif.hasconfig:{configTrigger}.path {workDirPath}/git.config.glob").AssertSuccess();

                ExecGit(repoPath, workDirPath, $"config --file {workDirPath}/git.config.loc {configKey} {configValue}").AssertSuccess();
                ExecGit(repoPath, workDirPath, $"config --local include.path {workDirPath}/git.config.loc").AssertSuccess();

                ExecGit(repoPath, workDirPath, $"config --local remote.test.url http://localhost/my/repo").AssertSuccess();

                string gitPath = GetGitPath();
                var trace = new NullTrace();
                var processManager = new TestProcessManager();

                var git = new GitProcess(trace, processManager, gitPath, repoPath);
                IGitConfiguration config = git.GetConfiguration();

                // value of included file set in scopes
                foreach (var scope in new GitConfigurationLevel[] { GitConfigurationLevel.Global, GitConfigurationLevel.Local })
                {
                    Assert.True(config.TryGet(scope, GitConfigurationType.Raw, configKey, out string value));
                    Assert.Equal(configValue, value);
                }
            }
            finally
            {
                System.Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", gitGlobal);
            }
        }

        [Fact]
        public void GitConfiguration_ValuelessBooleanKey_ParsesCorrectly()
        {
            string repoPath = CreateRepository(out string workDirPath);
            string localConfig = System.IO.Path.Combine(repoPath, "config");
            System.IO.File.AppendAllText(localConfig, "\n[grep]\n\textendedregexp\n\tempty =\n[user]\n\tname = tester\n");

            string gitPath = GetGitPath();
            var trace = new NullTrace();
            var processManager = new TestProcessManager();

            var git = new GitProcess(trace, processManager, gitPath, repoPath);
            IGitConfiguration config = git.GetConfiguration();

            Assert.True(config.TryGet(GitConfigurationLevel.Local, GitConfigurationType.Bool, "grep.extendedregexp", out string boolVal));
            Assert.Equal("true", boolVal);

            Assert.True(config.TryGet(GitConfigurationLevel.Local, GitConfigurationType.Bool, "grep.empty", out string emptyBoolVal));
            Assert.Equal("false", emptyBoolVal);

            Assert.True(config.TryGet(GitConfigurationLevel.Local, GitConfigurationType.Raw, "grep.extendedregexp", out string rawVal));
            Assert.Equal(string.Empty, rawVal);

            // Subsequent entries must not be corrupted by valueless keys
            Assert.True(config.TryGet(GitConfigurationLevel.Local, GitConfigurationType.Raw, "user.name", out string userName));
            Assert.Equal("tester", userName);
        }
    }
}
