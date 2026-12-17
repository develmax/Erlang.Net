using System.Collections;
using System.Numerics;
using System.Reflection;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamLeafMapAssociationChecks
{
    internal const string TestName = "compiler/beam/recomputes-collector-roots-for-frameless-map-construction";
    private const string Fixture = "beam_leaf_map_assoc_probe.erl";
    private const string WrongRoots = "Map construction must preserve an initialized X root prefix.";
    private const string WrongValue = "Map construction changed a key or its value.";
    private const string Source = """
        -module(beam_leaf_map_assoc_probe).
        -export([build/3, keyed/3, update/2]).

        build(Value, Option, Metadata) ->
            Actual = case Option of
                absent -> [];
                _ -> Option
            end,
            #{value => Value, option => Actual, metadata => Metadata}.

        keyed(Key, Value, Mode) ->
            Marker = case Mode of
                first -> one;
                _ -> two
            end,
            #{Key => Value, mode => Marker}.

        update(Input, Value) ->
            Input#{entry => {payload, Value}}.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_leaf_map_association).
            -export([probe/0, make/3, replace/3, exact/3]).

            make(A,B,V) -> #{A=>first,B=>{second,V}}.
            replace(M,K,V) -> M#{K=>[V]}.
            exact(M,K,V) -> M#{K:={new,V}}.

            probe() ->
                #{a:=first,b:={second,v}} = make(a,b,v),
                #{k:={second,v}} = make(k,k,v),
                #{1:=first,1.0:={second,v}} = make(1,1.0,v),
                #{a:=[v]} = replace(#{},a,v),
                #{a:={new,v}} = exact(#{a=>old},a,v),
                {'EXIT',{{badkey,a},_}} = catch exact(#{},a,v),
                {'EXIT',{{badmap,x},_}} = catch replace(x,a,v),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_leaf_map_association",
            source,
            "ba809c8b183bf0157dd1529ec6a595f856550903350e39ec8e295dff2b61e550"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] image = CodeGeneration.CompileBeamModule(Source, Fixture);
        object[] update = FunctionBody(image, "update");
        if (update.Any(instruction => Opcode(instruction) is Allocate or AllocateHeap)
            || update.SingleOrDefault(instruction => Opcode(instruction) == PutMapAssoc) is not { } registerUpdate
            || (string)Property(Items(registerUpdate, "Operands").ElementAt(1), "Kind") != "x"
            || Value(Items(registerUpdate, "Operands").ElementAt(3)).Sign <= 0)
        {
            throw new InvalidOperationException(WrongRoots);
        }

        object[] body = FunctionBody(image, "build");
        if (body.Any(instruction => Opcode(instruction) is Allocate or AllocateHeap)
            || body.SingleOrDefault(instruction => Opcode(instruction) == PutMapAssoc) is not { } association
            || Value(Items(association, "Operands").ElementAt(3)).Sign <= 0)
        {
            throw new InvalidOperationException(WrongRoots);
        }

        BeamModule module = BeamModule.Prepare(image, new BeamDependencySelection([]));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term value = Term.I(20);
            Term metadata = Term.A("metadata_value");
            Term option = Term.A("option_value");
            Term absent = Term.A("absent");
            Term dynamicKey = Term.A("dynamic");
            Term mode = Term.A("mode");
            Term first = Term.A("first");
            Term one = Term.A("one");
            Term two = Term.A("two");
            Term expectedDynamic = new MapTerm([new(dynamicKey, value), new(mode, two)]);
            Term expectedOverwrite = new MapTerm([new(mode, one)]);
            if (!Result(Nil.Value).Equals(await module.Invoke(
                context,
                "build",
                value,
                absent,
                metadata
            ))
                || !Result(option).Equals(await module.Invoke(
                    context,
                    "build",
                    value,
                    option,
                    metadata
                ))
                || !expectedDynamic.Equals(await module.Invoke(
                    context,
                    "keyed",
                    dynamicKey,
                    value,
                    absent
                ))
                || !expectedOverwrite.Equals(await module.Invoke(
                    context,
                    "keyed",
                    mode,
                    value,
                    first
                )))
            {
                throw new InvalidOperationException(WrongValue);
            }

            var updated = new MapTerm([new(dynamicKey, value), new(Term.A("entry"), Term.Tuple(Term.A("payload"), option))]);
            if (!updated.Equals(await module.Invoke(
                context,
                "update",
                new MapTerm([new(dynamicKey, value)]),
                option
            )))
            {
                throw new InvalidOperationException(WrongValue);
            }

            try
            {
                await module.Invoke(
                    context,
                    "update",
                    option,
                    value
                );
            }
            catch (ErlangException ex) when (ex.ExceptionClass == ErlangExceptionClasses.Error
                && ex.Reason.Equals(Term.Tuple(Term.A("badmap"), option)))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(WrongValue);

            Term Result(Term field) => new MapTerm([
                new(Term.A("value"), value),
                new(Term.A("option"), field),
                new(Term.A("metadata"), metadata)
            ]);
        });
    }

    private static object[] FunctionBody(byte[] image, string function)
    {
        object code = Code(image);
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] instructions = Items(code, "Instructions").ToArray();
        int entry = Array.FindIndex(
            instructions,
            instruction => Opcode(instruction) == FunctionInfo
                && atoms[(int)Value(Items(instruction, "Operands").ElementAt(1))] == function
        );
        if (entry < 0)
        {
            throw new InvalidOperationException(WrongRoots);
        }

        return instructions.Skip(entry + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static BigInteger Value(object operand) => (BigInteger)Property(operand, "Value");

    private static IEnumerable<object> Items(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>();
}
