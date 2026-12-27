namespace Erlang;

internal static class LocalFileNames
{
    internal const string Raw = "raw_file_io";
    internal const string List = "raw_file_io_list";
    internal const string Ram = "ram_file";
    internal const string Delayed = "raw_file_io_delayed";
    internal const string Compressed = "raw_file_io_compressed";
    internal const string Deflate = "raw_file_io_deflate";
    internal const string Inflate = "raw_file_io_inflate";
    internal const string Layer = "open_layer";
    internal const string Server = "file_io_server";
    internal const string Start = "start";
    internal const string StartLink = "start_link";
    internal const string Module = PrimFileEncodingNames.ModuleName;
    internal const string Buffer = PrimBufferBuiltinNames.Module;
    internal const string Descriptor = "file_descriptor";
    internal const string Handle = "handle";
    internal const string Owner = "owner";
    internal const string Cache = "r_buffer";
    internal const string AheadSize = "r_ahead_size";
    internal const string ReadAhead = "read_ahead";
    internal const string NotOwner = "not_on_controlling_process";
    internal const string ReadFile = "read_file";
    internal const string WriteFile = "write_file";
    internal const string Delete = "delete";
    internal const string Rename = "rename";
    internal const string DelDir = "del_dir";
    internal const string Open = "open";
    internal const string Close = "close";
    internal const string Read = "read";
    internal const string Write = "write";
    internal const string ReadLine = "read_line";
    internal const string ReadInfo = "read_handle_info";
    internal const string WriteInfo = "write_file_info";
    internal const string Pread = "pread";
    internal const string Pwrite = "pwrite";
    internal const string Seek = "position";
    internal const string Sync = "sync";
    internal const string DataSync = "datasync";
    internal const string Truncate = "truncate";
    internal const string Advise = "advise";
    internal const string Allocate = "allocate";
    internal const string Indirect = "ipread_s32bu_p32bu";
    internal const string Copy = "copy";
    internal const string CopyOpened = "copy_opened";
    internal const string Wipe = "wipe";
    internal const string ReadVector = "read_iovec";
    internal const string Binary = "binary";
    internal const string Directory = "directory";
    internal const string IoRequest = "request";
    internal const string Ok = CommonAtomNames.Ok;
    internal const string Error = CommonAtomNames.Error;
    internal const string Bad = ErlangErrorReasons.BadArgument;
    internal const string Invalid = PrimFileWindowsNames.Invalid;
    internal const string Denied = PrimFileWindowsNames.Denied;
    internal const string Unsupported = PrimFileWindowsErrors.Unsupported;
    internal const string Eof = PrimFileBuiltinNames.EndOfFile;
    internal const string BadDescriptor = PrimFileWindowsErrors.BadDescriptor;
    internal const string MissingSupport = "Local files require StartLocalFileServer, managed prim_file, prim_buffer, file_io_server, raw_file_io, raw_file_io_list and file and io protocols";
    internal const string NeedLocalWrites = "AllowLocalFileWrites requires StartLocalFileServer";
    internal const string UnsupportedDirectory = "Managed file:open/2 does not support directory handles on this platform";
    internal const string UnsupportedLayer = "Select an implementation of the requested compressed or delayed-write layer";
    internal const string UnsupportedAdvice = "The selected local file provider does not implement allocation or advice on this operating system";
    internal const string UnsupportedIo = "The local io:request/2 selection requires a local file device and an explicit character request";
    internal const int DefaultAhead = 64 << 10;
    internal const int LineBlock = 256;
    internal const int HeapBinary = 64;
    internal const int CopyLimit = 512;
    internal static readonly (string Name, int Arity)[] Operations =
    [
        (Close, 1), (Sync, 1), (DataSync, 1), (Truncate, 1), (Advise, 4), (Allocate, 3),
        (Seek, 2), (Write, 2), (Pwrite, 2), (Pwrite, 3), (ReadLine, 1), (Read, 2),
        (Pread, 2), (Pread, 3), (ReadInfo, 2), (Indirect, 3)
    ];
    internal static readonly (string Name, int Arity)[] Paths =
    [
        (ReadFile, 1), (WriteFile, 2), (WriteFile, 3), (Delete, 1), (DelDir, 1), (Rename, 2),
        (WriteInfo, 2), (WriteInfo, 3)
    ];
}
