using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GitCredentialManager;
using GitCredentialManager.Authentication.Entra;
using GitCredentialManager.Commands;
using Microsoft.Identity.Client;
using KnownGitCfg = GitCredentialManager.Constants.GitConfiguration;

namespace Microsoft.AzureRepos
{
    public class AzureReposHostProvider : DisposableObject, IHostProvider, IConfigurableComponent, ICommandProvider
    {
        private readonly ICommandContext _context;
        private readonly IAzureDevOpsRestApi _azDevOps;
        private readonly IAzureDevOpsAuthorityCache _authorityCache;
        private readonly IAzureReposBindingManager _bindingManager;
        private readonly Lazy<IEntraAuthentication> _entraAuth;

        public AzureReposHostProvider(ICommandContext context) :
            this(context, new AzureDevOpsRestApi(context), config => new EntraAuthentication(context, config),
                new AzureDevOpsAuthorityCache(context), new AzureReposBindingManager(context))
        {
        }

        internal AzureReposHostProvider(ICommandContext context, IAzureDevOpsRestApi azDevOps,
            IEntraAuthentication entraAuth, IAzureDevOpsAuthorityCache authorityCache,
            IAzureReposBindingManager bindingManager)
            : this(context, azDevOps, _ => entraAuth, authorityCache, bindingManager)
        {
            EnsureArgument.NotNull(entraAuth, nameof(entraAuth));
        }

        internal AzureReposHostProvider(ICommandContext context, IAzureDevOpsRestApi azDevOps,
            Func<PublicClientConfig, IEntraAuthentication> entraAuthFactory,
            IAzureDevOpsAuthorityCache authorityCache, IAzureReposBindingManager bindingManager)
        {
            EnsureArgument.NotNull(context, nameof(context));
            EnsureArgument.NotNull(azDevOps, nameof(azDevOps));
            EnsureArgument.NotNull(authorityCache, nameof(authorityCache));
            EnsureArgument.NotNull(bindingManager, nameof(bindingManager));
            EnsureArgument.NotNull(entraAuthFactory, nameof(entraAuthFactory));

            _context = context;
            _azDevOps = azDevOps;
            _authorityCache = authorityCache;
            _bindingManager = bindingManager;
            _entraAuth = new Lazy<IEntraAuthentication>(() => entraAuthFactory(GetEntraConfig()));
        }

        #region IHostProvider

        public string Id => "azure-repos";

        public string Name => "Azure Repos";

        public IEnumerable<string> SupportedAuthorityIds => EntraAuthentication.AuthorityIds;

        public bool IsSupported(GitRequest request)
        {
            if (request is null)
            {
                return false;
            }

            // We do not recommend unencrypted HTTP communications to Azure Repos,
            // but we report `true` here for HTTP so that we can show a helpful
            // error message for the user in `CreateCredentialAsync`.
            return request.TryGetHostAndPort(out string hostName, out _)
                   && (StringComparer.OrdinalIgnoreCase.Equals(request.Protocol, "http") ||
                       StringComparer.OrdinalIgnoreCase.Equals(request.Protocol, "https")) &&
                   UriHelpers.IsAzureDevOpsHost(hostName);
        }

        public bool IsSupported(HttpResponseMessage response)
        {
            // Azure DevOps Server (TFS) is handled by the generic provider, which supports basic auth, and WIA detection.
            return false;
        }

        public async Task<GitResponse> GetCredentialAsync(GitRequest request)
        {
            if (UseManagedIdentity(out ManagedIdentity mid))
            {
                _context.Trace.WriteLine($"Getting Entra access token for managed identity {mid}...");
                var entraResult = await _entraAuth.Value.GetTokenForManagedIdentityAsync(
                    AzureDevOpsConstants.AzureDevOpsResourceId, mid);
                return new GitResponse(
                    new GitCredential(mid.Id, entraResult.AccessToken)
                );
            }

            if (UseWorkloadFederation(out WorkloadFederationOptions fedOpts))
            {
                _context.Trace.WriteLine($"Getting Entra access token using WIF (scenario: {fedOpts.Scenario})...");
                var entraResult = await _entraAuth.Value.GetTokenUsingWorkloadFederationAsync(
                    AzureDevOpsConstants.AzureDevOpsDefaultScopes, fedOpts);
                return new GitResponse(
                    new GitCredential(fedOpts.ClientId, entraResult.AccessToken)
                );
            }

            if (UseServicePrincipal(out ServicePrincipalIdentity sp))
            {
                _context.Trace.WriteLine($"Getting Entra access token for service principal {sp.TenantId}/{sp.Id}...");
                var entraResult = await _entraAuth.Value.GetTokenForServicePrincipalAsync(
                    AzureDevOpsConstants.AzureDevOpsDefaultScopes, sp);
                return new GitResponse(
                    new GitCredential(sp.Id, entraResult.AccessToken)
                );
            }

            try
            {
                return await GetUserCredentialAsync(request);
            }
            catch (MsalException msalEx) when (IsClientConfigException(msalEx) &&
                                               _entraAuth.Value.PublicClientConfig.ClientId ==
                                               AzureDevOpsConstants.ClientId)
            {
                string legacyClientSetting =
                    $"{KnownGitCfg.Credential.SectionName}.{AzureDevOpsConstants.GitConfiguration.Credential.UseLegacyClientId}";
                _context.Console.WriteWarning(
                    "Authentication using the new GCM Entra application failed. " +
                    "To retry this command with the legacy Entra application, " +
                    $"set '{legacyClientSetting}' to 'true' in Git configuration.");
                _context.Console.WriteInfo(
                    $"If that succeeds, please report the original failure at {Constants.HelpUrls.GcmNewIssue}");

                throw;
            }
        }

