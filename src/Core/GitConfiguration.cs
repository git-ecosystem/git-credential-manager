using System;
using System.Collections.Generic;
using System.Text;

namespace GitCredentialManager
{
    /// <summary>
    /// Invoked for each Git configuration entry during an enumeration (<see cref="IGitConfiguration.Enumerate"/>).
    /// </summary>
    /// <param name="entry">Current configuration entry.</param>
    /// <returns>True to continue enumeration, false to stop enumeration.</returns>
    public delegate bool GitConfigurationEnumerationCallback(GitConfigurationEntry entry);

    public enum GitConfigurationLevel
    {
        All,
        System,
        Global,
        Local,
        Unknown,
    }

    public enum GitConfigurationType
    {
        Raw,
        Bool,
        Path
    }

    public interface IGitConfiguration
    {
        /// <summary>
        /// Enumerate all configuration entries invoking the specified callback for each entry.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="cb">Callback to invoke for each configuration entry.</param>
        void Enumerate(GitConfigurationLevel level, GitConfigurationEnumerationCallback cb);

        /// <summary>
        /// Try and get the value of a configuration entry as a string.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="type">Type constraint to which the config value should be canonicalized.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <param name="value">Configuration entry value.</param>
        /// <returns>True if the value was found, false otherwise.</returns>
        bool TryGet(GitConfigurationLevel level, GitConfigurationType type, string name, out string value);

        /// <summary>
        /// Set the value of a configuration entry.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <param name="value">Configuration entry value.</param>
        void Set(GitConfigurationLevel level, string name, string value);

        /// <summary>
        /// Add a new value for a configuration entry.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <param name="value">Configuration entry value.</param>
        void Add(GitConfigurationLevel level, string name, string value);

        /// <summary>
        /// Deletes a configuration entry from the highest level.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="name">Configuration entry name.</param>
        void Unset(GitConfigurationLevel level, string name);

        /// <summary>
        /// Get all value of a multivar configuration entry.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="type">Type constraint to which the config values should be canonicalized.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <returns>All values of the multivar configuration entry.</returns>
        IEnumerable<string> GetAll(GitConfigurationLevel level, GitConfigurationType type, string name);

        /// <summary>
        /// Get all values of a multivar configuration entry.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="type">Type constraint to which the config values should be canonicalized.</param>
        /// <param name="nameRegex">Configuration entry name regular expression.</param>
        /// <param name="valueRegex">Regular expression to filter which variables we're interested in. Use null to indicate all.</param>
        /// <returns>All values of the multivar configuration entry.</returns>
        IEnumerable<string> GetRegex(GitConfigurationLevel level, GitConfigurationType type, string nameRegex, string valueRegex);

        /// <summary>
        /// Set a multivar configuration entry value.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="nameRegex">Configuration entry name regular expression.</param>
        /// <param name="valueRegex">Regular expression to indicate which values to replace.</param>
        /// <param name="value">Configuration entry value.</param>
        /// <remarks>If the regular expression does not match any existing entry, a new entry is created.</remarks>
        void ReplaceAll(GitConfigurationLevel level, string nameRegex, string valueRegex, string value);

        /// <summary>
        /// Deletes one or several entries from a multivar.
        /// </summary>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <param name="valueRegex">Regular expression to indicate which values to delete.</param>
        void UnsetAll(GitConfigurationLevel level, string name, string valueRegex);
    }

    /// <summary>
    /// Represents a single configuration entry with its origin and level.
    /// </summary>
    internal class ConfigCacheEntry
    {
        public string Value { get; set; }
        public GitConfigurationLevel Level { get; set; }

        public ConfigCacheEntry(string scope, string value)
        {
            Value = value;
            Level = ParseScope(scope);
        }

        private static GitConfigurationLevel ParseScope(string scope)
        {
            switch (scope)
            {
                case "system":
                    return GitConfigurationLevel.System;
                case "global":
                    return GitConfigurationLevel.Global;
                case "local":
                case "worktree":
                case "command":
                    return GitConfigurationLevel.Local;
                default:
                    return GitConfigurationLevel.Unknown;
            }
        }
    }

