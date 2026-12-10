using System.Runtime.InteropServices;
using GitCredentialManager.Interop.Linux.Native;
using Xunit;

namespace GitCredentialManager.Tests.Interop.Linux;

public class LinuxTermiosTests
{
    [Fact]
    public void LinuxTermios_UsesLinuxLayoutAndLocalFlags()
    {
        Assert.Equal(16, Marshal.OffsetOf<termios_Linux>(nameof(termios_Linux.c_line)).ToInt32());
        Assert.Equal(17, Marshal.OffsetOf<termios_Linux>(nameof(termios_Linux.c_cc)).ToInt32());
        Assert.Equal(52, Marshal.OffsetOf<termios_Linux>(nameof(termios_Linux.c_ispeed)).ToInt32());
        Assert.Equal(56, Marshal.OffsetOf<termios_Linux>(nameof(termios_Linux.c_ospeed)).ToInt32());
        Assert.Equal(60, Marshal.SizeOf<termios_Linux>());

        Assert.Equal(0x01u, (uint)LocalFlags.ISIG);
        Assert.Equal(0x02u, (uint)LocalFlags.ICANON);
        Assert.Equal(0x08u, (uint)LocalFlags.ECHO);
    }
}