        private static bool IsClientConfigException(MsalException ex)
        {
            // Not a client configuration error!
            if (ex is MsalUiRequiredException or MsalThrottledServiceException or
                IntuneAppProtectionPolicyRequiredException)
            {
                return false;
            }

            if (ex is MsalServiceException svcEx)
            {
                // Not retryable and no additionally required claims means this is likely a client configuration issue
                // (e.g. invalid client ID, missing or invalid redirect URI, etc.)
                return svcEx.ErrorCode is MsalError.InvalidClient or MsalError.UnauthorizedClient &&
                       !svcEx.IsRetryable && string.IsNullOrWhiteSpace(svcEx.Claims);
            }

            return false;
        }

        private async Task<GitResponse> GetUserCredentialAsync(GitRequest request)
        {
            if (UsePersonalAccessTokens())
            {
                Uri remoteWithUserUri = request.GetRemoteUri(includeUser: true);
                string service = GetServiceName(remoteWithUserUri);
                string account = GetAccountNameForCredentialQuery(request);

                _context.Trace.WriteLine($"Looking for existing credential in store with service={service} account={account}...");

                ICredential credential = _context.CredentialStore.Get(service, account);
                if (credential == null)
                {
                    _context.Trace.WriteLine("No existing credentials found.");

                    // No existing credential was found, create a new one
                    _context.Trace.WriteLine("Creating new credential...");
                    credential = await GeneratePersonalAccessTokenAsync(request);
                    _context.Trace.WriteLine("Credential created.");
                }
                else
                {
                    _context.Trace.WriteLine("Existing credential found.");
                }

                return new GitResponse(credential);
            }

            // Include the username request here so that we may use it as an override
            // for user account lookups when getting Entra access tokens.
            var entraResult = await GetEntraAccessTokenAsync(request);
            var entraCredential = new GitCredential(entraResult.Account.UserName, entraResult.AccessToken);
            return new GitResponse(entraCredential);
        }

        public Task StoreCredentialAsync(GitRequest request)
        {
            Uri remoteUri = request.GetRemoteUri();

            if (UseManagedIdentity(out _))
            {
                _context.Trace.WriteLine("Nothing to store for managed identity authentication.");
            }
            else if (UseWorkloadFederation(out _))
            {
                _context.Trace.WriteLine("Nothing to store for federated identity authentication.");
            }
            else if (UseServicePrincipal(out _))
            {
                _context.Trace.WriteLine("Nothing to store for service principal authentication.");
            }
            else if (UsePersonalAccessTokens())
            {
                string service = GetServiceName(remoteUri);

                // We always store credentials against the given username argument for
                // both vs.com and dev.azure.com-style URLs.
                string account = request.UserName;

                // Add or update the credential in the store.
                _context.Trace.WriteLine($"Storing credential with service={service} account={account}...");
                _context.CredentialStore.AddOrUpdate(service, account, request.Password);
                _context.Trace.WriteLine("Credential was successfully stored.");
            }
            else
            {
                string orgName = UriHelpers.GetOrganizationName(remoteUri);
                _context.Trace.WriteLine($"Signing user {request.UserName} in to organization '{orgName}'...");
                _bindingManager.SignIn(orgName, request.UserName);
            }

            return Task.CompletedTask;
        }

        public Task EraseCredentialAsync(GitRequest request)
        {
            Uri remoteUri = request.GetRemoteUri();

            if (UseManagedIdentity(out _))
            {
                _context.Trace.WriteLine("Nothing to erase for managed identity authentication.");
            }
            else if (UseWorkloadFederation(out _))
            {
                _context.Trace.WriteLine("Nothing to erase for federated identity authentication.");
            }
            else if (UseServicePrincipal(out _))
            {
                _context.Trace.WriteLine("Nothing to erase for service principal authentication.");
            }
            else if (UsePersonalAccessTokens())
            {
                string service = GetServiceName(remoteUri);
                string account = GetAccountNameForCredentialQuery(request);

                // Try to locate an existing credential
                _context.Trace.WriteLine(
                    $"Erasing stored credential in store with service={service} account={account}...");
                if (_context.CredentialStore.Remove(service, account))
                {
                    _context.Trace.WriteLine("Credential was successfully erased.");
                }
                else
                {
                    _context.Trace.WriteLine("No credential was erased.");
                }
            }
            else
            {
                string orgName = UriHelpers.GetOrganizationName(remoteUri);

                _context.Trace.WriteLine($"Signing out of organization '{orgName}'...");
                _bindingManager.SignOut(orgName);

                // Clear the authority cache in case this was the reason for failure
                _authorityCache.EraseAuthority(orgName);
            }

            return Task.CompletedTask;
        }

        protected override void ReleaseManagedResources()
        {
            _azDevOps.Dispose();
            base.ReleaseManagedResources();
        }

        private void ThrowIfUnsafeRemote(GitRequest request)
        {
            if (!_context.Settings.AllowUnsafeRemotes &&
                StringComparer.OrdinalIgnoreCase.Equals(request.Protocol, "http"))
            {
                throw new Exception(
                    "Unencrypted HTTP is not recommended for Azure Repos. " +
                    "Ensure the repository remote URL is using HTTPS " +
                    $"or see {Constants.HelpUrls.GcmUnsafeRemotes} about how to allow unsafe remotes.");
            }
        }

