using M = Erlang.DirectOtpModuleNames;

namespace Erlang.Tests;

internal static class MarkupOtpTestNames
{
    internal const string Owners = "runtime/markup-otp/selected-owners-and-private-helpers";
    internal const string Reachable = "runtime/markup-otp/required-owners-only";
    internal const string Elements = "runtime/markup-otp/elements-attributes-and-simplification";
    internal const string Charset = "runtime/markup-otp/detected-charsets-and-invalid-utf8";
    internal const string Classes = "runtime/markup-otp/xml-name-classes-and-boundaries";
    internal const string Schema = "runtime/markup-otp/facets-and-qualified-schema-types";
    internal const string Escapes = "runtime/markup-otp/escaped-attribute-and-text-content";
    internal const string Render = "runtime/markup-otp/xml-html-and-sgml-renderers";
    internal const string Indentation = "runtime/markup-otp/indentation-tail-and-source-frames";
    internal const string Tokens = "runtime/markup-otp/xpath-tokens-and-axis-rejection";
    internal const string Numbers = "runtime/markup-otp/xpath-numbers-and-float-errors";
    internal const string Addresses = "runtime/markup-otp/uri-schemes-and-percent-escaping";
    internal const string BadSegment = "runtime/markup-otp/uri-nibble-construction-failure";
    internal const string Streaming = "runtime/markup-otp/attribute-and-text-stream-order";
    internal const string Visitors = "runtime/markup-otp/tree-visitors-and-accumulator-order";
    internal const string UpdatedTree = "runtime/markup-otp/preorder-mapfold-with-replaced-children";
    internal const string CallFailures = "runtime/markup-otp/tail-and-continuation-badfun-stacks";
    internal const string Lifetime = "runtime/markup-otp/callback-lifetimes-across-reduction-yields";

    internal const string Failure = "Generated XML data contract failed.";
    internal const string Dispatcher = "xmerl";
    internal const string ErlangModule = "erlang";
    internal const string Lists = "lists";
    internal const string Strings = "string";
    internal const string Characters = "unicode";
    internal const string CharacterUtility = "unicode_util";
    internal const string ExpandElement = "expand_element";
    internal const string NormalizeElement = "normalize_element";
    internal const string SimplifyElement = "simplify_element";
    internal const string ExpandContent = "expand_content";
    internal const string ExpandAttributes = "expand_attributes";
    internal const string FindAttribute = "find_attribute";
    internal const string DetectCharset = "detect_charset";
    internal const string AutoDetect = "autodetect";
    internal const string IsChar = "is_char";
    internal const string IsName = "is_name";
    internal const string IsNcName = "is_ncname";
    internal const string IsLetter = "is_letter";
    internal const string IsNameCharacter = "is_namechar";
    internal const string IsFacet = "is_facet";
    internal const string IsBuiltin = "is_builtin_simple_type";
    internal const string IsXsdString = "is_xsd_string";
    internal const string SchemaNamespace = "http://www.w3.org/2001/XMLSchema";
    internal const string QualifiedType = "integer";
    internal const string IdType = "ID";
    internal const string MinLength = "minLength";
    internal const string ExportText = "export_text";
    internal const string ExportAttribute = "export_attribute";
    internal const string ExportCdata = "export_cdata";
    internal const string XmlElement = "xmlElement";
    internal const string XmlAttribute = "xmlAttribute";
    internal const string XmlText = "xmlText";
    internal const string ElementTag = "#element#";
    internal const string CdataTag = "#cdata#";
    internal const string Paragraph = "p";
    internal const string Parent = "root";
    internal const string Value = "value";
    internal const string Item = "item";
    internal const string Leaf = "leaf";
    internal const string Key = "id";
    internal const string Marker = "changed";
    internal const string Break = "br";
    internal const string Strong = "strong";
    internal const string Ok = "ok";
    internal const string Invalid = "bad";
    internal const string Tail = "tail";
    internal const string Done = "done";
    internal const string Auto = "auto";
    internal const string Iso = "iso-10646-utf-1";
    internal const string MapXml = "mapxml";
    internal const string FoldXml = "foldxml";
    internal const string MapFoldXml = "mapfoldxml";
    internal const string Read = "hd";
    internal const string ScannerTokens = "tokens";
    internal const string ScannerAxis = "axis";
    internal const string ScannerNumber = "scan_number";
    internal const string NumberToken = "number";
    internal const string NameToken = "name";
    internal const string AxisToken = "axis";
    internal const string AttributeAxis = "attribute";
    internal const string LiteralToken = "literal";
    internal const string EndToken = "$end";
    internal const string Open = "[";
    internal const string Close = "]";
    internal const string Assignment = "=";
    internal const string Qualifier = "::";
    internal const string First = "a";
    internal const string Second = "b";
    internal const string Parse = "parse";
    internal const string Resolve = "resolve";
    internal const string Https = "https";
    internal const string Http = "http";
    internal const string Ftp = "ftp";
    internal const string Sip = "sip";
    internal const string Sms = "sms";
    internal const string None = "none";
    internal const string DecimalToHex = "dec2hex";
    internal const string BitCause = "cause";
    internal const string BitType = "type";
    internal const string IntegerKind = "integer";
    internal const string Info = "error_info";
    internal const string Module = "module";
    internal const string Function = "function";
    internal const string Formatter = "format_bs_fail";
    internal const string ErrorLibrary = "erl_erts_errors";
    internal const string Extension = ".erl";
    internal const string Projection = "-#element#/5-lc$^0/1-0-";
    internal const string FloatParser = "list_to_float";
    internal const string ListMap = "map";

