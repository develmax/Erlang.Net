using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Tests;

internal static class BeamOwnedEntryFrameChecks
{
    internal const string TestName = "compiler/beam/reuses-a-single-frame-after-an-owned-frameless-entry";
    private const string WrongValue = "The framed branch or the frameless external call changed its result.";
    private const byte Zero = 0;
    private const byte One = 0x10;
    private const byte Two = 0x20;
    private const byte Three = 0x30;
    private const byte Four = 0x40;
    private const byte X0 = 0x03;
    private const byte X1 = 0x13;
    private const byte Y0 = 0x04;
    private const byte Y1 = 0x14;
    private const byte Marker = 0x72;
    private const byte Other = 0x82;
    private const byte Naked = 0x35;
    private const byte Joined = 0x45;

    internal static async Task Run()
    {
        const string source = """
            -module(beam_owned_entry_frame).
            -export([probe/0, run/1, retained/2]).

            run(marker) -> {other,marker};
            run(A) when is_atom(A) -> {id(A),marker};
            run(L) -> length(L).
            retained(marker,P) -> {P,marker};
            retained(A,P) -> {id(A),P,A}.
            id(X) -> X.

            probe() ->
                {an_atom,marker} = run(an_atom), {other,marker} = run(marker),
                2 = run([an_atom,marker]), {p,marker} = retained(marker,p), {v,p,v} = retained(v,p),
                {'EXIT',{badarg,_}} = (catch run(42)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_owned_entry_frame",
            source,
            "71e787c3d8a7380b63b3cba232d70f7456d50d36a1c57fad34fa4815a2133571"
        );

        await CheckExecution();
    }

    private static async Task CheckExecution()
    {
        byte[] moved = Body(hasMove: true, width: One, second: Y0);
        BeamModule image = BeamModule.Prepare(BeamBinaryHostBytes.Image(moved, labels: 5));
        await using var runtime = new ProcessRuntime();
        Term marker = Term.A(BeamOpcodeEdgeNames.Marker);
        Term other = Term.A(BeamOpcodeEdgeNames.Other);
        Term accepted = Term.A("an_atom");
        ProcessHandle process = runtime.Spawn(async context =>
        {
            if (!Term.Tuple(accepted, marker).Equals(await image.Invoke(context, "run", accepted))
                || !Term.Tuple(other, marker).Equals(await image.Invoke(context, "run", marker))
                || !Term.I(2).Equals(await image.Invoke(context, "run", Term.List(accepted, marker))))
            {
                throw new InvalidOperationException(WrongValue);
            }

            return Term.A("ok");
        });
        Term exit = await process.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        if (!exit.Equals(Term.A("normal")))
        {
            throw new InvalidOperationException(WrongValue);
        }
    }

    private static byte[] Body(
        bool hasMove,
        byte width = Two,
        byte second = Y1,
        byte joinFailure = Joined,
        byte[]? nakedBody = null,
        byte[]? extra = null
    )
    {
        byte[] setup = hasMove ? [Move, X0, X1] : [];
        byte[] exit = nakedBody ?? [Label, Three, TailExternalCall, One, Zero];

        return
        [
            IsAtom, Naked, X0, .. setup, Allocate, width, hasMove ? Two : One,
            InitYRegisters, ExtendedListOperand, One, second, .. (extra ?? []),
            Move, X0, Y0, Move, Y0, X0, Move, Marker, second,
            ExactEqualTest, joinFailure, X0, Marker, Move, Other, X0, Label, Four,
            TestHeap, Three, One, PutTuple, X0, ExtendedListOperand, Two, X0, second,
            Deallocate, width, Return, .. exit
        ];
    }
}
