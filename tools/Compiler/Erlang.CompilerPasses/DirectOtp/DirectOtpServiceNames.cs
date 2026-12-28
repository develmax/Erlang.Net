internal static class DirectOtpServiceNames
{
    internal const string Inline = "inline";
    internal const string PrimaryLevel = "get_primary_level";
    internal const string LevelCode = "level_to_int";
    internal const string PrimaryMfa = "get_primary_level/0";
    internal const string LevelMfa = "level_to_int/1";
    internal const string InlinePrefix = "-inlined-";
    internal const string Not = "not";
    internal const string NotCall = "erlang:not/1";
    internal const string Maps = "maps";
    internal const string MapGet = "map_get";
    internal const string SourceMapGet = "maps:get/2";
    internal const string PrimitiveMapGet = "erlang:map_get/2";
    internal const string Persistent = "persistent_term";
    internal const string Get = "get";
    internal const string Put = "put";
    internal const string Comprehension = "-lc$^";
    internal const string ComprehensionEnd = "/1-0-";
    internal const string Block = "block";
    internal const string If = "if";
    internal const string Add = "+";
    internal const string Subtract = "-";
    internal const string Multiply = "*";
    internal const string Less = "<";
    internal const string Exact = "=:=";
    internal const string LessCall = "erlang:</2";
    internal const string ExactCall = "erlang:=:=/2";
    internal const string AppendCall = "erlang:++/2";
    internal const string SetElementName = "setelement";
    internal const string BadRecord = "badrecord";
    internal const string SetElement = "erlang:setelement/3";
    internal const string PropertyCall = "proplists:get_value/3";
    internal const string StartSupervisor = "supervisor:start_link/3";
    internal const string InstallHandler = "gen_event:add_handler/3";
    internal const string HandlerEvents = "handle_event/2";
    internal const string HandlerInfo = "handle_info/2";
    internal const string HandlerCalls = "handle_call/2";
    internal const string HandlerTermination = "terminate/2";
    internal const string EventModule = "gen_event";
    internal const string ErrorLoggerModule = "error_logger";
    internal const string TimerModule = "timer";
    internal const string ProplistsModule = "proplists";
    internal const string TreesModule = "gb_trees";
    internal const string GetValue = "get_value";

    internal static bool Library(string name) => name is EventModule or ErrorLoggerModule or TimerModule
        or ProplistsModule or TreesModule or Persistent or DirectOtpDataNames.Strings || DirectOtpServerNames.Library(name)
        || DirectOtpLibraryNames.Library(name) || DirectOtpCompilerNames.Library(name);

    internal static bool Intrinsic(string key) => key is LessCall or ExactCall or NotCall or AppendCall or SetElement
        or DirectOtpNames.AtomGuardMfa;

    internal static bool Allowed(string key) => key is StartSupervisor or PropertyCall or InstallHandler
        or PrimitiveMapGet or "lists:flatten/1" or "lists:sort/1"
        or "ets:new/2" or "ets:whereis/1" or "ets:delete/2" or "ets:insert/2" or "ets:match/2" or "ets:member/2"
        or "persistent_term:get/0" or "persistent_term:get/2" or "persistent_term:put/2"
        or "error_logger:info_report/1" or "gen_event:call/3" or "gen_event:delete_handler/3"
        or "gen_event:notify/2" or "gen_event:start_link/1" or "lists:keydelete/3"
        or "diameter_transport_sup:start_child/2" or "et:trace_me/5"
        or "erlang:element/2" or "erlang:self/0" or "erlang:whereis/1"
        or "erlang:+/2" or "erlang:-/2" or "erlang:*/2"
        or "supervisor:start_child/2" or "supervisor:restart_child/2"
        or "supervisor:terminate_child/2" or "supervisor:delete_child/2"
        or "supervisor:which_children/1" or "lists:keysearch/3" or "timer:seconds/1"
        or "gb_trees:delete/2" or "gb_trees:empty/0" or "gb_trees:insert/3"
        or "gb_trees:lookup/2" or "gb_trees:size/1"
        or "megaco_config_misc:verify_strict_int/1" or "megaco_config_misc:verify_strict_uint/1"
        or "megaco_config_misc:verify_uint/1";
}
