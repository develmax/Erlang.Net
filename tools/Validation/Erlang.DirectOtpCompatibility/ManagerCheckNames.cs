using static LinkedCheckNames;
using static ServerCheckNames;

internal static class ManagerCheckNames
{
    internal const string Run = "--manager";
    internal const int Modules = 14;
    internal const int Entries = 47;
    internal const int Cases = 1238;
    internal const string Dictionary = "dictionary";
    internal const string MissingCounter = "missing_counter";
    internal const string Services = "services";
    internal const string Counters = "counters";
    internal const string Match = "match";
    internal const string Key = "$1";
    internal const string Value = "$2";
    internal const string Wildcard = "_";
    internal const string Seen = "seen";
    internal const string Erase = "erase";
    internal const string SslDistribution = "ssl_dist_admin_sup";
    internal const string ApplicationModule = "tftp_app";
    internal const string ApplicationName = "tftp";
    internal const string Kernel = "mnesia_kernel_sup";
    internal const string SnmpUser = "snmpm_user_default";
    internal const string DataObject = "wxDataObject";
    internal const string ParentClass = "parent_class";
    internal const string ErrorLogger = "error_logger";
    internal static readonly string[] KernelDependencies = [Supervisor, TimerModule];
    internal static readonly string[] AdminDependencies = [Application, Supervisor];
    internal static readonly string[] TftpDependencies = ["erlang", "lists", Supervisor, TimerModule];

    internal static bool Expected(string module, string[] dependencies) => module switch
    {
        "asn1ct_table" => dependencies is ["erlang", ControlCheckNames.Ets],
        "diameter_misc_sup" => dependencies is ["lists", Supervisor],
        "megaco_stats" => dependencies is ["erlang", ControlCheckNames.Ets, "lists"],
        "mnesia_checkpoint_sup" => dependencies is [Kernel, Supervisor, TimerModule],
        "random" => dependencies is ["erlang"],
        SnmpUser => dependencies is ["erlang", ErrorLogger],
        "ssh_client_key_api" or "ssh_server_key_api" or "ssh_sftpd_file_api" or "ssl_crl_cache_api"
            or "ssl_session_cache_api" or DataObject => dependencies is [],
        SslDistribution => dependencies is [AdminModule, Supervisor],
        ApplicationModule => dependencies is [Application, TftpModule],
        _ => false
    };
}
