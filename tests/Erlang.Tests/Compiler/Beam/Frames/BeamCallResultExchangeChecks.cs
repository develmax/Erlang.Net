using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCallResultExchangeChecks
{
    internal const string TestName = "compiler/beam/exchanges-call-result-and-saved-input-in-one-frame-cell";
    private const string OwnedExchange = "The outgoing exchange must preserve both later value definitions in the original frame.";
    private const string UnusedExchangeSlot = "Expected an owned exchange to release its unused destination slot.";
    private const string UnsafeExchange = "Expected the frame to retain slots across an intervening collector, branch or later read.";
    private const byte One = 0x10;
    private const byte Two = 0x20;
    private const byte Three = 0x30;
    private const byte X0 = 0x03;
    private const byte Y0 = 0x04;
    private const byte Y1 = 0x14;
    private const byte Module = 0x12;
    private const byte Function = 0x22;

    internal static async Task Run()
    {
        const string source = """
            -module(beam_call_result_exchange).
            -export([probe/0, exchange/1, keep/1, bypass/2, dependent/1, reserve/1]).

            exchange(L) -> R = size_of(L), pair(0,R).
            keep(L) -> R = size_of(L), {pair(0,R),L}.
            bypass([],_) -> 0;
            bypass(L,X) -> R = size_of(L), pair(X,R).
            dependent(L) -> R = size_of(L), pair(R,R).
            reserve(L) -> R = size_of(L), pair([R],L).
            pair(A,B) -> {A,B}.
            size_of(L) -> length(L).

            probe() ->
                L = [5,6], {0,2} = exchange(L), {{0,2},L} = keep(L), 0 = bypass([],x),
                {x,2} = bypass(L,x), {2,2} = dependent(L), {[2],L} = reserve(L),
                {'EXIT',{badarg,_}} = (catch exchange(1)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_call_result_exchange",
            source,
            "04383a100f46798928fc6f98da609b883fa34d42d205797fb12eda6e9e16d49e"
        );

        await CheckExecution();
    }

    private static async Task CheckExecution()
    {
        byte[] entry = [Label, One, FunctionInfo, Module, Function, One, Label, Two];
        byte[] prefix =
        [
            Allocate, Two, One, InitYRegisters, ExtendedListOperand, One, Y1,
            Move, X0, Y0, Move, 0x02, X0, ExternalCall, One, 0
        ];
        byte[] moves = [Move, X0, Y1, Move, Y0, X0, InitYRegisters, ExtendedListOperand, One, Y0];
        byte[] call = [ExternalCall, One, 0];
        byte[] finish = [Deallocate, Two, Return];
        byte[] body =
        [
            .. prefix, .. moves, .. call,
            Move, X0, Y0, TestHeap, Three, 0, PutTuple, X0, ExtendedListOperand, Two, Y1, Y0, .. finish
        ];
        byte[] exchanged =
        [
            .. prefix, Swap, Y0, X0, .. call,
            Move, X0, Y1, TestHeap, Three, 0, PutTuple, X0, ExtendedListOperand, Two, Y0, Y1, .. finish
        ];
        byte[] oneSlotBody = [.. prefix, .. moves, .. call, Move, Y1, X0, .. finish];
        byte[] oneSlotExchange =
        [
            Allocate, One, One, Move, X0, Y0, Move, 0x02, X0, ExternalCall, One, 0,
            Swap, Y0, X0, .. call, Move, Y0, X0, Deallocate, One, Return
        ];

        BeamModule transformed = BeamModule.Prepare(BeamOpcodeEdgeBytes.Image([.. entry, .. exchanged]));
        BeamModule original = BeamModule.Prepare(BeamOpcodeEdgeBytes.Image([.. entry, .. body]));
        BeamModule compact = BeamModule.Prepare(BeamOpcodeEdgeBytes.Image([.. entry, .. oneSlotExchange]));
        BeamModule originalWide = BeamModule.Prepare(BeamOpcodeEdgeBytes.Image([.. entry, .. oneSlotBody]));
        await using var runtime = new ProcessRuntime();
        ProcessHandle process = runtime.Spawn(async context =>
        {
            Term input = Term.List(Term.I(5), Term.I(6));
            Term expected = Term.Tuple(Term.I(0), Term.I(2));
            foreach (BeamModule image in new[] { transformed, original })
            {
                if (!expected.Equals(await image.Invoke(context, BeamOpcodeEdgeNames.Run, input)))
                {
                    throw new InvalidOperationException(OwnedExchange);
                }

                try
                {
                    _ = await image.Invoke(context, BeamOpcodeEdgeNames.Run, Term.I(1));

                    throw new InvalidOperationException(UnsafeExchange);
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
                {
                }
            }

            foreach (BeamModule image in new[] { compact, originalWide })
            {
                if (!Term.I(0).Equals(await image.Invoke(context, BeamOpcodeEdgeNames.Run, input)))
                {
                    throw new InvalidOperationException(UnusedExchangeSlot);
                }
            }

            return Nil.Value;
        });
        Term exit = await process.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        if (!exit.Equals(Term.A(ProcessExitReasons.Normal)))
        {
            throw new InvalidOperationException(UnsafeExchange);
        }
    }
}