    /// <summary>
    /// Cache for Git configuration entries loaded from 'git config list --show-scope -z'.
    /// </summary>
    internal class ConfigCache
    {
        private Dictionary<string, List<ConfigCacheEntry>> _entries;
        private readonly object _lock = new object();

        public bool IsLoaded => _entries != null;

        public void Load(string data, ITrace trace, GitConfigurationType type = GitConfigurationType.Raw)
        {
            lock (_lock)
            {
                var entries = new Dictionary<string, List<ConfigCacheEntry>>(GitConfigurationKeyComparer.Instance);

                var scope = new StringBuilder();
                var key = new StringBuilder();
                var value = new StringBuilder();

                int i = 0;
                while (i < data.Length)
                {
                    scope.Clear();
                    key.Clear();
                    value.Clear();

                    // Read scope (NUL terminated)
                    while (i < data.Length && data[i] != '\0')
                    {
                        scope.Append(data[i++]);
                    }

                    if (i >= data.Length)
                    {
                        trace.WriteLine("Invalid Git configuration output. Expected null terminator (\\0) after scope.");
                        break;
                    }

                    // Skip the NUL terminator
                    i++;

                    // Read key (newline terminated, or NUL terminated for valueless boolean keys)
                    while (i < data.Length && data[i] != '\n' && data[i] != '\0')
                    {
                        key.Append(data[i++]);
                    }

                    if (i >= data.Length)
                    {
                        trace.WriteLine("Invalid Git configuration output. Expected newline (\\n) or null (\\0) terminator after key.");
                        break;
                    }

                    if (data[i] == '\0')
                    {
                        // Valueless key (shorthand for boolean true in git-config); skip the NUL terminator
                        i++;
                        if (type == GitConfigurationType.Bool)
                        {
                            value.Append("true");
                        }
                    }
                    else
                    {
                        // Skip the newline terminator
                        i++;

                        // Read value (NUL terminated)
                        while (i < data.Length && data[i] != '\0')
                        {
                            value.Append(data[i++]);
                        }

                        if (i >= data.Length)
                        {
                            trace.WriteLine("Invalid Git configuration output. Expected null terminator (\\0) after value.");
                            break;
                        }

                        // Skip the NUL terminator
                        i++;

                        if (type == GitConfigurationType.Bool && value.Length == 0)
                        {
                            value.Append("false");
                        }
                    }

                    string keyStr = key.ToString();
                    var entry = new ConfigCacheEntry(scope.ToString(), value.ToString());

                    if (!entries.ContainsKey(keyStr))
                    {
                        entries[keyStr] = new List<ConfigCacheEntry>();
                    }
                    entries[keyStr].Add(entry);
                }

                _entries = entries;
            }
        }

        public bool TryGet(string name, GitConfigurationLevel level, out string value)
        {
            lock (_lock)
            {
                if (_entries == null)
                {
                    value = null;
                    return false;
                }

                if (!_entries.TryGetValue(name, out var entryList))
                {
                    value = null;
                    return false;
                }

                // Find the last entry matching the level filter (respects Git's precedence)
                // Git config precedence: system < global < local, so last match wins
                ConfigCacheEntry lastMatch = null;
                foreach (var entry in entryList)
                {
                    if (level == GitConfigurationLevel.All || entry.Level == level)
                    {
                        lastMatch = entry;
                    }
                }

                if (lastMatch != null)
                {
                    value = lastMatch.Value;
                    return true;
                }

                value = null;
                return false;
            }
        }

        public IEnumerable<string> GetAll(string name, GitConfigurationLevel level)
        {
            lock (_lock)
            {
                if (_entries == null || !_entries.TryGetValue(name, out var entryList))
                {
                    return Array.Empty<string>();
                }

                var results = new List<string>();
                foreach (var entry in entryList)
                {
                    if (level == GitConfigurationLevel.All || entry.Level == level)
                    {
                        results.Add(entry.Value);
                    }
                }

                return results;
            }
        }

