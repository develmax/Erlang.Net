namespace Erlang.Tests;

internal static class FreadOtpTestNames
{
    internal const string Owners = "runtime/otp-fread-managed-closure";
    internal const string Fields = "runtime/otp-fread-fields-and-remainders";
    internal const string Radices = "runtime/otp-fread-radix-bounds";
    internal const string Continuation = "runtime/otp-fread-resume-and-eof";
    internal const string Rejection = "runtime/otp-fread-invalid-continuation-stack";
    internal const string Concurrent = "runtime/otp-fread-concurrent-continuations";
    internal const string Failure = "Unexpected input conversion result, error or module selection.";
    internal const string Read = "fread";
    internal const string Success = "ok";
    internal const string Error = "error";
    internal const string IntegerError = "integer";
    internal const string BasedError = "based";
    internal const string CharacterError = "character";
    internal const string FormatError = "format";
    internal const string More = "more";
    internal const string Done = "done";
    internal const string EndOfFile = "eof";
    internal const string Ignored = "ignored";
    internal const string Malformed = "bad";
    internal const string Clause = "function_clause";
    internal const string SourceFile = "file";
    internal const string SourceLine = "line";
    internal const string Filename = "io_lib_fread.erl";
    internal const int ContinuationLine = 56;
    internal const int Exports = 2;
    internal const int Dependencies = 2;
    internal const int Workers = 8;

    internal static readonly (string Name, int Arity)[] Helpers =
    [
        ("fread_collect", 5),
        ("fread_line", 6),
        ("fread", 4),
        ("fread_skip_white", 4),
        ("fread_field", 1),
        ("fread_field", 3),
        ("fread_field", 4),
        ("fread1", 8),
        ("fread1", 7),
        ("fread_float", 6),
        ("fread_integer", 7),
        ("fread_unsigned", 7),
        ("fread_based", 7),
        ("fread_sign_char", 5),
        ("fread_string", 6),
        ("fread_atom", 6),
        ("fread_chars", 6),
        ("fread_chars", 3),
        ("fread_chars", 4),
        ("fread_int_cs", 2),
        ("fread_float_cs", 2),
        ("fread_float_cs_1", 3),
        ("fread_float_cs_2", 3),
        ("fread_string_cs", 3),
        ("fread_skip_white", 1),
        ("fread_skip_white", 2),
        ("fread_skip_latin1_nonwhite", 3),
        ("fread_skip_nonwhite", 3),
        ("fread_sign", 3),
        ("fread_base", 2),
        ("fread_digits", 3),
        ("fread_digits", 4),
        ("fread_result", 3),
        ("fread_error", 1)
    ];
}
