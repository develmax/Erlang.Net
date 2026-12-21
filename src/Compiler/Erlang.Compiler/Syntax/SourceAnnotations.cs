namespace Erlang.Compiler;

internal static class SourceAnnotations
{
    private const string AnnotationLocation = "location";
    private const string AnnotationText = "text";

    private const string QuotedMaybe = "'" + ErlangKeywords.Maybe + "'";
    private const string QuotedElse = "'" + ErlangKeywords.Else + "'";

    internal static Term AbstractAnnotation(Token token, string source)
    {
        Term location = Annotation(token, source);
        string? spelling = token is { Kind: LexerTokenKinds.QuotedAtom } ? token.Text switch
        {
            ErlangKeywords.Maybe => QuotedMaybe,
            ErlangKeywords.Else => QuotedElse,
            _ => null
        } : null;

        return spelling is not null && source.AsSpan(token.Start, token.End - token.Start).SequenceEqual(spelling)
            ? WithTextAnnotation(location, spelling)
            : location;
    }

    internal static Term TypeSourceAnnotation(ReadOnlySpan<char> source, Term location)
    {
        // OTP epp:keep_ftr_keywords retains only the exact quoted spelling.
        if (source.StartsWith(QuotedMaybe, StringComparison.Ordinal))
        {
            return WithTextAnnotation(location, QuotedMaybe);
        }
        if (source.StartsWith(QuotedElse, StringComparison.Ordinal))
        {
            return WithTextAnnotation(location, QuotedElse);
        }

        return location;
    }

    private static Term WithTextAnnotation(Term location, string spelling) =>
        Term.List(
            Term.Tuple(Term.A(AnnotationText), Term.String(spelling)),
            Term.Tuple(Term.A(AnnotationLocation), location)
        );

    internal static Term Annotation(Token token, string source)
    {
        int beginning = token.PreprocessorColumnStart
            ?? (token.Start == 0 ? 0 : source.LastIndexOf('\n', token.Start - 1) + 1);
        int column = 1;
        foreach (var _ in source.AsSpan(beginning, token.Start - beginning).EnumerateRunes())
        {
            column++;
        }

        return Term.Tuple(Term.I(token.PreprocessorLine), Term.I(column));
    }
}
