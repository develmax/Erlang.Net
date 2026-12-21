namespace Erlang;

internal sealed record ErlDriverUnloadOptions(bool KillPorts, ErlDriverWait Monitor)
{
    internal static ErlDriverUnloadOptions Parse(Term value, CancellationToken cancellation)
    {
        bool killPorts = false;
        ErlDriverWait monitor = ErlDriverWait.None;
        while (value is Cons cell)
        {
            cancellation.ThrowIfCancellationRequested();
            if (cell.Head is Atom { Name: ErlDriverNames.KillPorts }) killPorts = true;
            else if (cell.Head is TupleTerm { Items.Count: 2 } option
                && option.Items[0] is Atom { Name: ErlDriverNames.Monitor })
                monitor = ErlDriverLoadOptions.ReadWait(option.Items[1]);
            else throw new ErlangException(ErlangErrorReasons.BadArgument);
            value = cell.Tail;
        }
        if (value is not Nil) throw new ErlangException(ErlangErrorReasons.BadArgument);

        return new(killPorts, monitor);
    }
}
