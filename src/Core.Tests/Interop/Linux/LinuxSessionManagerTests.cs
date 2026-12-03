using System;
using System.Collections.Generic;
using GitCredentialManager.Interop.Linux;
using GitCredentialManager.Tests.Objects;
using Xunit;

namespace GitCredentialManager.Tests.Interop.Linux;

public class LinuxSessionManagerTests
{
    [LinuxFact]
    public void LinuxSessionManager_IsWebBrowserAvailable_VSCodeCodespaces_ReturnsTrue()
    {
        var fs = new TestFileSystem();
        var env = CreateVSCodeRemoteEnvironment(fs);
        env.Variables["CODESPACE_NAME"] = "octocat-literate-space-parakeet-mld5";

        var sessionManager = new LinuxSessionManager(new NullTrace(), env, fs);

        Assert.True(sessionManager.IsWebBrowserAvailable);
    }

    [LinuxFact]
    public void LinuxSessionManager_IsWebBrowserAvailable_VSCodeRemoteTunnel_ReturnsFalse()
    {
        var fs = new TestFileSystem();
        var env = CreateVSCodeRemoteEnvironment(fs);

        var sessionManager = new LinuxSessionManager(new NullTrace(), env, fs);

        Assert.False(sessionManager.IsWebBrowserAvailable);
    }

    private static TestEnvironment CreateVSCodeRemoteEnvironment(TestFileSystem fs)
    {
        fs.Files = new Dictionary<string, byte[]>
        {
            ["/usr/bin/xdg-open"] = Array.Empty<byte>(),
        };

        return new TestEnvironment(fs)
        {
            Variables =
            {
                ["PATH"] = "/usr/bin",
                ["VSCODE_IPC_HOOK_CLI"] = "/tmp/vscode-ipc.sock",
                ["BROWSER"] = "/vscode/bin/helpers/browser.sh",
            }
        };
    }
}