        public void Enumerate(GitConfigurationLevel level, GitConfigurationEnumerationCallback cb)
        {
            lock (_lock)
            {
                if (_entries == null)
                    return;

                foreach (var kvp in _entries)
                {
                    foreach (var entry in kvp.Value)
                    {
                        if (level == GitConfigurationLevel.All || entry.Level == level)
                        {
                            var configEntry = new GitConfigurationEntry(kvp.Key, entry.Value);
                            if (!cb(configEntry))
                            {
                                return;
                            }
                        }
                    }
                }
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _entries = null;
            }
        }
    }

    public class GitProcessConfiguration : IGitConfiguration
    {
        private static readonly GitVersion TypeConfigMinVersion = new GitVersion(2, 18, 0);
        private static readonly GitVersion ConfigListTypeMinVersion = new GitVersion(2, 54, 0);
        private static readonly GitVersion ConfigListTypeMinVfsBase = new GitVersion(2, 53, 0);
        private static readonly GitVersion ConfigListTypeMinVfsSuffix = new GitVersion(0, 1);
        private static readonly GitVersion ConfigListRawMinVersion = new GitVersion(2, 26, 0);
        private static readonly GitVersion ConfigListSubcommandMinVersion = new GitVersion(2, 46, 0);

        private readonly ITrace _trace;
        private readonly GitProcess _git;
        private readonly Dictionary<GitConfigurationType, ConfigCache> _cache;
        private readonly bool _useConfigTypeCache;
        private readonly bool _useConfigRawCache;

        internal GitProcessConfiguration(ITrace trace, GitProcess git)
            : this(trace, git, useCache: true)
        {
        }

        internal GitProcessConfiguration(ITrace trace, GitProcess git, bool useCache)
        {
            EnsureArgument.NotNull(trace, nameof(trace));
            EnsureArgument.NotNull(git, nameof(git));

            _trace = trace;
            _git = git;

            // 'git config list --type=<X>' requires Git 2.54.0+,
            // or microsoft/git fork 2.53.0.vfs.0.1+
            if (useCache && !SupportsConfigListType(git))
            {
                trace.WriteLine($"Git version {git.Version.OriginalString} does not support 'git config --list --type'; config cache disabled");
                _useConfigTypeCache = false;
            }
            else
            {
                _useConfigTypeCache = useCache;
            }

            if (useCache && !SupportsConfigListRaw(git))
            {
                trace.WriteLine($"Git version {git.Version.OriginalString} does not support 'git config list --type'; config cache disabled");
                _useConfigRawCache = false;
            }
            else
            {
                _useConfigRawCache = useCache;
            }
            _cache = _useConfigTypeCache || _useConfigRawCache ? new Dictionary<GitConfigurationType, ConfigCache>() : null;
        }

        private static bool SupportsConfigListType(GitProcess git)
        {
            if (git.Version >= ConfigListTypeMinVersion)
                return true;

            // The microsoft/git fork fast-tracked the fix into 2.53.0.vfs.0.1.
            // Version strings like "2.53.0.vfs.0.1" parse as [2,53,0] because
            // GitVersion stops at the non-integer "vfs" component, so we check
            // the original string for the ".vfs." marker and parse the suffix.
            string versionStr = git.Version.OriginalString;
            if (versionStr != null)
            {
                int vfsIdx = versionStr.IndexOf(".vfs.");
                if (vfsIdx >= 0)
                {
                    var baseVersion = new GitVersion(versionStr.Substring(0, vfsIdx));
                    var vfsSuffix = new GitVersion(versionStr.Substring(vfsIdx + 5));
                    return baseVersion >= ConfigListTypeMinVfsBase
                        && vfsSuffix >= ConfigListTypeMinVfsSuffix;
                }
            }

            return false;
        }

        private static bool SupportsConfigListRaw(GitProcess git)
        {
            return git.Version >= ConfigListRawMinVersion;
        }

        private bool UseConfigCache(GitConfigurationType type)
        {
            return type != GitConfigurationType.Raw ? _useConfigTypeCache : _useConfigRawCache;
        }

