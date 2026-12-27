using static LinkedCheckNames;

internal static class ServiceCheckNames
{
    internal const string Run = "--service";
    internal const string Config = "config";
    internal const string ConfigModule = "logger_config";
    internal const string Primary = "primary";
    internal const string Level = "level";
    internal const string Emergency = "emergency";
    internal const string ConfigTable = "direct_otp_logger_table";
    internal const string RuntimeTable = "direct_otp_primary";
    internal const string TableToken = "table_ref";
    internal const string Set = "set";
    internal const string Where = "whereis";
    internal const string Info = "info";
    internal const string Name = "name";
    internal static readonly string[] ConfigLibrary = ["erlang", "ets", "lists", "persistent_term"];
    internal const string Ordered = "ordered";
    internal const string Third = "third";
    internal const string SetLevel = "set_module_level";
    internal const string UnsetLevel = "unset_module_level";
    internal const string GetLevel = "get_module_level";
    internal const string Notice = "notice";
    internal const string Undefined = "undefined";
    internal const string Persistent = "persistent_term";
    internal const string Get = "get";
    internal const string Put = "put";
    internal static readonly string[] TestModules = ["direct_otp_one", "direct_otp_two", "direct_otp_three"];
    internal const string Exchange = "exchange";
    internal const string Alarms = "alarms";
    internal const string Transport = "transport";
    internal const string TransportSupervisor = "diameter_transport_sup";
    internal const string StartLink = "start_link";
    internal const string AddChild = "start_child";
    internal const string Alarm = "alarm_handler";
    internal const string SetAlarm = "set_alarm";
    internal const string GetAlarms = "get_alarms";
    internal const string AddHandler = "add_alarm_handler";
    internal const string DeleteHandler = "delete_alarm_handler";
    internal const string First = "first";
    internal const string Second = "second";
    internal const string Handlers = "which_handlers";
    internal const string CommonTest = "ct_master_status";
    internal const string GenEvent = "gen_event";
    internal const string Logger = "logger";
    internal const string Network = "start_net_if";
    internal const string Manager = "snmpm_misc_sup";
    internal const string Caller = "caller_pid";
    internal const int Modules = 13;
    internal const int Entries = 81;
    internal const int Cases = 5141;

    internal static bool Expected(string module, string[] dependencies) => module switch
    {
        ConfigModule => dependencies.SequenceEqual(ConfigLibrary),
        Alarm => dependencies is ["error_logger", GenEvent, "lists"],
        "diameter_etcp_sup" => dependencies is [TransportSupervisor, Supervisor],
        "diameter_sctp_sup" or "diameter_tcp_sup" => dependencies is [TransportSupervisor, "erlang", Supervisor],
        "et" => dependencies.Length == 0,
        "megaco_misc_sup" or "megaco_trans_sup" => dependencies is [Supervisor, "timer"],
        "megaco_timer" => dependencies is ["erlang", "megaco_config_misc"],
        "mnesia_ext_sup" => dependencies is ["proplists", Supervisor],
        "snmpa_misc_sup" or Manager => dependencies is ["erlang", "lists", Supervisor],
        "ssl_server_session_cache_db" => dependencies is ["gb_trees"],
        _ => false
    };
}
