using System.Collections.Frozen;

namespace Erlang;

// Explicit isolated native-kernel experiment only. Never auto-registers or
// relaxes the original ETS image's complete51 capture gate.
internal static class RuntimeEtsCoreFacet
{
    internal static IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> CreateBodies(ProcessRuntime owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var result = new Dictionary<(string Function, int Arity), ErlangFunction>();
        foreach (var signature in new (string Function, int Arity)[] {
            (RuntimeEtsFacetNames.New, 2), (RuntimeEtsFacetNames.Whereis, 1),
            (RuntimeEtsFacetNames.Insert, 2), (RuntimeEtsFacetNames.Lookup, 2),
            (RuntimeEtsFacetNames.Member, 2), (RuntimeEtsFacetNames.Delete, 1), (RuntimeEtsFacetNames.Delete, 2), (RuntimeEtsFacetNames.Select, 2),
            (RuntimeEtsLookupNames.Function, 3), (RuntimeEtsLookupNames.Function, 4), (RuntimeEtsMatchNames.Function, 2) })
        {
            var bound = signature;
            result.Add(bound, (context, arguments) => Invoke(
                owner,
                context,
                bound,
                arguments
            ));
        }

        return result.ToFrozenDictionary();
    }

    private static async ValueTask<Term> Invoke(
        ProcessRuntime owner,
        ProcessContext context,
        (string Function, int Arity) signature,
        IReadOnlyList<Term> arguments
    )
    {
        if (!ReferenceEquals(context.Runtime, owner)) throw new ArgumentException(RuntimeEtsFacetNames.Foreign);
        if (arguments.Count != signature.Arity) throw new ArgumentException(RuntimeEtsFacetNames.Signature);
        context.Cancellation.ThrowIfCancellationRequested();
        try
        {
            var core = owner.EtsFoundation;

            return signature switch
            {
                (RuntimeEtsFacetNames.New, 2) => core.CoreNew407(context, arguments[0], arguments[1]),
                (RuntimeEtsFacetNames.Whereis, 1) => core.CoreWhereis407(context, arguments[0]),
                (RuntimeEtsFacetNames.Insert, 2) => await core.CoreInsert407(context, arguments[0], arguments[1]).ConfigureAwait(false),
                (RuntimeEtsFacetNames.Lookup, 2) => core.CoreLookup407(context, arguments[0], arguments[1]),
                (RuntimeEtsLookupNames.Function, 3) => core.CoreLookupElement411(
                    context,
                    arguments[0],
                    arguments[1],
                    arguments[2],
                    false,
                    Nil.Value
                ),
                (RuntimeEtsLookupNames.Function, 4) => core.CoreLookupElement411(
                    context,
                    arguments[0],
                    arguments[1],
                    arguments[2],
                    true,
                    arguments[3]
                ),
                (RuntimeEtsFacetNames.Select, 2) => await core.CoreSelect409(context, arguments[0], arguments[1]),
                (RuntimeEtsMatchNames.Function, 2) => await core.CoreMatch411(context, arguments[0], arguments[1]),
                (RuntimeEtsFacetNames.Member, 2) => core.CoreMember407(context, arguments[0], arguments[1]),
                (RuntimeEtsFacetNames.Delete, 2) => await core.CoreDeleteKey407(context, arguments[0], arguments[1]).ConfigureAwait(false),
                (RuntimeEtsFacetNames.Delete, 1) => await core.CoreDeleteTable407(context, arguments[0]).ConfigureAwait(false),
                _ => throw new InvalidOperationException(RuntimeEtsFacetNames.Signature)
            };
        }
        catch (RuntimeEtsCoreFailure failure)
        {
            var entries = new List<KeyValuePair<Term, Term>> { new(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeEtsFacetNames.Formatter)) };
            string? cause = failure.Cause switch
            {
                RuntimeEtsCoreCause.Type => RuntimeEtsFacetNames.Type,
                RuntimeEtsCoreCause.Id => RuntimeEtsFacetNames.Id,
                RuntimeEtsCoreCause.Access => RuntimeEtsFacetNames.Access,
                RuntimeEtsCoreCause.AlreadyExists => RuntimeEtsFacetNames.AlreadyExists,
                RuntimeEtsCoreCause.BadKey => RuntimeEtsLookupNames.BadKey,
                _ => null
            };
            if (cause is not null) entries.Add(new(Term.A(RuntimeEtsFacetNames.Cause), Term.A(cause)));
            throw context.CaptureNativeFailureWithInfo(
                new ErlangException(ErlangErrorReasons.BadArgument),
                RuntimeEtsFacetNames.Module,
                signature.Function,
                arguments,
                new MapTerm(entries)
            );
        }
    }
}
