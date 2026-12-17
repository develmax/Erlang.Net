using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamPositionedBinaryCasePlanChecks
{
    internal const string TestName = "compiler/beam/plans-owned-positioned-case-selectors";
    private const string PlanMismatch = "Unexpected source ownership or discriminator plan.";
    private const string Source = """
        -module(positioned_binary_case_ownership).
        -export([select/1, wider_selector/1, overlap/1, joined_selector/1]).

        select(Input) ->
            case Input of
                <<0:1, Rest/bitstring>> ->
                    Pad = erlang:bit_size(Rest) band 3,
                    {Value, Suffix} =
                        case Rest of
                            <<_:Pad, 0:1, Count:5, Tail/bitstring>> when Count > 0 ->
                                {Count, Tail};
                            <<_:Pad, 1:1, 0:1, Count:6, Tail/bitstring>> when Count > 0 ->
                                {Count + 64, Tail};
                            <<_:Pad, 1:1, 1:1, Count:4, Tail/bitstring>> when Count > 0 ->
                                {Count + 128, Tail}
                        end,
                    {Value, Suffix};
                <<1:1, Other/bitstring>> ->
                    {other, Other}
            end.

        wider_selector(Input) ->
            case Input of
                <<2:2, Rest/bitstring>> ->
                    Pad = erlang:bit_size(Rest) band 1,
                    {Value, Suffix} =
                        case Rest of
                            <<_:Pad, 0:1, 0:1, Count:4, Tail/bitstring>> when Count > 0 ->
                                {Count, Tail};
                            <<_:Pad, 0:1, 1:1, Count:6, Tail/bitstring>> when Count > 0 ->
                                {Count + 64, Tail};
                            <<_:Pad, 1:1, Count:5, Tail/bitstring>> when Count > 0 ->
                                {Count + 128, Tail}
                        end,
                    {Value, Suffix};
                <<_:2, Other/bitstring>> ->
                    {other, Other}
            end.

        overlap(Input) ->
            case Input of
                <<0:1, Rest/bitstring>> ->
                    Pad = erlang:bit_size(Rest) band 3,
                    {Value, Suffix} =
                        case Rest of
                            <<_:Pad, 0:1, Count:5, Tail/bitstring>> when Count > 0 ->
                                {Count, Tail};
                            <<_:Pad, 0:1, Count:5, Tail/bitstring>> ->
                                {fallback, {Count, Tail}};
                            <<_:Pad, 1:1, Count:5, Tail/bitstring>> ->
                                {other, {Count, Tail}}
                        end,
                    {Value, Suffix};
                <<1:1, Other/bitstring>> ->
                    {other, Other}
            end.

        joined_selector(Input) ->
            {Kind, Rest} =
                case Input of
                    <<0:1, Tail/bitstring>> -> {zero, Tail};
                    <<1:1, Tail/bitstring>> -> {one, Tail}
                end,
            Pad = erlang:bit_size(Rest) band 3,
            {Value, Suffix} =
                case Rest of
                    <<_:Pad, 0:1, Count:5, TailAfter/bitstring>> when Count > 0 ->
                        {Count, TailAfter};
                    <<_:Pad, 1:1, 0:1, Count:6, TailAfter/bitstring>> when Count > 0 ->
                        {Count + 64, TailAfter};
                    <<_:Pad, 1:1, 1:1, Count:4, TailAfter/bitstring>> when Count > 0 ->
                        {Count + 128, TailAfter}
                end,
            {Kind, Value, Suffix}.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_positioned_binary_case_plan).
            -export([probe/0, read/2, escaped/2]).

            read(Pad,Bin) ->
                case Bin of
                    <<_:Pad,0:1,N:3,T/bitstring>> when N > 0 -> {zero,N,T};
                    <<_:Pad,1:1,0:1,N:2,T/bitstring>> when N > 0 -> {one,N,T};
                    <<_:Pad,1:1,1:1,N:2,T/bitstring>> -> {two,N,T};
                    _ -> other
                end.
            escaped(Pad,Bin) ->
                case Bin of
                    <<_:Pad,1:1,1:1,V:2,Rest/bitstring>> -> {Rest,V,Bin};
                    <<_:Pad,1:1,V:3,Rest/bitstring>> -> {V,Rest};
                    _ -> Bin
                end.

            probe() ->
                {zero,3,<<1:1>>} = read(2,<<0:2,0:1,3:3,1:1>>),
                {one,2,<<>>} = read(1,<<1:1,1:1,0:1,2:2>>),
                {two,0,<<0:1>>} = read(0,<<1:1,1:1,0:2,0:1>>),
                other = read(4,<<1:3>>), other = read(-1,<<0>>),
                other = read(0,<<0:4>>),
                B = <<1:1,1:1,3:2,4:3>>, {<<4:3>>,3,B} = escaped(0,B),
                {1,<<>>} = escaped(0,<<1:1,1:3>>),
                <<1:2>> = escaped(2,<<1:2>>),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_positioned_binary_case_plan",
            source,
            "809b6c37e9509963b5a1eb85d2d08e92e25afe5ef204d56b9d1d443a98440cf7"
        );
    }

    private static async Task CheckExistingCases()
    {
        string earlierPrefix = Source.Replace(
            "<<_:Pad, 1:1, 0:1, Count:6, Tail/bitstring>>",
            "<<_:Pad, 0:1, 0:1, Count:6, Tail/bitstring>>",
            StringComparison.Ordinal
        );
        BeamCompilerOracle.CompileAndCompare(earlierPrefix, "positioned_binary_case_ownership.erl");

        string escaping = Source.Replace("{Value, Suffix};", "{Value, Suffix, Rest};", StringComparison.Ordinal);
        BeamCompilerOracle.CompileAndCompare(escaping, "positioned_binary_case_ownership.erl");

        string separateSizeFunction = Source.Replace(
            "-module(positioned_binary_case_ownership).",
            "-module(positioned_binary_case_ownership).\n-compile({no_auto_import,[bit_size/1]}).",
            StringComparison.Ordinal
        ).Replace("erlang:bit_size(Rest)", "bit_size(Rest)", StringComparison.Ordinal)
            + "\nbit_size(_) -> 0.\n";
        BeamCompilerOracle.CompileAndCompare(separateSizeFunction, "positioned_binary_case_ownership.erl");

        await CheckPositionedCaseEmission();
    }

    private static async Task CheckPositionedCaseEmission()
    {
        byte[] bytes = BeamCompilerOracle.CompileAndCompare(Source, "positioned_binary_case_ownership.erl");
        byte[] opcodes = ((IEnumerable)Property(Code(bytes), "Instructions")).Cast<object>()
            .Select(instruction => (byte)Property(Property(instruction, "Definition"), "Opcode")).ToArray();
        int[] starts = Enumerable.Range(0, opcodes.Length).Where(index => opcodes[index] == FunctionInfo).ToArray();
        if (starts.Length < 5)
        {
            throw new InvalidOperationException(PlanMismatch);
        }

        for (int index = 0; index < 2; index++)
        {
            byte[] body = opcodes[starts[index]..starts[index + 1]];
            int rollback = Array.IndexOf(body, SetBinaryPosition);
            if (body.Count(opcode => opcode == SkipBinaryBits) != 1 || !body.Contains(GetBinaryPosition)
                || rollback < 0 || !body.Skip(rollback + 1).Contains(CaseEnd))
            {
                throw new InvalidOperationException(PlanMismatch);
            }
        }

        if (!opcodes[starts[2]..starts[4]].Contains(SetBinaryPosition))
        {
            throw new InvalidOperationException(PlanMismatch);
        }

        var image = BeamModule.Prepare(bytes);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term tail = new BitString([128], 2);
            Term expectation = Term.Tuple(Term.I(5), tail);
            Term shortInput = new BitString([98, 192], 11);
            Term zeroCount = new BitString([96, 64], 11);
            if (!expectation.Equals(await image.Invoke(context, "select", shortInput))
                || !expectation.Equals(await image.Invoke(context, "wider_selector", new BitString([162, 192], 11)))
                || !Term.Tuple(Term.I(69), new BitString([176], 4)).Equals(
                    await image.Invoke(context, "select", new BitString([112, 182], 15)))
                || !Term.Tuple(Term.I(133), tail).Equals(
                    await image.Invoke(context, "select", new BitString([122, 192], 11)))
                || !Term.Tuple(Term.A("fallback"), Term.Tuple(Term.I(0), tail)).Equals(
                    await image.Invoke(context, "overlap", zeroCount))
                || !Term.Tuple(Term.A("zero"), Term.I(5), tail).Equals(
                    await image.Invoke(context, "joined_selector", shortInput)))
            {
                throw new InvalidOperationException(PlanMismatch);
            }

            await Reject(zeroCount, new BitString([192, 128], 10));
            await Reject(new BitString([96], 7), new BitString([192], 6));
            await Reject(new BitString([]), new BitString([]));

            return Nil.Value;

            async Task Reject(Term input, Term suffix)
            {
                try
                {
                    await image.Invoke(context, "select", input);
                    throw new InvalidOperationException(PlanMismatch);
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.Tuple(Term.A("case_clause"), suffix)))
                {
                }
            }
        });
    }

}