        private async Task<ICredential> GeneratePersonalAccessTokenAsync(GitRequest request)
        {
            ThrowIfDisposed();
            ThrowIfUnsafeRemote(request);

            Uri remoteUserUri = request.GetRemoteUri(includeUser: true);
            Uri orgUri = UriHelpers.CreateOrganizationUri(remoteUserUri, out _);

            // Determine the Entra authentication authority for this organization
            _context.Trace.WriteLine("Determining Entra authentication authority...");
            string authAuthority = await _azDevOps.GetAuthorityAsync(orgUri);
            _context.Trace.WriteLine($"Authority is '{authAuthority}'.");

            // Get an Entra access token for the Azure DevOps SPS
            _context.Trace.WriteLine("Getting Entra access token...");
            IEntraAuthenticationResult result = await _entraAuth.Value.GetTokenForUserAsync(
                AzureDevOpsConstants.AzureDevOpsDefaultScopes,
                authAuthority);
            _context.Trace.WriteLineSecrets(
                $"Acquired Entra access token. Account='{result.Account.UserName}' Token='{{0}}'", new object[] {result.AccessToken});

            // Ask the Azure DevOps instance to create a new PAT
            var patScopes = new[]
            {
                AzureDevOpsConstants.PersonalAccessTokenScopes.ReposWrite,
                AzureDevOpsConstants.PersonalAccessTokenScopes.ArtifactsRead
            };
            _context.Trace.WriteLine($"Creating Azure DevOps PAT with scopes '{string.Join(", ", patScopes)}'...");
            string pat = await _azDevOps.CreatePersonalAccessTokenAsync(
                orgUri,
                result.AccessToken,
                patScopes);
            _context.Trace.WriteLineSecrets("PAT created. PAT='{0}'", new object[] {pat});

            return new GitCredential(result.Account.UserName, pat);
        }

        private async Task<IEntraAuthenticationResult> GetEntraAccessTokenAsync(GitRequest request)
        {
            ThrowIfUnsafeRemote(request);

            Uri remoteWithUserUri = request.GetRemoteUri(includeUser: true);
            string userName = request.UserName;

            Uri orgUri = UriHelpers.CreateOrganizationUri(remoteWithUserUri, out string orgName);

            _context.Trace.WriteLine($"Determining Entra authority for Azure DevOps organization '{orgName}'...");
            if (TryGetAuthorityFromHeaders(request.WwwAuth, out string authAuthority))
            {
                _context.Trace.WriteLine("Authority was found in WWW-Authenticate headers from Git request.");
            }
            else
            {
                // Try to get the authority from the cache
                authAuthority = _authorityCache.GetAuthority(orgName);
                if (authAuthority is null)
                {
                    // If there is no cached value we must query for it and cache it for future use
                    _context.Trace.WriteLine($"No cached authority value - querying {orgUri} for authority...");
                    authAuthority = await _azDevOps.GetAuthorityAsync(orgUri);
                    _authorityCache.UpdateAuthority(orgName, authAuthority);
                }
                else
                {
                    _context.Trace.WriteLine("Authority was found in cache.");
                }
            }

            _context.Trace.WriteLine($"Authority is '{authAuthority}'.");

            //
            // If the remote URI is a classic "*.visualstudio.com" host name and we have a user specified from the
            // remote then take that as the current Entra/MSA user in the first instance.
            //
            // For "dev.azure.com" host names we only use the user info part of the remote when this doesn't
            // match the Azure DevOps organization name. Our friends in Azure DevOps decided "borrow" the username
            // part of the remote URL to include the organization name (not an actual username).
            //
            // If we have no specified user from the remote (or this is org@dev.azure.com/org/..) then query the
            // user manager for a bound user for this organization, if one exists...
            //
            var icmp = StringComparer.OrdinalIgnoreCase;
            if (!string.IsNullOrWhiteSpace(userName) &&
                (UriHelpers.IsVisualStudioComHost(remoteWithUserUri.Host) ||
                 (UriHelpers.IsAzureDevOpsHost(remoteWithUserUri.Host) && !icmp.Equals(orgName, userName))))
            {
                _context.Trace.WriteLine("Using username as specified in remote.");
            }
            else
            {
                _context.Trace.WriteLine($"Looking up user for organization '{orgName}'...");
                userName = _bindingManager.GetUser(orgName);
            }

            IEntraAccount account = null;
            if (string.IsNullOrWhiteSpace(userName))
            {
                _context.Trace.WriteLine("No user found.");
            }
            else
            {
                _context.Trace.WriteLine($"Looking for cached Entra account matching username '{userName}'...");
                IReadOnlyList<IEntraAccount> cached = await _entraAuth.Value.GetUserAccountsAsync();
                account = cached.FirstOrDefault(a => icmp.Equals(a.UserName, userName));
                _context.Trace.WriteLine(account is null
                    ? "No cached account found."
                    : $"Found cached account '{account.HomeAccountId}'");
            }

            // Get an Entra access token for the Azure DevOps SPS
            _context.Trace.WriteLine("Getting Entra access token...");
            IEntraAuthenticationResult result = await _entraAuth.Value.GetTokenForUserAsync(
                AzureDevOpsConstants.AzureDevOpsDefaultScopes,
                authAuthority,
                account);
            _context.Trace.WriteLineSecrets(
                $"Acquired Entra access token. Account='{result.Account.UserName}' Token='{{0}}'", new object[] {result.AccessToken});

            return result;
        }

