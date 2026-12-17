using System.Collections;
using System.Numerics;
using System.Reflection;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamTerminalTupleFrameSlotChecks
{
    internal const string TestName = "compiler/beam/promotes-terminal-tuple-result-scratch";
    private const string Fixture = "beam_terminal_tuple_frame.erl";
    private const string IncorrectWidth = "Only the post-call tuple projection may leave the frame.";
    private const string IncorrectRoots = "Each terminal record result must retain the roots used by that branch.";
    private const string Source = """
        -module(beam_terminal_tuple_frame).
        -export([read/1, negative/1, get/2, touch/1]).
        -record(state, {name, handle, cont}).

        read(S) ->
            Fd = S#state.handle,
            case ?MODULE:get(Fd, S#state.cont) of
                {error, Reason} -> {error, {truncated, Reason}};
                eof -> {ok, S, []};
                {Next, []} -> read(S#state{cont = Next});
                {Next, Items, _} -> {ok, S#state{cont = Next}, Items};
                {Next, Items} -> {ok, S#state{cont = Next}, Items}
            end.

        negative(S) ->
            Fd = S#state.handle,
            case ?MODULE:get(Fd, S#state.cont) of
                {Next, Items, _} -> ?MODULE:touch(Next), {ok, S#state{cont = Next}, Items};
                {Next, Items} -> {ok, S#state{cont = Next}, Items};
                eof -> {ok, S, []}
            end.

        get(_, {return, Value}) -> Value;
        get(_, {retry, Value}) -> {{return, Value}, []}.

        touch(Value) -> Value.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_terminal_tuple_frame_slot).
            -export([probe/0, read/1, keep/1, first/2]).
            -record(state,{name,key,cont}).

            read(#state{key=K,cont=C}=S) ->
                case step(K,C) of
                    eof -> {ok,S,[]};
                    {error,E} -> {error,{failed,E}};
                    {Next,Rows} -> {ok,S#state{cont=Next},Rows}
                end.
            keep(#state{key=K}=S) -> V = id(K), {V,[S#state.name],S}.
            first(S,Other) -> K = S#state.key, V = id(Other), {K,V,[S#state.name]}.
            step(_,done) -> eof;
            step(error,E) -> {error,E};
            step(K,V) -> {done,[{K,V}]}.
            id(X) -> X.

            probe() ->
                {ok,{state,n,k,done},[{k,v}]} = read({state,n,k,v}),
                {ok,{state,n,k,done},[]} = read({state,n,k,done}),
                {error,{failed,reason}} = read({state,n,error,reason}),
                {k,[n],{state,n,k,v}} = keep({state,n,k,v}),
                {k,z,[n]} = first({state,n,k,v},z),
                {'EXIT',{{badrecord,other},_}} = catch first(other,z),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_tuple_frame_slot",
            source,
            "65ca1ae4570ab78b3337e96989f85975057952929214b6922a57f6be14c034d8"
        );
    }

    private static Task CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, Fixture));
        var functions = ((IEnumerable)Property(code, "Functions")).Cast<object>().ToArray();
        var instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        int readStart = FindStart("read");
        int negativeStart = FindStart("negative");
        var read = instructions[readStart..negativeStart];
        var negative = instructions[negativeStart..FindStart("get")];
        if (Allocation(read) != 1 || Allocation(negative) != 3)
        {
            throw new InvalidOperationException(IncorrectWidth);
        }

        var heaps = read.Where(instruction => Opcode(instruction) == TestHeap)
            .Select(instruction => ((int)Operand(instruction, 0), (int)Operand(instruction, 1)));
        if (!heaps.SequenceEqual([(9, 1), (6, 1), (5, 2), (9, 2), (4, 0)]))
        {
            throw new InvalidOperationException(IncorrectRoots);
        }

        int firstHeap = Array.FindIndex(read, instruction => Opcode(instruction) == TestHeap);
        if (Opcode(read[firstHeap + 1]) != GetTupleElement || Operand(read[firstHeap + 1], 2) != 1
            || Opcode(read[firstHeap + 2]) != UpdateRecord || Operand(read[firstHeap + 2], 3) != 1
            || Opcode(read[firstHeap + 3]) != GetTupleElement || Operand(read[firstHeap + 3], 2) != 0
            || Opcode(read[firstHeap + 4]) != PutTuple)
        {
            throw new InvalidOperationException(IncorrectRoots);
        }

        var nil = read.Single(instruction => Opcode(instruction) == IsNil);
        if (Operand(nil, 1) != 0)
        {
            throw new InvalidOperationException(IncorrectRoots);
        }

        return Task.CompletedTask;

        int FindStart(string name) =>
            (int)Property(functions.Single(function => (string)Property(function, "Name") == name), "FirstInstructionIndex");
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static BigInteger Allocation(IEnumerable<object> instructions) =>
        Operand(instructions.Single(instruction => Opcode(instruction) is Allocate or AllocateHeap), 0);

    private static BigInteger Operand(object instruction, int index) =>
        (BigInteger)Property(((IEnumerable)Property(instruction, "Operands")).Cast<object>().ElementAt(index), "Value");
}
