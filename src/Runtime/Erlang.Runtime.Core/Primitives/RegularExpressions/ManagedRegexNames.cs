namespace Erlang;

internal static class ManagedRegexNames
{
    internal const string Source = "re.erl";
    internal const int UnicodeCompile = 1748;
    internal const int UnicodeRun = 1761;
    internal const int MaximumPattern = 4096;
    internal const int MaximumSubject = 1048576;
    internal const int DeadlineMilliseconds = 250;
    internal const string Option = "Managed re for filename matching supports only compile/2 with [] or [unicode] and run/3 with [{capture,none}] or global binary subcaptures";
    internal const string Subcaptures = "all_but_first";
    internal const string AnyUnicodeDot = @"(?:[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\uD800-\uDFFF\r\n\v\f\x85\u2028\u2029])";
    internal const string AnyByteDot = @"[^\r\n\v\f\x85]";
    internal const string NonemptyStart = @"\G(?:";
    internal const string NonemptyEnd = @")(?!\G)";
    internal const int CaptureLimit = 65536;
    internal const string Syntax = "The requested PCRE syntax is outside the managed filename matcher";
    internal const string Limit = "The managed filename regex size limit was exceeded";
    internal const string Timeout = "The managed filename regex execution deadline was exceeded";
    internal const string InvalidUtf8 = "This invalid UTF-8 pattern is outside the managed filename matcher";
    internal const string InvalidByte = "UTF-8 error: illegal byte (0xfe or 0xff)";
    internal const string MissingClosing = "missing closing parenthesis";
    internal const string UnmatchedClosing = "unmatched closing parenthesis";
    internal const string UnfinishedClass = "missing terminating ] for character class";
    internal const string ReversedClass = "range out of order in character class";
    internal const string ReversedBound = "numbers out of order in {} quantifier";
    internal const string Repetition = "quantifier does not follow a repeatable item";
    internal const string TerminalEscape = "\\ at end of pattern";
    internal const string ScalarDot = @"(?:[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\uD800-\uDFFF\n])";
    internal const string NegatedStart = @"(?:[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\uD800-\uDFFF";
    internal const string DigitClass = "[0-9]";
    internal const string WordClass = "[a-zA-Z_0-9]";
    internal const string SpaceClass = @"[\x09-\x0D ]";
    internal const string OpenGroup = "(?:";
    internal const string BoundCharacters = "0123456789,";
    internal const string ClosedNegation = "])";
    internal const int IllegalByte = 0xfe;
}
