using System.Threading.Tasks;
using GitCredentialManager.Commands;
using GitCredentialManager.Tests.Objects;
using Moq;
using Xunit;

namespace GitCredentialManager.Tests.Commands
{
    public class UnconfigureCommandTests
    {
        [Fact]
        public async Task UnconfigureCommand_ExecuteAsync_User_InvokesConfigurationServiceUnconfigureUser()
        {
            var configService = new Mock<IConfigurationService>();
            configService.Setup(x => x.UnconfigureAsync(It.IsAny<ConfigurationTarget>()))
                .Returns(Task.CompletedTask)
                .Verifiable();

            var context = new TestCommandContext();
            var command = new UnconfigureCommand(context, configService.Object);

            int result = await command.Parse([]).InvokeAsync();

            configService.Verify(x => x.UnconfigureAsync(ConfigurationTarget.User), Times.Once);

            Assert.Equal(0, result);
        }

        [Fact]
        public async Task UnconfigureCommand_ExecuteAsync_System_InvokesConfigurationServiceUnconfigureSystem()
        {
            var configService = new Mock<IConfigurationService>();
            configService.Setup(x => x.UnconfigureAsync(It.IsAny<ConfigurationTarget>()))
                .Returns(Task.CompletedTask)
                .Verifiable();

            var context = new TestCommandContext();
            var command = new UnconfigureCommand(context, configService.Object);

            int result = await command.Parse(["--system"]).InvokeAsync();

            configService.Verify(x => x.UnconfigureAsync(ConfigurationTarget.System), Times.Once);

            Assert.Equal(0, result);
        }
    }
}