        internal /* for testing purposes */ static bool TryGetAuthorityFromHeaders(IEnumerable<string> headers, out string authority)
        {
            authority = null;

            if (headers is null)
            {
                return false;
            }

            var regex = new Regex(@"authorization_uri=""?(?<authority>.+)""?", RegexOptions.Compiled | RegexOptions.IgnoreCase);

            foreach (string header in headers)
            {
                Match match = regex.Match(header);
                if (match.Success)
                {
                    authority = match.Groups["authority"].Value.Trim(new[] { '"', '\'' });
                    return true;
                }
            }

            return false;
        }

        private PublicClientConfig GetEntraConfig()
        {
            (string clientId, bool isLegacy) = GetClientAppInfo();

            _context.Trace.WriteLine(isLegacy
                ? $"Using legacy Entra client ID '{clientId}'"
                : $"Using new Entra client ID '{clientId}'");

            return new PublicClientConfig
            {
                ClientId = clientId,
                IsMsaPassthroughEnabled = true,
                UseSharedCache = GetUseSharedCache(),
                SupportsWindowsBroker = true,
                // Only the new client ID supports broker on Mac and Linux
                SupportsMacBroker = !isLegacy,
                SupportsLinuxBroker = !isLegacy,
            };
        }

        internal bool GetUseSharedCache()
        {
            const bool defaultValue = true; // prefer using the shared Microsoft dev cache

            if (_context.Settings.TryGetSetting(
                    AzureDevOpsConstants.EnvironmentVariables.UseSharedCache,
                    Constants.GitConfiguration.Credential.SectionName,
                    AzureDevOpsConstants.GitConfiguration.Credential.UseSharedCache,
                    out string str))
            {
                return str.ToBooleanyOrDefault(defaultValue);
            }

            return defaultValue;
        }

        private (string clientId, bool isLegacy) GetClientAppInfo()
        {
            // Check for override to use the legacy client ID
            if (_context.Settings.TryGetSetting(
                    AzureDevOpsConstants.EnvironmentVariables.UseLegacyClientId,
                    Constants.GitConfiguration.Credential.SectionName,
                    AzureDevOpsConstants.GitConfiguration.Credential.UseLegacyClientId,
                    out string str) && str.IsTruthy())
            {
                return (AzureDevOpsConstants.LegacyClientId, true);
            }

            return (AzureDevOpsConstants.ClientId, false);
        }

        /// <remarks>
        /// For dev.azure.com-style URLs we use the path arg to get the Azure DevOps organization name.
        /// We ensure the presence of the path arg by setting credential.useHttpPath = true at install time.
        ///
        /// The result of this workaround is that we are now unable to determine if the user wanted to store
        /// credentials with the full path or not for dev.azure.com-style URLs.
        ///
        /// Rather than always assume we're storing credentials against the full path, and therefore resulting
        /// in an personal access token being created per remote URL/repository, we never store against
        /// the full path and always store with the organization URL "dev.azure.com/org".
        ///
        /// For visualstudio.com-style URLs we know the AzDevOps organization name from the host arg, and
        /// don't set the useHttpPath option. This means if we get the full path for a vs.com-style URL
        /// we can store against the full remote path (the intended design).
        ///
        /// Users that need to clone a repository from Azure Repos against the full path therefore must
        /// use the vs.com-style remote URL and not the dev.azure.com one.
        /// </remarks>
        private static string GetServiceName(Uri remoteUri)
        {
            // dev.azure.com
            if (UriHelpers.IsDevAzureComHost(remoteUri.Host))
            {
                // We can never store the new dev.azure.com-style URLs against the full path because
                // we have forced the useHttpPath option to true to in order to retrieve the AzDevOps
                // organization name from Git.
                return UriHelpers.CreateOrganizationUri(remoteUri, out _).AbsoluteUri.TrimEnd('/');
            }

            // *.visualstudio.com
            if (UriHelpers.IsVisualStudioComHost(remoteUri.Host))
            {
                // If we're given the full path for an older *.visualstudio.com-style URL then we should
                // respect that in the service name.
                return remoteUri.WithoutUserInfo().AbsoluteUri.TrimEnd('/');
            }

            throw new InvalidOperationException("Host is not Azure DevOps.");
        }

        private static string GetAccountNameForCredentialQuery(GitRequest request)
        {
            if (!request.TryGetHostAndPort(out string hostName, out _))
            {
                throw new InvalidOperationException("Failed to parse host name and/or port");
            }

            // dev.azure.com
            if (UriHelpers.IsDevAzureComHost(hostName))
            {
                // We ignore the given username for dev.azure.com-style URLs because AzDevOps recommends
                // adding the organization name as the user in the remote URL (resulting in URLs like
                // https://org@dev.azure.com/org/foo/_git/bar) and we don't know if the given username
                // is an actual username, or the org name.
                // Use `null` as the account name so we match all possible credentials (regardless of
                // the account).
                return null;
            }

            // *.visualstudio.com
            if (UriHelpers.IsVisualStudioComHost(hostName))
            {
                // If we're given a username for the vs.com-style URLs we can and should respect any
                // specified username in the remote URL/request arguments.
                return request.UserName;
            }

            throw new InvalidOperationException("Host is not Azure DevOps.");
        }

