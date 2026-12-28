internal static class DirectOtpDataNames
{
    internal const string Verbose = "verbose";
    internal const string ReportWarnings = "report_warnings";
    internal const string WarnUnusedVariables = "warn_unused_vars";
    internal const string All = "all";
    internal const string AllItems = "lists:all/2";
    internal const string FlatMap = "lists:flatmap/2";

    internal const string XmlLibrary = "xmerl_lib";
    internal const string VariableMap = "lists:map/2";
    internal const string TupleSize = "erlang:tuple_size/1";
    internal const string IntegerRange = "erlang:is_integer/3";
    internal const string ParseRadix = "erlang:list_to_integer/2";
    internal const string Strings = "string";

    internal static bool Allowed(string key) => key is AllItems or FlatMap or VariableMap or ParseRadix or IntegerRange
        or "erlang:binary_to_list/1" or "erlang:list_to_binary/1" or "error_logger:error_msg/2"
        or "xmerl_ucs:from_utf16be/1" or "xmerl_ucs:from_utf16le/1" or "xmerl_ucs:from_utf8/1"
        or "xmerl_ucs:from_ucs4be/1" or "xmerl_ucs:from_ucs4le/1"
        or "xmerl_lib:is_letter/1" or "xmerl_lib:is_namechar/1"
        or "xmerl_lib:empty_tag/2" or "xmerl_lib:end_tag/1" or "xmerl_lib:start_tag/2"
        or "xmerl_lib:export_cdata/1" or "xmerl_lib:export_comment/1" or "xmerl_lib:export_text/1"
        or "xmerl_lib:find_attribute/2" or "xmerl_lib:is_empty_data/1" or "xmerl_lib:markup/3"
        or "lists:duplicate/2" or "error_logger:warning_msg/2"
        or "lists:sublist/3" or "erlang:list_to_float/1" or "erlang:list_to_integer/1" or "string:tokens/2";
}
