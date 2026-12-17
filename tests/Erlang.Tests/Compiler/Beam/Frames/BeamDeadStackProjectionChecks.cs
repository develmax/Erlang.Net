using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamDeadStackProjectionChecks
{
    internal const string TestName = "compiler/beam/clears-unread-stack-projections";
    private const string EnlargedFrames = "Removing unread projections enlarged a previously compacted frame.";

    private const string Source = """
        -module(beam_late_stack_projection).
        -export([restore/1, field/1]).
        restore({_Count, [], Prefix}) ->
            Prefix;
        restore({_Count, Suffix, Prefix}) ->
            Prefix ++ lists:reverse(Suffix).

        field(Value) ->
            case lookup(Value) of
                [[_Ignored, {_, _, Field}, {_, _, _}]] -> {field, Field};
                [] -> false
            end.

        lookup(Value) ->
            case erlang:get(Value) of
                undefined -> [];
                Rows -> Rows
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
            -module(beam_dead_stack_projection).
            -export([probe/0, dead/1, read/1, conditional/2, shared/2]).

            dead({tag,A,_Unused}) -> V = keep(A), {V,A}.
            read({tag,A,B}) -> V = keep(A), {V,B}.
            conditional({tag,A,B},K) ->
                V = keep(A),
                case K of use -> {V,B}; skip -> {V,A} end.
            shared({tag,A,B},K) ->
                V = case K of left -> keep(A); right -> keep(B) end,
                {V,A,B}.
            keep(V) -> {saved,V}.

            probe() ->
                {{saved,x},x} = dead({tag,x,y}), {{saved,x},y} = read({tag,x,y}),
                {{saved,x},x} = conditional({tag,x,y},skip),
                {{saved,x},y} = conditional({tag,x,y},use),
                {{saved,y},x,y} = shared({tag,x,y},right),
                {{saved,x},x,y} = shared({tag,x,y},left),
                {'EXIT',{function_clause,_}} = catch dead({tag,x}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_dead_stack_projection",
            source,
            "5c5606678176c46cec9234fd1756ee54f20099cfab857e977667bb287a41e3b0"
        );
    }

    private static Task CheckExistingCases()
    {
        RequirePreservedFrameWidths();

        return Task.CompletedTask;
    }

    private static void RequirePreservedFrameWidths()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, "beam_late_stack_projection.erl"));
        var instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        var functions = ((IEnumerable)Property(code, "Functions")).Cast<object>().ToArray();
        (string Function, int Limit)[] expectedFrames = [("restore", 1), ("field", 3)];
        foreach (var (name, limit) in expectedFrames)
        {
            object function = functions.Single(item => (string)Property(item, "Name") == name);
            int start = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");
            foreach (object instruction in instructions[start..end])
            {
                byte opcode = (byte)Property(Property(instruction, "Definition"), "Opcode");
                if (opcode is Allocate or AllocateHeap)
                {
                    object frame = ((IEnumerable)Property(instruction, "Operands")).Cast<object>().First();
                    if ((BigInteger)Property(frame, "Value") > limit)
                    {
                        throw new InvalidOperationException(EnlargedFrames);
                    }
                }
            }
        }
    }

}