        /// <summary>
        /// Check if Azure DevOps Personal Access Tokens should be used or not.
        /// </summary>
        /// <returns>True if Personal Access Tokens should be used, false otherwise.</returns>
        internal bool UsePersonalAccessTokens()
        {
            // Default to using OAuth tokens
            const bool defaultValue = false;

            if (_context.Settings.TryGetSetting(
                AzureDevOpsConstants.EnvironmentVariables.CredentialType,
                KnownGitCfg.Credential.SectionName,
                AzureDevOpsConstants.GitConfiguration.Credential.CredentialType,
                out string valueStr))
            {
                _context.Trace.WriteLine($"Azure Repos credential type override set to '{valueStr}'");

                switch (valueStr.ToLowerInvariant())
                {
                    case AzureDevOpsConstants.PatCredentialType:
                        return true;

                    case AzureDevOpsConstants.OAuthCredentialType:
                        return false;

                    default:
                        _context.Console.WriteWarning(
                            $"unknown Azure Repos credential type '{valueStr}' - using OAuth");
                        return defaultValue;
                }
            }

            return defaultValue;
        }

        private bool UseServicePrincipal(out ServicePrincipalIdentity sp)
        {
            if (!_context.Settings.TryGetSetting(
                    AzureDevOpsConstants.EnvironmentVariables.ServicePrincipalId,
                    Constants.GitConfiguration.Credential.SectionName,
                    AzureDevOpsConstants.GitConfiguration.Credential.ServicePrincipal,
                    out string spStr) || string.IsNullOrWhiteSpace(spStr))
            {
                sp = null;
                return false;
            }

            string[] split = spStr.Split(new[] { '/' }, count: 2);

            if (split.Length < 1 || string.IsNullOrWhiteSpace(split[0]))
            {
                _context.Console.WriteError("unable to use configured service principal - missing tenant ID in configuration");
                sp = null;
                return false;
            }

            if (split.Length < 2 || string.IsNullOrWhiteSpace(split[1]))
            {
                _context.Console.WriteError("unable to use configured service principal - missing client ID in configuration");
                sp = null;
                return false;
            }

            string tenantId = split[0];
            string clientId = split[1];

            sp = new ServicePrincipalIdentity
            {
                Id = clientId,
                TenantId = tenantId,
            };

            bool hasClientSecret = _context.Settings.TryGetSetting(
                AzureDevOpsConstants.EnvironmentVariables.ServicePrincipalSecret,
                Constants.GitConfiguration.Credential.SectionName,
                AzureDevOpsConstants.GitConfiguration.Credential.ServicePrincipalSecret,
                out string clientSecret);

            bool hasCertThumbprint = _context.Settings.TryGetSetting(
                AzureDevOpsConstants.EnvironmentVariables.ServicePrincipalCertificateThumbprint,
                Constants.GitConfiguration.Credential.SectionName,
                AzureDevOpsConstants.GitConfiguration.Credential.ServicePrincipalCertificateThumbprint,
                out string certThumbprint);

            if (hasCertThumbprint && hasClientSecret)
            {
                _context.Console.WriteWarning("both service principal client secret and certificate thumbprint are configured - using certificate");
            }

            if (hasCertThumbprint)
            {
                sp.SendX5C = _context.Settings.TryGetSetting(
                    AzureDevOpsConstants.EnvironmentVariables.ServicePrincipalCertificateSendX5C,
                    Constants.GitConfiguration.Credential.SectionName,
                    AzureDevOpsConstants.GitConfiguration.Credential.ServicePrincipalCertificateSendX5C,
                    out string certHasX5CStr) && certHasX5CStr.ToBooleanyOrDefault(false);

                X509Certificate2 cert = X509Utils.GetCertificateByThumbprint(certThumbprint);
                if (cert is null)
                {
                    _context.Console.WriteError($"unable to find certificate with thumbprint '{certThumbprint}' for service principal");
                    return false;
                }

                sp.Certificate = cert;
            }
            else if (hasClientSecret)
            {
                sp.ClientSecret = clientSecret;
            }

            return true;
        }

        private bool UseManagedIdentity(out ManagedIdentity mid)
        {
            if (!_context.Settings.TryGetSetting(
                    AzureDevOpsConstants.EnvironmentVariables.ManagedIdentity,
                    KnownGitCfg.Credential.SectionName,
                    AzureDevOpsConstants.GitConfiguration.Credential.ManagedIdentity,
                    out string miStr) ||
                string.IsNullOrWhiteSpace(miStr))
            {
                mid = null;
                return false;
            }

            mid = ManagedIdentity.Create(miStr);
            return true;
        }

