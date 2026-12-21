using Erlang;

namespace Erlang.Tests;

internal static class DistributionStateAtoms
{
    internal static readonly Atom Module = Term.A(DistributionStateNames.ModuleName);
    internal static readonly Atom Abort = Term.A(DistributionStateNames.AbortFunction);
    internal static readonly Atom Remote = Term.A(DistributionStateNames.Remote);
    internal static readonly Atom Other = Term.A(DistributionStateNames.Other);
    internal static readonly Atom BadHandle = Term.A(DistributionStateNames.MalformedHandle);
    internal static readonly Atom True = Term.A(ErlangBooleanAtoms.True);
    internal static readonly Atom False = Term.A(ErlangBooleanAtoms.False);
    internal static readonly Atom BadArgument = Term.A(ErlangErrorReasons.BadArgument);
    internal static readonly Atom Undefined = Term.A(DistributionStateNames.Undefined);
    internal static readonly Atom Killed = Term.A(ProcessExitReasons.Killed);
    internal static readonly Atom Ok = Term.A(DistributionStateNames.Success);
    internal static readonly Term NativeInfo = Term.List(Term.Tuple(
        Term.A(DistributionStateNames.ErrorInfo),
        new MapTerm([new(Term.A(DistributionStateNames.InfoModule), Term.A(DistributionStateNames.NativeFormatter))])
    ));
}
