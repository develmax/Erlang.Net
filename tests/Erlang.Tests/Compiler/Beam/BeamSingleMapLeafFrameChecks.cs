using System.Collections;
using System.Numerics;
using System.Reflection;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamSingleMapLeafFrameChecks
{
    internal const string TestName = "compiler/beam/keeps-single-key-map-leaf-projections-frameless";
    private const string Fixture = "beam_single_map_leaf_probe.erl";
    private const string WrongFrame = "The checked single-key map path must release its unnecessary frame.";
    private const string WrongResult = "Map matching changed the present, absent, or invalid value.";
    private const string Source = """
        -module(beam_single_map_leaf_probe).
        -export([lookup/3, with_heap/3]).

        lookup(Key, {Map, _}, Default) ->
            case Map of
                #{Key := Value} -> Value;
                #{} -> Default
            end.

        with_heap(Key, {Map, _}, Default) ->
            case Map of
                #{Key := Value} -> {found,Value};
                #{} -> {missing,Default}
            end.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_single_map_leaf_frame).
            -export([probe/0, get_one/3, built/3, kept/3]).

            get_one(K,{M,_},D) -> case M of #{K:=V} -> V; #{} -> D; _ -> invalid end.
            built(K,M,D) -> case M of #{K:=V} -> {present,[V]}; #{} -> D; _ -> invalid end.
            kept(K,M,D) -> case M of #{K:=V} -> {id(V),M}; _ -> D end.
            id(V) -> V.

            probe() ->
                a = get_one(1,{#{1=>a},x},b), b = get_one(1.0,{#{1=>a},x},b),
                invalid = get_one(k,{bad,x},unused), {present,[a]} = built(k,#{k=>a},b),
                b = built(k,#{},b), invalid = built(k,invalid,b),
                {a,#{k:=a}} = kept(k,#{k=>a},b), b = kept(k,bad,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_single_map_leaf_frame",
            source,
            "3abf52d67d64b1c306597bb154288931b5f39f73843fdf6856869ca9f83623e2"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] image = CodeGeneration.CompileBeamModule(Source, Fixture);
        if (!IsFrameless(image, "lookup") || !IsFrameless(image, "with_heap"))
        {
            throw new InvalidOperationException(WrongFrame);
        }

        BeamModule module = BeamModule.Prepare(image, new BeamDependencySelection([]));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term key = Term.A("target");
            Term missing = Term.A("absent");
            Term ignored = Term.A("ignored");
            Term invalid = Term.A("invalid");
            Term present = Term.I(42);
            Term fallback = Term.I(91);
            Term map = new MapTerm([new(key, present)]);
            Term input = Term.Tuple(map, ignored);
            if (!present.Equals(await module.Invoke(
                context,
                "lookup",
                key,
                input,
                fallback
            ))
                || !fallback.Equals(await module.Invoke(
                    context,
                    "lookup",
                    missing,
                    input,
                    fallback
                ))
                || !Term.Tuple(Term.A("found"), present).Equals(await module.Invoke(
                    context,
                    "with_heap",
                    key,
                    input,
                    fallback
                ))
                || !Term.Tuple(Term.A("missing"), fallback).Equals(await module.Invoke(
                    context,
                    "with_heap",
                    missing,
                    input,
                    fallback
                )))
            {
                throw new InvalidOperationException(WrongResult);
            }

            try
            {
                await module.Invoke(
                    context,
                    "lookup",
                    key,
                    Term.Tuple(invalid, ignored),
                    fallback
                );
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
                && error.Reason.Equals(Term.Tuple(Term.A("case_clause"), invalid)))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(WrongResult);
        });
    }

    private static bool IsFrameless(byte[] image, string name)
    {
        object code = Code(image);
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] instructions = Items(code, "Instructions").ToArray();
        int start = Array.FindIndex(
            instructions,
            instruction => Opcode(instruction) == FunctionInfo
                && atoms[(int)(BigInteger)Property(Items(instruction, "Operands").ElementAt(1), "Value")] == name
        );
        if (start < 0)
        {
            return false;
        }

        byte[] body = instructions.Skip(start + 1)
            .TakeWhile(instruction => Opcode(instruction) != FunctionInfo)
            .Select(Opcode).ToArray();

        return body.Contains(GetMapElements) && !body.Contains(Allocate) && !body.Contains(AllocateHeap);
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>();
}