        private bool UseWorkloadFederation(out WorkloadFederationOptions fedOpts)
        {
            if (!_context.Settings.TryGetSetting(
                    AzureDevOpsConstants.EnvironmentVariables.WorkloadFederation,
                    Constants.GitConfiguration.Credential.SectionName,
                    AzureDevOpsConstants.GitConfiguration.Credential.WorkloadFederation,
                    out string wifStr))
            {
                fedOpts = null;
                return false;
            }

            WorkloadFederationScenario scenario;
            switch (wifStr.ToLowerInvariant())
            {
                case "generic":
                    scenario = WorkloadFederationScenario.Generic;
                    break;

                case "mi":
                case "managedidentity":
                    scenario = WorkloadFederationScenario.ManagedIdentity;
                    break;

                case "github":
                case "githubactions":
                    scenario = WorkloadFederationScenario.GitHubActions;
                    break;

                default: // Unknown scenario value
                    fedOpts = null;
                    return false;
            }

            bool hasClientId = _context.Settings.TryGetSetting(
                AzureDevOpsConstants.EnvironmentVariables.WorkloadFederationClientId,
                Constants.GitConfiguration.Credential.SectionName,
                AzureDevOpsConstants.GitConfiguration.Credential.WorkloadFederationClientId,
                out string clientId);

            bool hasTenantId = _context.Settings.TryGetSetting(
                AzureDevOpsConstants.EnvironmentVariables.WorkloadFederationTenantId,
                Constants.GitConfiguration.Credential.SectionName,
                AzureDevOpsConstants.GitConfiguration.Credential.WorkloadFederationTenantId,
                out string tenantId);

            if (!hasClientId || !hasTenantId)
            {
                _context.Console.WriteError("both client ID and tenant ID are required for workload federation");
                fedOpts = null;
                return false;
            }

            // Audience is optional - the default is "api://AzureADTokenExchange"
            if (!_context.Settings.TryGetSetting(
                    AzureDevOpsConstants.EnvironmentVariables.WorkloadFederationAudience,
                    Constants.GitConfiguration.Credential.SectionName,
                    AzureDevOpsConstants.GitConfiguration.Credential.WorkloadFederationAudience,
                    out string audience) || string.IsNullOrWhiteSpace(audience))
            {
                audience = WorkloadFederationOptions.DefaultAudience;
            }

            fedOpts = new WorkloadFederationOptions
            {
                Scenario = scenario,
                ClientId = clientId,
                TenantId = tenantId,
                Audience = audience
            };

            switch (scenario)
            {
                case WorkloadFederationScenario.Generic:
                    if (!_context.Settings.TryGetSetting(
                            AzureDevOpsConstants.EnvironmentVariables.WorkloadFederationAssertion,
                            Constants.GitConfiguration.Credential.SectionName,
                            AzureDevOpsConstants.GitConfiguration.Credential.WorkloadFederationAssertion,
                            out string assertion) || string.IsNullOrWhiteSpace(assertion))
                    {
                        _context.Console.WriteError("assertion is required for the generic workload federation scenario");
                        fedOpts = null;
                        return false;
                    }

                    // Check if this value points to a file containing the actual assertion (file://<path>)
                    if (Uri.TryCreate(assertion, UriKind.Absolute, out Uri assertionUri)
                        && StringComparer.OrdinalIgnoreCase.Equals(assertionUri.Scheme, "file"))
                    {
                        string filePath = assertionUri.LocalPath;
                        if (!_context.FileSystem.FileExists(filePath))
                        {
                            _context.Console.WriteError($"assertion file not found: {filePath}");
                            fedOpts = null;
                            return false;
                        }

                        _context.Trace.WriteLine($"Reading workload federation assertion from file '{filePath}'...");
                        assertion = _context.FileSystem.ReadAllText(filePath).Trim();
                        if (string.IsNullOrWhiteSpace(assertion))
                        {
                            _context.Console.WriteError($"assertion file is empty: {filePath}");
                            fedOpts = null;
                            return false;
                        }
                    }

                    fedOpts.GenericClientAssertion = assertion;
                    break;

                case WorkloadFederationScenario.ManagedIdentity:
                    if (!_context.Settings.TryGetSetting(
                            AzureDevOpsConstants.EnvironmentVariables.WorkloadFederationManagedIdentity,
                            Constants.GitConfiguration.Credential.SectionName,
                            AzureDevOpsConstants.GitConfiguration.Credential.WorkloadFederationManagedIdentity,
                            out string managedIdentity) || string.IsNullOrWhiteSpace(managedIdentity))
                    {
                        _context.Console.WriteError("managed identity is required for the managed identity workload federation scenario");
                        fedOpts = null;
                        return false;
                    }

                    fedOpts.ManagedIdentityId = managedIdentity;
                    break;

                case WorkloadFederationScenario.GitHubActions:
                    if (!_context.Environment.Variables.TryGetValue(
                            Constants.EnvironmentVariables.GitHubActionsTokenRequestUrl, out string tokenRequestUrl)
                        || !Uri.TryCreate(tokenRequestUrl, UriKind.Absolute, out Uri tokenRequestUri))
                    {
                        _context.Console.WriteError(
                            "unable to get valid token request URL from environment variable for the GitHub Actions workload federation scenario");
                        fedOpts = null;
                        return false;
                    }

                    if (!_context.Environment.Variables.TryGetValue(
                            Constants.EnvironmentVariables.GitHubActionsTokenRequestToken, out string tokenRequestToken)
                        || string.IsNullOrWhiteSpace(tokenRequestToken))
                    {
                        _context.Console.WriteError(
                            "unable to get valid token request token from environment variable for the GitHub Actions workload federation scenario");
                        fedOpts = null;
                        return false;
                    }

                    fedOpts.GitHubTokenRequestUrl = tokenRequestUri;
                    fedOpts.GitHubTokenRequestToken = tokenRequestToken;
                    break;
            }

            return true;
        }

        #endregion

        #region IConfigurationComponent

        string IConfigurableComponent.Name => "Azure Repos provider";

