using System.Collections.Generic;
using System.Threading.Tasks;
using GitCredentialManager.Commands;
using GitCredentialManager.Tests.Objects;
using Moq;
using Xunit;

namespace GitCredentialManager.Tests.Commands
{
    public class StoreCommandTests
    {[Fact]
        public async Task StoreCommand_ExecuteAsync_CallsHostProvider()
        {
            const string testUserName = "john.doe";
            const string testPassword = "letmein123"; // [SuppressMessage("Microsoft.Security", "CS001:SecretInline", Justification="Fake credential")]
            var stdin = $"protocol=http\nhost=example.com\nusername={testUserName}\npassword={testPassword}\n\n";
            var expectedInput = new GitRequest(new Dictionary<string, string>
            {
                ["protocol"] = "http",
                ["host"]     = "example.com",
                ["username"] = testUserName,
                ["password"] = testPassword
            });

            var providerMock = new Mock<IHostProvider>();
            providerMock.Setup(x => x.StoreCredentialAsync(It.IsAny<GitRequest>()))
                        .Returns(Task.CompletedTask);
            var providerRegistry = new TestHostProviderRegistry {Provider = providerMock.Object};
            var context = new TestCommandContext
            {
                Streams = {In = stdin}
            };

            var command = new StoreCommand(context, providerRegistry);

            int result = await command.Parse([]).InvokeAsync();

            providerMock.Verify(
                x => x.StoreCredentialAsync(It.Is<GitRequest>(y => AreRequestsEquivalent(expectedInput, y))),
                Times.Once);

            Assert.Equal(0, result);
        }

        bool AreRequestsEquivalent(GitRequest a, GitRequest b)
        {
            return a.Protocol == b.Protocol &&
                   a.Host     == b.Host &&
                   a.Path     == b.Path &&
                   a.UserName == b.UserName &&
                   a.Password == b.Password;
        }
    }
}
