namespace Erlang.Compiler;

public static partial class Execution
{
    private sealed record InlineFrame(ProcessContext Context, Action<int, IReadOnlyDictionary<string, Term>> Visit);

    private static readonly AsyncLocal<InlineFrame?> InlineScope = new();

    public static async ValueTask<Term> EvaluateDebugAsync(
        Expr expression,
        ProcessContext context,
        Action<int, IReadOnlyDictionary<string, Term>> visit)
    {
        var previous = InlineScope.Value;
        InlineScope.Value = new InlineFrame(context, visit);
        try
        {
            return await EvaluateAsync(expression, context);
        }
        finally
        {
            InlineScope.Value = previous;
        }
    }

    private static void VisitInlineCall(ProcessContext context, int line, Dictionary<string, Term> bindings)
    {
        if (InlineScope.Value is { } frame && ReferenceEquals(frame.Context, context))
            frame.Visit(line, new Dictionary<string, Term>(bindings, StringComparer.Ordinal));
    }
}