        public Task ConfigureAsync(ConfigurationTarget target)
        {
            string useHttpPathKey = $"{KnownGitCfg.Credential.SectionName}.https://dev.azure.com.{KnownGitCfg.Credential.UseHttpPath}";

            GitConfigurationLevel configurationLevel = target == ConfigurationTarget.System
                ? GitConfigurationLevel.System
                : GitConfigurationLevel.Global;

            IGitConfiguration targetConfig = _context.Git.GetConfiguration();

            if (targetConfig.TryGet(useHttpPathKey, false, out string currentValue) && currentValue.IsTruthy())
            {
                _context.Trace.WriteLine("Git configuration 'credential.useHttpPath' is already set to 'true' for https://dev.azure.com.");
            }
            else
            {
                _context.Trace.WriteLine("Setting Git configuration 'credential.useHttpPath' to 'true' for https://dev.azure.com...");
                targetConfig.Set(configurationLevel, useHttpPathKey, "true");
            }

            return Task.CompletedTask;
        }

        public Task UnconfigureAsync(ConfigurationTarget target)
        {
            string helperKey = $"{Constants.GitConfiguration.Credential.SectionName}.{Constants.GitConfiguration.Credential.Helper}";
            string useHttpPathKey = $"{KnownGitCfg.Credential.SectionName}.https://dev.azure.com.{KnownGitCfg.Credential.UseHttpPath}";

            _context.Trace.WriteLine("Clearing Git configuration 'credential.useHttpPath' for https://dev.azure.com...");

            GitConfigurationLevel configurationLevel = target == ConfigurationTarget.System
                ? GitConfigurationLevel.System
                : GitConfigurationLevel.Global;

            IGitConfiguration targetConfig = _context.Git.GetConfiguration();

            // On Windows, if there is a "manager" or "manager-core" entry remaining in the system config then we must
            // not clear the useHttpPath option otherwise this would break the bundled version of GCM in Git for Windows.
            if (!PlatformUtils.IsWindows() || target != ConfigurationTarget.System ||
                targetConfig.GetAll(helperKey).All(x => !string.Equals(x, "manager") && !string.Equals(x, "manager-core")))
            {
                targetConfig.Unset(configurationLevel, useHttpPathKey);
            }

            return Task.CompletedTask;
        }

        #endregion

        #region ICommandProvider

        ProviderCommand ICommandProvider.CreateCommand()
        {
            //
            // clear-cache
            //
            var clearCacheCmd = new Command("clear-cache", "Clear the Azure authority cache");
            clearCacheCmd.SetAction(ClearCacheCmd);

            //
            // list <organization> [--show-remotes] [--verbose]
            //
            var listCmd = new Command("list", "List all user account bindings");
            var orgFilterArg = new Argument<string>("organization")
            {
                Arity = ArgumentArity.ZeroOrOne,
                Description = "(optional) Filter results by Azure DevOps organization name"
            };
            var remoteOpt = new Option<bool>("--show-remotes")
            {
                Description = "Also show Azure DevOps remote user bindings for the current repository"
            };
            var verboseOpt = new Option<bool>("--verbose", "-v")
            {
                Description = "Verbose output - show remote URLs"
            };
            listCmd.Add(orgFilterArg);
            listCmd.Add(remoteOpt);
            listCmd.Add(verboseOpt);
            listCmd.SetAction(pr => ListCmd(pr, orgFilterArg, remoteOpt, verboseOpt));

            //
            // bind <organization> <username> [--local]
            //
            var bindCmd = new Command("bind", "Bind a user account to an Azure DevOps organization");
            var orgArg = new Argument<string>("organization")
            {
                Arity = ArgumentArity.ExactlyOne,
                Description = "Azure DevOps organization name"
            };
            var userNameArg = new Argument<string>("username")
            {
                Arity = ArgumentArity.ExactlyOne,
                Description = "Username or email (e.g.: alice@example.com)"
            };
            var localOpt = new Option<bool>("--local")
            {
                Description = "Target the local repository Git configuration"
            };
            bindCmd.Add(orgArg);
            bindCmd.Add(userNameArg);
            bindCmd.Add(localOpt);
            bindCmd.SetAction(pr => BindCmd(pr, orgArg, userNameArg, localOpt));

            //
            // unbind <organization> [--local]
            //
            var unbindCmd = new Command("unbind")
            {
                Description = "Remove user account binding for an Azure DevOps organization",
            };
            unbindCmd.Add(orgArg);
            unbindCmd.Add(localOpt);
            unbindCmd.SetAction(pr => UnbindCmd(pr, orgArg, localOpt));

            var rootCmd = new ProviderCommand(this);
            rootCmd.Add(listCmd);
            rootCmd.Add(bindCmd);
            rootCmd.Add(unbindCmd);
            rootCmd.Add(clearCacheCmd);
            return rootCmd;
        }

        private int ClearCacheCmd(ParseResult pr)
        {
            _authorityCache.Clear();
            _context.Console.WriteLine("Authority cache cleared");
            return 0;
        }

        private class RemoteBinding
        {
            public string Remote { get; set; }
            public bool IsPush { get; set; }
            public Uri Uri { get; set; }
        }

