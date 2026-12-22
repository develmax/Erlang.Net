using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamPhysicalLabelOrderChecks
{
    internal const string TestName = "compiler/beam/numbers-final-labels-in-physical-order";
    private const string Fixture = "beam_label_identity_probe.erl";
    private const string NonphysicalLabels = "Labels must be numbered from one in final physical code order.";
    private const string Source = """
        -module(beam_label_identity_probe).
        -on_load(init/0).
        -export([pack/1, via/2, caught/1, initialized/0]).

        init() ->
            persistent_term:put({?MODULE, ready}, true),
            ok.

        initialized() ->
            persistent_term:get({?MODULE, ready}, false).

        pack(Input) ->
            <<Head, Tail/binary>> = produce(Input),
            case Head band 128 of
                128 -> <<0,Head,Tail/binary>>;
                _ -> <<Head,Tail/binary>>
            end.

        via(Captured, Input) ->
            Fun = wrap(Captured),
            Fun(Input).

        wrap(Captured) ->
            fun(Input) -> {Captured, pack(Input)} end.

        caught(Input) ->
            try pack(Input) of
                Value -> {ok,Value}
            catch
                error:Reason -> {error,Reason}
            end.

        produce(high) -> <<128,27,13>>;
        produce(low) -> <<4,3>>;
        produce(Other) -> Other.
        """;

    internal static async Task Run()
    {
        CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_physical_label_order).
            -export([probe/0, create/2, consume/2, protect/1, run/2]).

            create(left,X) -> fun(A) -> {left,A,X} end;
            create(right,X) -> fun() -> X end;
            create(other,_) -> fun run/2.
            consume(F,X) -> F(X).
            protect(F) -> try F() catch error:badarg -> rejected end.
            run(A,B) -> {B,A}.

            probe() ->
                {left,1,k} = consume(create(left,k),1),
                value = protect(create(right,value)),
                F = create(other,ignore), {y,x} = F(x,y),
                rejected = protect(fun() -> error(badarg) end),
                {'EXIT',{{badarity,_},_}} = catch consume(create(right,z),x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_physical_label_order",
            source,
            "5d095641aa54355783e0f51cf40da852e5da17b926861b1674071ae1bf998650"
        );
    }

    private static void CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, Fixture));
        int[] labels = Items(code, "Instructions")
            .Where(instruction => Opcode(instruction) == Label)
            .Select(instruction => (int)(BigInteger)Property(Items(instruction, "Operands").Single(), "Value"))
            .ToArray();
        if (labels.Length == 0 || !labels.SequenceEqual(Enumerable.Range(1, labels.Length)))
        {
            throw new InvalidOperationException(NonphysicalLabels);
        }

    }

    private static byte Opcode(object instruction) =>
        (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>();
}
