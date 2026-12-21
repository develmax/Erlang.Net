namespace Erlang;

internal sealed class SourceStatementRoots : IDisposable
{
    private readonly OwnedTermInvocation invocation;
    private ProcessTermFrame lexical;
    private readonly int watermark;

    internal SourceStatementRoots(OwnedTermInvocation invocation)
    {
        this.invocation = invocation;
        watermark = invocation.Frame.SourceWatermark511;
        lexical = invocation.Frame.EnterSourceLexicalRoots511();
    }

    internal void PublishCompletedStatement(IReadOnlyList<Term> lexicalRoots)
        => lexical = invocation.Frame.PublishLexicalAndRetire511(
            lexical,
            watermark,
            invocation.ResultSlot507,
            lexicalRoots
        );

    public void Dispose() => lexical.Dispose();
}
