namespace Erlang;

internal static class Base64Names
{
    internal const string Module = "base64";
    internal const string Disabled = "false";
    internal const string Invalid = "bad";
    internal const string PaddingMarker = "eq";
    internal const string General = "general";
    internal const string Message = "data to decode is missing final = padding characters, if this is intended, use the `padding => false` option";
    internal const string StandardAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    internal const string UrlAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
    internal const string Encode = "encode";
    internal const string EncodeToString = "encode_to_string";
    internal const string Decode = "decode";
    internal const string DecodeToString = "decode_to_string";
    internal const string MimeDecode = "mime_decode";
    internal const string MimeDecodeToString = "mime_decode_to_string";
    internal const string FormatError = "format_error";
    internal const string Mode = "mode";
    internal const string Urlsafe = "urlsafe";
    internal const string Padding = "padding";
    internal const string MissingPadding = "missing_padding";
    internal const string Badarg = "badarg";
    internal const string Badarith = "badarith";
    internal const string CaseClause = "case_clause";
}
