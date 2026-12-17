using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamStackArgumentLifetimeChecks
{
    internal const string TestName = "compiler/beam/reuses-dead-outgoing-stack-values-without-clobbering-live-inputs";
    private const string Source = """
        -module(ordered_stack_value_probe).
        -export([closed/1, live/1, reserve/1, tap/2, record/4, finish/3]).
        closed(Input) ->
            A = ?MODULE:reserve({a, Input}),
            B = ?MODULE:reserve({b, Input}),
            C = ?MODULE:reserve({c, Input}),
            Tail = ?MODULE:reserve({tail, Input}),
            ?MODULE:record(A, B, C, [{value, Tail}]),
            Left = ?MODULE:tap(Input, left),
            Right = ?MODULE:tap(Input, right),
            ?MODULE:finish(Input, Left, Right).
        live(Input) ->
            A = ?MODULE:reserve({a, Input}),
            B = ?MODULE:reserve({b, Input}),
            C = ?MODULE:reserve({c, Input}),
            Tail = ?MODULE:reserve({tail, Input}),
            ?MODULE:record(A, B, C, [{value, Tail}]),
            Left = ?MODULE:tap(Input, left),
            Right = ?MODULE:tap(Input, right),
            ?MODULE:finish(A, Left, Right).
        reserve({_, fail}) -> erlang:error(known_error);
        reserve(Value) -> {reserved, Value}.
        tap(Input, Name) -> {Input, Name}.
        record(A,B,C,D) -> put(trace, {A,B,C,D}).
        finish(Input, A, B) -> {Input, A, B, erase(trace)}.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_stack_argument_lifetime).
            -export([probe/0, closed/1, live/1, caught/1]).

            closed(X) -> A = id({a,X}), B = id({b,X}), V = record(A,B), {V,done}.
            live(X) -> A = id({a,X}), B = id({b,X}), V = record(A,B), {V,A,B,X}.
            caught(X) ->
                A = id({a,X}), B = id({b,X}),
                try list_to_atom(X) of V -> {V,A} catch error:badarg -> {bad,B} end.
            id(X) -> X.
            record(A,B) -> {B,A}.

            probe() ->
                {{{b,x},{a,x}},done} = closed(x),
                {{{b,x},{a,x}},{a,x},{b,x},x} = live(x),
                {ok,{a,"ok"}} = caught("ok"), {bad,{b,invalid}} = caught(invalid),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_stack_argument_lifetime",
            source,
            "48a3dd8cac420ceeb3b0a5c689497db1488a2631ae1105d113f2761886430df1"
        );
    }

    private static Task CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, "ordered_stack_value_probe.erl"));
        object[] instructions = Items(code, "Instructions");
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] closed = Setup("closed");
        object[] live = Setup("live");
        Require(closed.Length == 3 && closed.All(instruction => Opcode(instruction) == Move));
        Require(IsRegister(Items(closed[0], "Operands")[1], "y", 0));
        Require(IsRegister(Items(closed[1], "Operands")[0], "y", 1));
        Require(IsRegister(Items(closed[1], "Operands")[1], "x", 0));
        Require(IsRegister(Items(closed[2], "Operands")[1], "x", 1));
        Require(live.Length == 2 && Opcode(live[0]) == Swap && Opcode(live[1]) == Move);

        return Task.CompletedTask;

        object[] Setup(string name)
        {
            int entry = Array.FindIndex(instructions, instruction => Opcode(instruction) == FunctionInfo
                && atoms[Value(Items(instruction, "Operands")[1])] == name);

            return instructions.Skip(entry + 1)
                .TakeWhile(instruction => Opcode(instruction) != FunctionInfo)
                .SkipWhile(instruction => Opcode(instruction) != ExternalCall || Value(Items(instruction, "Operands")[0]) != 4)
                .Skip(1)
                .SkipWhile(instruction => Opcode(instruction) != ExternalCall || Value(Items(instruction, "Operands")[0]) != 2)
                .Skip(1)
                .TakeWhile(instruction => Opcode(instruction) is Move or Swap)
                .ToArray();
        }
    }

    private static object[] Items(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>().ToArray();

    private static byte Opcode(object item) => (byte)Property(Property(item, "Definition"), "Opcode");

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static bool IsRegister(object operand, string kind, int index) =>
        (string)Property(operand, "Kind") == kind && Value(operand) == index;

    private static void Require(bool passed)
    {
        if (!passed)
        {
            throw new InvalidOperationException("An outgoing stack value was cleared or scheduled outside its lifetime.");
        }
    }
}
