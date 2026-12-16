using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;
using GitCredentialManager.UI.ViewModels;

namespace GitCredentialManager.UI.Commands;

public abstract class DefaultAccountCommand : HelperCommand
{
    private readonly Option<string> _titleOpt;
    private readonly Option<string> _userNameOpt;
    private readonly Option<bool> _noLogoOpt;

    protected DefaultAccountCommand(ICommandContext context)
        : base(context, "default-account", "Show prompt to confirm use of the default OS account.")
    {
        _titleOpt = new Option<string>("--title")
        {
            Description = "Window title (optional)."
        };
        Add(_titleOpt);

        _userNameOpt = new Option<string>("--username")
        {
            Required = true,
            Description = "User name to display."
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
        string userName = pr.GetValue(_userNameOpt);
        bool noLogo = pr.GetValue(_noLogoOpt);

        var viewModel = new DefaultAccountViewModel(Context.SessionManager)
        {
            Title = !string.IsNullOrWhiteSpace(title)
                ? title
                : "Git Credential Manager",
            UserName = userName,
            ShowProductHeader = !noLogo
        };

        await ShowAsync(viewModel, CancellationToken.None);

        if (!viewModel.WindowResult)
        {
            throw new Exception("User cancelled dialog.");
        }

        WriteResult(
            new Dictionary<string, string>
            {
                ["use_default_account"] = viewModel.UseDefaultAccount ? "1" : "0"
            }
        );

        return 0;
    }

    protected abstract Task ShowAsync(DefaultAccountViewModel viewModel, CancellationToken ct);
}
