internal static class MarkupCheckNames
{
    internal const string StreamCase = "xml_stream";
    internal const string Read = "hd";
    internal const string Done = "done";
    internal const string Map = "mapxml";
    internal const string Absolute = "abs";
    internal const string Expand = "expand_content";
    internal const string Strings = "string";
    internal const string Characters = "unicode";
    internal const string CharacterUtility = "unicode_util";
    internal static readonly string[] StringImports = [DirectCheckNames.ErlangModule, DirectCheckNames.Lists, Characters, CharacterUtility];
    internal static readonly string[] CharacterImports = [DirectCheckNames.Lists, CharacterUtility];

    internal const string Transform = "xml_transform";
    internal const string Library = "xmerl_lib";
    internal const string PathScanner = "xmerl_xpath_scan";
    internal const string AddressParser = "xmerl_uri";
    internal const string Html = "xmerl_html";
    internal const string OtpSgml = "xmerl_otpsgml";
    internal const string Sgml = "xmerl_sgml";
    internal const string Xml = "xmerl_xml";
    internal const string Indented = "xmerl_xml_indent";

    internal static bool Source(string target)
        => target is "expand_attributes" or Expand or "normalize_content";

    internal static bool Allowed(string target, string callback, int arity)
        => (target, callback, arity) is (Map, Absolute, 1) or ("foldxml", "max", 2) or ("mapfoldxml", "append_element", 2);
}
