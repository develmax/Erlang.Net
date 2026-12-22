using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedCallResultConsChecks
{
    internal const string TestName = "compiler/beam/roots-a-checked-call-tuple-before-building-an-outgoing-cons";
    private const string WrongLayout = "The singleton argument must use the checked tuple's X root without changing a live frame slot.";
    private const int Reject = 3;
    private const int ProducerInfo = 4;
    private const int Producer = 5;
    private const int Handler = 6;
    private const int Labels = 7;
    private const int FunctionCount = 2;
    private const int MarkerAtom = 7;
    private const int NilAtom = 0;

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_call_result_cons).
            -export([probe/0, count/1, retain/1, protected/1]).

            count(X) ->
                case id(X) of {marker,V} -> length([V]); _ -> 0 end.
            retain(X) ->
                case id(X) of {marker,V}=R -> {id([V]),R}; R -> {other,R} end.
            protected(X) ->
                try case id(X) of {marker,V} -> [V] end
                catch error:{case_clause,V0} -> {reject,V0}
                end.
            id(X) -> X.

            probe() ->
                T = {marker,42}, 1 = count(T), 0 = count(other),
                {[42],T} = retain(T), {other,no} = retain(no),
                [42] = protected(T), {reject,no} = protected(no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_call_result_cons",
            source,
            "668d1b2cf4ef378202c9e1e7d7fdd51dc769eb564e26f6919d4e81fdc2b227cd"
        );

        await CheckExecution();
    }

    private static async Task CheckExecution()
    {
        byte[] ordinary = Fixture(caught: false);
        byte[] caught = Fixture(caught: true);
        byte[] tail = Fixture(caught: false, rooted: true);
        byte[] withHandler = Fixture(caught: true, rooted: true);

        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term match = Term.Tuple(Term.A(BeamOpcodeEdgeNames.Marker), Term.I(42));
            Term mismatch = Term.A(BeamOpcodeEdgeNames.Other);
            foreach (byte[] code in new[] { ordinary, tail, caught, withHandler })
            {
                BeamModule module = BeamModule.Prepare(ToImage(code));
                if (!Term.I(1).Equals(await module.Invoke(context, BeamOpcodeEdgeNames.Run, match))
                    || !mismatch.Equals(await module.Invoke(context, BeamOpcodeEdgeNames.Run, mismatch)))
                {
                    throw new InvalidOperationException(WrongLayout);
                }
            }

            return Nil.Value;
        });
    }

    private static byte[] Fixture(
        bool caught,
        bool rooted = false,
        bool readSlot = false,
        bool initialized = true
    )
    {
        byte[] projection = [GetTupleElement, X(0), U(1), X(0)];
        byte[] construction = rooted
            ? [TestHeap, U(2), U(1), .. projection, PutList, X(0), A(NilAtom), X(0)]
            : [.. projection, Move, X(0), Y(0), TestHeap, U(2), U(0), PutList, Y(0), A(NilAtom), X(0)];
        byte[] continuation = caught
            ? [ExternalCall, U(1), U(0), CatchEnter, Y(0), F(Handler), Label, U(Handler), CatchEnd, Y(0), Deallocate, U(1), Return]
            : [TailExternalCallWithFrame, U(1), U(0), U(1)];

        return
        [
            .. Start(
                1,
                2,
                2,
                1
            ),
            Allocate, U(1), U(1),
            .. (initialized ? new byte[] { InitYRegisters, ExtendedListOperand, U(1), Y(0) } : []),
            LocalCall, U(1), F(Producer),
            IsTaggedTuple, F(Reject), X(0), U(2), A(MarkerAtom),
            .. construction,
            .. (readSlot ? new byte[] { Move, Y(0), X(1) } : []),
            .. continuation,
            Label, U(Reject), Deallocate, U(1), Return,
            .. Start(
                ProducerInfo,
                Producer,
                3,
                1
            ),
            Return,
            EndCode
        ];
    }

    private static byte[] ToImage(byte[] code) => Image(code[..^1], labels: Labels, functions: FunctionCount);
}
