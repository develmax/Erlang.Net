using System.Numerics;

namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal Term ExecuteDebugSharing425(ProcessContext context, string function, IReadOnlyList<Term> arguments)
    {
        lock (gate)
        {
            if (!ReferenceEquals(context.Runtime, this)) throw new ArgumentException(DebugSharingNames.Foreign);
            RequireEtsFoundationActor(context);
            context.Cancellation.ThrowIfCancellationRequested();
        }
        int arity = function == DebugSharingNames.Copy ? 2 : 1;
        if (arguments.Count != arity) throw new ArgumentException(DebugSharingNames.Arity);
        try
        {
            if (function == DebugSharingNames.Copy)
            {
                if (arguments[1] is not Atom flag || flag.Name is not (ErlangBooleanAtoms.True or ErlangBooleanAtoms.False))
                    throw new ErlangException(ErlangErrorReasons.BadArgument);

                return DebugCopy.Copy(context, arguments[0], flag.Name == ErlangBooleanAtoms.True);
            }
            ulong words = 0;
            if (!(context.OwnedExecutionEnabled683 && RuntimeActorExecutionTurn.IsOwnedBy(context)
                && context.TermHeap506.TryReadPhysicalSize526(
                    context,
                    arguments[0],
                    function == DebugSharingNames.Flat,
                    out words
                )))
                words = function == DebugSharingNames.Flat
                    ? DebugSharingSize.Flat(this, arguments[0]) : DebugSharingSize.Shared(this, arguments[0]);

            return new Integer(new BigInteger(words));
        }
        catch (ErlangException failure)
        {
            throw context.CaptureNativeFailure(
                failure,
                DebugSharingNames.Module,
                function,
                arguments
            );
        }
    }
}
