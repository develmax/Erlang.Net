internal static class XmlExportCheckNames
{
    internal const string Run = "--xml-export";
    internal const string Module = "xmerl";
    internal const string Validator = "xmerl_validate";
    internal const string Validation = "validate";
    internal const string Text = "xmerl_text";
    internal const string Rules = "xml_rules";
    internal const string RuleTable = "xml_dtd_rules";
    internal const string ElementRule = "elem_def";
    internal const string Clear = "delete_all_objects";
    internal const string EntityCase = "xml_entity";
    internal const string Entity = "entity";
    internal const string Scanner = "xmerl_scanner";
    internal const string Undefined = "undefined";
    internal const int ScannerSize = 39;
    internal const int RulesField = 11;
    internal const int ReaderField = 27;
    internal const string Fixture = "xml_export_fixture";
    internal const string Cycle = "xml_export_cycle";
    internal const string Inherit = "#xml-inheritance#";
    internal const string Alias = "#xml-alias#";
    internal const string Redefine = "#xml-redefine#";
    internal const string Forward = "forward";
    internal const string Rewrite = "rewrite";
    internal const string Chain = "chain";
    internal const string Carry = "carry";
    internal const string Seen = "seen";
    internal const string Leaf = "leaf";
    internal const string Replacement = "changed";
    internal const string Resolve = "resolve";
    internal const string Known = "known";
    internal const string External = "external";
    internal const string Local = "local";
    internal const string Ndata = "ndata";
    internal const string Raw = "raw";
    internal const int TagArity = 4;
    internal const int ReaderArity = 3;

    internal const int Modules = 10;
    internal const int Entries = 118;
    internal const int Cases = 2842;

    internal static bool Expected(string name, string[] dependencies)
        => name switch
        {
            Module => dependencies is [DirectCheckNames.ErlangModule, DirectCheckNames.Lists, MarkupCheckNames.Library],
            Validator => dependencies is [DirectCheckNames.ErlangModule, ControlCheckNames.Ets,
                DirectCheckNames.Lists, MarkupCheckNames.Library],
            Text => dependencies.Length == 0,
            MarkupCheckNames.Html or MarkupCheckNames.Library or MarkupCheckNames.Sgml or MarkupCheckNames.Xml
                or MarkupCheckNames.OtpSgml or MarkupCheckNames.Indented or DataCheckNames.Unicode => DataCheckNames.Expected(name, dependencies),
            _ => false
        };
}