        private void EnsureCacheLoaded(GitConfigurationType type)
        {
            ConfigCache cache;
            if (!UseConfigCache(type) || (_cache.TryGetValue(type, out cache) && cache.IsLoaded))
            {
                return;
            }

            using IDisposable region = Trace2.StartRegion("git_config", "load_cache");
            Trace2.WriteData("git_config", "type", type.ToString().ToLowerInvariant());

            if (cache == null)
            {
                cache = new ConfigCache();
                _cache[type] = cache;
            }

            string typeArg;

            switch (type)
            {
            case GitConfigurationType.Raw:
                typeArg = "";
                break;

            case GitConfigurationType.Path:
                typeArg = "--type=path";
                break;

            case GitConfigurationType.Bool:
                typeArg = "--type=bool";
                break;

            default:
                return;
            }

            string argList = (_git.Version >= ConfigListSubcommandMinVersion) ? "list" : "--list";
            using (ChildProcess git = _git.CreateProcess($"config {argList} --show-scope -z {typeArg}"))
            {
                git.Start();
                // To avoid deadlocks, always read the output stream first and then wait
                string data = git.StandardOutput.ReadToEnd();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                        cache.Load(data, _trace, type);
                        break;
                    default:
                        _trace.WriteLine($"Failed to load config cache (exit={git.ExitCode})");
                        // Don't throw - fall back to individual commands
                        break;
                }
            }
        }

        private void InvalidateCache()
        {
            if (_useConfigTypeCache ||_useConfigRawCache)
            {
                foreach (ConfigCache cache in _cache.Values)
                {
                    cache.Clear();
                }
            }
        }

