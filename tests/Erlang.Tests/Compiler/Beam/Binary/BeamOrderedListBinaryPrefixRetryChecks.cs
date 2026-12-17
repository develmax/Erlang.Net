using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamOrderedListBinaryPrefixRetryChecks
{
    internal const string TestName = "compiler/beam/reuses-cursor-for-ordered-binary-list-prefix-retry";
    private const string WrongCursor = "The ordered binary prefixes lost their shared cursor or raw fallback.";
    private const string SourceFile = "beam_prefix_retries_probe.erl";
    private const string Source = """
        -module(beam_prefix_retries_probe).
        -export([walk/2]).
        walk([<<"012345678", _/binary>>|Tail], Acc) ->
            {lists:reverse(Acc),Tail};
        walk([<<"012345678beta-longrest", _/binary>>|Tail], Acc) ->
            {lists:reverse(Acc),Tail};
        walk([Head|Tail], Acc) ->
            walk(Tail, [Head|Acc]).
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_ordered_list_binary_prefix_retry).
            -export([probe/0, walk/1, arity/1]).

            walk([<<"abc-long",R/binary>>|T]) -> {long,R,T};
            walk([<<"abc",R/binary>>|T]) -> {short,R,T};
            walk([<<"abd",R/binary>>|T]) -> {other,R,T};
            walk([H|T]) -> {raw,H,T};
            walk([]) -> empty.
            arity([{key,A,B}|Tail]) -> {A,B,Tail};
            arity([{key,A}|Tail]) -> {A,Tail};
            arity([H|Tail]) -> {raw,H,Tail}.

            probe() ->
                {long,<<"x">>,[t]} = walk([<<"abc-longx">>,t]),
                {short,<<"-lo">>,[]} = walk([<<"abc-lo">>]),
                {short,<<>>,[]} = walk([<<"abc">>]),
                {other,<<"x">>,[]} = walk([<<"abdx">>]),
                {raw,<<"ab">>,[]} = walk([<<"ab">>]),
                {raw,one,tail} = walk([one|tail]), empty = walk([]),
                {a,b,[]} = arity([{key,a,b}]), {a,t} = arity([{key,a}|t]),
                {raw,{key},[]} = arity([{key}]),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_ordered_list_binary_prefix_retry",
            source,
            "e068ea844de823781e73685905a17f60f48c034778a83d6e0c2a5ad71f2124ec"
        );
    }

    private static Task CheckExistingCases()
    {
        byte[] image = CodeGeneration.CompileBeamModule(Source, SourceFile);
        object[] instructions = Read(Code(image), "Instructions").ToArray();
        object[] matches = instructions.Where(instruction => Opcode(instruction) == MatchBinaryString).ToArray();
        if (instructions.Count(instruction => Opcode(instruction) == StartBinaryMatch) != 1
            || matches.Length != 2
            || matches.Any(match => Operand(match, 1) != 3)
            || Operand(matches[0], 2) != 72
            || Operand(matches[1], 2) != 88
            || !instructions.Any(instruction => Opcode(instruction) == TailLocalCall && Operand(instruction, 0) == 2))
        {
            throw new InvalidOperationException(WrongCursor);
        }

        return Task.CompletedTask;

    }

    private static int Operand(object instruction, int index) =>
        (int)(BigInteger)Property(Read(instruction, "Operands").ElementAt(index), "Value");

    private static byte Opcode(object instruction) =>
        (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Read(object value, string name) =>
        ((IEnumerable)Property(value, name)).Cast<object>();
}
