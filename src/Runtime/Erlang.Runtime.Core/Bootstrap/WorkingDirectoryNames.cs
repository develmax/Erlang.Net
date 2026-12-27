namespace Erlang;

internal static class WorkingDirectoryNames
{
    internal const string Server = "file_server_2";
    internal const string Call = "$gen_call";
    internal const string Invoke = "call";
    internal const string Request = "get_cwd";
    internal const string Unsupported = "enotsup";
    internal const string BadDrive = "einval";
    internal const string Error = "error";
    internal const string Success = "ok";
    internal const string MissingSupport = "Working directory server requires file:get_cwd/0,1, gen_server:call/3 and gen:call/4";
}
