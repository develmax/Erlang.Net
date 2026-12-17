using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedPairListArgumentsChecks
{
    internal const string TestName = "compiler/beam/schedules-live-checked-pair-list-arguments";
    private const string Module = "beam_nested_pair_list_probe";
    private const string WrongLayout = "Checked pair projections may move past the heap test only for fields owned by the outgoing list.";
    private const string Source = """
        -module(beam_nested_pair_list_probe).
        -export([run/1, retained/1, report/2]).
        run(Key) ->
            Status = erlang:get(Key),
            ?MODULE:report(before, []),
            case Status of
                ok -> ok;
                {error,{Kind,Detail}} ->
                    ?MODULE:report(status, [Kind, Detail]),
                    Status
            end.
        retained(Key) ->
            Status = erlang:get(Key),
            ?MODULE:report(before, []),
            case Status of
                ok -> ok;
                {error,{Kind,Detail}} ->
                    ?MODULE:report(status, [Kind, Detail]),
                    {Status, Kind}
            end.
        report(Key, Values) -> erlang:put(Key, Values).
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_checked_pair_list_arguments).
            -export([probe/0, project/1, saved/1, report/2]).

            project(Key) ->
                Pair = get(Key), report(before,[]),
                case Pair of {ok,{A,B}} -> report(result,[B,A]); _ -> absent end.
            saved(Key) ->
                Pair = get(Key), report(before,[]),
                case Pair of {ok,{A,B}} -> {report(result,[B,A]),Pair,A}; _ -> absent end.
            report(Tag,List) -> put(last,{Tag,List}).

            probe() ->
                absent = project(unset),
                put(pair,{ok,{a,b}}),
                {before,[]} = project(pair),
                {result,[b,a]} = get(last),
                {{before,[]},{ok,{a,b}},a} = saved(pair),
                put(pair,{ok,bad}),
                absent = saved(pair),
                erase(pair),
                erase(last),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_pair_list_arguments",
            source,
            "77b8d52d52fb411731a376b66a738e0498521de7fb122e0d4b19adc4b820ce89"
        );
    }

    private static Task CheckExistingCases()
    {
        object image = Code(BeamCompilerOracle.CompileAndCompare(Source, Module + ".erl"));
        object[] instructions = Items(image, "Instructions").ToArray();
        string[] atoms = Items(Property(image, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] reused = Body("run");
        int heap = Array.FindIndex(reused, instruction => Opcode(instruction) == TestHeap);
        if (heap < 3 || heap + 2 >= reused.Length || Opcode(reused[heap - 1]) != TestArity
            || Operands(reused[heap]) is not [var words, var live] || Value(words) != 4 || Value(live) != 1
            || !Projects(reused[heap + 1], 0, 1) || !Projects(reused[heap + 2], 1, 0))
        {
            throw new InvalidOperationException(WrongLayout);
        }

        object[] retained = Body("retained");
        int retainedHeap = Array.FindIndex(retained, instruction => Opcode(instruction) == TestHeap);
        if (retainedHeap < 2 || Opcode(retained[retainedHeap - 1]) != TestArity || Opcode(retained[retainedHeap + 1]) != GetTupleElement
            || Operands(retained[retainedHeap + 1]) is not [_, _, var saved] || !Equals(Property(saved, "Kind"), "y"))
        {
            throw new InvalidOperationException(WrongLayout);
        }

        return Task.CompletedTask;

        object[] Body(string name)
        {
            int entry = Array.FindIndex(
                instructions,
                instruction => Opcode(instruction) == FunctionInfo && atoms[Value(Operands(instruction)[1])] == name
            );

            return instructions.Skip(entry + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
        }
    }

    private static bool Projects(object instruction, int field, int destination) =>
        Opcode(instruction) == GetTupleElement && Operands(instruction) is [var source, var index, var target]
        && IsX(source, 0) && Value(index) == field && IsX(target, destination);

    private static bool IsX(object operand, int register) => Equals(Property(operand, "Kind"), "x") && Value(operand) == register;

    private static object[] Operands(object instruction) => Items(instruction, "Operands").ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static IEnumerable<object> Items(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>();
}
