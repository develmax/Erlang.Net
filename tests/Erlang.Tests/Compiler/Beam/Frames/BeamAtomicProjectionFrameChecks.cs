using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Tests;

internal static class BeamAtomicProjectionFrameChecks
{
    internal const string TestName = "compiler/beam/reuses-dead-stack-inputs-in-atomic-projections";
    private const string WrongResult = "An aliased projection changed the source failure, a projected term, or a live original input.";
    private const byte One = 0x10;
    private const byte Two = 0x20;
    private const byte Three = 0x30;
    private const byte Four = 0x40;
    private const byte Five = 0x50;
    private const byte Six = 0x60;
    private const byte X0 = 0x03;
    private const byte X1 = 0x13;
    private const byte Handler = 0x45;
    private const byte Y0 = 0x04;
    private const byte Y1 = 0x14;
    private const byte Y2 = 0x24;
    private const byte Failed = 0x35;
    private const byte Join = 0x45;
    private const byte Cold = 0x55;
    private const byte Framed = 0x65;

    internal static async Task Run()
    {
        const string source = """
            -module(beam_atomic_projection_frame).
            -export([probe/0, project/2, live/2, tags/2, nested/2]).

            project({B,A},[A|T]) -> {id(A),T,B};
            project(P,L) -> {bad,P,L}.
            live({B,A}=P,[H|T]=L) -> {id(H),A,B,T,P,L}.
            tags({tag,{X,Y}},[H|T]) -> {id(Y),X,H,T};
            tags(P,L) -> {P,L}.
            nested({ok,{ok,P}},X) -> {id(P),X};
            nested({ok,Other},X) -> {other,Other,X};
            nested(T,X) -> {miss,T,X}.
            id(X) -> X.

            probe() ->
                P = {b,a}, L = [a,b], {a,[b],b} = project(P,L), {bad,P,[]} = project(P,[]),
                {bad,P,[x]} = project(P,[x]), {a,a,b,[b],P,L} = live(P,L),
                {a,b,a,[b]} = tags({tag,P},L), {other,L} = tags(other,L),
                {v,x} = nested({ok,{ok,v}},x), {other,no,x} = nested({ok,no},x),
                {miss,bad,x} = nested(bad,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_atomic_projection_frame",
            source,
            "23cafbd5d5f230e309770de83d0b2b86f6630ca1ad479586ddd9dceb782491af"
        );

        await CheckExecution();
    }

    private static async Task CheckExecution()
    {
        byte[] tupleExpected =
        [
            Allocate, One, One, InitYRegisters, ExtendedListOperand, One, Y0, Move, X0, Y0,
            IsTuple, Failed, Y0, TestArity, Failed, Y0, Two,
            GetTupleElement, Y0, One, Y0, Move, Y0, X0, Deallocate, One, Return,
            Label, Three, BadMatch, Y0
        ];
        byte[] coldPrefix =
        [
            IsNonemptyList, Cold, X0, Jump, Framed,
            Label, Five, Line, One, BadMatch, X0,
            Label, Six
        ];
        byte[] headBody = CompactListBody(headAlias: true);
        byte[] tailBody = CompactListBody(headAlias: false);
        byte[] ownedList = [.. coldPrefix, .. tailBody];
        byte[] tupleLive = TupleBody(keepInput: true);
        byte[] listLive = ListBody(headAlias: true, keepInput: true);
        byte[] closedTryProjection = TryProjectionBody(compacted: true);

        BeamModule tupleImage = BeamModule.Prepare(BeamBinaryHostBytes.Image(tupleExpected));
        BeamModule tupleLiveImage = BeamModule.Prepare(BeamBinaryHostBytes.Image(tupleLive));
        BeamModule listHead = BeamModule.Prepare(BeamBinaryHostBytes.Image(headBody, labels: 5));
        BeamModule listTail = BeamModule.Prepare(BeamBinaryHostBytes.Image(tailBody, labels: 5));
        BeamModule listLiveImage = BeamModule.Prepare(BeamBinaryHostBytes.Image(listLive, labels: 5));
        BeamModule ownedImage = BeamModule.Prepare(BeamBinaryHostBytes.Image(ownedList, labels: 7));
        BeamModule tryProjectionImage = BeamModule.Prepare(BeamBinaryHostBytes.Image(closedTryProjection, labels: 5));
        await using var runtime = new ProcessRuntime();
        Term a = Term.A("a");
        Term b = Term.A("b");
        Term pair = Term.Tuple(b, a);
        Term list = Term.List(a, b);
        Term projected = Term.Tuple(a, Term.List(b));
        Term payload = Term.A("not_a_constructed_term");
        ProcessHandle process = runtime.Spawn(async context =>
        {
            if (!a.Equals(await tupleImage.Invoke(context, "run", pair))
                || !Term.Tuple(pair, a).Equals(await tupleLiveImage.Invoke(context, "run", pair))
                || !projected.Equals(await listHead.Invoke(context, "run", list))
                || !projected.Equals(await listTail.Invoke(context, "run", list))
                || !projected.Equals(await ownedImage.Invoke(context, "run", list))
                || !a.Equals(await tryProjectionImage.Invoke(context, "run", pair))
                || !Term.Tuple(Term.A("badmatch"), payload).Equals(await tryProjectionImage.Invoke(context, "run", payload))
                || !Term.Tuple(list, a, Term.List(b)).Equals(await listLiveImage.Invoke(context, "run", list)))
            {
                throw new InvalidOperationException(WrongResult);
            }

            foreach (BeamModule image in new[] { tupleImage, listHead, listTail, ownedImage })
            {
                try
                {
                    _ = await image.Invoke(context, "run", payload);

                    throw new InvalidOperationException(WrongResult);
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.Tuple(Term.A("badmatch"), payload)))
                {
                }
            }

            return Term.A("ok");
        });
        Term exit = await process.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        if (!exit.Equals(Term.A("normal")))
        {
            throw new InvalidOperationException(WrongResult);
        }
    }

    private static byte[] CompactListBody(bool headAlias)
    {
        byte head = headAlias ? Y1 : Y0;
        byte tail = headAlias ? Y0 : Y1;

        return
        [
            Allocate, Two, One, InitYRegisters, ExtendedListOperand, Two, Y0, Y1, Move, X0, Y1,
            IsNonemptyList, Failed, Y1, GetList, Y1, head, tail,
            IsAtom, Join, head, Jump, Join, Label, Four,
            TestHeap, Three, 0, PutTuple, X0, ExtendedListOperand, Two, head, tail, Deallocate, Two, Return,
            Label, Three, BadMatch, Y1
        ];
    }

    private static byte[] TupleBody(bool keepInput)
    {
        byte[] output = keepInput
            ? [TestHeap, Three, 0, PutTuple, X0, ExtendedListOperand, Two, Y0, Y1]
            : [Move, Y1, X0];

        return
        [
            Allocate, Two, One, InitYRegisters, ExtendedListOperand, One, Y1, Move, X0, Y0,
            IsTuple, Failed, Y0, TestArity, Failed, Y0, Two,
            GetTupleElement, Y0, One, Y1, .. output, Deallocate, Two, Return, Label, Three, BadMatch, Y0
        ];
    }

    private static byte[] TryProjectionBody(
        bool compacted = false,
        bool active = false,
        bool keepInput = false,
        bool reuseTag = false
    )
    {
        byte frame = compacted || reuseTag ? Two : Three;
        byte tag = compacted ? Y1 : reuseTag ? Y0 : Y2;
        byte result = compacted ? Y0 : Y1;
        byte[] close = [TryEnd, tag];
        byte[] carryInput = reuseTag
            ? [TryEnter, tag, Handler]
            : [Move, X0, result, TryEnter, tag, Handler, Move, result, X0];
        byte[] setup = reuseTag
            ? [.. close, Move, X0, Y0]
            : [Move, X0, Y0];
        byte[] output = keepInput
            ? [TestHeap, Three, 0, PutTuple, X0, ExtendedListOperand, Two, Y0, result]
            : [Move, result, X0];

        return
        [
            Allocate, frame, One,
            InitYRegisters, ExtendedListOperand, One, reuseTag ? Y1 : Y0,
            .. carryInput, .. setup,
            IsTuple, Failed, Y0, TestArity, Failed, Y0, Two,
            .. (active || reuseTag ? [] : close), GetTupleElement, Y0, One, result,
            .. (active ? close : []), .. output, Deallocate, frame, Return,
            Label, Three, BadMatch, Y0,
            Label, Four, TryCase, tag, Move, X1, X0, Deallocate, frame, Return
        ];
    }

    private static byte[] ListBody(bool headAlias, bool keepInput)
    {
        byte head = headAlias ? Y1 : Y2;
        byte tail = headAlias ? Y2 : Y1;
        byte[] output = keepInput ? [Y0, head, tail] : [head, tail];

        return
        [
            Allocate, Three, One, InitYRegisters, ExtendedListOperand, Two, Y1, Y2, Move, X0, Y0,
            IsNonemptyList, Failed, Y0, GetList, Y0, head, tail,
            IsAtom, Join, head, Jump, Join, Label, Four,
            TestHeap, keepInput ? Four : Three, 0, PutTuple, X0, ExtendedListOperand, keepInput ? Three : Two, .. output,
            Deallocate, Three, Return, Label, Three, BadMatch, Y0
        ];
    }
}
