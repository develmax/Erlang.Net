using System.Collections;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamDeferredTaggedConsHeadChecks
{
    internal const string TestName = "compiler/beam/defers-safe-recursive-cons-head";
    private const string WrongCode = "The tagged head must use the saved operands after the recursive tail returns.";
    private const string Source = """
        -module(beam_deferred_tagged_cons).
        -export([entry/1, effect/1]).
        entry([{tag, Name, Payload}|Rest]) ->
            Group = {packed, Payload},
            [{frame, Name, Group}|entry(Rest)];
        entry([]) ->
            [].
        effect([{tag, Name, Payload}|Rest]) ->
            Group = erlang:put(mark, Payload),
            [{frame, Name, Group}|effect(Rest)];
        effect([]) ->
            [].
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_deferred_tagged_cons_head).
            -export([probe/0, walk/1, effects/1, retain/1]).

            walk([{tag,N,V}|T]) -> P = {packed,V}, [{frame,N,P}|walk(T)];
            walk([]) -> [].
            effects([{tag,N,V}|T]) -> P = put(last,V), [{frame,N,P}|effects(T)];
            effects([]) -> [].
            retain([{tag,N,V}|T]) -> P = {packed,V}, put(current,P), [{frame,N,P}|retain(T)];
            retain([]) -> [].

            probe() ->
                L = [{tag,a,1},{tag,b,2}],
                R = [{frame,a,{packed,1}},{frame,b,{packed,2}}],
                R = walk(L), [] = walk([]), R = retain(L),
                {packed,2} = erase(current),
                [{frame,a,undefined},{frame,b,1}] = effects(L), 2 = erase(last),
                {'EXIT',{function_clause,_}} = catch effects([{tag,a,kept},invalid]),
                kept = erase(last),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_deferred_tagged_cons_head",
            source,
            "0f8128dff5cea15344340318f102a85f3bb258525ee7450c985508730c4b1421"
        );
    }

    private static Task CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, "beam_deferred_tagged_cons.erl"));
        object function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == "entry");
        int first = (int)Property(function, "FirstInstructionIndex");
        int end = (int)Property(function, "EndInstructionIndex");
        byte[] opcodes = Items(code, "Instructions")[first..end].Select(instruction =>
            (byte)Property(Property(instruction, "Definition"), "Opcode")).ToArray();
        ReadOnlySpan<byte> afterCall = [LocalCall, TestHeap, PutTuple, PutList, Deallocate, Return];
        if (opcodes.AsSpan().IndexOf(afterCall) < 0)
        {
            throw new InvalidOperationException(WrongCode);
        }

        return Task.CompletedTask;

    }

    private static object[] Items(object owner, string property) =>
        ((IEnumerable)Property(owner, property)).Cast<object>().ToArray();
}
