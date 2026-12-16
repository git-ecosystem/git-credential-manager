using System.CommandLine;
using System.Threading.Tasks;

namespace GitCredentialManager.Commands
{
    public abstract class ConfigurationCommandBase : Command
    {
        private readonly Option<bool> _systemOpt;

        protected ConfigurationCommandBase(ICommandContext context, string name, string description, IConfigurationService configurationService)
            : base(name, description)
        {
            EnsureArgument.NotNull(context, nameof(context));
            EnsureArgument.NotNull(configurationService, nameof(configurationService));

            Context = context;
            ConfigurationService = configurationService;

            _systemOpt = new Option<bool>("--system")
            {
                Description = "Modify the system-wide Git configuration instead of the current user"
            };
            Add(_systemOpt);

            SetAction(ExecuteAsync);
        }

        protected ICommandContext Context { get; }

        protected IConfigurationService ConfigurationService { get; }

        private async Task ExecuteAsync(ParseResult pr)
        {
            bool system = pr.GetValue(_systemOpt);
            var target = system
                ? ConfigurationTarget.System
                : ConfigurationTarget.User;

            using var _ = Trace2.StartRegion("cfg_cmd", "run");
            Trace2.WriteData("cfg_cmd", "name", Name);
            Trace2.WriteData("cfg_cmd", "target", target.ToString());

            await ExecuteInternalAsync(target);
        }

        protected abstract Task ExecuteInternalAsync(ConfigurationTarget target);
    }

    public class ConfigureCommand : ConfigurationCommandBase
    {
        public ConfigureCommand(ICommandContext context, IConfigurationService configurationService)
            : base(context, "configure", "Configure Git Credential Manager as the Git credential helper", configurationService) { }

        protected override Task ExecuteInternalAsync(ConfigurationTarget target)
        {
            return ConfigurationService.ConfigureAsync(target);
        }
    }

    public class UnconfigureCommand : ConfigurationCommandBase
    {
        public UnconfigureCommand(ICommandContext context, IConfigurationService configurationService)
            : base(context, "unconfigure", "Unconfigure Git Credential Manager as the Git credential helper", configurationService) { }

        protected override Task ExecuteInternalAsync(ConfigurationTarget target)
        {
            return ConfigurationService.UnconfigureAsync(target);
        }
    }
}
