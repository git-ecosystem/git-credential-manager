using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;
using GitHub.UI.ViewModels;
using GitCredentialManager;
using GitCredentialManager.UI;

namespace GitHub.UI.Commands
{
    public abstract class CredentialsCommand : HelperCommand
    {
        private readonly Option<string> _urlOpt;
        private readonly Option<string> _userNameOpt;
        private readonly Option<bool> _basicOpt;
        private readonly Option<bool> _browserOpt;
        private readonly Option<bool> _deviceOpt;
        private readonly Option<bool> _patOpt;
        private readonly Option<bool> _allOpt;

        protected CredentialsCommand(ICommandContext context)
            : base(context, "prompt", "Show authentication prompt.")
        {
            _urlOpt = new Option<string>("--enterprise-url")
            {
                Description = "GitHub Enterprise URL."
            };
            Add(_urlOpt);

            _userNameOpt = new Option<string>("--username")
            {
                Description = "Username or email."
            };
            Add(_userNameOpt);

            _basicOpt = new Option<bool>("--basic")
            {
                Description = "Enable username/password (basic) authentication."
            };
            Add(_basicOpt);

            _browserOpt = new Option<bool>("--browser")
            {
                Description = "Enable browser-based OAuth authentication."
            };
            Add(_browserOpt);

            _deviceOpt = new Option<bool>("--device")
            {
                Description = "Enable device code OAuth authentication."
            };
            Add(_deviceOpt);

            _patOpt = new Option<bool>("--pat")
            {
                Description = "Enable personal access token authentication."
            };
            Add(_patOpt);

            _allOpt = new Option<bool>("--all")
            {
                Description = "Enable all available authentication options."
            };
            Add(_allOpt);

            SetAction(ExecuteAsync);
        }

        private async Task<int> ExecuteAsync(ParseResult pr)
        {
            string enterpriseUrl = pr.GetValue(_urlOpt);
            string userName = pr.GetValue(_userNameOpt);
            bool basic = pr.GetValue(_basicOpt);
            bool browser = pr.GetValue(_browserOpt);
            bool device = pr.GetValue(_deviceOpt);
            bool pat = pr.GetValue(_patOpt);
            bool all = pr.GetValue(_allOpt);

            var viewModel = new CredentialsViewModel(Context.SessionManager, Context.ProcessManager)
            {
                ShowBrowserLogin = all || browser,
                ShowDeviceLogin  = all || device,
                ShowTokenLogin   = all || pat,
                ShowBasicLogin   = all || basic,
            };

            if (!GitHubHostProvider.IsGitHubDotCom(enterpriseUrl))
            {
                viewModel.EnterpriseUrl = enterpriseUrl;
            }

            if (!string.IsNullOrWhiteSpace(userName))
            {
                viewModel.UserName = userName;
            }

            await ShowAsync(viewModel, CancellationToken.None);

            if (!viewModel.WindowResult)
            {
                throw new Exception("User cancelled dialog.");
            }

            var result = new Dictionary<string, string>();

            switch (viewModel.SelectedMode)
            {
                case AuthenticationModes.Basic:
                    result["mode"] = "basic";
                    result["username"] = viewModel.UserName;
                    result["password"] = viewModel.Password;
                    break;

                case AuthenticationModes.Browser:
                    result["mode"] = "browser";
                    break;

                case AuthenticationModes.Device:
                    result["mode"] = "device";
                    break;

                case AuthenticationModes.Pat:
                    result["mode"] = "pat";
                    result["pat"] = viewModel.Token;
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }

            WriteResult(result);
            return 0;
        }

        protected abstract Task ShowAsync(CredentialsViewModel viewModel, CancellationToken ct);
    }
}
