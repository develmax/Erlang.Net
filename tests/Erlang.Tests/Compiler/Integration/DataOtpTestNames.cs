namespace Erlang.Tests;

internal static class DataOtpTestNames
{
    internal const string Owners = "runtime/data-otp/ucs-owners-private-helpers-and-dependencies";
    internal const string Predicates = "runtime/data-otp/ucs-predicate-boundaries";
    internal const string Wide = "runtime/data-otp/ucs4-signed-byte-order";
    internal const string Narrow = "runtime/data-otp/ucs2-signed-byte-order-and-tail";
    internal const string Surrogates = "runtime/data-otp/utf16-pairs-and-replacements";
    internal const string Malformed = "runtime/data-otp/truncated-input-with-logger";
    internal const string MissingConfig = "runtime/data-otp/missing-logger-config";
    internal const string Utf8 = "runtime/data-otp/utf8-noncanonical-and-incomplete-input";
    internal const string Legacy = "runtime/data-otp/latin9-character-replacements";
    internal const string Delegation = "runtime/data-otp/charset-aliases-and-rejection";
    internal const string Nested = "runtime/data-otp/nested-named-funs-and-invalid-tail";
    internal const string Deep = "runtime/data-otp/long-binary-with-improper-tail";
    internal const string Failure = "Generated xmerl character conversion failed.";
    internal const string IsIso = "is_iso10646";
    internal const string IsUnicode = "is_unicode";
    internal const string IsBmp = "is_bmpchar";
    internal const string LatinVisible = "is_visible_latin1";
    internal const string IsInCharset = "is_incharset";
    internal const string ToUnicode = "to_unicode";
    internal const string ToUcs4Le = "to_ucs4le";
    internal const string FromUcs4Be = "from_ucs4be";
    internal const string FromUcs4Le = "from_ucs4le";
    internal const string ToUcs2Be = "to_ucs2be";
    internal const string FromUcs2Be = "from_ucs2be";
    internal const string FromUcs2Le = "from_ucs2le";
    internal const string FromUtf16Be = "from_utf16be";
    internal const string FromUtf16Le = "from_utf16le";
    internal const string ToUtf16Be = "to_utf16be";
    internal const string ToUtf16Le = "to_utf16le";
    internal const string FromUtf8 = "from_utf8";
    internal const string ToUtf8 = "to_utf8";
    internal const string FromLatin9 = "from_latin9";
    internal const string LatinAlias = "iso-8859-15";
    internal const string AsciiAlias = "ansi_x3.4-1968";
    internal const string Marker = "tail";
    internal const string Unknown = "unknown_encoding";
    internal const string BadCode = "bad_character_code";
    internal const string BadUtf = "bad_utf8_character_code";
    internal const string Ucs = "ucs";
    internal const string InvalidUtf16 = "not_utf16be";
    internal const string InvalidUcs2 = "not_ucs2le";
    internal const string InvalidUcs4 = "not_ucs4be";
    internal const string FlatMap = "flatmap_1";
    internal const string Lists = "lists";
    internal const int GrinningFace = 0x1F600;
    internal const int FirstSurrogate = 0xD800;
    internal const int OutsideUnicode = 0x110000;
    internal const int Length = 4096;
    internal const int Exports = 31;
    internal const int Helpers = 18;
    internal const int Dependencies = 3;

    internal static readonly (string Function, int Arity)[] Private =
    [
        ("latin9_to_ucs4", 1),
        ("char_to_ucs4be", 1),
        ("char_to_ucs4le", 1),
        ("char_to_ucs2be", 1),
        ("char_to_ucs2le", 1),
        ("char_to_utf16be", 1),
        ("char_to_utf16le", 1),
        ("char_to_utf8", 1),
        (FromUcs4Be, 3),
        (FromUcs4Le, 3),
        (FromUcs2Be, 3),
        (FromUcs2Le, 3),
        (FromUtf16Be, 3),
        (FromUtf16Le, 3),
        ("expand_utf8", 1),
        ("expand_utf8_1", 3),
        ("test_charset", 2),
        ("ucs_error", 3)
    ];
}
