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
    public abstract class TwoFactorCommand : HelperCommand
    {
        private readonly Option<bool> _smsOpt;

        protected TwoFactorCommand(ICommandContext context)
            : base(context, "2fa", "Show two-factor prompt.")
        {
            _smsOpt = new Option<bool>("--sms")
            {
                Description = "Two-factor code was sent via SMS."
            };
            Add(_smsOpt);

            SetAction(ExecuteAsync);
        }

        private async Task<int> ExecuteAsync(ParseResult pr)
        {
            bool sms = pr.GetValue(_smsOpt);
            var viewModel = new TwoFactorViewModel(Context.SessionManager, Context.ProcessManager)
            {
                IsSms = sms
            };

            await ShowAsync(viewModel, CancellationToken.None);

            if (!viewModel.WindowResult)
            {
                throw new Exception("User cancelled dialog.");
            }

            WriteResult(new Dictionary<string, string>
            {
                ["code"] = viewModel.Code
            });

            return 0;
        }

        protected abstract Task ShowAsync(TwoFactorViewModel viewModel, CancellationToken ct);
    }
}