    internal const int PublicEntries = 105;
    internal const int HiddenEntries = 74;
    internal const int DependencyEdges = 21;
    internal const int Iterations = 1024;
    internal const int ProjectionLine = 84;
    internal const int DecimalLine = 474;
    internal const int MapTailLine = 429;
    internal const int MapBodyLine = 422;
    internal const int AxisLine = 190;
    internal const int NameLine = 565;
    internal const int TokenLine = 1;
    internal const int FirstInvalidSurrogate = 55296;
    internal const int MaxLetter = 40869;
    internal const int FirstCombining = 768;
    internal const int DefaultHttpPort = 80;
    internal const int DefaultHttpsPort = 443;
    internal const int DefaultFtpPort = 21;
    internal const int DefaultSipPort = 5060;

    internal static readonly (string Owner, string Name, int Arity)[] Private =
    [
        (M.Name_xmerl_html, "markup", 3),
        (M.Name_xmerl_html, "markup_noend", 3),
        (M.Name_xmerl_html, "forbid_end", 1),
        (M.Name_xmerl_lib, "export_text", 2),
        (M.Name_xmerl_lib, "flatten_text", 2),
        (M.Name_xmerl_lib, "export_cdata", 2),
        (M.Name_xmerl_lib, "export_comment", 2),
        (M.Name_xmerl_lib, "export_attribute", 2),
        (M.Name_xmerl_lib, "expand_element", 4),
        (M.Name_xmerl_lib, "expand_text", 2),
        (M.Name_xmerl_lib, "expand_content", 4),
        (M.Name_xmerl_lib, "expand_value", 1),
        (M.Name_xmerl_lib, "simplify_attributes", 1),
        (M.Name_xmerl_lib, "attributes", 1),
        (M.Name_xmerl_lib, "attr_string", 1),
        (M.Name_xmerl_lib, "autodetect", 2),
        (M.Name_xmerl_lib, "is_name1", 1),
        (M.Name_xmerl_lib, "is_base_char", 1),
        (M.Name_xmerl_lib, "is_ideographic", 1),
        (M.Name_xmerl_lib, "is_combining_char", 1),
        (M.Name_xmerl_lib, "is_digit", 1),
        (M.Name_xmerl_lib, "is_extender", 1),
        (M.Name_xmerl_lib, "to_lower", 2),
        (M.Name_xmerl_lib, "-mapxml/2-fun-0-", 2),
        (M.Name_xmerl_lib, "-foldxml/3-fun-0-", 3),
        (M.Name_xmerl_lib, "-mapfoldxml/3-fun-0-", 3),
        (M.Name_xmerl_otpsgml, "convert_tag", 2),
        (M.Name_xmerl_otpsgml, "convert_aref", 1),
        (M.Name_xmerl_otpsgml, "convert_aref_attrs", 2),
        (M.Name_xmerl_otpsgml, "html_content", 1),
        (M.Name_xmerl_otpsgml, "forbid_end", 1),
        (M.Name_xmerl_uri, "parse_scheme", 1),
        (M.Name_xmerl_uri, "parse_scheme", 2),
        (M.Name_xmerl_uri, "parse_scheme2", 2),
        (M.Name_xmerl_uri, "parse_http", 2),
        (M.Name_xmerl_uri, "scan_pathquery", 1),
        (M.Name_xmerl_uri, "parse_ftp", 2),
        (M.Name_xmerl_uri, "ftp_userinfo", 1),
        (M.Name_xmerl_uri, "ftp_userinfo", 2),
        (M.Name_xmerl_uri, "ftp_userinfo_1", 4),
        (M.Name_xmerl_uri, "parse_sip", 2),
        (M.Name_xmerl_uri, "sip_userinfo", 1),
        (M.Name_xmerl_uri, "scan_parameters", 1),
        (M.Name_xmerl_uri, "scan_parameters2", 3),
        (M.Name_xmerl_uri, "scan_headers", 1),
        (M.Name_xmerl_uri, "parse_sms", 2),
        (M.Name_xmerl_uri, "scan_hostport", 2),
        (M.Name_xmerl_uri, "scan_host", 1),
        (M.Name_xmerl_uri, "scan_host2", 5),
        (M.Name_xmerl_uri, "scan_port", 2),
        (M.Name_xmerl_uri, "scan_abspath", 1),
        (M.Name_xmerl_uri, "scan_pathsegments", 2),
        (M.Name_xmerl_uri, "scan_segment", 2),
        (M.Name_xmerl_uri, "scan_query", 2),
        (M.Name_xmerl_uri, "scan_pchars", 2),
        (M.Name_xmerl_uri, "hex2dec", 1),
        (M.Name_xmerl_uri, "dec2hex", 1),
        (M.Name_xmerl_uri, "nibble2hex", 1),
        (M.Name_xmerl_xml_indent, "is_char", 1),
        (M.Name_xmerl_xml_indent, "indent", 1),
        (M.Name_xmerl_xpath_scan, "tokens", 2),
        (M.Name_xmerl_xpath_scan, "scan_token", 2),
        (M.Name_xmerl_xpath_scan, "operator_name", 3),
        (M.Name_xmerl_xpath_scan, "other_name", 3),
        (M.Name_xmerl_xpath_scan, "node_type_or_function_name", 3),
        (M.Name_xmerl_xpath_scan, "axis", 3),
        (M.Name_xmerl_xpath_scan, "scan_literal", 3),
        (M.Name_xmerl_xpath_scan, "scan_name", 1),
        (M.Name_xmerl_xpath_scan, "scan_prefix", 2),
        (M.Name_xmerl_xpath_scan, "scan_local_part", 2),
        (M.Name_xmerl_xpath_scan, "scan_number", 2),
        (M.Name_xmerl_xpath_scan, "scan_digits", 2),
        (M.Name_xmerl_xpath_scan, "strip_ws", 1),
        (M.Name_xmerl_xpath_scan, "special_token", 1),
    ];
}
