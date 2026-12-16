using System;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;
using GitHub.UI.ViewModels;
using GitCredentialManager;
using GitCredentialManager.UI;

namespace GitHub.UI.Commands
{
    public abstract class DeviceCodeCommand : HelperCommand
    {
        private readonly Option<string> _codeOpt;
        private readonly Option<string> _urlOpt;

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

            SetAction(ExecuteAsync);
        }

        private async Task<int> ExecuteAsync(ParseResult pr)
        {
            string code = pr.GetValue(_codeOpt);
            string url = pr.GetValue(_urlOpt);

            var viewModel = new DeviceCodeViewModel(Context.SessionManager)
            {
                UserCode = code,
                VerificationUrl = url,
            };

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
