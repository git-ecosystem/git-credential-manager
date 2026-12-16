using System;
using System.IO;
using System.Threading.Tasks;
using GitCredentialManager.Commands;
using Moq;
using Xunit;

namespace GitCredentialManager.Tests.Commands
{
    public class GitCommandBaseTests
    {
        [Fact]
        public async Task GitCommandBase_ExecuteAsync_CallsExecuteInternalAsyncWithCorrectArgs()
        {
            var mockContext = new Mock<ICommandContext>();
            var mockStreams = new Mock<IStandardStreams>();
            var mockProvider = new Mock<IHostProvider>();
            var mockHostRegistry = new Mock<IHostProviderRegistry>();

            mockHostRegistry.Setup(x => x.GetProviderAsync(It.IsAny<GitRequest>()))
                .ReturnsAsync(mockProvider.Object)
                .Verifiable();

            mockProvider.Setup(x => x.IsSupported(It.IsAny<GitRequest>()))
                .Returns(true);

            string standardIn = "protocol=test\nhost=example.com\npath=a/b/c\n\n";
            TextReader standardInReader = new StringReader(standardIn);

            mockStreams.Setup(x => x.In).Returns(standardInReader);
            mockContext.Setup(x => x.Streams).Returns(mockStreams.Object);
            mockContext.Setup(x => x.Trace).Returns(Mock.Of<ITrace>());
            mockContext.Setup(x => x.Settings).Returns(Mock.Of<ISettings>());

            GitCommandBase testCommand = new TestCommand(mockContext.Object, mockHostRegistry.Object)
            {
                VerifyExecuteInternalAsync = (request, provider) =>
                {
                    Assert.Same(mockProvider.Object, provider);
                    Assert.Equal("test", request.Protocol);
                    Assert.Equal("example.com", request.Host);
                    Assert.Equal("a/b/c", request.Path);
                    return 0;
                }
            };

            int result = await testCommand.Parse([]).InvokeAsync();
            Assert.Equal(0, result);
        }

        [Fact]
        public async Task GitCommandBase_ExecuteAsync_ConfiguresSettingsRemoteUri()
        {
            var mockContext = new Mock<ICommandContext>();
            var mockStreams = new Mock<IStandardStreams>();
            var mockProvider = new Mock<IHostProvider>();
            var mockSettings = new Mock<ISettings>();
            var mockHostRegistry = new Mock<IHostProviderRegistry>();

            mockHostRegistry.Setup(x => x.GetProviderAsync(It.IsAny<GitRequest>()))
                .ReturnsAsync(mockProvider.Object);

            string standardIn = "protocol=test\nhost=example.com\npath=a/b/c\n\n";
            TextReader standardInReader = new StringReader(standardIn);

            var remoteUri = new Uri("test://example.com/a/b/c");

            mockSettings.SetupProperty(x => x.RemoteUri);

            mockStreams.Setup(x => x.In).Returns(standardInReader);
            mockContext.Setup(x => x.Streams).Returns(mockStreams.Object);
            mockContext.Setup(x => x.Trace).Returns(Mock.Of<ITrace>());
            mockContext.Setup(x => x.Settings).Returns(mockSettings.Object);

            GitCommandBase testCommand = new TestCommand(mockContext.Object, mockHostRegistry.Object);

            int result = await testCommand.Parse([]).InvokeAsync();

            Assert.Equal(remoteUri, mockSettings.Object.RemoteUri);
            Assert.Equal(0, result);
        }

        private class TestCommand : GitCommandBase
        {
            public TestCommand(ICommandContext context, IHostProviderRegistry hostProviderRegistry)
                : base(context, "test", null, hostProviderRegistry)
            {
            }

            protected override Task<int> ExecuteInternalAsync(GitRequest request, IHostProvider provider)
            {
                int result = VerifyExecuteInternalAsync?.Invoke(request, provider) ?? 0;
                return Task.FromResult(result);
            }

            public Func<GitRequest, IHostProvider, int> VerifyExecuteInternalAsync { get; set; }
        }
    }
}
