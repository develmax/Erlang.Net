using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.AssemblerOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class AssemblerOtpChecks
{
    private static async Task<Term> AddFunctions(ProcessContext context)
    {
        Term state = await Call(context, New);
        state = await Call(
            context,
            Local,
            A(ModuleName),
            I(1),
            I(Label),
            state
        );

        return await Call(
            context,
            Export,
            A(FunctionName),
            I(TupleArity),
            I(OtherLabel),
            state
        );
    }

    private static async Task VerifyLabels(ProcessContext context)
    {
        Term state = await AddFunctions(context);
        Term named = Tuple(I(1), I(1), I(Label));
        Term exported = Tuple(I(2), I(TupleArity), I(OtherLabel));
        Require((await Call(context, LocalTable, state)).Equals(Tuple(I(1), List(named))));
        Require((await Call(context, ExportTable, state)).Equals(Tuple(I(1), List(exported))));
    }

    private static async Task VerifyImports(ProcessContext context)
    {
        var state = await Call(context, New);
        var expected = new List<Term>();
        for (int i = 0; i < ImportsCount; i++)
        {
            Term arity = I(ImportsCount - i);
            state = await Insert(
                context,
                Import,
                i,
                A(ModuleName),
                A(FunctionName),
                arity,
                state
            );
            expected.Add(Tuple(I(1), I(2), arity));
        }

        var duplicate = await Insert(
            context,
            Import,
            0,
            A(ModuleName),
            A(FunctionName),
            I(ImportsCount),
            state
        );
        Require(duplicate.Equals(state));
        Require((await Call(context, ImportTable, duplicate)).Equals(Tuple(I(ImportsCount), Cons.From(expected))));
    }

    private static async Task VerifyStrings(ProcessContext context)
    {
        var empty = await Call(context, New);
        var start = await Insert(
            context,
            InsertString,
            0,
            new BitString("abcdeabc"u8),
            empty
        );
        var middle = await Insert(
            context,
            InsertString,
            MatchOffset,
            new BitString("cde"u8),
            start
        );
        Require(middle.Equals(start));
        var first = await Insert(
            context,
            InsertString,
            0,
            new BitString("abc"u8),
            middle
        );
        Require(first.Equals(start));
        var appended = await Insert(
            context,
            InsertString,
            PoolLength,
            new BitString("xyz"u8),
            first
        );
        var combined = new BitString("abcdeabcxyz"u8);
        Require((await Call(context, StringTable, appended)).Equals(Tuple(I(PoolLength + 3), combined)));
    }

    private static BitString Words(params int[] words)
    {
        var data = new byte[words.Length * sizeof(int)];
        for (int i = 0; i < words.Length; i++)
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(i * sizeof(int)), words[i]);

        return new BitString(data);
    }

    private static async Task VerifyLambdas(ProcessContext context)
    {
        var state = await AddFunctions(context);
        var local = await Insert(
            context,
            Lambda,
            0,
            I(Label),
            I(1),
            state
        );
        Require(local.Equals(await Insert(
            context,
            Lambda,
            0,
            I(Label),
            I(2),
            local
        )));
        var both = await Insert(
            context,
            Lambda,
            1,
            I(OtherLabel),
            I(2),
            local
        );
        var first = Words(
            1,
            1,
            Label,
            0,
            1,
            0
        );
        var second = Words(
            2,
            TupleArity,
            OtherLabel,
            1,
            2,
            0
        );
        Require(first.BitLength == LambdaWordCount * LambdaWordBits);
        Require((await Call(context, LambdaTable, both)).Equals(Tuple(I(2), List(first, second))));
        var invalid = await Insert(
            context,
            Lambda,
            0,
            I(Label),
            A(Broken),
            state
        );
        var frames = await FailureTrace(Call(context, LambdaTable, invalid), A(ErlangErrorReasons.BadArgument));
        Require(frames.Length == 2);
        VerifyLambdaFrame(frames[0], LambdaProjection, LambdaBodyLine);
        VerifyLambdaFrame(frames[1], LambdaTable, LambdaCallerLine);
    }

    private static void VerifyLambdaFrame(Term frame, string function, int expected)
    {
        Require(frame is TupleTerm { Items: [var module, var operation, var arity, var info] }
            && module.Equals(A(M.Name_beam_dict)) && operation.Equals(A(function)) && arity.Equals(I(1))
            && Cons.Items(info).Contains(Tuple(A(SourceLine), I(expected))));
    }

    private static async Task VerifySignedZero(ProcessContext context)
    {
        var empty = await Call(context, New);
        var first = await Insert(
            context,
            Literal,
            0,
            new FloatTerm(0.0),
            empty
        );
        var second = await Insert(
            context,
            Literal,
            1,
            new FloatTerm(-0.0),
            first
        );
        var again = await Insert(
            context,
            Literal,
            0,
            new FloatTerm(0.0),
            second
        );
        Require(again.Equals(second));
        var length = Words(ExternalFloatLength);
        var positive = new BitString([ExternalVersion, NewFloat, 0, 0, 0, 0, 0, 0, 0, 0]);
        var negative = new BitString([ExternalVersion, NewFloat, 0x80, 0, 0, 0, 0, 0, 0, 0]);
        Term wanted = Tuple(I(2), List(List(length, positive), List(length, negative)));
        Require((await Call(context, LiteralTable, second)).Equals(wanted));
    }

    private static async Task VerifyLiteralMaps(ProcessContext context)
    {
        var empty = await Call(context, New);
        var a = new MapTerm([new(I(1), A(True)), new(new FloatTerm(1.0), A(False))]);
        var b = new MapTerm([new(new FloatTerm(1.0), A(False)), new(I(1), A(True))]);
        var first = await Insert(
            context,
            Literal,
            0,
            a,
            empty
        );
        var second = await Insert(
            context,
            Literal,
            0,
            b,
            empty
        );
        var duplicate = await Insert(
            context,
            Literal,
            0,
            b,
            first
        );
        Require(first.Equals(duplicate));
        var one = await Call(context, LiteralTable, first);
        var two = await Call(context, LiteralTable, second);
        Require(one.Equals(two));
    }

    private static async Task VerifyLiteralFailure(ProcessContext context)
    {
        var blank = (TupleTerm)await Call(context, New);
        var columns = blank.Items.ToArray();
        columns[LiteralSlot] = A(Broken);
        var error = Tuple(A(ErlangErrorReasons.BadMap), A(Broken));
        var frames = await FailureTrace(Call(context, LiteralTable, Tuple(columns)), error);
        Require(frames.Length == 2);
        Require(frames[0] is TupleTerm call && call.Items[0].Equals(A(Maps)) && call.Items[1].Equals(A(Fold)));
        Require(frames[1] is TupleTerm caller && caller.Items[0].Equals(A(M.Name_beam_dict)) && caller.Items[1].Equals(A(LiteralTable)));
    }
}
