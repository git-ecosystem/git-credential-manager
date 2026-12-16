using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;
using Atlassian.Bitbucket.UI.ViewModels;
using GitCredentialManager;
using GitCredentialManager.UI;

namespace Atlassian.Bitbucket.UI.Commands
{
    public abstract class CredentialsCommand : HelperCommand
    {
        private readonly Option<Uri> _urlOpt;
        private readonly Option<string> _userNameOpt;
        private readonly Option<bool> _oauthOpt;
        private readonly Option<bool> _basicOpt;

        protected CredentialsCommand(ICommandContext context)
            : base(context, "prompt", "Show authentication prompt.")
        {
            _urlOpt = new Option<Uri>("--url")
            {
                Description = "Bitbucket Server or Data Center URL"
            };
            Add(_urlOpt);

            _userNameOpt = new Option<string>("--username")
            {
                Description = "Username or email."
            };
            Add(_userNameOpt);

            _oauthOpt = new Option<bool>("--show-oauth")
            {
                Description = "Show OAuth option."
            };
            Add(_oauthOpt);

            _basicOpt = new Option<bool>("--show-basic")
            {
                Description = "Show username/password option."
            };
            Add(_basicOpt);

            SetAction(ExecuteAsync);
        }

        private async Task<int> ExecuteAsync(ParseResult pr)
        {
            Uri url = pr.GetValue(_urlOpt);
            string userName = pr.GetValue(_userNameOpt);
            bool showOAuth = pr.GetValue(_oauthOpt);
            bool showBasic = pr.GetValue(_basicOpt);

            var viewModel = new CredentialsViewModel(Context.SessionManager)
            {
                Url = url,
                UserName = userName,
                ShowOAuth = showOAuth,
                ShowBasic = showBasic
            };

            await ShowAsync(viewModel, CancellationToken.None);

            if (!viewModel.WindowResult || viewModel.SelectedMode == AuthenticationModes.None)
            {
                throw new Exception("User cancelled dialog.");
            }

            switch (viewModel.SelectedMode)
            {
                case AuthenticationModes.OAuth:
                    WriteResult(new Dictionary<string, string>
                    {
                        ["mode"] = "oauth"
                    });
                    break;

                case AuthenticationModes.Basic:
                    WriteResult(new Dictionary<string, string>
                    {
                        ["mode"] = "basic",
                        ["username"] = viewModel.UserName,
                        ["password"] = viewModel.Password,
                    });
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(AuthenticationModes),
                        "Unknown authentication mode", viewModel.SelectedMode.ToString());
            }

            return 0;
        }

        protected abstract Task ShowAsync(CredentialsViewModel viewModel, CancellationToken ct);
    }
}
