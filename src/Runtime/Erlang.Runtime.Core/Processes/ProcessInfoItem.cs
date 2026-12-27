namespace Erlang;

internal sealed record ProcessInfoItem(Term Key, string Name, Term? DictionaryKey = null)
{
    public static ProcessInfoItem Parse(Term key)
    {
        if (key is Atom atom && ProcessInfoAtoms.IsSupported(atom))
            return new(key, atom.Name);
        if (key is TupleTerm { Items.Count: 2 } tuple && tuple.Items[0] is Atom { Name: ProcessInfoNames.Dictionary })
            return new(key, ProcessInfoNames.Dictionary, tuple.Items[1]);

        throw new ErlangException(ErlangErrorReasons.BadArgument);
    }

    internal bool RequiresDeferredSnapshot => Name is ProcessBinaryInfoNames.Binary or ProcessInfoResourceNames.MagicReference
        or ProcessDisplayNames.Backtrace;

    // OTP 29.2.1 erl_bif_info.c pi_args, ERTS_PI_FLAG_FORCE_SIG_SEND.
    internal bool ForcesSignal => RequiresDeferredSnapshot || Name is ProcessInfoLogicalNames.Suspending
        or ProcessInfoNames.Links or ProcessInfoNames.Label or ProcessInfoNames.Dictionary or ProcessInfoNames.Messages
        or ProcessInfoResourceNames.Memory or ProcessInfoResourceNames.TotalHeapSize or ProcessInfoNames.Monitors
        or ProcessInfoNames.MonitoredBy or ProcessInfoNames.CurrentFunction or ProcessInfoNames.CurrentLocation
        or ProcessInfoNames.CurrentStackTrace;

    public bool RequiresOwnerSnapshot => ForcesSignal || Name is ProcessInfoNames.CatchLevel or ProcessInfoNames.MessageQueueLength
        or ProcessInfoResourceNames.Trace or ProcessInfoResourceNames.SequentialTraceToken or ProcessInfoNames.Status;
}
