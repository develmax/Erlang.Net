using M = Erlang.DirectOtpModuleNames;

namespace Erlang.Tests;

internal static class XmlExportOtpTestNames
{
    internal const string Inheritance = "runtime/xml-export/inheritance-and-search-order";
    internal const string ExplicitOnly = "runtime/xml-export/missing-owner-has-no-fallback";
    internal const string Nested = "runtime/xml-export/nested-iolist-preserves-escaping";
    internal const string Unhandled = "runtime/xml-export/unhandled-text-produces-exit";
    internal const string Processing = "runtime/xml-export/processing-instruction-carries-state";
    internal const string Cycle = "runtime/xml-export/inheritance-cycle-is-rejected";
    internal const string Forward = "runtime/xml-export/alias-redefine-and-guest-yield";
    internal const string Root = "runtime/xml-export/validator-root-and-record-shapes";
    internal const string MutableRules = "runtime/xml-export/dtd-read-after-write";
    internal const string Stack = "runtime/xml-export/failed-validation-retains-caught-stack";

    internal const string Callbacks = "callbacks";
    internal const string ExportElement = "export_element";
    internal const string SimpleElement = "export_simple_element";
    internal const string Text = "text";
    internal const string TextTag = "#text#";
    internal const string Unknown = "unknown_tag";
    internal const string Instruction = "xmlPI";
    internal const string Inherit = "#xml-inheritance#";
    internal const string CycleReason = "cyclic_inheritance";
    internal const string Check = "check_inheritance";
    internal const string CycleOwner = "xml_export_cycle_test";
    internal const string Fixture = "xml_export_alias_test";
    internal const string Alias = "#xml-alias#";
    internal const string Redefine = "#xml-redefine#";
    internal const string Validator = "validate";
    internal const string Document = "do_validation";
    internal const string NotElement = "no_xml_element";
    internal const string UnknownElement = "unknown_element";
    internal const string Mismatch = "mismatched_root_element";
    internal const string Scanner = "xmerl_scanner";
    internal const string Undefined = "undefined";
    internal const string StandaloneNo = "no";
    internal const string Internal = "internal";
    internal const string RuleTable = "xml_rule_test";
    internal const string Definition = "elem_def";
    internal const string Empty = "empty";
    internal const string Exit = "EXIT";
    internal const string RecordError = "badrecord";

    internal const int Exports = 11;
    internal const int Dependencies = 7;
    internal const int Hidden = 54;
    internal const int CallbackLine = 436;
    internal const int CheckLine = 453;
    internal const int ValidationLine = 44;
    internal const int DocumentLine = 60;
    internal const int TagArity = 4;
    internal const int ScannerSize = 39;
    internal const int StandaloneField = 3;
    internal const int RootField = 6;
    internal const int DtdField = 7;
    internal const int RulesField = 11;
    internal const int ContentField = 9;

    internal static readonly (string Owner, string Name, int Arity)[] Private =
    [
        (M.Name_xmerl, "export_simple1", 3),
        (M.Name_xmerl, "export1", 3),
        (M.Name_xmerl, "tagdef", 5),
        (M.Name_xmerl, "callbacks", 2),
        (M.Name_xmerl, "check_inheritance", 2),
        (M.Name_xmerl, "apply_text_cb", 2),
        (M.Name_xmerl, "apply_cdata_cb", 2),
        (M.Name_xmerl, "apply_comment_cb", 2),
        (M.Name_xmerl, "apply_tag_cb", 3),
        (M.Name_xmerl, "apply_cb", 4),
        (M.Name_xmerl, "apply_cb", 5),
        (M.Name_xmerl, "apply_cb", 6),
        (M.Name_xmerl_validate, "do_validation", 4),
        (M.Name_xmerl_validate, "check_direct_ws_SDD", 2),
        (M.Name_xmerl_validate, "ws_action_mode", 3),
        (M.Name_xmerl_validate, "element_content", 1),
        (M.Name_xmerl_validate, "read_rules", 2),
        (M.Name_xmerl_validate, "valid_attributes", 3),
        (M.Name_xmerl_validate, "valid_attribute", 7),
        (M.Name_xmerl_validate, "vc_Name_Token_IDREFS", 2),
        (M.Name_xmerl_validate, "valid_nmtoken_value", 2),
        (M.Name_xmerl_validate, "valid_IDREFS", 2),
        (M.Name_xmerl_validate, "single_ID_definition", 1),
        (M.Name_xmerl_validate, "check_SDD_validity", 4),
        (M.Name_xmerl_validate, "search_attr", 2),
        (M.Name_xmerl_validate, "is_attribute_exist", 2),
        (M.Name_xmerl_validate, "test_attribute_value", 4),
        (M.Name_xmerl_validate, "valid_contents", 5),
        (M.Name_xmerl_validate, "parse", 5),
        (M.Name_xmerl_validate, "parse_any", 3),
        (M.Name_xmerl_validate, "choice", 5),
        (M.Name_xmerl_validate, "plus", 5),
        (M.Name_xmerl_validate, "star", 6),
        (M.Name_xmerl_validate, "question", 4),
        (M.Name_xmerl_validate, "seq", 5),
        (M.Name_xmerl_validate, "seq2", 6),
        (M.Name_xmerl_validate, "el_name", 1),
        (M.Name_xmerl_validate, "parse_pcdata", 1),
        (M.Name_xmerl_validate, "parse_pcdata", 2),
        (M.Name_xmerl_validate, "whitespace", 1),
        (M.Name_xmerl_validate, "whitespace_action", 2),
        (M.Name_xmerl_validate, "whitespace_remove", 2),
        (M.Name_xmerl_validate, "ws_action", 2),
        (M.Name_xmerl_validate, "scan_name", 2),
        (M.Name_xmerl_validate, "-valid_attributes/3-fun-0-", 2),
        (M.Name_xmerl_validate, "-valid_attributes/3-fun-1-", 4),
        (M.Name_xmerl_validate, "-valid_attributes/3-fun-2-", 3),
        (M.Name_xmerl_validate, "-valid_nmtoken_value/2-fun-0-", 2),
        (M.Name_xmerl_validate, "-test_attribute_value/4-fun-1-", 3),
        (M.Name_xmerl_validate, "-test_attribute_value/4-fun-0-", 3),
        (M.Name_xmerl_validate, "-test_attribute_value/4-fun-2-", 3),
        (M.Name_xmerl_validate, "-test_attribute_value/4-fun-3-", 4),
        (M.Name_xmerl_validate, "-test_attribute_value/4-fun-4-", 3),
        (M.Name_xmerl_validate, "-valid_contents/5-fun-0-", 1),
    ];
}
