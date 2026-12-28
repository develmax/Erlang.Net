internal static class LinkedCheckNames
{
    internal const string Run = "--linked";
    internal const string Admission = "--linked-admission";
    internal const string Missing = " -> ";
    internal const string FunctionSeparator = ":";
    internal const string AritySeparator = "/";
    internal const int MissingExports = 4;
    internal const string Supervisor = "supervisor";
    internal const string GenServer = "gen_server";
    internal const string WhichChildren = "which_children";
    internal const string CountChildren = "count_children";
    internal const string Stop = "stop";
    internal const string Reply = "reply";
    internal const string Duplicate = "duplicate";
    internal const string Lifecycle = "lifecycle";
    internal const string Direct = "direct";
    internal const string Request = "request";
    internal const string Anonymous = "anonymous";
    internal const string GenCall = "$gen_call";
    internal const string Observed = "observed";
    internal const string Target = "target_pid";
    internal const string Error = "error";
    internal const string AlreadyStarted = "already_started";
    internal const string Ok = "ok";
    internal const int Modules = 25;
    internal const int Entries = 69;
    internal const int Cases = 681;
    internal static readonly string[] ServiceModules =
    [
        DirectCheckNames.ErlangModule,
        "lists",
        "maps",
        "erts_internal",
        "sys",
        "proc_lib",
        "gen",
        GenServer,
        Supervisor
    ];
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);
}
