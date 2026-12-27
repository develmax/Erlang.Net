internal static class DirectOtpManagerNames
{
    internal const string Deprecated = "deprecated";
    internal const string Opaque = "opaque";

    internal const string And = "band";
    internal const string Or = "bor";
    internal const string Shift = "bsr";
    internal const string Divide = "/";
    internal const string Multiply = "erlang:*/2";
    internal const string Truncate = "trunc";
    internal const string Remainder = "rem";
    internal const string RemainderCall = "erlang:rem/2";

    internal static bool EtsBif(string call) => call is "ets:insert/2" or "ets:delete/1" or "ets:info/2"
        or "ets:lookup/2" or "ets:match/2" or "ets:new/2" or "ets:update_counter/3";

    internal static bool Optimized(string call) => call is "erlang://2" or "erlang:-/2" or DirectOtpServiceNames.NotCall;

    internal static bool Allowed(string call) => call is "erlang:get/1" or "erlang:put/2"
        or "erlang:band/2" or "erlang:bor/2" or "erlang:bsr/2" or RemainderCall
        or "erlang:erase/1" or "erlang:abs/1" or "erlang:trunc/1"
        or "error_logger:info_msg/2" or "ets:tab2list/1" or "ets:update_counter/3"
        or "lists:member/2" or "mnesia_kernel_sup:supervisor_timeout/1"
        or "ssl_admin_sup:manager_opts/0" or "tftp_sup:start_link/1";
}
