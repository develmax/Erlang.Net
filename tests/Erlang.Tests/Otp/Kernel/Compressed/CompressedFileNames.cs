namespace Erlang.Tests;

internal static class CompressedFileNames
{
    internal const string Module = "raw_file_io_compressed";
    internal const string FileApi = "file";
    internal const string Raw = "raw_file_io";
    internal const string List = "raw_file_io_list";
    internal const string Runtime = "erlang";
    internal const string Sys = "sys";
    internal const string Machine = "gen_statem";
    internal const string PrimBuffer = "prim_buffer";
    internal const string Lists = "lists";
    internal const string Error = "error";
    internal const string ExceptionTag = "exception";
    internal const string Normal = "normal";
    internal const string File = "compressed-\u03a9-\u4e2d.gz";
    internal const string Root = "compressed-file-";
    internal const string Descriptor = "file_descriptor";
    internal const string Owner = "owner";
    internal const string BufferKey = "buffer";
    internal const string Secret = "secret";
    internal const string Token = "token";
    internal const string Monitor = "monitor";
    internal const string True = "true";
    internal const string False = "false";
    internal const string Alive = "is_process_alive";
    internal const string Process = "process";
    internal const string ModuleInfo = "module_info";
    internal const string Ok = "ok";
    internal const string ListKind = "list";
    internal const string RawKind = "raw";
    internal const string Open = "open";
    internal const string ReadFile = "read_file";
    internal const string ReadInfo = "read_info";
    internal const string FileInfo = "read_file_info";
    internal const string Delete = "delete";
    internal const string Visible = "visible";
    internal const string Indirect = "ipread";
    internal const string IndirectCall = "ipread_s32bu_p32bu";
    internal const string Internal = "internal";
    internal const string Resource = "internal_get_nif_resource";
    internal const string SendFile = "sendfile";
    internal const string Undefined = "undefined";
    internal const string Init = "init";
    internal const string Opening = "opening";
    internal const string Opened = "opened";
    internal const string Delayed = "delayed_write";
    internal const string Callback = "callback_mode";
    internal const string Other = "other";
    internal const string Info = "info";
    internal const string OpenMessage = "$open";
    internal const string CallTag = "call";
    internal const string Cast = "cast";
    internal const string Close = "close";
    internal const string Tag = "tag";
    internal const string From = "from";
    internal const string Size = "size";
    internal const string Terminate = "terminate";
    internal const string Deflate = "raw_file_io_deflate";
    internal const string Inflate = "raw_file_io_inflate";
    internal const string Zlib = "zlib";
    internal const string Zstd = "zstd";
    internal const string Format = "compressed";
    internal const string FirstMember = "compressed_one";
    internal const string Seed = "seed";
    internal const string Unpack = "unpack";
    internal const string WaitBytes = "await_gzip";
    internal const string Gunzip = "gunzip";
    internal const string DataError = "data_error";
    internal const string WriteFile = "write_file";
    internal const string Failure = "OTP compressed file mismatch";
    internal const string Fixture = "compressed_file_contract.etf";
    internal const string Digest = "79BFEB09201494CA180AAAB79666ED3A66F941B19E033AD7A8AE0E5169378D75";
    internal const int Groups = 22;
    internal const int Operations = 366;
    internal const int Signatures = 30;
    internal const int Attempts = 200;
    internal const int Interval = 10;
    internal const int PlatformIndex = 9;
    internal const byte Windows = 10;
    internal const byte Unix = 3;
    internal const byte First = 31;
    internal const byte Second = 139;
    internal static readonly Dictionary<string, string[]> Dependencies = new()
    {
        [Module] = [Runtime, Machine, Lists, Deflate, Inflate],
        [Deflate] = [Runtime, Raw, Zlib],
        [Inflate] = [Runtime, Raw, PrimBuffer, Zlib]
    };
    internal static readonly Dictionary<string, string> Images = new()
    {
        [Module] = "FF938617127F683B6E30F995AA9A80B01E68563012C4C0904F50736F065C84ED",
        [Deflate] = "4E37255C5B4F4176CB5400EA1182DDD29B149D5D76BC254E976D73C09FC1E753",
        [Inflate] = "84F43BFEAA0999C0B2FDB15B9CD1A2DF9608F877D40F8164C51618BF3F5DC455"
    };
}
