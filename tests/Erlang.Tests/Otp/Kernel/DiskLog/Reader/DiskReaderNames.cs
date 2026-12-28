namespace Erlang.Tests;

internal static class DiskReaderNames
{
    internal const string Log = "disk_log";
    internal const string Server = "disk_log_server";
    internal const string Reader = "wrap_log_reader";
    internal const string Ets = "ets";
    internal const string Runtime = "erlang";
    internal const string ProcLib = "proc_lib";
    internal const string Sys = "sys";
    internal const string Supervisor = "supervisor";
    internal const string Formatter = "io_lib_format";
    internal const string Open = "open";
    internal const string Listen = "listen";
    internal const string Finish = "finish";
    internal const string Other = "other";
    internal const string Peer = "peer";
    internal const string Dead = "dead";
    internal const string Name = "known";
    internal const string Table = "disk_log_names";
    internal const string New = "new";
    internal const string Named = "named_table";
    internal const string Set = "set";
    internal const string Insert = "insert";
    internal const string Delete = "delete";
    internal const string Stale = "stale";
    internal const string Stop = "disk_log_stopped";
    internal const string Short = "short";
    internal const string Info = "info";
    internal const string Control = "control";
    internal const string Chunk = "chunk";
    internal const string Left = "left";
    internal const string Right = "right";
    internal const string Data = "observed";
    internal const string Wrap = "wrap_reader";
    internal const string Undef = "undef";
    internal const string BooleanTrue = "true";
    internal const string Root = "erl-reader-";
    internal const string Selection = "otp/disk-log-reader-selection";
    internal const string Managed = "otp/disk-log-reader-managed";
    internal const string Linked = "otp/disk-log-reader-linked";
    internal const string Fixture = "disk_reader_contract.etf";
    internal const string Digest = "86EBA629B11C1F5A46C390330CB48552630B26032A32BCE04D8F112523F668A5";
    internal const string Failure = "OTP disk log reader contract mismatch";
    internal const string Prefix = "Erlang.Tests.LocalFiles.";
    internal const string Extension = ".beam";
    internal const int MaxCount = 65536;
    internal const int MaxDiagnosticLength = 211;
    internal const string Abandoned = "empty_then_missing";
    internal const int Messages = 186;
    internal const int Calls = 14;
    internal static readonly Dictionary<string, string> Images = new()
    {
        [DiskStorageContractNames.Module] = DiskStorageContractNames.ImageDigest,
        [Log] = "6DF458999C9B73BF6D087E909003F3694B444ADB3886989C5DC4FED225B84C5E",
        [Server] = "F1FAF1BB3B5B2820783D0D3BA06A9B0B1BD7281B9534774133A12EFD3CA502E4",
        [Reader] = "7A20F01A463912EE968DF974FCE7B21838CC9669995CB5922C830856F97A646F"
    };
    internal static readonly string[] ReaderDependencies = ["disk_log", "disk_log_1", "erlang", "calendar", "file", "lists"];
    internal static readonly string[] ServerDependencies = ["gen_server", "disk_log", "erlang", "lists", "supervisor", "ets"];
    internal static readonly string[] LogDependencies =
        ["disk_log_server", "erlang", "lists", "proc_lib", "ets", "sys", "disk_log_1", "io_lib", "file"];
    internal static readonly (string Name, int Count)[] Groups =
    [
        ("control", 28), ("decode", 26), ("missing", 10), ("bad_index", 2), ("empty", 8), ("single", 18),
        ("unicode", 4), ("several", 14), ("rotated", 11), ("live_index", 12), ("not_log", 2), ("short", 2),
        ("missing_one", 2), ("missing_two", 4), ("bad_two", 4), ("older_two", 4), ("empty_between", 5),
        (Abandoned, 4), ("forged", 5),
        ("recover", 6), ("skip", 5), ("torn", 5), ("large", 5)
    ];
}