        public void Enumerate(GitConfigurationLevel level, GitConfigurationEnumerationCallback cb)
        {
            using IDisposable region = Trace2.StartRegion("git_config", "enumerate");
            Trace2.WriteData("git_config", "scope", level.ToString().ToLowerInvariant());

            if (_useConfigRawCache)
            {
                EnsureCacheLoaded(GitConfigurationType.Raw);

                ConfigCache cache = _cache[GitConfigurationType.Raw];

                if (cache.IsLoaded)
                {
                    cache.Enumerate(level, cb);
                    return;
                }
            }

            // Fall back to original implementation
            string levelArg = GetLevelFilterArg(level);
            using (ChildProcess git = _git.CreateProcess($"config --null {levelArg} --includes --list"))
            {
                git.Start();
                // To avoid deadlocks, always read the output stream first and then wait
                // TODO: don't read in all the data at once; stream it
                string data = git.StandardOutput.ReadToEnd();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                        break;
                    default:
                        _trace.WriteLine($"Failed to enumerate config entries (exit={git.ExitCode}, level={level})");
                        throw GitProcess.CreateGitException(git, "Failed to enumerate all Git configuration entries");
                }

                var name  = new StringBuilder();
                var value = new StringBuilder();
                int i = 0;
                while (i < data.Length)
                {
                    name.Clear();
                    value.Clear();

                    // Read key name (LF terminated, or NUL terminated for valueless boolean keys)
                    while (i < data.Length && data[i] != '\n' && data[i] != '\0')
                    {
                        name.Append(data[i++]);
                    }

                    if (i >= data.Length)
                    {
                        _trace.WriteLine("Invalid Git configuration output. Expected newline (\\n) or null (\\0) terminator after key.");
                        break;
                    }

                    if (data[i] == '\0')
                    {
                        // Valueless key (shorthand for boolean true in git-config); skip the NUL terminator
                        i++;
                    }
                    else
                    {
                        // Skip the LF terminator
                        i++;

                        // Read value (null terminated)
                        while (i < data.Length && data[i] != '\0')
                        {
                            value.Append(data[i++]);
                        }

                        if (i >= data.Length)
                        {
                            _trace.WriteLine("Invalid Git configuration output. Expected null terminator (\\0) after value.");
                            break;
                        }

                        // Skip the null terminator
                        i++;
                    }

                    var entry = new GitConfigurationEntry(name.ToString(), value.ToString());

                    if (!cb(entry))
                    {
                        break;
                    }
                }
            }
        }

        public bool TryGet(GitConfigurationLevel level, GitConfigurationType type, string name, out string value)
        {
            if (UseConfigCache(type))
            {
                EnsureCacheLoaded(type);

                ConfigCache cache = _cache[type];
                if (cache.IsLoaded)
                {
                    // Cache is loaded, use it for the result (whether found or not)
                    return cache.TryGet(name, level, out value);
                }
            }

            // Fall back to individual git config command if cache not available
            using var _ = Trace2.StartRegion("git_config", "get");
            Trace2.WriteData("git_config", "scope", level.ToString().ToLowerInvariant());
            Trace2.WriteData("git_config", "type", type.ToString().ToLowerInvariant());
            string levelArg = GetLevelFilterArg(level);
            string typeArg = GetCanonicalizeTypeArg(type);
            using (ChildProcess git = _git.CreateProcess($"config --null {levelArg} --includes {typeArg} {QuoteCmdArg(name)}"))
            {
                git.Start();
                // To avoid deadlocks, always read the output stream first and then wait
                // TODO: don't read in all the data at once; stream it
                string data = git.StandardOutput.ReadToEnd();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                        break;
                    case 1: // Not found
                        value = null;
                        return false;
                    default: // Error
                        _trace.WriteLine($"Failed to read Git configuration entry '{name}'. (exit={git.ExitCode}, level={level})");
                        value = null;
                        return false;
                }

                string[] entries = data.Split('\0');
                if (entries.Length > 0)
                {
                    value = entries[0];
                    return true;
                }

                value = null;
                return false;
            }
        }

        public void Set(GitConfigurationLevel level, string name, string value)
        {
            using IDisposable region = Trace2.StartRegion("git_config", "set");
            Trace2.WriteData("git_config", "scope", level.ToString().ToLowerInvariant());

            EnsureSpecificLevel(level);

            string levelArg = GetLevelFilterArg(level);
            using (ChildProcess git = _git.CreateProcess($"config {levelArg} {QuoteCmdArg(name)} {QuoteCmdArg(value)}"))
            {
                git.Start();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                        InvalidateCache();
                        break;
                    default:
                        _trace.WriteLine($"Failed to set config entry '{name}' to value '{value}' (exit={git.ExitCode}, level={level})");
                        throw GitProcess.CreateGitException(git, $"Failed to set Git configuration entry '{name}'");
                }
            }
        }

        public void Add(GitConfigurationLevel level, string name, string value)
        {
            using IDisposable region = Trace2.StartRegion("git_config", "add");
            Trace2.WriteData("git_config", "scope", level.ToString().ToLowerInvariant());

            EnsureSpecificLevel(level);

            string levelArg = GetLevelFilterArg(level);
            using (ChildProcess git = _git.CreateProcess($"config {levelArg} --add {QuoteCmdArg(name)} {QuoteCmdArg(value)}"))
            {
                git.Start();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                        InvalidateCache();
                        break;
                    default:
                        _trace.WriteLine($"Failed to add config entry '{name}' with value '{value}' (exit={git.ExitCode}, level={level})");
                        throw GitProcess.CreateGitException(git, $"Failed to add Git configuration entry '{name}'");
                }
            }
        }

        public void Unset(GitConfigurationLevel level, string name)
        {
            using IDisposable region = Trace2.StartRegion("git_config", "unset");
            Trace2.WriteData("git_config", "scope", level.ToString().ToLowerInvariant());

            EnsureSpecificLevel(level);

            string levelArg = GetLevelFilterArg(level);
            using (ChildProcess git = _git.CreateProcess($"config {levelArg} --unset {QuoteCmdArg(name)}"))
            {
                git.Start();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                    case 5: // Trying to unset a value that does not exist
                        InvalidateCache();
                        break;
                    default:
                        _trace.WriteLine($"Failed to unset config entry '{name}' (exit={git.ExitCode}, level={level})");
                        throw GitProcess.CreateGitException(git, $"Failed to unset Git configuration entry '{name}'");
                }
            }
        }

        public IEnumerable<string> GetAll(GitConfigurationLevel level, GitConfigurationType type, string name)
        {
            using IDisposable region = Trace2.StartRegion("git_config", "get_all");
            Trace2.WriteData("git_config", "scope", level.ToString().ToLowerInvariant());
            Trace2.WriteData("git_config", "type", type.ToString().ToLowerInvariant());

            if (UseConfigCache(type))
            {
                EnsureCacheLoaded(type);

                ConfigCache cache = _cache[type];
                if (cache.IsLoaded)
                {
                    var cachedValues = cache.GetAll(name, level);
                    foreach (var val in cachedValues)
                    {
                        yield return val;
                    }
                    yield break;
                }
            }

            // Fall back to individual git config command
            string levelArg = GetLevelFilterArg(level);
            string typeArg = GetCanonicalizeTypeArg(type);

            var gitArgs = $"config --null {levelArg} --includes {typeArg} --get-all {QuoteCmdArg(name)}";

            using (ChildProcess git = _git.CreateProcess(gitArgs))
            {
                git.Start();
                // To avoid deadlocks, always read the output stream first and then wait
                // TODO: don't read in all the data at once; stream it
                string data = git.StandardOutput.ReadToEnd();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                        string[] entries = data.Split('\0');

                        // Because each line terminates with the \0 character, splitting leaves us with one
                        // bogus blank entry at the end of the array which we should ignore
                        for (var i = 0; i < entries.Length - 1; i++)
                        {
                            yield return entries[i];
                        }
                        break;

                    case 1: // No results
                        break;

                    default:
                        _trace.WriteLine($"Failed to get all config entries '{name}' (exit={git.ExitCode}, level={level})");
                        throw GitProcess.CreateGitException(git, $"Failed to get all Git configuration entries '{name}'");
                }
            }
        }

        public IEnumerable<string> GetRegex(GitConfigurationLevel level, GitConfigurationType type, string nameRegex, string valueRegex)
        {
            using IDisposable region = Trace2.StartRegion("git_config", "get_regex");
            Trace2.WriteData("git_config", "scope", level.ToString().ToLowerInvariant());
            Trace2.WriteData("git_config", "type", type.ToString().ToLowerInvariant());

            string levelArg = GetLevelFilterArg(level);
            string typeArg = GetCanonicalizeTypeArg(type);

            var gitArgs = $"config --null {levelArg} --includes {typeArg} --get-regex {QuoteCmdArg(nameRegex)}";
            if (valueRegex != null)
            {
                gitArgs += $" {QuoteCmdArg(valueRegex)}";
            }

            using (ChildProcess git = _git.CreateProcess(gitArgs))
            {
                git.Start();
                // To avoid deadlocks, always read the output stream first and then wait
                // TODO: don't read in all the data at once; stream it
                string data = git.StandardOutput.ReadToEnd();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                    case 1: // No results
                        break;
                    default:
                        _trace.WriteLine($"Failed to get all multivar regex '{nameRegex}' and value regex '{valueRegex}' (exit={git.ExitCode}, level={level})");
                        throw GitProcess.CreateGitException(git, $"Failed to get Git configuration multi-valued entries with name regex '{nameRegex}'");
                }

                string[] entries = data.Split('\0');
                foreach (string entry in entries)
                {
                    string[] kvp = entry.Split(new[]{'\n'}, count: 2);

                    if (kvp.Length == 2)
                    {
                        yield return kvp[1];
                    }
                }
            }
        }

        public void ReplaceAll(GitConfigurationLevel level, string name, string valueRegex, string value)
        {
            using IDisposable region = Trace2.StartRegion("git_config", "replace_all");

            EnsureSpecificLevel(level);

            string levelArg = GetLevelFilterArg(level);
            var gitArgs = $"config {levelArg} --replace-all {QuoteCmdArg(name)} {QuoteCmdArg(value)}";
            if (valueRegex != null)
            {
                gitArgs += $" {QuoteCmdArg(valueRegex)}";
            }

            using (ChildProcess git = _git.CreateProcess(gitArgs))
            {
                git.Start();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                        InvalidateCache();
                        break;
                    default:
                        _trace.WriteLine($"Failed to replace all multivar '{name}' and value regex '{valueRegex}' with new value '{value}' (exit={git.ExitCode}, level={level})");
                        throw GitProcess.CreateGitException(git, $"Failed to replace all Git configuration multi-valued entries '{name}'");
                }
            }
        }

        public void UnsetAll(GitConfigurationLevel level, string name, string valueRegex)
        {
            using IDisposable region = Trace2.StartRegion("git_config", "unset_all");

            EnsureSpecificLevel(level);

            string levelArg = GetLevelFilterArg(level);
            var gitArgs = $"config {levelArg} --unset-all {QuoteCmdArg(name)}";
            if (valueRegex != null)
            {
                gitArgs += $" {QuoteCmdArg(valueRegex)}";
            }

            using (ChildProcess git = _git.CreateProcess(gitArgs))
            {
                git.Start();
                git.WaitForExit();

                switch (git.ExitCode)
                {
                    case 0: // OK
                    case 5: // Trying to unset a value that does not exist
                        InvalidateCache();
                        break;
                    default:
                        _trace.WriteLine($"Failed to unset all multivar '{name}' with value regex '{valueRegex}' (exit={git.ExitCode}, level={level})");
                        throw GitProcess.CreateGitException(git, $"Failed to unset all Git configuration multi-valued entries '{name}'");
                }
            }
        }

        private static void EnsureSpecificLevel(GitConfigurationLevel level)
        {
            if (level == GitConfigurationLevel.All)
            {
                throw new InvalidOperationException("Must have a specific configuration level filter to modify values.");
            }
        }

        private static string GetLevelFilterArg(GitConfigurationLevel level)
        {
            switch (level)
            {
                case GitConfigurationLevel.System:
                    return "--system";
                case GitConfigurationLevel.Global:
                    return "--global";
                case GitConfigurationLevel.Local:
                    return "--local";
                case GitConfigurationLevel.Unknown:
                default:
                    return null;
            }
        }

        private string GetCanonicalizeTypeArg(GitConfigurationType type)
        {
            if (_git.Version >= TypeConfigMinVersion)
            {
                return type switch
                {
                    GitConfigurationType.Bool   => "--type=bool",
                    GitConfigurationType.Path   => "--type=path",
                    _                           => null
                };
            }
            else
            {
                return type switch
                {
                    GitConfigurationType.Bool   => "--bool",
                    GitConfigurationType.Path   => "--path",
                    _                           => null
                };
            }
        }

        public static string QuoteCmdArg(string str)
        {
            bool needsQuotes = string.IsNullOrEmpty(str);
            var result = new StringBuilder();

            for (int i = 0; i < (str?.Length ?? 0); i++)
            {
                switch (str![i])
                {
                    case '"':
                        result.Append("\\\"");
                        needsQuotes = true;
                        break;

                    case ' ':
                    case '{':
                    case '*':
                    case '?':
                    case '\r':
                    case '\n':
                    case '\t':
                    case '\'':
                        result.Append(str[i]);
                        needsQuotes = true;
                        break;

                    case '\\':
                        int end = i;

                        // Copy all the '\'s in this run.
                        while (end < str.Length && str[end] == '\\')
                        {
                            result.Append('\\');
                            end++;
                        }

                        // If we ended the run of '\'s with a '"' then we need to double up the number of '\'s.
                        // The '"' will be escaped on the next pass of the loop.
                        // Also if we have reached the end of the string, and we need to book-end the result
                        // with double quotes ('"') we should escape all the '\'s to prevent ending on an
                        // escaped '"' in the result.
                        if (end < str.Length && str[end] == '"' ||
                            end == str.Length && needsQuotes)
                        {
                            result.Append('\\', end - i);
                        }

                        // Back-off one character
                        if (end > i)
                        {
                            end--;
                        }

                        i = end;
                        break;

                    default:
                        result.Append(str[i]);
                        break;
                }
            }

            if (needsQuotes)
            {
                result.Insert(0, '"');
                result.Append('"');
            }

            return result.ToString();
        }
    }

    public static class GitConfigurationExtensions
    {
        /// <summary>
        /// Enumerate all configuration entries invoking the specified callback for each entry.
        /// </summary>
        /// <param name="config">Configuration object.</param>
        /// <param name="cb">Callback to invoke for each matching configuration entry.</param>
        public static void Enumerate(this IGitConfiguration config, GitConfigurationEnumerationCallback cb)
        {
            config.Enumerate(GitConfigurationLevel.All, cb);
        }

        /// <summary>
        /// Enumerate all configuration entries invoking the specified callback for each entry.
        /// </summary>
        /// <param name="config">Configuration object.</param>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="section">Optional section name to filter; use null for any.</param>
        /// <param name="property">Optional property name to filter; use null for any.</param>
        /// <param name="cb">Callback to invoke for each matching configuration entry.</param>
        public static void Enumerate(this IGitConfiguration config,
            GitConfigurationLevel level, string section, string property, GitConfigurationEnumerationCallback cb)
        {
            config.Enumerate(level, entry =>
            {
                if (GitConfigurationKeyComparer.TrySplit(entry.Key, out string entrySection, out _, out string entryProperty) &&
                    (section  is null || GitConfigurationKeyComparer.SectionComparer.Equals(section, entrySection)) &&
                    (property is null || GitConfigurationKeyComparer.PropertyComparer.Equals(property, entryProperty)))
                {
                    return cb(entry);
                }

                return true;
            });
        }

        /// <summary>
        /// Enumerate all configuration entries invoking the specified callback for each entry.
        /// </summary>
        /// <param name="config">Configuration object.</param>
        /// <param name="section">Optional section name to filter; use null for any.</param>
        /// <param name="property">Optional property name to filter; use null for any.</param>
        /// <param name="cb">Callback to invoke for each matching configuration entry.</param>
        public static void Enumerate(this IGitConfiguration config, string section, string property, GitConfigurationEnumerationCallback cb)
        {
            Enumerate(config, GitConfigurationLevel.All, section, property, cb);
        }

        /// <summary>
        /// Get the value of a configuration entry as a string.
        /// </summary>
        /// <exception cref="System.Collections.Generic.KeyNotFoundException">A configuration entry with the specified key was not found.</exception>
        /// <param name="config">Configuration object.</param>
        /// <param name="level">Filter to the specific configuration level.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <returns>Configuration entry value.</returns>
        public static string Get(this IGitConfiguration config, GitConfigurationLevel level, string name)
        {
            if (!config.TryGet(level, GitConfigurationType.Raw, name, out string value))
            {
                throw new KeyNotFoundException($"Git configuration entry with the name '{name}' was not found.");
            }

            return value;
        }

        /// <summary>
        /// Get the value of a configuration entry as a string.
        /// </summary>
        /// <exception cref="System.Collections.Generic.KeyNotFoundException">A configuration entry with the specified key was not found.</exception>
        /// <param name="config">Configuration object.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <returns>Configuration entry value.</returns>
        public static string Get(this IGitConfiguration config, string name)
        {
            return Get(config, GitConfigurationLevel.All, name);
        }

        /// <summary>
        /// Try and get the value of a configuration entry as a string.
        /// </summary>
        /// <param name="config">Configuration object.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <param name="isPath">Whether the entry should be canonicalized as a path.</param>
        /// <param name="value">Configuration entry value.</param>
        /// <returns>True if the value was found, false otherwise.</returns>
        public static bool TryGet(this IGitConfiguration config, string name, bool isPath, out string value)
        {
            return config.TryGet(GitConfigurationLevel.All,
                isPath ? GitConfigurationType.Path : GitConfigurationType.Raw,
                name, out value);
        }

        /// <summary>
        /// Get all value of a multivar configuration entry.
        /// </summary>
        /// <param name="config">Configuration object.</param>
        /// <param name="name">Configuration entry name.</param>
        /// <returns>All values of the multivar configuration entry.</returns>
        public static IEnumerable<string> GetAll(this IGitConfiguration config, string name)
        {
            return config.GetAll(GitConfigurationLevel.All, GitConfigurationType.Raw, name);
        }

        /// <summary>
        /// Get all values of a multivar configuration entry.
        /// </summary>
        /// <param name="config">Configuration object.</param>
        /// <param name="nameRegex">Configuration entry name regular expression.</param>
        /// <param name="valueRegex">Regular expression to filter which variables we're interested in. Use null to indicate all.</param>
        /// <returns>All values of the multivar configuration entry.</returns>
        public static IEnumerable<string> GetRegex(this IGitConfiguration config, string nameRegex, string valueRegex)
        {
            return config.GetRegex(GitConfigurationLevel.All, GitConfigurationType.Raw, nameRegex, valueRegex);
        }
    }
}
