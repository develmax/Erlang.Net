using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.ListMapFoldLeftNames;

namespace Erlang.Tests;

internal static partial class ListMapFoldLeftChecks
{
    private static ValueTask<Term> Slice(ProcessContext context, params Term[] values)
        => context.Runtime.Modules.Call(
            context,
            Module,
            Sublist,
            values
        );

    private static async Task VerifyBoundaries(ProcessContext context)
    {
        var data = List(I(1), I(2));
        var huge = new Integer(BigInteger.One << Width);
        Require((await Slice(context, data, huge)).Equals(data));
        Require(await Slice(
            context,
            data,
            huge,
            A(Marker)
        ) is Nil);
        var clause = A(ErlangErrorReasons.FunctionClause);
        var negative = await FailureOn(Slice(context, data, I(-1)), clause);
        Require(negative.Equals(List(Frame(SublistHelper, List(data, I(-1)), SublistLine))));
        var invalid = await FailureOn(Slice(context, data, new FloatTerm(1)), clause);
        Require(invalid.Equals(List(Frame(Sublist, List(data, new FloatTerm(1)), TakeLine))));
    }

    private static async Task VerifyRange(ProcessContext context)
    {
        var data = List(I(1), I(2));
        var length = A(Marker);
        Require(await Slice(
            context,
            data,
            I(4),
            length
        ) is Nil);
        Require(await Slice(
            context,
            Nil.Value,
            I(2),
            length
        ) is Nil);
        var clause = A(ErlangErrorReasons.FunctionClause);
        var atEnd = await FailureOn(Slice(
            context,
            data,
            I(3),
            length
        ), clause);
        Require(atEnd.Equals(List(Frame(Sublist, List(Nil.Value, I(1), length), RangeLine))));
        var negative = await FailureOn(Slice(
            context,
            data,
            I(2),
            I(-1)
        ), clause);
        Require(negative.Equals(List(Frame(Sublist, List(List(I(2)), I(1), I(-1)), RangeLine))));
    }

    private static async Task VerifyReachedTail(ProcessContext context)
    {
        var malformed = Cons.From([I(1), I(2)], A(Marker));
        Require((await Slice(context, malformed, I(2))).Equals(List(I(1), I(2))));
        Require((await Slice(
            context,
            malformed,
            I(2),
            I(1)
        )).Equals(List(I(2))));
        var clause = A(ErlangErrorReasons.FunctionClause);
        var trace = await FailureOn(Slice(context, malformed, I(4)), clause);
        Require(trace.Equals(List(
            Frame(SublistHelper, List(A(Marker), I(2)), SublistLine),
            Frame(SublistHelper, I(2), SublistContinue)
        )));
        var offset = await FailureOn(Slice(
            context,
            malformed,
            I(5),
            I(0)
        ), clause);
        Require(offset.Equals(List(Frame(Sublist, List(A(Marker), I(3), I(0)), RangeLine))));
    }

    private static async Task VerifyLongPrefix(ProcessContext context)
    {
        var input = Cons.From(Enumerable.Range(0, Iterations).Select(i => I(i)));
        var result = await Slice(
            context,
            input,
            I(Iterations - 1),
            I(Iterations)
        );
        Require(result.Equals(List(I(Iterations - 2), I(Iterations - 1))));
        Require((await Slice(context, input, I(Iterations))).Equals(input));
    }
}
