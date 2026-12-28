using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.TypeOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class TypeOtpChecks
{
    private static async Task VerifyLargeMap(ProcessContext context)
    {
        var source = new MapTerm(Enumerable.Range(1, MapSize)
            .Select(key => new KeyValuePair<Term, Term>(I(key), I(-key))));
        var inferred = await Call(context, MakeType, source);
        Require(inferred.Equals(Tuple(A(MapType), Range(I(1), I(MapSize)), Range(I(-MapSize), I(-1)))));
    }

    private static async Task VerifyTuple(ProcessContext context)
    {
        var empty = new MapTerm([]);
        Term last = I(TupleCapacity);
        Term outside = I(TupleCapacity + 1);
        Term type = await Call(context, MakeBoolean);
        var populated = await Call(
            context,
            SetTuple,
            last,
            type,
            empty
        );
        Require(populated.Equals(new MapTerm([new(last, type)])));
        Require((await Call(
            context,
            SetTuple,
            outside,
            type,
            populated
        )).Equals(populated));
        Require((await Call(
            context,
            GetTuple,
            outside,
            populated
        )).Equals(A(Any)));
        Require((await Call(
            context,
            SetTuple,
            last,
            A(None),
            populated
        )).Equals(populated));
        Require((await Call(
            context,
            SetTuple,
            last,
            A(Any),
            populated
        )).Equals(empty));
    }

    private static async Task VerifyFields(ProcessContext context)
    {
        Term key = A(Field);
        Term type = await Call(context, MakeBoolean);
        Term missing = await Call(
            context,
            SetField,
            key,
            A(None),
            new MapTerm([])
        );
        Term present = await Call(
            context,
            SetField,
            key,
            type,
            missing
        );
        Require(missing.Equals(new MapTerm([new(key, A(Missing))])));
        Require(present.Equals(new MapTerm([new(key, Tuple(A(Present), type))])));
        Term record = Tuple(A(RecordType), A(NilType), present);
        Require((await Call(context, LimitDepth, record)).Equals(record));
    }

    private static async Task VerifyDepth(ProcessContext context)
    {
        Term source = Range(I(0), I(0));
        for (int i = 0; i < OriginalDepth; i++)
            source = Tuple(A(ListType), source, A(NilType));
        Term expected = Tuple(A(ListType), A(Any), A(Any));
        for (int i = 0; i < RetainedDepth; i++)
            expected = Tuple(A(ListType), expected, A(NilType));
        var limited = await Call(context, LimitDepth, source);
        Require(limited.Equals(expected));
        Require((await Call(context, LimitDepth, limited)).Equals(limited));
    }

    // Numeric keys make the callback position independent of atom registration order.
    private static async Task VerifyFold(ProcessContext context)
    {
        Term valid = Tuple(A(Present), Range(I(1), I(2)));
        Term invalid = A(Missing);
        foreach (var first in new[] { true, false })
        {
            var fields = new MapTerm([new(I(1), first ? invalid : valid), new(I(2), first ? valid : invalid)]);
            var record = Tuple(A(RecordType), A(NilType), fields);
            var frames = await FailureTrace(Call(context, LimitDepth, record), A(ErlangErrorReasons.FunctionClause));
            Require(frames.Length == 3);
            Require(frames[0].Equals(Frame(
                M.Name_beam_types,
                LimitRecordFunction,
                List(Tuple(I(first ? 1 : 2), invalid), fields),
                LimitRecordLine
            )));
            Require(frames[1].Equals(Frame(
                Lists,
                first ? FoldFirst : FoldLater,
                I(FoldArity),
                first ? FoldFirstLine : FoldLaterLine
            )));
            Require(frames[2].Equals(Frame(
                M.Name_beam_types,
                LimitRecord,
                I(LimitArity),
                LimitRecordLine
            )));
        }
    }

    private static async Task VerifyBadTuple(ProcessContext context)
    {
        Term malformed = Tuple(
            A(TupleType),
            I(1),
            A(True),
            A(Bad)
        );
        Term reason = Tuple(A(ErlangErrorReasons.BadMap), A(Bad));
        var frames = await FailureTrace(Call(context, LimitDepth, malformed), reason);
        Require(frames.Length == 2);
        Require(frames[0] is TupleTerm map && map.Items[0].Equals(A(Maps))
            && map.Items[1].Equals(A(ToList)) && map.Items[2].Equals(List(A(Bad))));
        Require(frames[1].Equals(Frame(
            M.Name_beam_types,
            LimitTuple,
            I(LimitArity),
            LimitTupleLine
        )));
    }
}
