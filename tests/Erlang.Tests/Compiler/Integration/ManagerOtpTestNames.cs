using M = Erlang.DirectOtpModuleNames;

namespace Erlang.Tests;

internal static class ManagerOtpTestNames
{
    internal const string Owners = "runtime/manager-otp/selection-and-hidden-functions";
    internal const string Demand = "runtime/manager-otp/transitive-selections";
    internal const string Random = "runtime/manager-otp/implicit-and-explicit-state";
    internal const string Isolation = "runtime/manager-otp/independent-process-dictionaries";
    internal const string Nested = "runtime/manager-otp/nested-table-deletion";
    internal const string Missing = "runtime/manager-otp/ets-failure-frame";
    internal const string Counters = "runtime/manager-otp/exact-counter-keys-and-reset";
    internal const string Mnesia = "runtime/manager-otp/checkpoint-supervisor";
    internal const string Diameter = "runtime/manager-otp/named-map-callback";
    internal const string Network = "runtime/manager-otp/application-service-lifecycle";
    internal const string Distribution = "runtime/manager-otp/distribution-child-configuration";
    internal const string Behaviour = "runtime/manager-otp/ssh-and-ssl-behaviour-metadata";
    internal const string Subscriber = "runtime/manager-otp/report-and-inform";
    internal const string ParentType = "runtime/manager-otp/wx-base-type-error";
    internal const string Failure = "Generated manager compatibility failed.";
    internal const int Count = 14;
    internal const int Required = 17;
    internal const int Exports = 47;
    internal const int Depth = 4096;
    internal const string Seed = "seed";
    internal const string Uniform = "uniform";
    internal const string UniformState = "uniform_s";
    internal const string NewReuse = "new_reuse";
    internal const string Exists = "exists";
    internal const string Table = "manager_otp_asn1_table";
    internal const string Lookup = "lookup";
    internal const string LookupSource = "asn1ct_table.erl";
    internal const string Counter = "counter";
    internal const string GetStats = "get_stats";
    internal const string ResetStats = "reset_stats";
    internal const string Increment = "inc";
    internal const string Start = "start";
    internal const string Normal = "normal";
    internal const string Id = "id";
    internal const string ManagerId = "ssl_dist_manager";
    internal const string Parent = "parent_class";
    internal const string BadType = "badtype";
    internal const string HandleInform = "handle_inform";
    internal const string HandleReport = "handle_report";
    internal const string Ignore = "ignore";
    internal const string NoReply = "no_reply";
    internal const string ErrorLogger = "error_logger";
    internal static readonly (string Module, int All, int Optional)[] Callbacks =
    [
        (M.Name_ssh_client_key_api, 6, 5),
        (M.Name_ssh_server_key_api, 2, 0),
        (M.Name_ssh_sftpd_file_api, 17, 0),
        (M.Name_ssl_crl_cache_api, 4, 1),
        (M.Name_ssl_session_cache_api, 8, 2)
    ];
    internal static readonly string[] Workers =
    [
        "diameter_sync",
        "diameter_stats",
        "diameter_reg",
        "diameter_peer",
        "diameter_dist",
        "diameter_config"
    ];
    internal static readonly (string Module, string Function, int Arity)[] Private =
    [
        (M.Name_diameter_misc_sup, "spec", 1),
        (M.Name_megaco_stats, "create_global_snmp_counters", 2),
        (M.Name_megaco_stats, "do_inc", 3),
        (M.Name_megaco_stats, "do_get_stats", 3),
        (M.Name_megaco_stats, "do_reset_stats", 3),
        (M.Name_megaco_stats, "reset_stats", 3),
        (M.Name_megaco_stats, "get_handles_and_global_counters", 1),
        (M.Name_megaco_stats, "remove_duplicates", 2),
        (M.Name_random, "seed_put", 1),
        (M.Name_snmpm_user_default, "info", 2),
        (M.Name_ssl_dist_admin_sup, "pem_cache_child_spec", 0),
        (M.Name_ssl_dist_admin_sup, "session_and_cert_manager_child_spec", 0),
        (M.Name_tftp_app, "get_configuration", 0)
    ];
}
