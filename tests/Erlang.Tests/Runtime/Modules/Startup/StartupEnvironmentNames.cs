namespace Erlang.Tests;

internal static class StartupEnvironmentNames
{
    internal const string Receipt = "runtime/startup-environment/init-os-selection-and-isolation";
    internal const string WorkingDirectory = "runtime/startup-environment/file-server-get-cwd-and-drive-errors";
    internal const string Protocol = "runtime/startup-environment/file-server-explicit-protocol";
    internal const string Refusal = "runtime/startup-environment/missing-dependencies";
    internal const string Runtime = "erlang";
    internal const string Init = "init";
    internal const string Os = "os";
    internal const string FileApi = "file";
    internal const string Gen = "gen";
    internal const string GenServer = "gen_server";
    internal const string Name = "file_server_2";
    internal const string Call = "$gen_call";
    internal const string GetCwd = "get_cwd";
    internal const string Argument = "get_argument";
    internal const string Home = "home";
    internal const string HomeVariable = "HOME";
    internal const string SystemType = "type";
    internal const string Get = "getenv";
    internal const string Put = "putenv";
    internal const string Unset = "unsetenv";
    internal const string Variable = "ERLANG_NET_STARTUP_ENVIRONMENT_CASE";
    internal const string Marker = "runtime-only";
    internal const string InvalidDrive = "1:";
    internal const string FirstDrive = "A:";
    internal const string Denied = "eacces";
    internal const string CallerDirectory = "caller/directory";
    internal const string Error = "error";
    internal const string BadDrive = "einval";
    internal const string BadArgument = "badarg";
    internal const string Ok = "ok";
    internal const string True = "true";
    internal const string False = "false";
    internal const string Normal = "normal";
    internal const string Failure = "Startup environment contract failed";
}
