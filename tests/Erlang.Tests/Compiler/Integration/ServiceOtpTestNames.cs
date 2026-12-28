using M = Erlang.DirectOtpModuleNames;

namespace Erlang.Tests;

internal static class ServiceOtpTestNames
{
    internal const string Owners = "runtime/service-otp/strict-owner-and-private-closure";
    internal const string Lists = "runtime/service-otp/key-list-tail-frames-and-numeric-equality";
    internal const string Alarm = "runtime/service-otp/error-logger-and-event-manager-callback";
    internal const string MissingLogger = "runtime/service-otp/error-logger-requires-config";
    internal const string MissingReport = "runtime/service-otp/proc-lib-reporter-requires-config";
    internal const string Startup = "runtime/service-otp/megaco-init-error-and-crash-report";
    internal const string Worker = "runtime/service-otp/mnesia-gen-event-child-restart";
    internal const string Cache = "runtime/service-otp/cache-numeric-comparison-and-duplicates";
    internal const string Timers = "runtime/service-otp/megaco-timer-records-and-bignums";
    internal const string Settings = "runtime/service-otp/logger-threshold-and-module-overrides";

    internal const string Failure = "Generated service contract mismatch.";
    internal const string ListModule = "lists";
    internal const string ListFile = "lists.erl";
    internal const string KeyTake = "keytake";
    internal const string CommonTest = "ct_master_status";
    internal const string Logger = "logger";
    internal const string Allow = "allow";
    internal const string Emergency = "emergency";
    internal const string Primary = "primary";
    internal const string Level = "level";
    internal const string Notice = "notice";
    internal const string Set = "set";
    internal const string Table = "service_test_table";
    internal const string SetLevel = "set_module_level";
    internal const string UnsetLevel = "unset_module_level";
    internal const string GetLevel = "get_module_level";
    internal const string All = "all";
    internal const string SetAlarm = "set_alarm";
    internal const string GetAlarms = "get_alarms";
    internal const string ClearAlarm = "clear_alarm";
    internal const string AddHandler = "add_alarm_handler";
    internal const string Handlers = "which_handlers";
    internal const string HandleEvent = "handle_event";
    internal const string GenEvent = "gen_event";
    internal const string BadReturn = "bad_return";
    internal const string Undef = "undef";
    internal const string StartProc = "start_proc";
    internal const string StopProc = "stop_proc";
    internal const string Lookup = "lookup";
    internal const string Size = "size";
    internal const string Update = "update";
    internal const string Value = "value";
    internal const string Exists = "key_exists";
    internal const string Restart = "restart";
    internal const string TimerTag = "megaco_incr_timer";
    internal const string Verify = "verify";
    internal const int Count = 13;
    internal const int Exports = 81;
    internal const int Required = 30;
    internal static readonly (string Name, string Helper, int Arity, int Line, int Caller)[] Keys =
    [
        ("keydelete", "keydelete3", 3, 1396, 1398),
        ("keyreplace", "keyreplace3", 4, 1426, 1429),
        (KeyTake, KeyTake, 3, 1459, 0),
        ("keystore", "keystore2", 4, 1490, 1493)
    ];
    internal static readonly (string Module, string Function, int Arity)[] Private =
    [
        (M.Name_logger_config, "less_or_equal_level", 2),
        (M.Name_logger_config, "get_primary_level", 0),
        (M.Name_logger_config, "int_to_level", 1),
        (M.Name_logger_config, "table_key", 1),
        (M.Name_megaco_misc_sup, "init", 0),
        (M.Name_megaco_trans_sup, "init", 0),
        (M.Name_megaco_timer, "wait_for", 3),
        (M.Name_megaco_timer, "verify_max_retries", 1),
        (M.Name_megaco_timer, "return_incr", 1),
        (M.Name_megaco_timer, "decr", 1),
        (M.Name_snmpa_misc_sup, "start_mibserver", 3),
        (M.Name_snmpa_misc_sup, "start_netif", 4),
        (M.Name_snmpa_misc_sup, "start_notestore", 3),
        (M.Name_snmpm_misc_sup, "start_sup_child", 4),
        (M.Name_snmpm_misc_sup, "stop_sup_child", 2)
    ];
}
