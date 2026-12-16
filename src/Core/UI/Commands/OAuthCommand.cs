using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;
using GitCredentialManager.Authentication;
using GitCredentialManager.UI.ViewModels;

namespace GitCredentialManager.UI.Commands
{
    public abstract class OAuthCommand : HelperCommand
    {
        private readonly Option<string> _titleOpt;
        private readonly Option<string> _resourceOpt;
        private readonly Option<bool> _browserOpt;
        private readonly Option<bool> _deviceCodeOpt;
        private readonly Option<bool> _noLogoOpt;

        protected OAuthCommand(ICommandContext context)
            : base(context, "oauth", "Show OAuth authentication prompt.")
        {
            _titleOpt = new Option<string>("--title")
            {
                Description = "Window title (optional)."
            };
            Add(_titleOpt);

            _resourceOpt = new Option<string>("--resource")
            {
                Description = "Resource name or URL (optional)."
            };
            Add(_resourceOpt);

            _browserOpt = new Option<bool>("--browser")
            {
                Description = "Show browser authentication option."
            };
            Add(_browserOpt);

            _deviceCodeOpt = new Option<bool>("--device-code")
            {
                Description = "Show device code authentication option."
            };
            Add(_deviceCodeOpt);

            _noLogoOpt = new Option<bool>("--no-logo")
            {
                Description = "Hide the Git Credential Manager logo and logotype."
            };
            Add(_noLogoOpt);

            SetAction(ExecuteAsync);
        }

        private async Task<int> ExecuteAsync(ParseResult pr)
        {
            string title = pr.GetValue(_titleOpt);
            string resource = pr.GetValue(_resourceOpt);
            bool browser = pr.GetValue(_browserOpt);
            bool deviceCode = pr.GetValue(_deviceCodeOpt);
            bool noLogo = pr.GetValue(_noLogoOpt);

            var viewModel = new OAuthViewModel();

            if (!string.IsNullOrWhiteSpace(title))
            {
                viewModel.Title = title;
            }

            viewModel.Description = !string.IsNullOrWhiteSpace(resource)
                ? $"Sign in to '{resource}'"
                : "Select a sign-in option";

            viewModel.ShowBrowserLogin = browser;
            viewModel.ShowDeviceCodeLogin = deviceCode;
            viewModel.ShowProductHeader = !noLogo;

            await ShowAsync(viewModel, CancellationToken.None);

            if (!viewModel.WindowResult)
            {
                throw new Exception("User cancelled dialog.");
            }

            var result = new Dictionary<string, string>();
            switch (viewModel.SelectedMode)
            {
                case OAuthAuthenticationModes.Browser:
                    result["mode"] = "browser";
                    break;

                case OAuthAuthenticationModes.DeviceCode:
                    result["mode"] = "devicecode";
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }

            WriteResult(result);
            return 0;
        }

        protected abstract Task ShowAsync(OAuthViewModel viewModel, CancellationToken ct);
    }
}
