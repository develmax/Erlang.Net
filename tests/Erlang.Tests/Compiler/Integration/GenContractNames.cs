namespace Erlang.Tests;

internal static class GenContractNames
{
    internal const string WaitPosition = "runtime/gen/receive-timeout-operand-position";
    internal const string Requests = "runtime/gen/strict-alias-retention-abandonment-and-selective-drain";
    internal const string Collections = "runtime/gen/strict-request-collection-and-monitor-cleanup";
    internal const string Servers = "runtime/gen/strict-monitored-server-and-registered-duplicate";
    internal const string Failure = "Managed gen contract mismatch";
    internal const string Module = "gen";
    internal const string ProcLib = "proc_lib";
    internal const string GenServer = "gen_server";
    internal const string CallLabel = "$gen_call";
    internal const string Server = "gen_contract_server";
    internal const string Behavior = "gen_contract_callback";
    internal const string Init = "init";
    internal const string HandleCall = "handle_call";
    internal const string StartMonitor = "start_monitor";
    internal const string AlreadyStarted = "already_started";
    internal const string Local = "local";
    internal const string ErlangModule = "erlang";
    internal const string GarbageCollect = "garbage_collect";
    internal const string SendRequest = "send_request";
    internal const string WaitResponse = "wait_response";
    internal const string ReceiveResponse = "receive_response";
    internal const string CheckResponse = "check_response";
    internal const string TimeoutAtom = "timeout";
    internal const string Reply = "reply";
    internal const string Call = "call";
    internal const string Stop = "stop";
    internal const string Error = "error";
    internal const string Ok = "ok";
    internal const string Mark = "marker";
    internal const string Missing = "gen_missing_process";
    internal const string NoProcess = "noproc";
    internal const string Alias = "alias";
    internal const string Infinity = "infinity";
    internal const string Reqs = "reqids_new";
    internal const string ReqAdd = "reqids_add";
    internal const string ReqList = "reqids_to_list";
    internal const string Label = "collection_label";
    internal const string NoRequest = "no_request";
    internal const string WaitFile = "gen.erl";
    internal const int WaitLine = 347;
    internal const int GenExportCount = 30;
    internal const int ProcLibExportCount = 39;
    internal static readonly string[] Dependencies = [ErlangModule, "lists", "maps", "erts_internal", "sys", GenServer, ProcLib, Module];
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
}
