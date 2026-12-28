internal static class DirectOtpXmlNames
{
    internal const string Module = "xmerl";
    internal const string Validate = "xmerl_validate";
    internal const string Whitespace = "whitespace";
    internal static readonly int[] Spaces = [' ', '\r', '\n', '\t'];
    internal const string CheckDocument = "validate";
    internal const string CheckElement = "do_validation";
    internal const string CheckAttributes = "valid_attributes";
    internal const string Parse = "parse";
    internal const string ParseAny = "parse_any";
    internal const string Inherit = "#xml-inheritance#";
    internal const string CheckInheritance = "check_inheritance";
    internal const string CallbackList = "callbacks";
    internal const string Dispatch = "apply_cb";
    internal const string Tag = "tagdef";
    internal const string ExportDocument = "export1";
    internal const string ExportElement = "export_element";
    internal const string DispatchTag = "apply_tag_cb";
    internal const string DispatchText = "apply_text_cb";
    internal const string DispatchCdata = "apply_cdata_cb";
    internal const string DispatchComment = "apply_comment_cb";
    internal const string Element = "#element#";
    internal const string Member = "member";
    internal const string Exported = "function_exported";
    internal const string Apply = "apply";
    internal const string ExportedCall = "erlang:function_exported/3";

    internal const int DispatchArity = 6;
    internal static readonly int[] ArgumentCounts = [1, 4, 5];

    // OTP emits separate function_clause shims for each captured callback.
    internal static string? ClauseName(string name) => name switch
    {
        "-valid_attributes/3-fun-0-" => "-valid_attributes/3-inlined-1-",
        "-valid_attributes/3-fun-1-" => "-valid_attributes/3-inlined-2-",
        "-valid_attributes/3-fun-2-" => "-valid_attributes/3-inlined-0-",
        _ => null
    };

    internal static bool Allowed(string module, string key) => module switch
    {
        Module => key is "xmerl_lib:expand_content/1" or "xmerl_lib:expand_content/3"
            or "xmerl_lib:expand_attributes/3" or "xmerl_lib:expand_element/1"
            or DirectOtpSsaNames.Apply or ExportedCall,
        Validate => key is "ets:lookup/2" or "lists:dropwhile/2" or "lists:keysearch/3"
            or "lists:flatten/1" or "lists:foreach/2" or "erlang:list_to_atom/1" or "erlang:++/2",
        _ => false
    };
}
