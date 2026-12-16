using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;
using GitCredentialManager.UI.ViewModels;

namespace GitCredentialManager.UI.Commands
{
    public abstract class CredentialsCommand : HelperCommand
    {
        private readonly Option<string> _titleOpt;
        private readonly Option<string> _resourceOpt;
        private readonly Option<string> _userNameOpt;
        private readonly Option<bool> _noLogoOpt;

        protected CredentialsCommand(ICommandContext context)
            : base(context, "basic", "Show basic authentication prompt.")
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

            _userNameOpt = new Option<string>("--username")
            {
                Description = "User name (optional)."
            };
            Add(_userNameOpt);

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
            string userName = pr.GetValue(_userNameOpt);
            bool noLogo = pr.GetValue(_noLogoOpt);

            var viewModel = new CredentialsViewModel();

            if (!string.IsNullOrWhiteSpace(title))
            {
                viewModel.Title = title;
            }

            viewModel.Description = !string.IsNullOrWhiteSpace(resource)
                ? $"Enter your credentials for '{resource}'"
                : "Enter your credentials";

            if (!string.IsNullOrWhiteSpace(userName))
            {
                viewModel.UserName = userName;
            }

            viewModel.ShowProductHeader = !noLogo;

            await ShowAsync(viewModel, CancellationToken.None);

            if (!viewModel.WindowResult)
            {
                throw new Exception("User cancelled dialog.");
            }

            WriteResult(
                new Dictionary<string, string>
                {
                    ["username"] = viewModel.UserName,
                    ["password"] = viewModel.Password
                }
            );
            return 0;
        }

        protected abstract Task ShowAsync(CredentialsViewModel viewModel, CancellationToken ct);
    }
}
