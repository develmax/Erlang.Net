using System.Collections;
using System.Numerics;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamDirectTupleDestinationChecks
{
    internal const string TestName = "compiler/beam/builds-tuple-in-proven-copy-destination";
    private const string Fixture = "beam_tuple_destination_probe.erl";
    private const string IncorrectDestination = "The tuple was not constructed directly in the proven argument register.";
    private const string IncorrectLiveCopy = "The tuple copy was removed even though both registers are live.";
    private const string IncorrectValue = "Tuple placement changed a result or its guard failure.";

    internal const string Source = """
        -module(beam_tuple_destination_probe).
        -export([guarded/3, negative/1]).

        guarded(Value, Options, Name) when is_list(Value), is_list(Options), is_atom(Name) ->
            deliver(Name,{tag,Value,Options}).
        negative(V) -> T={tag,V}, deliver(T,T).
        deliver(Name,Request) -> {Name,Request}.
        """;

    internal static byte[] CompileFixture() => BeamCompilerOracle.CompileAndCompare(Source, Fixture);

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_direct_tuple_destination).
            -export([probe/0, direct/3, shared/3, fresh/2]).

            direct(K,X,Y) -> call(K,{tag,X,Y}).
            shared(K,X,Y) -> Pair = {tag,X,Y}, {call(K,Pair),Pair}.
            fresh(V,T) -> Head = [V|T], call(Head,{tag,V,Head}).
            call(K,Pair) -> {K,Pair}.

            probe() ->
                {key,{tag,x,y}} = direct(key,x,y),
                {{key,{tag,x,y}},{tag,x,y}} = shared(key,x,y),
                {[a,b],{tag,a,[a,b]}} = fresh(a,[b]),
                {[a|x],{tag,a,[a|x]}} = fresh(a,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_direct_tuple_destination",
            source,
            "c994c9938e7bf8a23047bb1ad91b6615481e128dcca94ea0415e2ca18e6e9e20"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] image = CompileFixture();
        object code = Code(image);
        object[] instructions = Items(code, "Instructions").ToArray();
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] positive = Body("guarded");
        int construction = Array.FindIndex(positive, instruction => Opcode(instruction) == PutTuple);
        if (construction < 0 || Value(Operands(positive[construction])[0]) != 1
            || Opcode(positive[construction + 1]) != Move
            || Value(Operands(positive[construction + 1])[0]) != 2)
        {
            throw new InvalidOperationException(IncorrectDestination);
        }

        object[] negative = Body("negative");
        construction = Array.FindIndex(negative, instruction => Opcode(instruction) == PutTuple);
        if (construction < 0 || Value(Operands(negative[construction])[0]) != 1
            || Opcode(negative[construction + 1]) != Move
            || !Operands(negative[construction + 1]).Select(Value).SequenceEqual([1, 0]))
        {
            throw new InvalidOperationException(IncorrectLiveCopy);
        }

        var module = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        await receiver.InvokeAsync(async context =>
        {
            Term name = Term.A("request");
            Term value = Term.List(Term.A("value"));
            Term options = Term.List(Term.A("option"));
            Term tag = Term.A("tag");
            Term request = Term.Tuple(tag, value, options);
            Term shared = Term.Tuple(tag, Term.I(42));
            if (!Term.Tuple(name, request).Equals(await module.Invoke(
                context,
                "guarded",
                value,
                options,
                name
            )) || !Term.Tuple(shared, shared).Equals(await module.Invoke(context, "negative", Term.I(42))))
            {
                throw new InvalidOperationException(IncorrectValue);
            }

            try
            {
                _ = await module.Invoke(
                    context,
                    "guarded",
                    Term.I(1),
                    options,
                    name
                );
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
                && error.Reason.Equals(Term.A(ErlangErrorReasons.FunctionClause)))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(IncorrectValue);
        });

        object[] Body(string name)
        {
            int info = Array.FindIndex(
                instructions,
                instruction => Opcode(instruction) == FunctionInfo
                && Operands(instruction) is [_, var atom, _] && atoms[Value(atom)] == name
            );

            return instructions.Skip(info + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
        }
    }

    private static object[] Operands(object instruction) => Items(instruction, "Operands").ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static IEnumerable<object> Items(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>();
}
