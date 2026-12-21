namespace Erlang;

internal sealed class BeamOwnedTemporary : IDisposable
{
    private readonly ProcessTermFrame frame;

    internal BeamOwnedTemporary(ProcessContext context, Term graph)
    {
        frame = context.TermHeap506.Enter();
        try
        {
            frame.SetLocalGraph507(frame.Reserve(), graph);
        }
        catch
        {
            frame.Dispose();
            throw;
        }
    }

    public void Dispose() => frame.Dispose();
}
