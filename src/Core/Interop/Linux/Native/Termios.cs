using System;
using System.Runtime.InteropServices;

namespace GitCredentialManager.Interop.Linux.Native
{
    public static class Termios
    {
        [DllImport("libc", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int tcgetattr(int fd, out TermiosAttributes termios);

        [DllImport("libc", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int tcsetattr(int fd, SetActionFlags optActions, ref TermiosAttributes termios);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TermiosAttributes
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

    // Generic Linux UAPI termios flags (termbits.h includes termbits-common.h):
    // https://github.com/torvalds/linux/blob/44e0b165b6c078b84767da4ba06ffa27af562c96/include/uapi/asm-generic/termbits.h
    public enum SetActionFlags
    {
        TCSANOW = 0,
        TCSADRAIN = 1,
        TCSAFLUSH = 2,
    }

    [Flags]
    public enum InputFlags : uint
    {
        IGNBRK  = 0x00000001,
        BRKINT  = 0x00000002,
        IGNPAR  = 0x00000004,
        PARMRK  = 0x00000008,
        INPCK   = 0x00000010,
        ISTRIP  = 0x00000020,
        INLCR   = 0x00000040,
        IGNCR   = 0x00000080,
        ICRNL   = 0x00000100,
        IUCLC   = 0x00000200,
        IXON    = 0x00000400,
        IXANY   = 0x00000800,
        IXOFF   = 0x00001000,
        IMAXBEL = 0x00002000,
        IUTF8   = 0x00004000,
    }

    [Flags]
    public enum OutputFlags : uint
    {
        OPOST  = 0x00000001,
        OLCUC  = 0x00000002,
        ONLCR  = 0x00000004,
        OCRNL  = 0x00000008,
        ONOCR  = 0x00000010,
        ONLRET = 0x00000020,
        OFILL  = 0x00000040,
        OFDEL  = 0x00000080,
        NLDLY  = 0x00000100,
        CRDLY  = 0x00000600,
        TABDLY = 0x00001800,
        BSDLY  = 0x00002000,
        VTDLY  = 0x00004000,
        FFDLY  = 0x00008000,
    }

    [Flags]
    public enum ControlFlags : uint
    {
        CSIZE   = 0x00000030,
        CS5     = 0x00000000,
        CS6     = 0x00000010,
        CS7     = 0x00000020,
        CS8     = 0x00000030,
        CSTOPB  = 0x00000040,
        CREAD   = 0x00000080,
        PARENB  = 0x00000100,
        PARODD  = 0x00000200,
        HUPCL   = 0x00000400,
        CLOCAL  = 0x00000800,
        CRTSCTS = 0x80000000,
    }

    [Flags]
    public enum LocalFlags : uint
    {
        ISIG    = 0x00000001,
        ICANON  = 0x00000002,
        XCASE   = 0x00000004,
        ECHO    = 0x00000008,
        ECHOE   = 0x00000010,
        ECHOK   = 0x00000020,
        ECHONL  = 0x00000040,
        NOFLSH  = 0x00000080,
        TOSTOP  = 0x00000100,
        ECHOCTL = 0x00000200,
        ECHOPRT = 0x00000400,
        ECHOKE  = 0x00000800,
        FLUSHO  = 0x00001000,
        PENDIN  = 0x00004000,
        IEXTEN  = 0x00008000,
        EXTPROC = 0x00010000,
    }
}
