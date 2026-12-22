using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamSingleReturningCallFrameChecks
{
    internal const string TestName = "compiler/beam/uses-zero-slot-frame-for-single-returning-call";
    private const string Fixture = "single_returning_call_frame_probe.erl";
    private const string WrongCallFrame = "Pre-call closure preparation must keep its heap roots and only the return frame.";
    private const string LostSavedValue = "The value read after the call must retain a stack slot.";

    internal const string Source = """
        -module(single_returning_call_frame_probe).
        -export([list_helper/1, external/1, local/1, captures/2, needs_slot/2, checked/1, discard/1]).

        list_helper(Bytes) ->
            Encode = fun
                (0) -> $x;
                (C) -> C
            end,
            unicode:characters_to_list([Encode(C) || C <- Bytes]).

        external(Bytes) ->
            Encode = fun(C) -> C band 127 end,
            list_to_binary(lists:map(Encode, Bytes)).

        local(Bytes) ->
            Encode = fun(C) -> C band 127 end,
            list_to_binary(map_local(Encode, Bytes)).

        captures(Bytes, Mask) ->
            Encode = fun(C) -> C band Mask end,
            list_to_binary(lists:map(Encode, Bytes)).

        needs_slot(Bytes, Header) ->
            Encode = fun(C) -> C band 127 end,
            Values = lists:map(Encode, Bytes),
            list_to_binary([Header | Values]).

        checked({list, Bytes}) ->
            Encode = fun(C) -> C band 127 end,
            list_to_binary(lists:map(Encode, Bytes)).

        discard(Bytes) ->
            Inspect = fun(C) -> C band 127 end,
            lists:foreach(Inspect, Bytes),
            ok.

        map_local(Fun, Bytes) -> lists:map(Fun, Bytes).
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_single_returning_call_frame).
            -export([probe/0, leaf/1, called/1, capture/2, guarded/2, effect/1]).

            leaf({ok,X}) -> {ok,[X]};
            leaf(X) -> X.
            called({ok,X}) -> {ok,atom_to_list(X)};
            called({use,X}) -> {used,local(X)};
            called(X) -> X.
            capture(X,T) -> F = fun(Y) -> {X,Y} end, {local(F),T}.
            guarded(X,Y) when is_atom(X) -> {atom_to_list(X),Y};
            guarded(_,Y) -> {other,Y}.
            effect(X) -> put(value,X), ok.
            local(X) -> X.

            probe() ->
                {ok,[x]} = leaf({ok,x}), absent = leaf(absent),
                {ok,"a"} = called({ok,a}), {used,y} = called({use,y}),
                42 = called(42), {F,y} = capture(x,y), {x,z} = F(z),
                {"ok",saved} = guarded(ok,saved), {other,saved} = guarded(1,saved),
                ok = effect(v), v = erase(value),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_single_returning_call_frame",
            source,
            "ecb778ca4c8702abd370de2f0c50842486a6d3c9c9720a4e4cd8ede09d8bd96d"
        );
    }

    private static Task CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, Fixture));
        object[] instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        int[] starts = Enumerable.Range(0, instructions.Length)
            .Where(index => Opcode(instructions[index]) == FunctionInfo)
            .ToArray();
        for (int index = 0; index < 4; index++)
        {
            object[] function = instructions[starts[index]..starts[index + 1]];
            object allocation = function.Single(instruction => Opcode(instruction) == AllocateHeap);
            object tail = function.Single(instruction => Opcode(instruction) == TailExternalCallWithFrame);
            object closure = function.Single(instruction => Opcode(instruction) == MakeFun);
            if (Value(Operands(allocation)[0]) != 0 || Value(Operands(tail)[^1]) != 0
                || (string)Property(Operands(closure)[1], "Kind") != "x"
                || function.Count(instruction => Opcode(instruction) is LocalCall or ExternalCall) != 1)
            {
                throw new InvalidOperationException(WrongCallFrame);
            }
        }

        object[] discarded = instructions[starts[6]..starts[7]];
        if (!discarded.Any(instruction => Opcode(instruction) == AllocateHeap && Value(Operands(instruction)[0]) == 0)
            || !discarded.Any(instruction => Opcode(instruction) == Deallocate && Value(Operands(instruction)[0]) == 0)
            || discarded.Count(instruction => Opcode(instruction) == ExternalCall) != 1)
        {
            throw new InvalidOperationException(WrongCallFrame);
        }

        object[] kept = instructions[starts[4]..starts[5]];
        int call = Array.FindIndex(kept, instruction => Opcode(instruction) == ExternalCall);
        if (call < 0 || !kept.Skip(call + 1).Any(instruction => Operands(instruction)
                .Any(operand => (string)Property(operand, "Kind") == "y")))
        {
            throw new InvalidOperationException(LostSavedValue);
        }


        return Task.CompletedTask;
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static object[] Operands(object instruction) => ((IEnumerable)Property(instruction, "Operands")).Cast<object>().ToArray();

    private static BigInteger Value(object operand) => (BigInteger)Property(operand, "Value");
}