        private void ListCmd(ParseResult pr, Argument<string> orgArg, Option<bool> showRemotesOpt, Option<bool> verboseOpt)
        {
            string organization = pr.GetValue(orgArg);
            bool showRemotes = pr.GetValue(showRemotesOpt);
            bool verbose = pr.GetValue(verboseOpt);

            // Get all organization bindings from the user manager
            IList<AzureReposBinding> bindings = _bindingManager.GetBindings(organization).ToList();
            IDictionary<string, IEnumerable<AzureReposBinding>> orgBindingMap =
                bindings.GroupBy(x => x.Organization).ToDictionary();

            // If we are asked to also show remotes we build the remote binding map
            var orgRemotesMap = new Dictionary<string, ICollection<RemoteBinding>>();
            if (showRemotes)
            {
                if (!_context.Git.IsInsideRepository())
                {
                    _context.Console.WriteWarning("not inside a git repository (--show-remotes has no effect)");
                }

                static bool IsAzureDevOpsHttpRemote(string url, out Uri uri)
                {
                    return Uri.TryCreate(url, UriKind.Absolute, out uri) &&
                           (StringComparer.OrdinalIgnoreCase.Equals(Uri.UriSchemeHttp, uri.Scheme) ||
                            StringComparer.OrdinalIgnoreCase.Equals(Uri.UriSchemeHttps, uri.Scheme)) &&
                           UriHelpers.IsAzureDevOpsHost(uri.Host);
                }

                foreach (GitRemote remote in _context.Git.GetRemotes())
                {
                    if (IsAzureDevOpsHttpRemote(remote.FetchUrl, out Uri fetchUri))
                    {
                        string fetchOrg = UriHelpers.GetOrganizationName(fetchUri);
                        var binding = new RemoteBinding {IsPush = false, Remote = remote.Name, Uri = fetchUri};
                        orgRemotesMap.Append(fetchOrg, binding);
                    }

                    if (IsAzureDevOpsHttpRemote(remote.PushUrl, out Uri pushUri))
                    {
                        string pushOrg = UriHelpers.GetOrganizationName(pushUri);
                        var binding = new RemoteBinding {IsPush = true, Remote = remote.Name, Uri = pushUri};
                        orgRemotesMap.Append(pushOrg, binding);
                    }
                }
            }

            bool isFiltered = !string.IsNullOrWhiteSpace(organization);
            string indent = isFiltered ? string.Empty : "  ";

            // Get the set of all organization names (organization names are not case sensitive)
            ISet<string> orgNames = new HashSet<string>(orgBindingMap.Keys, StringComparer.OrdinalIgnoreCase);
            orgNames.UnionWith(orgRemotesMap.Keys);

            var icmp = StringComparer.OrdinalIgnoreCase;

            foreach (string orgName in orgNames)
            {
                if (!isFiltered)
                {
                    _context.Console.WriteLine($"{orgName}:");
                }

                // Print organization bindings
                foreach (AzureReposBinding binding in orgBindingMap.GetValues(orgName))
                {
                    if (binding.GlobalUserName != null)
                    {
                        _context.Console.WriteLine($"{indent}(global) -> {binding.GlobalUserName}");
                    }

                    if (binding.LocalUserName != null)
                    {
                        string value = string.IsNullOrEmpty(binding.LocalUserName)
                            ? "(no inherit)"
                            : binding.LocalUserName;
                        _context.Console.WriteLine($"{indent}(local)  -> {value}");
                    }
                }

                // Print remote bindings
                IEnumerable<IGrouping<string, RemoteBinding>> remoteBindingMap =
                    orgRemotesMap.GetValues(orgName).GroupBy(x => x.Remote);

                foreach (var remoteBinding in remoteBindingMap)
                {
                    _context.Console.WriteLine($"{indent}{remoteBinding.Key}:");
                    foreach (RemoteBinding binding in remoteBinding)
                    {
                        // User names in dev.azure.com URLs cannot always be used as *actual user names*
                        // because of the unfortunate decision to use this field to get the Azure DevOps
                        // organization name to be sent by Git to credential helpers.
                        //
                        // We show dev.azure.com URLs as "inherit", if there is a username that matches
                        // the organization name.
                        if (!binding.Uri.TryGetUserInfo(out string userName, out _) ||
                            UriHelpers.IsDevAzureComHost(binding.Uri.Host) && icmp.Equals(userName, orgName))
                        {
                            userName = "(inherit)";
                        }

                        string url = null;
                        if (verbose)
                        {
                            url = $"{binding.Uri.WithoutUserInfo()} ";
                        }

                        _context.Console.WriteLine(binding.IsPush
                            ? $"{indent}  {url}(push)  -> {userName}"
                            : $"{indent}  {url}(fetch) -> {userName}");
                    }
                }
            }
        }

        private Task<int> BindCmd(ParseResult pr, Argument<string> orgArg, Argument<string> userNameArg, Option<bool> localOpt)
        {
            string organization = pr.GetRequiredValue(orgArg);
            string userName = pr.GetRequiredValue(userNameArg);
            bool local = pr.GetValue(localOpt);

            if (local && !_context.Git.IsInsideRepository())
            {
                _context.Console.WriteError("not inside a git repository (cannot use --local)");
                return Task.FromResult(-1);
            }

            _bindingManager.Bind(organization, userName, local);
            return Task.FromResult(0);
        }

        private Task<int> UnbindCmd(ParseResult pr, Argument<string> orgArg, Option<bool> localOpt)
        {
            string organization = pr.GetRequiredValue(orgArg);
            bool local = pr.GetValue(localOpt);

            if (local && !_context.Git.IsInsideRepository())
            {
                _context.Console.WriteError("not inside a git repository (cannot use --local)");
                return Task.FromResult(-1);
            }

            _bindingManager.Unbind(organization, local);
            return Task.FromResult(0);
        }

        #endregion
    }
}
