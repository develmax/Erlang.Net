internal static class DirectOtpServerNames
{
    internal const string Logger = "logger";
    internal const string Application = "application";
    internal const string Calendar = "calendar";
    internal const string GenServer = "gen_server";
    internal const string Rpc = "rpc";
    internal const string AnonymousSupervisor = "supervisor:start_link/2";
    internal const string StartServer = "gen_server:start_link/4";
    internal const string ServerCall = "handle_call/3";
    internal const string ServerCast = "handle_cast/2";
    internal const string PidGuard = "is_pid";
    internal const string BinaryGuard = "is_binary";
    internal const string ListGuard = "is_list";
    internal const string PidCall = "erlang:is_pid/1";
    internal const string BinaryCall = "erlang:is_binary/1";
    internal const string ListCall = "erlang:is_list/1";
    internal const string OrElse = "orelse";
    internal const string OrElseCall = "erlang:orelse/2";
    internal const string Node = "node";
    internal const string SelfNode = "erlang:node/0";
    internal const string TermNode = "erlang:node/1";
    internal const string IsKey = "is_key";
    internal const string MapKey = "is_map_key";
    internal const string SourceIsKey = "maps:is_key/2";
    internal const string PrimitiveIsKey = "erlang:is_map_key/2";
    internal const string DefaultGet = "maps:get/3";
    internal const string Send = "!";
    internal const string SendCall = "erlang:!/2";
    internal const string SendOperation = "send";
    internal const string SendTarget = "erlang:send/2";
    internal const string Tail = "erlang:tl/1";
    internal const string TryClause = "try_clause";
    internal const string Fold = "ets:foldl/3";

    internal static bool Library(string name) => name is Logger or Application or Calendar or GenServer or Rpc or DirectOtpServiceNames.Maps;

    internal static bool Intrinsic(string call) => call is PidCall or BinaryCall or ListCall or OrElseCall;

    internal static bool Optimized(string call) => call is DefaultGet or SendTarget or Tail;

    internal static bool Allowed(string call) => call is AnonymousSupervisor or StartServer or PrimitiveIsKey
        or "lists:keytake/3" or "lists:keystore/4" or "lists:prefix/2" or "gen_server:call/2"
        or "application:get_env/2" or "rpc:block_call/4" or "ets:match_object/2"
        or "logger:compare_levels/2" or "logger:get_handler_config/1" or "logger:remove_handler/1"
        or "logger:error/2" or "logger:info/2" or "logger:warning/2" or "calendar:now_to_universal_time/1"
        or "timer:hours/1" or "timer:minutes/1" or "supervisor:which_child/2"
        or "erlang:unique_integer/1" or "erlang:monitor/2" or "erlang:process_flag/2"
        or "erlang:timestamp/0" or "erlang:binary_to_list/1" or "erlang:integer_to_list/1"
        or "erlang:list_to_atom/1" or "proplists:get_value/2" or DirectOtpServiceNames.AppendCall
        or "ets:delete/1" or Fold or "ets:info/2" or "ets:select/2";
}
