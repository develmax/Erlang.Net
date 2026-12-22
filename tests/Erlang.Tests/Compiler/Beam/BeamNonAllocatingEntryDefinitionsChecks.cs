using System.Collections;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamNonAllocatingEntryDefinitionsChecks
{
    internal const string TestName = "compiler/beam/ignores-overwritten-entry-roots-before-handler-and-bif";
    internal const string Fixture = "beam_entry_root_defs.erl";
    private const string RedundantRoot = "A nonallocating entry definition retained its overwritten frame root.";

    internal const string Source = """
        -module(beam_entry_root_defs).
        -export([query/0, stop/0, observe/0]).

        query() -> consume({node(), registered()}).
        stop() -> catch ets:delete(erase(example_table)).
        consume({Node, Names}) -> {Node, is_list(Names)}.

        observe() ->
            put(example_table, ets:new(entry_definition_fixture, [])),
            A = stop(),
            B = case stop() of
                {'EXIT', {badarg, _}} -> missing_table;
                Other -> Other
            end,
            {query(), A, B, get(example_table)}.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_non_allocating_entry_definitions).
            -export([probe/0, replace/2, retained/2, caught/2]).

            replace(K,V) ->
                A = case K of old -> V; _ -> self() end,
                {read(A),K}.
            retained(K,V) ->
                A = case K of fresh -> read({new,V}); _ -> V end,
                {read(A),K,V}.
            caught(K,V) ->
                try list_to_atom(K) of A -> {A,V} catch error:badarg -> {V,K} end.
            read(X) -> X.

            probe() ->
                {stored,old} = replace(old,stored),
                {Pid,other} = replace(other,stored),
                Pid = self(),
                {{new,v},fresh,v} = retained(fresh,v),
                {v,other,v} = retained(other,v),
                {ok,v} = caught("ok",v),
                {v,x} = caught(x,v),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_non_allocating_entry_definitions",
            source,
            "7d3dcb0440e0d5ae2eeacb66639d099969be4cde5b4c23a9ccd489398ff96454"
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
        if (!DefinesWithoutClear(opcodes[entries[0]..entries[1]], BifZero)
            || !DefinesWithoutClear(opcodes[entries[1]..entries[2]], CatchEnter))
        {
            throw new InvalidOperationException(RedundantRoot);
        }


        return Task.CompletedTask;
    }

    private static bool DefinesWithoutClear(byte[] body, byte definition)
    {
        int assignment = Array.IndexOf(body, definition);
        int frame = Array.IndexOf(body, Allocate);

        return frame >= 0 && assignment > frame && !body[(frame + 1)..assignment].Contains(InitYRegisters);
    }
}
