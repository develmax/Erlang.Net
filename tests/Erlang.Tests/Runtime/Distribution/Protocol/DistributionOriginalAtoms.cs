using Erlang;

namespace Erlang.Tests;

internal static class DistributionOriginalAtoms
{
    internal static readonly Atom Returned = Term.A(DistributionOriginalNames.Returned);
    internal static readonly Atom Caught = Term.A(DistributionOriginalNames.Caught);
    internal static readonly Atom Protocol = Term.A(DistributionOriginalNames.Protocol);
    internal static readonly Atom ProbeReturned = Term.A(DistributionOriginalNames.ProbeReturned);
    internal static readonly Atom True = Term.A(ErlangBooleanAtoms.True);
    internal static readonly Atom Error = Term.A(ErlangExceptionClasses.Error);
    internal static readonly Atom BadArgument = Term.A(ErlangErrorReasons.BadArgument);
    internal static readonly Atom NativeModule = Term.A(DistributionOriginalNames.NativeModule);
    internal static readonly Atom NativeAbort = Term.A(DistributionOriginalNames.NativeAbort);
    internal static readonly Atom WrongNode = Term.A(DistributionOriginalNames.WrongNode);
    internal static readonly Atom Noname = Term.A(ProcessNodeDefaults.Local);
    internal static readonly Term NativeInfo = DistributionStateAtoms.NativeInfo;
}
