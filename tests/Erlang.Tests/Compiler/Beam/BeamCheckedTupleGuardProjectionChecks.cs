using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedTupleGuardProjectionChecks
{
    internal const string TestName = "compiler/beam/sinks-checked-tuple-fields-through-guards";
    private const string Fixture = "beam_guarded_projection_probe.erl";
    private const string WrongLayout = "The projected field crossed a guard with the wrong successor requirements.";
    private const string WrongResult = "Moving a projection changed the case result.";
    private const string Source = """
        -module(beam_guarded_projection_probe).
        -export([lookup/3, compared/3, second_tuple/2, port/1]).
        -record(entry, {key, value}).

        lookup(Entry, Wanted, Default) ->
            case Entry of
                {Wanted, Value} -> Value;
                _ -> Default
            end.

        compared(Entry, Minimum, Default) ->
            case Entry of
                #entry{key = Key, value = Value} when Key >= Minimum -> Value;
                _ -> Default
            end.

        second_tuple({event, Pid, _}, {Witness, _, _}) when Pid =:= Witness -> accepted;
        second_tuple(_, State) -> {ok, State}.

        port({Address, Port}) when is_integer(Port) -> address(Address, Port);
        port(Value) -> {unknown, Value}.
        address(Address, Port) -> {address, Address, Port}.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_checked_tuple_guard_projection).
            -export([probe/0, select/3, shared/3, second/2]).

            select({entry,K,V},K,_) when is_atom(K) -> consume(K,V);
            select(_,_,D) -> D.
            shared({entry,K,V},K,_) when is_atom(K) -> consume(K,V);
            shared({entry,_,V},_,D) -> {D,V};
            shared(_,_,D) -> D.
            second({entry,K,V},{other,K}) -> consume(K,V);
            second(_,X) -> X.
            consume(K,V) -> {K,V}.

            probe() ->
                {k,a} = select({entry,k,a},k,x),
                x = select({entry,1,a},1,x),
                {d,v} = shared({entry,k,v},a,d),
                d = shared({short},k,d),
                {k,v} = second({entry,k,v},{other,k}),
                {other,b} = second({entry,k,v},{other,b}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_tuple_guard_projection",
            source,
            "d963b4695a36c8ea3ad11c2199e191cd59cb05653042401dc3936468903668af"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] beam = BeamCompilerOracle.CompileAndCompare(Source, Fixture);
        CheckLayouts(beam);
        var module = BeamModule.Prepare(beam);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term first = Term.A("first");
            Term second = Term.A("second");
            Term value = Term.A("value");
            Term fallback = Term.A("fallback");
            Term receiver = Term.Tuple(Term.A("event"), first, value);
            Term witness = Term.Tuple(first, second, value);
            Term rejected = Term.Tuple(second, first, value);
            Term pair = Term.Tuple(first, value);
            Term entry = Term.Tuple(Term.A("entry"), second, value);
            Term port = Term.Tuple(value, Term.I(17));
            Term wrongPort = Term.Tuple(value, fallback);
            if (!Term.Tuple(Term.A("address"), value, Term.I(17)).Equals(await module.Invoke(context, "port", port))
                || !Term.Tuple(Term.A("unknown"), wrongPort).Equals(await module.Invoke(context, "port", wrongPort))
                || !Term.Tuple(Term.A("unknown"), fallback).Equals(await module.Invoke(context, "port", fallback))
                || !Term.A("accepted").Equals(await module.Invoke(
                    context,
                    "second_tuple",
                    receiver,
                    witness
                ))
                || !Term.Tuple(Term.A("ok"), rejected).Equals(await module.Invoke(
                    context,
                    "second_tuple",
                    receiver,
                    rejected
                ))
                || !Term.Tuple(Term.A("ok"), fallback).Equals(await module.Invoke(
                    context,
                    "second_tuple",
                    receiver,
                    fallback
                ))
                || !value.Equals(await module.Invoke(
                    context,
                    "lookup",
                    pair,
                    first,
                    fallback
                ))
                || !fallback.Equals(await module.Invoke(
                    context,
                    "lookup",
                    pair,
                    second,
                    fallback
                ))
                || !value.Equals(await module.Invoke(
                    context,
                    "compared",
                    entry,
                    first,
                    fallback
                ))
                || !fallback.Equals(await module.Invoke(
                    context,
                    "compared",
                    entry,
                    value,
                    fallback
                )))
            {
                throw new InvalidOperationException(WrongResult);
            }

            return Nil.Value;
        });
    }

    private static void CheckLayouts(byte[] beam)
    {
        object code = Code(beam);
        object[] instructions = Children(code, "Instructions").ToArray();
        string[] atoms = Children(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] positive = Body("second_tuple");
        int guard = Array.FindIndex(positive, instruction => Opcode(instruction) == TestArity);
        int field = Array.FindIndex(positive, instruction => Opcode(instruction) == GetTupleElement);
        byte[] negative = Body("compared").Select(Opcode).ToArray();
        int compare = Array.IndexOf(negative, IsGreaterOrEqual);
        int projectedValue = Array.LastIndexOf(negative, GetTupleElement);
        if (guard < 0 || field <= guard || projectedValue < 0 || compare < 0 || compare >= projectedValue)
        {
            throw new InvalidOperationException(WrongLayout);
        }

        object[] Body(string name)
        {
            int entry = Array.FindIndex(
                instructions,
                instruction => Opcode(instruction) == FunctionInfo
                && atoms[(int)Value(Children(instruction, "Operands").ElementAt(1))] == name
            );

            return instructions.Skip(entry + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
        }
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static BigInteger Value(object operand) => (BigInteger)Property(operand, "Value");

    private static IEnumerable<object> Children(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>();
}
