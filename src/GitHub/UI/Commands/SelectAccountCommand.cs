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
    public abstract class SelectAccountCommand : HelperCommand
    {
        private readonly Option<string> _urlOpt;
        private readonly Option<bool> _noHelpOpt;

        protected SelectAccountCommand(ICommandContext context)
            : base(context, "select-account", "Show account selection prompt. Accounts are read line-by-line from standard input.")
        {
            _urlOpt = new Option<string>("--enterprise-url")
            {
                Description = "Enterprise URL."
            };
            Add(_urlOpt);

            _noHelpOpt = new Option<bool>("--no-help")
            {
                Description = "Hide the help link."
            };
            Add(_noHelpOpt);

            SetAction(ExecuteAsync);
        }

        private async Task<int> ExecuteAsync(ParseResult pr)
        {
            string enterpriseUrl = pr.GetValue(_urlOpt);
            bool noHelp = pr.GetValue(_noHelpOpt);

            // Read accounts from standard input
            IList<string> accounts = ReadAccounts();

            var viewModel = new SelectAccountViewModel(Context.SessionManager, accounts)
            {
                EnterpriseUrl = enterpriseUrl,
                ShowHelpLink = !noHelp
            };

            await ShowAsync(viewModel, CancellationToken.None);

            if (!viewModel.WindowResult)
            {
                throw new Exception("User cancelled dialog.");
            }

            WriteResult(new Dictionary<string, string>
            {
                ["account"] = viewModel.SelectedAccount?.UserName
            });

            return 0;
        }

        private IList<string> ReadAccounts()
        {
            var accounts = new List<string>();

            string line;
            while (!string.IsNullOrWhiteSpace(line = Context.Streams.In.ReadLine()))
            {
                accounts.Add(line.Trim());
            }

            return accounts;
        }

        protected abstract Task ShowAsync(SelectAccountViewModel viewModel, CancellationToken ct);
    }
}
