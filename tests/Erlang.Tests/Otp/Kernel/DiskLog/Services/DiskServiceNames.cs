namespace Erlang.Tests;

internal static class DiskServiceNames
{
    internal const string Supervisor = "disk_log_sup";
    internal const string Posix = "erl_posix_msg";
    internal const string Start = "start_link";
    internal const string DictionaryKey = "log";
    internal const string Record = "record";
    internal const string Flag = "process_flag";
    internal const string Trap = "trap_exit";
    internal const string Server = "server";
    internal const string LogPid = "logpid";
    internal const string RegistryLookup = "get_log_pid";
    internal const string LogName = "sample";
    internal const string Cursor = "cursor";
    internal const string Descriptor = "descriptor";
    internal const string Notes = "notes";
    internal const string Erase = "stop";
    internal const string All = "all";
    internal const string Where = "whereis";
    internal const string RNode = "node";
    internal const string Exit = "EXIT";
    internal const string Root = "erl-disk-service-";
    internal const string Failure = "OTP disk log service contract mismatch";
    internal const string Selection = "otp/disk-log-service-selection";
    internal const string Managed = "otp/disk-log-service-managed";
    internal const string Linked = "otp/disk-log-service-linked";
    internal const string Fixture = "disk_service_contract.etf";
    internal const string Digest = "E3C114AD90D0CFB9686E83D75C433515C04373D262D864FC45B25AB7E8B03C2A";
    internal const string ImageDigest = "69CD4738BBA16B2588090409A8CBBBA51DF131A177822E47C3320C2AA16E50CC";
    internal const int Signatures = 54;
    internal const int Exports = 60;
    internal const int Rows = 309;
    internal static readonly (string Name, int Count)[] Groups =
    [
        ("startup", 18), ("missing", 35), ("invalid", 24), ("errors", 31), ("halt", 41),
        ("external", 19), ("limit", 17), ("locking", 25), ("owners", 19), ("readonly", 21),
        ("wrap", 22), ("wrap_external", 14), ("rotate", 13), ("files", 10)
    ];
}
