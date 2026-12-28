internal static class SelectionNames
{
    internal const string Ordinary = "ordinary";
    internal const string Scan = "local-file-scan";
    internal const string Archive = "archive-text";
    internal const string Service = "disk-service";
    internal const string SafeKernel = "kernel-safe";
    internal const string Language = "language-writer";
    internal const string PosixMessages = "erl_posix_msg";
    internal const string ErrorLogger = "error_logger";
    internal const string Filters = "logger_filters";
    internal const string FileServer = "file_io_server";
    internal const string File = "file";
    internal const string PrimFile = "prim_file";
    internal const string GenServer = "gen_server";
    internal const string Gen = "gen";
    internal const string Erlang = "erlang";

    internal static readonly string[] NeedsArchive = ["disk_log_1", "zip", "erl_tar", "wrap_log_reader"];
    internal static readonly string[] ErrorDependencies = [Erlang, "logger", "io_lib"];
    internal static readonly string[] PrimDependencies = [Erlang, "prim_buffer", File];
    internal static readonly string[] FileDependencies =
    [
        Erlang, "filename", GenServer, "io", "lists", PrimFile, "raw_file_io", "proplists", PosixMessages
    ];
}
