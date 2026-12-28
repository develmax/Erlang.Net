using static LinkedCheckNames;
using static ServiceCheckNames;

internal static class ServerCheckNames
{
    internal const string Run = "--server";
    internal const int Modules = 12;
    internal const int Entries = 57;
    internal const int Cases = 4360;
    internal const string Rollback = "rollback";
    internal const string Megaco = "megaco_sup";
    internal const string AcceptSupervisor = "megaco_tcp_accept_sup";
    internal const string MiscSupervisor = "megaco_misc_sup";
    internal const string TransSupervisor = "megaco_trans_sup";
    internal const string TimerModule = "timer";
    internal const string Cache = "cache";
    internal const string Environment = "environment";
    internal const string Debugger = "debugger";
    internal const string Dtls = "dtls";
    internal const string Watcher = "watcher";
    internal const string TcpInit = "tcp_init";
    internal const string Worker = "worker";
    internal const string Unique = "unique";
    internal const string DebuggerModule = "dbg_idb";
    internal const string CacheModule = "ssl_client_session_cache_db";
    internal const string WatcherModule = "logger_handler_watcher";
    internal const string TcpModule = "megaco_tcp_sup";
    internal const string TftpModule = "tftp_sup";
    internal const string DtlsModule = "dtls_connection_sup";
    internal const string DtlsDist = "dtls_connection_sup_dist";
    internal const string AdminModule = "ssl_admin_sup";
    internal const string Rpc = "rpc";
    internal const string Rex = "rex";
    internal const string Stopped = "stopped";
    internal const string Calendar = "calendar";
    internal static readonly string[] CalendarLibrary = ["erlang", "lists", "proplists"];
    internal const string Start = "start";
    internal const string Erpc = "erpc";
    internal const string Application = "application";
    internal const string Ssl = "ssl";
    internal const string Env = "env";
    internal const string Load = "load";
    internal const string Unload = "unload";
    internal const string Init = "init";
    internal const string Update = "update";
    internal const string Terminate = "terminate";
    internal const string Role = "role";
    internal const string Client = "client";
    internal const string Owner = "owner";
    internal const string Type = "type";
    internal const string Protection = "protection";
    internal const string MakeFun = "make_fun";
    internal const string Append = "append_element";
    internal const string TableList = "tab2list";
    internal const string Public = "public";
    internal const string Sort = "sort";
    internal const string DebuggerTableName = "direct_otp_debugger";
    internal const string Key = "key";
    internal const string HandleCall = "handle_call";
    internal const string Register = "register";
    internal const string RegisterHandler = "register_handler";
    internal const string GetState = "get_state";
    internal const string Sys = "sys";
    internal const string State = "state";
    internal const string Demonitor = "demonitor";
    internal const string MonitorRef = "monitor_ref";
    internal const string Options = "options";
    internal const string Accept = "accept";
    internal const string Refuse = "refuse";
    internal const string Refused = "refused";
    internal const string None = "none";
    internal const string Tftpd = "tftpd";
    internal const string Positive = "positive_id";
    internal const string Transient = "transient";
    internal const string StopChild = "stop_child";
    internal const string Present = "installed";

    internal static bool Expected(string module, string[] dependencies) => module switch
    {
        DebuggerModule => dependencies is [ControlCheckNames.Ets, Rpc],
        DtlsModule or "tls_dyn_connection_sup" => dependencies is ["erlang", "maps", Supervisor],
        "logger_filters" => dependencies is ["erlang", "lists", Logger],
        WatcherModule => dependencies is ["erlang", GenServer, "lists", Logger],
        Megaco => dependencies is [Supervisor],
        TcpModule => dependencies is ["erlang", "lists", Supervisor],
        "mnesia_kernel_sup" => dependencies is [Supervisor, "timer"],
        AdminModule => dependencies is [Application, Supervisor],
        CacheModule => dependencies is ["erlang", ControlCheckNames.Ets, "proplists"],
        "tftp_logger" => dependencies is [Calendar, "erlang", Logger],
        TftpModule => dependencies is ["erlang", "lists", Supervisor, "timer"],
        _ => false
    };
}
