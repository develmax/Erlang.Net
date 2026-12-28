// SPDX-License-Identifier: Apache-2.0
// Source locations and exception boundaries in OTP-29.2.1 lib/stdlib/src/erl_anno.erl.
using static Erlang.ErlAnnoNames;

namespace Erlang;

internal static class ErlAnnoSource
{
    private const string Lookup = "anno_info";
    private const string Set = "set";
    private const string SetAnno = "set_anno";
    private const string ResetFunction = "reset";

    internal static CollectionFrame Read(string function, string key) => function switch
    {
        Line => new(
            Module,
            Line,
            1,
            330
        ),
        Column => new(
            Module,
            Column,
            1,
            253
        ),
        SetLine => new(
            Module,
            SetLine,
            2,
            403
        ),
        EndLocation when key == EndLocation => new(
            Module,
            EndLocation,
            1,
            276
        ),
        EndLocation when key == Text => new(
            Module,
            EndLocation,
            1,
            278
        ),
        EndLocation when key == Location => new(
            Module,
            EndLocation,
            1,
            282
        ),
        _ => throw new ArgumentOutOfRangeException(nameof(function))
    };

    internal static CollectionFrame Reset() => new(
        Module,
        ResetFunction,
        2,
        483
    );

    internal static CollectionFrame Update(int line) => new(
        Module,
        SetAnno,
        3,
        line
    );

    internal static ErlangException InvalidLocation(ProcessContext context, Term location)
        => new CollectionFrame(
            Module,
            New,
            1,
            189
        ).Error(context, Term.A(Badarg), [location]);

    internal static ErlangException InvalidValue(
        ProcessContext context,
        string key,
        Term value,
        Term anno
    )
        => new CollectionFrame(
            Module,
            Set,
            3,
            465
        ).Error(context, Term.A(Badarg), [Term.A(key), value, anno]);

    internal static ErlangException LookupError(
        ProcessContext context,
        Term anno,
        string key,
        Term? fallback
    )
        => fallback is null
            ? new CollectionFrame(
                Module,
                Lookup,
                2,
                518
            ).Error(context, Term.A(Badarg), [anno, Term.A(key)])
            : new CollectionFrame(
                Module,
                Lookup,
                3,
                507
            ).Error(context, Term.A(Badarg), [anno, Term.A(key), fallback]);

    internal static ErlangException LookupClause(ProcessContext context, Term result, bool hasDefault)
    {
        var frame = hasDefault ? new CollectionFrame(
            Module,
            Lookup,
            3,
            500
        ) : new CollectionFrame(
            Module,
            Lookup,
            2,
            511
        );

        return frame.Error(context, Term.Tuple(Term.A(TryClause), result));
    }

    internal static ErlangException InvalidTail(
        ProcessContext context,
        Term text,
        Term line,
        Term? column
    )
        => column is null
            ? new CollectionFrame(
                Module,
                EndLocation,
                2,
                528
            ).Clause(context, [text, line])
            : new CollectionFrame(
                Module,
                EndLocation,
                3,
                521
            ).Clause(context, [text, line, column]);

    internal static Term Increment(
        ProcessContext context,
        Term value,
        int arity,
        int line
    )
    {
        if (value is Integer integer)
            return new Integer(integer.Value + 1);

        // A raw annotation list may contain a float even though is_anno/1 rejects it.
        Term one = Term.I(1);
        try
        {
            return CoreModules.Arithmetic(ErlangOperators.Plus, value, one);
        }
        catch (ErlangException error)
        {
            using var frame = new CollectionFrame(
                Module,
                EndLocation,
                arity,
                line
            ).Enter(context);

            throw RuntimeExceptionCapture.Call(
                context,
                error,
                context.CaptureExecutionChain(),
                ErlangModuleNames.Module,
                ErlangOperators.Plus,
                [value, one],
                true
            );
        }
    }
}
