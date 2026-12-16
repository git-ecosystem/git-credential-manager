using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Threading.Tasks;

namespace GitCredentialManager.UI
{
    public class HelperApplication : ApplicationBase
    {
        private readonly IList<Command> _commands = new List<Command>();

        public HelperApplication(ICommandContext context) : base(context)
        {
        }

        protected override async Task<int> RunInternalAsync(string[] args)
        {
            var rootCommand = new RootCommand();

            foreach (Command command in _commands)
            {
                rootCommand.Add(command);
            }

            ParseResult pr = rootCommand.Parse(args);

            try
            {
                return await pr.InvokeAsync(
                    new InvocationConfiguration
                    {
                        // Use our own exception handler
                        EnableDefaultExceptionHandler = false,
                        // TODO: pass the cancellation token through command invocations
                        ProcessTerminationTimeout = null
                    }
                );
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        public void RegisterCommand(Command command)
        {
            _commands.Add(command);
        }

        private int HandleException(Exception ex)
        {
            if (ex is AggregateException aex)
            {
                aex.Handle(WriteException);
            }
            else
            {
                WriteException(ex);
            }

            return -1;
        }

        private bool WriteException(Exception ex)
        {
            Trace2.WriteError(ex);

            Context.Streams.Out.WriteDictionary(new Dictionary<string, string>
            {
                ["error"] = ex.Message
            });

            return true;
        }
    }
}
