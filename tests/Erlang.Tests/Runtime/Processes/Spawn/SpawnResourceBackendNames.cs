namespace Erlang.Tests;

internal static class SpawnResourceBackendNames
{
    internal const string ChildSwitch = "--spawn-resource542-child";
    internal const string ManagedBackend = "managed-proc-lib";
    internal const string OriginalBackend = "original-proc-lib";
    internal const string AdmissionPath = "AdmissionPath";
    internal const string AdmissionSha = "AdmissionSha256";
    internal const string PassiveFunction = "Metadata inspection cannot invoke function literals";
    internal const string Inventory = "Inventory";
    internal const string SourceCommit = "SourceCommit";
    internal const string ReleaseTag = "ReleaseTag";
    internal const string Release = "OTP-29.1.1";
    internal const string FullArchive = "EveryExtractedFileMatchesArchive";
    internal const string InstalledRoot = "InstalledOtpRoot";
    internal const string OriginalSuffix = "/ebin/proc_lib.beam";
    internal const string LibraryPrefix = "lib/";
    internal const string Lists = "lists";
    internal const string Member = "member";
    internal const string KeyFind = "keyfind";
    internal const string ProofFile = "proc-lib-image.json";
    internal const int OfficialFileCount = 6427;
    internal static readonly string[] Imports =
    [
        "c", "erl_error", "erlang", "error_logger", "io_lib", "lists",
        "logger", "maps", "proc_lib", "rpc", "string", "sys"
    ];
}
