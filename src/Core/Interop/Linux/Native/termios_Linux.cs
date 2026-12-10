using System.Runtime.InteropServices;

namespace GitCredentialManager.Interop.Linux.Native
{
    public static class Termios_Linux
    {
        [DllImport("libc", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int tcgetattr(int fd, out termios_Linux termios);

        [DllImport("libc", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int tcsetattr(int fd, SetActionFlags optActions, ref termios_Linux termios);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct termios_Linux
    {
        // Linux has an array of 32 elements
        private const int NCCS = 32;

        // Linux uses unsigned 32-bit sized flags
        public InputFlags c_iflag;
        public OutputFlags c_oflag;
        public ControlFlags c_cflag;
        public LocalFlags c_lflag;
        public byte c_line;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = NCCS)]
        public byte[] c_cc;
        public uint c_ispeed;
        public uint c_ospeed;
    }
}
