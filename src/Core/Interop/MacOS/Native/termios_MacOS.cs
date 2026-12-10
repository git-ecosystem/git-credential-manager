using System.Runtime.InteropServices;

namespace GitCredentialManager.Interop.MacOS.Native
{
    public static class Termios_MacOS
    {
        [DllImport("libc", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int tcgetattr(int fd, out termios_MacOS termios);

        [DllImport("libc", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int tcsetattr(int fd, SetActionFlags optActions, ref termios_MacOS termios);
    }

    // See Termios.cs for the Darwin header defining this layout.
    [StructLayout(LayoutKind.Sequential)]
    public struct termios_MacOS
    {
        // macOS has an array of 20 elements
        private const int NCCS = 20;

        // macOS uses unsigned 64-bit sized flags
        public InputFlags c_iflag;
        public OutputFlags c_oflag;
        public ControlFlags c_cflag;
        public LocalFlags c_lflag;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = NCCS)]
        public byte[] c_cc;
        public ulong c_ispeed;
        public ulong c_ospeed;
    }
}
