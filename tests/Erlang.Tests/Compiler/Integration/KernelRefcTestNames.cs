namespace Erlang.Tests;

internal static class KernelRefcTestNames
{
    private const string Prefix = "runtime/kernel-refc/";
    internal const string Selection = Prefix + "selection-exports-and-dependencies";
    internal const string Callbacks = Prefix + "callback-refcounts-down-and-flush";
    internal const string BadInputs = Prefix + "invalid-state-errors-and-source-stacks";
    internal const string MapFrames = Prefix + "map-and-iterator-callback-stacks";
    internal const string MixedServer = Prefix + "server-lifecycle-with-original-gen";
    internal const string StrictServer = Prefix + "server-lifecycle-managed-only";
    internal const string Failure = "Unexpected kernel_refc protocol result.";
    internal const string ExpectedFailure = "Expected an Erlang error.";
    internal const string Key = "scheduler_wall_time";
    internal const string Init = "init";
    internal const string StartLink = "start_link";
    internal const string Stop = "stop";
    internal const string HandleCall = "handle_call";
    internal const string HandleCast = "handle_cast";
    internal const string HandleInfo = "handle_info";
    internal const string Terminate = "terminate";
    internal const string CodeChange = "code_change";
    internal const string Internal = "erts_internal";
    internal const string Gen = "gen";
    internal const string Sys = "sys";
    internal const string GetState = "get_state";
    internal const string Maps = "maps";
    internal const string Map = "map";
    internal const string MapHelper = "map_1";
    internal const string None = "none";
    internal const string MapsFile = "maps.erl";
    internal const string File = "file";
    internal const string Line = "line";
    internal const string ErrorModule = "module";
    internal const string Formatter = "erl_stdlib_errors";
    internal const string InternalFile = "kernel_refc.erl";
    internal const string Cleanup = "cleanup";
    internal const string DoStart = "do_start";
    internal const string DoStop = "do_stop";
    internal const string Ok = "ok";
    internal const string True = "true";
    internal const string False = "false";
    internal const string AlreadyStarted = "already_started";
    internal const string Reply = "reply";
    internal const string NoReply = "noreply";
    internal const string Bad = "bad";
    internal const string Invalid = "invalid";
    internal const string Ignored = "ignored";
    internal const string Reference = "ref";
    internal const string Normal = "normal";
    internal const string Flag = "system_flag";
    internal const string Stats = "statistics";
    internal const string Undefined = "undefined";
    internal static readonly string[] Dependencies = [Internal, GenServerModule.Name, Maps];
    internal static readonly (string, int)[] Exports =
    [
        (StartLink, 0), (Key, 1), (Init, 1), (HandleCall, 3),
        (HandleCast, 2), (HandleInfo, 2), (Terminate, 2), (CodeChange, 3)
    ];
}
