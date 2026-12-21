namespace Erlang;

internal sealed record ErlDriverLoadOptions(
    bool KillPorts,
    ErlDriverWait Monitor,
    ErlDriverWait Reload
)
{
    // Source ordering: complete options validation, then name, then native path.
    // Duplicate monitor/reload are last-wins; driver flags accumulate by OR.
    internal static ErlDriverLoadOptions Parse(Term value, CancellationToken cancellation)
    {
        bool killPorts = false;
        ErlDriverWait monitor = ErlDriverWait.None;
        ErlDriverWait reload = ErlDriverWait.None;
        while (value is Cons cell)
        {
            cancellation.ThrowIfCancellationRequested();
            if (cell.Head is not TupleTerm { Items.Count: 2 } option || option.Items[0] is not Atom key)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            switch (key.Name)
            {
                case ErlDriverNames.DriverOptions:
                    Term flags = option.Items[1];
                    while (flags is Cons flag)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (flag.Head is not Atom { Name: ErlDriverNames.KillPorts })
                            throw new ErlangException(ErlangErrorReasons.BadArgument);
                        killPorts = true;
                        flags = flag.Tail;
                    }
                    if (flags is not Nil) throw new ErlangException(ErlangErrorReasons.BadArgument);
                    break;
                case ErlDriverNames.Monitor:
                    monitor = ReadWait(option.Items[1]);
                    break;
                case ErlDriverNames.Reload:
                    reload = ReadWait(option.Items[1]);
                    break;
                default:
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
            value = cell.Tail;
        }
        if (value is not Nil) throw new ErlangException(ErlangErrorReasons.BadArgument);

        return new(killPorts, monitor, reload);
    }

    internal static ErlDriverWait ReadWait(Term value) => value switch
    {
        Atom { Name: ErlDriverNames.PendingDriver } => ErlDriverWait.PendingDriver,
        Atom { Name: ErlDriverNames.Pending } => ErlDriverWait.Pending,
        _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
    };
}
