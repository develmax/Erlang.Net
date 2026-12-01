using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamFloatCallArithmeticChecks
{
    internal const string TestName = "compiler/beam/converts-call-results-for-floating-multiplication";
    private const string Fixture = "float_call_arithmetic_probe.erl";
    private const string WrongArithmetic = "A floating operand did not select the float register path or changed an integer control.";
    internal const string Source = """
        -module(float_call_arithmetic_probe).
        -export([scale/1, reverse/1, integer/1, ratio/2, effectful/2]).
        scale(T) -> round(erlang:element(1, T) * 1.5).
        reverse(T) -> round(1.5 * erlang:element(1, T)).
        integer(T) -> round(erlang:element(1, T) * 2).
        ratio(A, B) -> if B == 0.0 -> 0.0; true -> A / B end.
        effectful(A, B) -> if B == 0.0 -> 0.0; true -> lists:sum(A) / B end.
        """;

    internal static async Task Run()
    {
        byte[] image = CodeGeneration.CompileBeamModule(Source, Fixture);
        object code = Code(image);
        object[] instructions = Items(code, "Instructions").ToArray();
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        if (!Body("scale").Any(instruction => Opcode(instruction) == FloatConvert)
            || !Body("reverse").Any(instruction => Opcode(instruction) == FloatConvert)
            || Body("integer").Any(instruction => Opcode(instruction) == FloatConvert)
            || Body("ratio").Count(instruction => Opcode(instruction) == FloatConvert) != 2
            || !Body("ratio").Any(instruction => Opcode(instruction) == NumericEqualTest)
            || Body("ratio").Any(instruction => Opcode(instruction) is Allocate or AllocateHeap or Deallocate)
            || !Body("effectful").Any(instruction => Opcode(instruction) == ExternalCall))
        {
            throw new InvalidOperationException(WrongArithmetic);
        }

        var module = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term invalid = Term.A("invalid");
            if (!new FloatTerm(0).Equals(await module.Invoke(context, "ratio", [invalid, Term.I(0)]))
                || !new FloatTerm(4).Equals(await module.Invoke(context, "ratio", [Term.I(8), Term.I(2)])))
            {
                throw new InvalidOperationException(WrongArithmetic);
            }

            try
            {
                await module.Invoke(context, "ratio", [invalid, Term.I(2)]);
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A("badarith")))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(WrongArithmetic);
        });

        IEnumerable<object> Body(string name)
        {
            int start = Array.FindIndex(instructions, item => Opcode(item) == FunctionInfo
                && atoms[Value(Items(item, "Operands").ElementAt(1))] == name);

            return instructions.Skip(start + 1).TakeWhile(item => Opcode(item) != FunctionInfo);
        }
    }

    private static byte Opcode(object item) => (byte)Property(Property(item, "Definition"), "Opcode");

    private static int Value(object item) => (int)(BigInteger)Property(item, "Value");

    private static IEnumerable<object> Items(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>();
}
