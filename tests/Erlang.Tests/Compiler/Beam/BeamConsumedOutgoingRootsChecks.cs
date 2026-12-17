using System.Collections;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamConsumedOutgoingRootsChecks
{
    internal const string TestName = "compiler/beam/clears-a-retained-argument-at-its-final-call";
    internal const string Fixture = "beam_outgoing_last_use.erl";
    private const string MissingRootClear = "The final use of the retained argument did not release its Y root.";
    private const string ClearedLiveRoot = "A live or protected argument was cleared by outgoing call lowering.";
    internal const string Source = """
        -module(beam_outgoing_last_use).
        -export([terminal/1, reuse/1, caught/1, observe/0]).

        terminal(Text) ->
            {ok, Pattern} = re:compile("^[0-9A-Za-z_\\-]+$", [unicode]),
            case re:run(Text, Pattern) of
                {match, _} -> true;
                nomatch -> false
            end.

        reuse(Text) ->
            {ok, Pattern} = re:compile("^[0-9A-Za-z_\\-]+$", [unicode]),
            {Text, re:run(Text, Pattern)}.

        caught(Text) ->
            {ok, Pattern} = re:compile("^[0-9A-Za-z_\\-]+$", [unicode]),
            case catch re:run(Text, Pattern) of
                {'EXIT', _} -> {failed, Text};
                Result -> Result
            end.

        observe() ->
            [terminal("abc"), terminal("abc!"), reuse("abc"),
             caught("abc"), caught(invalid)].
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_consumed_outgoing_roots).
            -export([probe/0, final/2, retained/2, protected/2, append/2]).

            final(X,Y) -> V = take(Y), {ok,take({V,X})}.
            retained(X,Y) -> V = take(Y), {take({V,X}),X}.
            protected(X,Y) ->
                V = take(Y),
                try list_to_atom(X) of R -> {V,R} catch error:badarg -> {bad,X} end.
            append([H|T],Acc) -> V = take(H), append(T,Acc++[V]);
            append([],Acc) -> Acc.
            take(X) -> X.

            probe() ->
                {ok,{y,x}} = final(x,y),
                {{y,x},x} = retained(x,y),
                {ok,a} = protected("a",ok),
                {bad,x} = protected(x,ok),
                [1,2,3] = append([2,3],[1]),
                {'EXIT',{function_clause,_}} = catch append([1|x],[]),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_consumed_outgoing_roots",
            source,
            "5012c40f3f916bcb7e11459a8d27f37899273771715d690a863c0d75816c2bb8"
        );
    }

    private static Task CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, Fixture));
        byte[] opcodes = ((IEnumerable)Property(code, "Instructions")).Cast<object>()
            .Select(instruction => (byte)Property(Property(instruction, "Definition"), "Opcode"))
            .ToArray();
        int[] entries = Enumerable.Range(0, opcodes.Length)
            .Where(index => opcodes[index] == FunctionInfo)
            .ToArray();
        byte[] terminal = opcodes[entries[0]..entries[1]];
        byte[] reuse = opcodes[entries[1]..entries[2]];
        if (!ClearsBeforeSecondCall(terminal))
        {
            throw new InvalidOperationException(MissingRootClear);
        }

        if (ClearsBeforeSecondCall(reuse))
        {
            throw new InvalidOperationException(ClearedLiveRoot);
        }


        return Task.CompletedTask;
    }

    private static bool ClearsBeforeSecondCall(byte[] body)
    {
        int first = Array.IndexOf(body, ExternalCall);
        int last = Array.IndexOf(body, ExternalCall, first + 1);

        return first >= 0 && last > first && body[(first + 1)..last].Contains(InitYRegisters);
    }
}
