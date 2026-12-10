using System.Runtime.InteropServices;
using GitCredentialManager.Interop.MacOS.Native;
using Xunit;

namespace GitCredentialManager.Tests.Interop.MacOS;

public class MacOSTermiosTests
{
    [Fact]
    public void MacOSTermios_UsesDarwinLayout()
    {
        Assert.Equal(0, Marshal.OffsetOf<termios_MacOS>(nameof(termios_MacOS.c_iflag)).ToInt32());
        Assert.Equal(8, Marshal.OffsetOf<termios_MacOS>(nameof(termios_MacOS.c_oflag)).ToInt32());
        Assert.Equal(16, Marshal.OffsetOf<termios_MacOS>(nameof(termios_MacOS.c_cflag)).ToInt32());
        Assert.Equal(24, Marshal.OffsetOf<termios_MacOS>(nameof(termios_MacOS.c_lflag)).ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<termios_MacOS>(nameof(termios_MacOS.c_cc)).ToInt32());
        Assert.Equal(56, Marshal.OffsetOf<termios_MacOS>(nameof(termios_MacOS.c_ispeed)).ToInt32());
        Assert.Equal(64, Marshal.OffsetOf<termios_MacOS>(nameof(termios_MacOS.c_ospeed)).ToInt32());
        Assert.Equal(72, Marshal.SizeOf<termios_MacOS>());
    }
}
