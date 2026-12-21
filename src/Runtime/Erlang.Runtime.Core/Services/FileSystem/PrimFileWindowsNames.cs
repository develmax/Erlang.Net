namespace Erlang;

internal static class PrimFileWindowsNames
{
    internal const uint RegularMode = 0x8000;
    internal const uint DirectoryMode = 0x4000;
    internal const uint OwnerExecute = 0x40;
    internal const uint OwnerWrite = 0x80;
    internal const uint OwnerRead = 0x100;
    internal const uint OwnerMask = OwnerRead | OwnerWrite | OwnerExecute;

    internal const int FileInfoArity = 14;
    internal const int NativeWordBits = sizeof(uint) * 8;
    internal const int PermissionGroupBits = 3;

    internal const int ReparseTagProbeBytes = 24;

    internal const string Kernel = "kernel32.dll";
    internal const string Runtime = "ucrtbase.dll";
    internal const string FullPath = "GetFullPathNameW";
    internal const string Create = "CreateFileW";
    internal const string Attributes = "GetFileAttributesW";
    internal const string Information = "GetFileInformationByHandle";
    internal const string Read = "ReadFile";
    internal const string First = "FindFirstFileW";
    internal const string Next = "FindNextFileW";
    internal const string CloseSearch = "FindClose";
    internal const string FinalPath = "GetFinalPathNameByHandleW";
    internal const string DeviceControl = "DeviceIoControl";
    internal const string WorkingDirectory = "_wgetdcwd";
    internal const string LongPrefix = "\\\\?\\";
    internal const string DevicePrefix = "\\\\.\\";
    internal const string LongUncPrefix = "\\\\?\\UNC\\";
    internal const string UncPrefix = "\\\\";
    internal const string SearchSuffix = "\\*";
    internal const string Dot = ".";
    internal const string DotDot = "..";
    internal const string Executable = ".exe";
    internal const string Command = ".cmd";
    internal const string Batch = ".bat";
    internal const string Com = ".com";
    internal const string Ok = "ok";
    internal const string Error = "error";
    internal const string FileInfo = "file_info";
    internal const string Directory = "directory";
    internal const string Regular = "regular";
    internal const string Symlink = "symlink";
    internal const string ReadWrite = "read_write";
    internal const string ReadOnly = "read";
    internal const string Invalid = "einval";
    internal const string Missing = "enoent";
    internal const string NoMemory = "enomem";
    internal const string Denied = "eacces";
    internal const string IsDirectory = "eisdir";
    internal const string UnsupportedPlatform = "prim_file native subset410 is Windows-only";
    internal const uint InvalidAttributes = uint.MaxValue;
    internal const uint DirectoryAttribute = 0x10;
    internal const uint ReadOnlyAttribute = 1;
    internal const uint ReparseAttribute = 0x400;
    internal const uint GenericRead = 0x80000000;
    internal const uint ShareAll = 7;
    internal const uint OpenExisting = 3;
    internal const uint Normal = 0x80;
    internal const uint BackupSemantics = 0x02000000;
    internal const uint OpenReparse = 0x00200000;
    internal const uint GetReparsePoint = 0x000900A8;
    internal const uint NameSurrogate = 0x20000000;
    internal const int MoreData = 234;
    internal const int BadNetPath = 53;
    internal const int MaxPath = 260;
    internal const int UnknownReadBuffer = 16 << 10;
    internal const long EpochDifference = 11644473600;
    internal const ulong TicksPerSecond = 10000000;
    internal const long MinimumTime = -2145916800;
    internal const long MaximumTime = 253402300799;
}
