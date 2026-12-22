using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamLateOutgoingRootTrimChecks
{
    internal const string TestName = "compiler/beam/trim-consumed-outgoing-root-before-terminal-call";
    private const string ShapeError = "The consumed high Y slot did not receive the retained value before the call.";
    private const string Source = """
        -module(beam_late_outgoing_root_trim).
        -export([resolve/3]).
        -record(handle,{ref,type,state=[]}).

        resolve(Window = #handle{}, Name, Class) when is_list(Name), is_atom(Class) ->
            Identifier = service:identify(Name),
            Found = service:lookup(Window, Identifier),
            service:cast(Found, Class).
        """;

    internal static async Task Run()
    {
        CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_late_outgoing_root_trim).
            -export([probe/0, consumed/3, kept/3, failed/3]).

            consumed(A,B,C) ->
                Bin = list_to_binary([A,B]),
                V = id(Bin), {V,C}.
            kept(A,B,C) ->
                Bin = list_to_binary([A,B]),
                V = id(Bin), {V,A,B,C}.
            failed(A,B,C) ->
                try list_to_binary([A,B]) of Bin -> {Bin,C} catch error:badarg -> {A,B,C} end.
            id(X) -> X.

            probe() ->
                {<<1,2>>,c} = consumed(1,2,c),
                {<<1,2>>,1,[2],c} = kept(1,[2],c),
                {<<1,2>>,c} = failed([1],2,c),
                {1,not_byte,c} = failed(1,not_byte,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_late_outgoing_root_trim",
            source,
            "585f45d1e27d56735b2b246374d42827873c4b5ad9293e06997624573894b3c0"
        );
    }

    private static void CheckExistingCases()
    {
        string retainedWindow = Source.Replace("service:cast(Found, Class)", "service:cast(Found, Class, Window)", StringComparison.Ordinal);
        if (!HasConsumedRootTrim(Source) || HasConsumedRootTrim(retainedWindow))
        {
            throw new InvalidOperationException(ShapeError);
        }

    }

    private static bool HasConsumedRootTrim(string source)
    {
        object code = Code(CodeGeneration.CompileBeamModule(source, "beam_late_outgoing_root_trim.erl"));
        object[] body = ((IEnumerable)Property(code, "Instructions")).Cast<object>()
            .SkipWhile(instruction => Opcode(instruction) != FunctionInfo).Skip(1)
            .TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
        int trim = Array.FindIndex(body, instruction => Opcode(instruction) == TrimFrame);
        if (trim < 1 || Opcode(body[trim - 1]) != Move)
        {
            return false;
        }

        object[] relocation = Operands(body[trim - 1]);
        object[] sizes = Operands(body[trim]);

        return (string)Property(relocation[0], "Kind") == "y" && Value(relocation[0]) == 0
            && (string)Property(relocation[1], "Kind") == "y" && Value(relocation[1]) == 1
            && Value(sizes[0]) == 1 && Value(sizes[1]) == 1
            && body.Skip(trim + 1).First(instruction => Opcode(instruction) != Line) is { } call
            && Opcode(call) == ExternalCall
            && body.Any(instruction => Opcode(instruction) == TailExternalCallWithFrame && Value(Operands(instruction)[2]) == 1);
    }

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static object[] Operands(object instruction) => ((IEnumerable)Property(instruction, "Operands")).Cast<object>().ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");
}
