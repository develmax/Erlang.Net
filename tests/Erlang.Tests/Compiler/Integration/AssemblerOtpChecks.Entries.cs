using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.AssemblerOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class AssemblerOtpChecks
{
    private static async Task VerifyLines(ProcessContext context)
    {
        var blank = await Call(context, New);
        Term first = String(FirstSource);
        Term second = String(SecondSource);
        Term location = Tuple(A(Location), first, I(Label));
        var state = await Insert(
            context,
            Line,
            0,
            Nil.Value,
            blank,
            A(Line)
        );
        state = await Insert(
            context,
            Line,
            1,
            List(A(Broken), location),
            state,
            A(Line)
        );
        state = await Insert(
            context,
            Line,
            1,
            List(location),
            state,
            A(ExecutableLine)
        );
        state = await Insert(
            context,
            Line,
            2,
            List(Tuple(A(Location), second, I(OtherLabel))),
            state,
            A(DebugLine)
        );
        var same = await Insert(
            context,
            Filename,
            0,
            first,
            state
        );
        Require(same.Equals(state));
        var rows = List(Tuple(I(0), I(Label)), Tuple(I(1), I(OtherLabel)));
        var expected = Tuple(
            I(4),
            I(2),
            List(first, second),
            I(2),
            rows,
            A(True)
        );
        Require((await Call(context, LineTable, state)).Equals(expected));
    }

    private static async Task VerifyDebug(ProcessContext context)
    {
        Term blank = await Call(context, New);
        Term index = I(DebugIndex);
        Term data = new MapTerm([new(A(ModuleName), List(I(1), I(2)))]);
        var snapshot = await Call(
            context,
            DebugInfo,
            index,
            data,
            blank
        );
        var failure = Call(
            context,
            DebugInfo,
            index,
            new MapTerm([]),
            snapshot
        );
        await FailureTrace(failure, Tuple(A(ErlangErrorReasons.BadMatch), A(True)));
        Require((await Call(context, DebugTable, snapshot)).Equals(new MapTerm([new(index, data)])));
    }

    private static async Task VerifyTypes(ProcessContext context)
    {
        var empty = await Call(context, New);
        var first = await Insert(
            context,
            InsertType,
            0,
            Tuple(A(AtomType), List(A(True))),
            empty
        );
        var duplicate = await Insert(
            context,
            InsertType,
            0,
            Tuple(A(AtomType), List(A(False))),
            first
        );
        Require(duplicate.Equals(first));
        var both = await Insert(
            context,
            InsertType,
            1,
            A(NilType),
            duplicate
        );
        var entries = await Call(context, TypeTable, both);
        Require(entries.Equals(Tuple(I(2), new BitString([0, 1, 0, 128]))));
    }

    private static async Task VerifyRejected(ProcessContext context)
    {
        var blank = await Call(context, New);
        var clause = A(ErlangErrorReasons.FunctionClause);
        await FailureTrace(Call(context, ExportTable, A(Broken)), clause);
        await FailureTrace(Call(
            context,
            InsertAtom,
            I(1),
            blank
        ), clause);
        await FailureTrace(Call(
            context,
            InsertString,
            new BitString([0], 3),
            blank
        ), clause);
        await FailureTrace(Call(
            context,
            Line,
            Nil.Value,
            blank,
            I(1)
        ), clause);
    }

    private static async Task VerifySnapshots(ProcessContext context)
    {
        var empty = await Call(context, New);
        var state = empty;
        for (int i = 0; i < LabelsCount; i++)
        {
            state = await Insert(
                context,
                Literal,
                i,
                Tuple(I(i), I(i * i)),
                state
            );
        }
        Term result = await Call(context, LiteralTable, state);
        Require(result is TupleTerm { Items: [var count, var rows] } && count.Equals(I(LabelsCount))
            && Cons.Items(rows).Count() == LabelsCount);
        Require((await Call(context, LiteralTable, empty)).Equals(Tuple(I(0), Nil.Value)));
    }
}
