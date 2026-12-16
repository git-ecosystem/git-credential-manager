using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Linq;
using System.Threading.Tasks;
using GitCredentialManager;
using GitCredentialManager.Commands;
using GitCredentialManager.Tty;
using Spectre.Console;

namespace GitHub;

public partial class GitHubHostProvider : ICommandProvider
{
    public ProviderCommand CreateCommand()
    {
        var rootCmd = new ProviderCommand(this);

        var urlOpt = new Option<Uri>("--url")
        {
            Description = "URL of the GitHub instance to target, otherwise use GitHub.com"
        };

        //
        // list [--url <url>]
        //
        var listCmd = new Command("list", "List all known GitHub accounts.");
        listCmd.Add(urlOpt);
        listCmd.SetAction(pr => ListAccounts(pr, urlOpt));

        //
        // login [--url <url>] [--username <username>] [--device | --browser/--web | --pat/--token <token>]
        //
        var loginCmd = new Command("login", "Add a GitHub account.");
        var userNameOpt = new Option<string>("--username")
        {
            Description = "User name to authenticate with"
        };
        var deviceOpt = new Option<bool>("--device")
        {
            Description = "Use device flow to authenticate"
        };
        var browserOpt = new Option<bool>("--web", "--browser")
        {
            Description = "Use a web browser to authenticate"
        };
        var tokenOpt = new Option<string>("--pat", "--token")
        {
            Description = "Use personal access token to authenticate"
        };
        var forceOpt = new Option<bool>("--force")
        {
            Description = "Force re-authentication even if a credential already exists for the account"
        };
        loginCmd.Add(urlOpt);
        loginCmd.Add(userNameOpt);
        loginCmd.AddOptionSet(OptionArity.ZeroOrOne, deviceOpt, browserOpt, tokenOpt);
        loginCmd.Add(forceOpt);
        loginCmd.SetAction(pr => AddAccountAsync(pr, urlOpt, userNameOpt, deviceOpt, browserOpt, tokenOpt, forceOpt));

        //
        // logout <account> [--url <url>]
        //
        var logoutCmd = new Command("logout", "Remove a GitHub account.");
        var accountArg = new Argument<string>("account")
        {
            Arity = ArgumentArity.ExactlyOne,
            Description = "Account to remove"
        };
        logoutCmd.Add(accountArg);
        logoutCmd.Add(urlOpt);
        logoutCmd.SetAction(pr => RemoveAccount(pr, accountArg, urlOpt));

        rootCmd.Add(listCmd);
        rootCmd.Add(loginCmd);
        rootCmd.Add(logoutCmd);

        return rootCmd;
    }

    private void ListAccounts(ParseResult pr, Option<Uri> urlOpt)
    {
        Uri url = pr.GetValue(urlOpt);
        string service = url is null || IsGitHubDotCom(url)
            ? $"https://{GitHubConstants.GitHubBaseUrlHost}"
            : GetServiceName(url);

        IList<string> accounts = _context.CredentialStore.GetAccounts(service);

        foreach (string account in accounts)
        {
            _context.Console.WriteLine(account);
        }
    }

    private async Task<int> AddAccountAsync(ParseResult pr, Option<Uri> urlOpt, Option<string> userNameOpt, Option<bool> deviceOpt, Option<bool> browserOpt, Option<string> tokenOpt, Option<bool> forceOpt)
    {
        Uri url = pr.GetValue(urlOpt);
        string userName = pr.GetValue(userNameOpt);
        bool device = pr.GetValue(deviceOpt);
        bool browser = pr.GetValue(browserOpt);
        string token = pr.GetValue(tokenOpt);
        bool force = pr.GetValue(forceOpt);

        // Default to GitHub.com
        url ??= new Uri($"https://{GitHubConstants.GitHubBaseUrlHost}");

        // Prefer the username specified on the command-line
        userName ??= url.GetUserName();

        string service = GetServiceName(url);

        // If we've already got a credential for this account then we can skip the login flow
        // (so long as the user isn't explicitly forcing a re-authentication).
        if (!string.IsNullOrWhiteSpace(userName) && !force)
        {
            IList<string> existingAccounts = _context.CredentialStore.GetAccounts(service);
            if (existingAccounts.Any(x => StringComparer.OrdinalIgnoreCase.Equals(x, userName)))
            {
                string prettyUrl = url.AbsoluteUri.TrimEnd('/');
                _context.Console.WriteLine(
                    $"Account '{userName}' already has credentials for {prettyUrl}; use --force to re-authenticate"
                );
                return 0;
            }
        }

        ICredential credential;
        if (token is not null)
        {
            // Resolve the GitHub user handle if the user didn't supply one
            if (string.IsNullOrEmpty(userName))
            {
                GitHubUserInfo userInfo = await _gitHubApi.GetUserInfoAsync(url, token);
                userName = userInfo.Login;
            }

            credential = new GitCredential(userName, token);
        }
        else if (device || browser)
        {
            credential = await GenerateOAuthCredentialAsync(url, loginHint: userName, useBrowser: browser);
        }
        else
        {
            credential = await GenerateCredentialAsync(url, userName);
        }

        _context.CredentialStore.AddOrUpdate(service, credential.Account, credential.Password);

        return 0;
    }

    private Task<int> RemoveAccount(ParseResult pr, Argument<string> accountArg, Option<Uri> urlOpt)
    {
        string account = pr.GetRequiredValue(accountArg);
        Uri url = pr.GetValue(urlOpt);

        string service = url is null || IsGitHubDotCom(url)
            ? $"https://{GitHubConstants.GitHubBaseUrlHost}"
            : GetServiceName(url);

        bool result = _context.CredentialStore.Remove(service, account);

        if (!result)
        {
            _context.Console.WriteWarning($"no such account '{account}' found.");
            return Task.FromResult(-1);
        }

        return Task.FromResult(0);
    }
}
