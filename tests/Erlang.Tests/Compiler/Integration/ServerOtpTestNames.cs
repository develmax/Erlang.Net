using M = Erlang.DirectOtpModuleNames;

namespace Erlang.Tests;

internal static class ServerOtpTestNames
{
    internal const string Owners = "runtime/server-otp/strict-library-closure";
    internal const string Monitor = "runtime/server-otp/net-kernel-node-monitor-counts";
    internal const string Prefix = "runtime/server-otp/exact-and-improper-prefix";
    internal const string LocalRpc = "runtime/server-otp/rex-observer-and-public-debugger-table";
    internal const string Watcher = "runtime/server-otp/handler-process-down";
    internal const string Filtering = "runtime/server-otp/node-identity-and-domain-selection";
    internal const string Supervisors = "runtime/server-otp/megaco-generated-child-lifecycle";
    internal const string Rollback = "runtime/server-otp/megaco-missing-worker-rollback";
    internal const string Cache = "runtime/server-otp/ordered-session-key-and-protected-call";
    internal const string Settings = "runtime/server-otp/application-session-settings";
    internal const string Tftp = "runtime/server-otp/retained-comprehension-and-trace";
    internal const string Dtls = "runtime/server-otp/tls-bad-map-frame";
    internal const string Failure = "Generated server contract mismatch.";
    internal const int Count = 12;
    internal const int Exports = 57;
    internal const int Required = 33;
    internal const string Network = "net_kernel";
    internal const string ChangeFlag = "monitor_nodes";
    internal const string ListPrefix = "prefix";
    internal const string CalendarModule = "calendar";
    internal const string Proplists = "proplists";
    internal const string Rpc = "rpc";
    internal const string Erpc = "erpc";
    internal const string Rex = "rex";
    internal const string Observer = "nodes_observer";
    internal const string RpcObserverTable = "rex_nodes_observer";
    internal const string Stopped = "stopped";
    internal const string Public = "public";
    internal const string Undefined = "undefined";
    internal const string Owner = "owner";
    internal const string Table = "direct_otp_debugger_table";
    internal const string Persistent = "persistent_term";
    internal const string Get = "get";
    internal const string Info = "info";
    internal const string Sys = "sys";
    internal const string GetState = "get_state";
    internal const string State = "state";
    internal const string RegisterHandler = "register_handler";
    internal const string Handler = "direct_otp_handler";
    internal const string RemoteGroup = "remote_gl";
    internal const string Domain = "domain";
    internal const string Meta = "meta";
    internal const string Leader = "gl";
    internal const string Remote = "direct@other";
    internal const string Log = "log";
    internal const string Ignore = "ignore";
    internal const string Sub = "sub";
    internal const string OtpDomain = "otp";
    internal const string Sasl = "sasl";
    internal const string StartSupervisor = "start_sup_child";
    internal const string StopSupervisor = "stop_sup_child";
    internal const string StartChild = "start_child";
    internal const string WhichAccept = "which_accept_sup";
    internal const string MissingConfig = "megaco_config";
    internal const string Shutdown = "shutdown";
    internal const string StartFailed = "failed_to_start_child";
    internal const string ExitTag = "EXIT";
    internal const string Temporary = "temporary";
    internal const string SupervisorFile = "supervisor.erl";
    internal const string GenFile = "gen_server.erl";
    internal const string Peer = "peer";
    internal const string Tag = "try_clause";
    internal const string CacheFile = "ssl_client_session_cache_db.erl";
    internal const string Fold = "foldl";
    internal const string Terminate = "terminate";
    internal const string Ssl = "ssl";
    internal const string Application = "application";
    internal const string Env = "env";
    internal const string Load = "load";
    internal const string Unload = "unload";
    internal const string Lifetime = "session_lifetime";
    internal const string Options = "manager_opts";
    internal const string Session = "session_cb";
    internal const string SessionArgs = "session_cb_init_args";
    internal const string Daemon = "tftpd";
    internal const string PortOption = "port";
    internal const string TftpFile = "tftp_sup.erl";
    internal const string Projection = "-init/1-lc$^0/1-0-";
    internal const int ProjectionLine = 82;
    internal static readonly (string Module, string Function, int Arity, int Line, string File)[] StartupFrames =
    [
        (LinkedOtpTestNames.Supervisor, "do_start_child_i", 3, 1036, SupervisorFile),
        (LinkedOtpTestNames.Supervisor, "do_start_child", 3, 1021, SupervisorFile),
        (LinkedOtpTestNames.Supervisor, "-start_children/2-fun-0-", 3, 1005, SupervisorFile),
        (LinkedOtpTestNames.Supervisor, "children_map", 4, 1955, SupervisorFile),
        (LinkedOtpTestNames.Supervisor, "init_children", 2, 971, SupervisorFile),
        (GenContractNames.GenServer, "init_it", 2, 2276, GenFile),
        (GenContractNames.GenServer, "init_it", 6, 2236, GenFile)
    ];
    internal static readonly (string Module, string Function, int Arity)[] Private =
    [
        (M.Name_dtls_connection_sup, StartChild, 3),
        (M.Name_logger_filters, "filter_domain", 4),
        (M.Name_logger_filters, "is_prefix", 3),
        (M.Name_logger_filters, "filter_level", 4),
        (M.Name_logger_filters, "filter_progress", 2),
        (M.Name_logger_filters, "filter_remote_gl", 2),
        (M.Name_logger_filters, "on_match", 2),
        (M.Name_megaco_sup, "init", 0),
        (M.Name_megaco_sup, "sup_spec", 1),
        (M.Name_megaco_sup, "worker_spec", 2),
        (M.Name_megaco_tcp_sup, "which_child", 2),
        (M.Name_megaco_tcp_sup, "sup_spec", 2),
        (M.Name_megaco_tcp_sup, "worker_spec", 3),
        (M.Name_mnesia_kernel_sup, "worker_spec", 3),
        (M.Name_mnesia_kernel_sup, "supervisor_spec", 1),
        (M.Name_ssl_admin_sup, "pem_cache_child_spec", 0),
        (M.Name_ssl_admin_sup, "session_and_cert_manager_child_spec", 0),
        (M.Name_ssl_admin_sup, "ticket_store_spec", 0),
        (M.Name_ssl_admin_sup, "session_cb_init_args", 0),
        (M.Name_ssl_admin_sup, "client_session_ticket_store_size", 0),
        (M.Name_ssl_admin_sup, "client_session_ticket_lifetime", 0),
        (M.Name_ssl_client_session_cache_db, "cache_name", 1),
        (M.Name_tftp_logger, "add_timestamp", 2),
        (M.Name_tftp_logger, "t", 1),
        (M.Name_tftp_sup, "worker_spec", 2),
        (M.Name_tftp_sup, "unique_name", 1),
        (M.Name_tftp_sup, "default_kill_after", 0),
        (M.Name_tftp_sup, "supervisor_timeout", 1),
        (M.Name_tls_dyn_connection_sup, "sender", 1),
        (M.Name_tls_dyn_connection_sup, "receiver", 2)
    ];
}
