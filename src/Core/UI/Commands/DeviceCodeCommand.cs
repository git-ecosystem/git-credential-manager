using System;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;
using GitCredentialManager.UI.ViewModels;

namespace GitCredentialManager.UI.Commands
{
    public abstract class DeviceCodeCommand : HelperCommand
    {
        private readonly Option<string> _codeOpt;
        private readonly Option<string> _urlOpt;
        private readonly Option<bool> _noLogoOpt;

        protected DeviceCodeCommand(ICommandContext context)
            : base(context, "device", "Show device code prompt.")
        {
            _codeOpt = new Option<string>("--code")
            {
                Description = "User code."
            };
            Add(_codeOpt);

            _urlOpt = new Option<string>("--url")
            {
                Description = "Verification URL."
            };
            Add(_urlOpt);

            _noLogoOpt = new Option<bool>("--no-logo")
            {
                Description = "Hide the Git Credential Manager logo and logotype."
            };
            Add(_noLogoOpt);

            SetAction(ExecuteAsync);
        }

        private async Task<int> ExecuteAsync(ParseResult pr)
        {
            string code = pr.GetValue(_codeOpt);
            string url = pr.GetValue(_urlOpt);
            bool noLogo = pr.GetValue(_noLogoOpt);

            var viewModel = new DeviceCodeViewModel(Context.SessionManager)
            {
                UserCode = code,
                VerificationUrl = url,
            };

            viewModel.ShowProductHeader = !noLogo;

            await ShowAsync(viewModel, CancellationToken.None);

            if (!viewModel.WindowResult)
            {
                throw new Exception("User cancelled dialog.");
            }

            return 0;
        }

        protected abstract Task ShowAsync(DeviceCodeViewModel viewModel, CancellationToken ct);
    }
}
