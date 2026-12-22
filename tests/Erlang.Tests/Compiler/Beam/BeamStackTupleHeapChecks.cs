using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamStackTupleHeapChecks
{
    internal const string TestName = "compiler/beam/reserves-heap-before-projecting-a-stack-rooted-tuple";
    private const string IncorrectRoots = "The heap check must retain X sources and may reserve before reading a tuple rooted in Y.";
    private const string Source = """
        -module(y_tuple_heap_probe).
        -export([nonterminal/1, x_root/1]).
        -record(payload,{marker,data}).
        nonterminal(Row=#payload{}) ->
            remember(Row#payload.marker),
            Result = {wrapped,Row#payload.data},
            remember(Result),
            Result.
        x_root(Row=#payload{}) -> {wrapped,Row#payload.data}.
        remember(Value) -> erlang:put(last_tuple_heap,Value).
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_stack_tuple_heap).
            -export([probe/0, saved/1, root/2, disjoint/2]).

            saved({tag,K,_}=T) -> remember(K), {K,[element(3,T)],T}.
            root({tag,K,V},X) -> {X,[{K,V}],K}.
            disjoint(left,{tag,K,V}) -> remember(V), {K, [V]};
            disjoint(right,{tag,K,V}) -> remember(K), {[K],V};
            disjoint(_,V) -> V.
            remember(K) -> put(last,K).

            probe() ->
                {k,[v],{tag,k,v}} = saved({tag,k,v}), k = get(last),
                {x,[{k,v}],k} = root({tag,k,v},x), {k,[v]} = disjoint(left,{tag,k,v}),
                v = get(last), {[k],v} = disjoint(right,{tag,k,v}), k = erase(last),
                bad = disjoint(left,bad),
                {'EXIT',{function_clause,_}} = catch saved({tag,k}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_stack_tuple_heap",
            source,
            "845f47870e0ab7f4f4d19e93cd26ab69095d5ee1503a4f16ae039b153705dc06"
        );
    }

    private static Task CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, "y_tuple_heap_probe.erl"));
        object[] instructions = Items(code, "Instructions").ToArray();
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        Verify("nonterminal", "y", 0);
        Verify("x_root", "x", 1);

        return Task.CompletedTask;

        void Verify(string name, string source, int count)
        {
            int info = Array.FindIndex(
                instructions,
                i => Opcode(i) == FunctionInfo && atoms[(int)Number(i, 1)] == name
            );
            object[] body = instructions.Skip(info + 1).TakeWhile(i => Opcode(i) != FunctionInfo).ToArray();
            int check = Array.FindIndex(body, i => Opcode(i) == TestHeap);
            if (info < 0 || check < 0 || check + 1 >= body.Length
                || Number(body[check], 1) != count || Opcode(body[check + 1]) != GetTupleElement
                || (string)Property(Items(body[check + 1], "Operands").First(), "Kind") != source)
            {
                throw new InvalidOperationException(IncorrectRoots);
            }
        }
    }

    private static BigInteger Number(object instruction, int index) =>
        (BigInteger)Property(Items(instruction, "Operands").ElementAt(index), "Value");

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object item, string name) => ((IEnumerable)Property(item, name)).Cast<object>();
}
