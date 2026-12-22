using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamIntegerTailSelectorChecks
{
    internal const string TestName = "compiler/beam/groups-bounded-integer-tail-selector-destinations";
    private const string Fixture = "beam_integer_tail_selector_probe.erl";
    private const string WrongLayout = "The bounded integer selector did not share terminal labels in reverse postorder.";
    private const string WrongControl = "An unproved selector acquired a bounded operand.";
    private const string WrongValue = "Integer selector layout changed the returned term or failure.";

    internal const string Source = """
        -module(beam_integer_tail_selector_probe).
        -export([start/2, open/2, escaping/0, escaped_entry/1, unknown_entry/2]).

        start(one, V) -> forward([1], V);
        start(two, V) -> forward([2], V);
        start(three, V) -> forward([3], V);
        start(four, V) -> forward([4], V);
        start(other, V) -> forward([5], V).
        forward(Stack, V) -> choice(hd(Stack), V).
        choice(1=S, V) -> shared(S,V);
        choice(2=S, V) -> shared(S,V);
        choice(3, V) -> alternate(17,V);
        choice(4=S, V) -> shared(S,V).

        open(1=S, V) -> shared(S,V);
        open(2=S, V) -> shared(S,V);
        open(3, V) -> alternate(17,V);
        open(4=S, V) -> shared(S,V).

        escaping() -> fun escaped/2.
        escaped_entry(V) -> escaped(1, V).
        escaped(1=S, V) -> shared(S,V);
        escaped(2=S, V) -> shared(S,V);
        escaped(3, V) -> alternate(17,V);
        escaped(4=S, V) -> shared(S,V).

        unknown_entry(Stack,V) -> unknown_choice(hd(Stack),V).
        unknown_choice(1=S, V) -> shared(S,V);
        unknown_choice(2=S, V) -> shared(S,V);
        unknown_choice(3, V) -> alternate(17,V);
        unknown_choice(4=S, V) -> shared(S,V).

        shared(State,V) -> {shared,State,V}.
        alternate(State,V) -> {alternate,State,V}.
        """;

    internal static byte[] CompileFixture() => CodeGeneration.CompileBeamModule(Source, Fixture);

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_integer_tail_selector).
            -export([probe/0, start/2, open/2, escape/0, mixed/1]).

            start(one,X) -> bounded(1,X);
            start(two,X) -> bounded(2,X);
            start(three,X) -> bounded(3,X).
            bounded(1,X) -> {small,X};
            bounded(2,X) -> {small,X};
            bounded(3,X) -> {large,X}.
            open(1,X) -> {small,X};
            open(2,X) -> {small,X};
            open(3,X) -> {large,X};
            open(N,X) -> {N,X}.
            escape() -> fun open/2.
            mixed(X) -> open(1.0,X).

            probe() ->
                {small,x} = start(one,x),
                {small,y} = start(two,y),
                {large,z} = start(three,z),
                {1.0,x} = mixed(x),
                F = escape(),
                {42,x} = F(42,x),
                {2.0,y} = F(2.0,y),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_integer_tail_selector",
            source,
            "c3abca8fcb9491a2e467df0453eb6172027e9f7db13c50eaf781b38184b3e238"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] image = CompileFixture();
        object code = Code(image);
        object[] instructions = Items(code, "Instructions").ToArray();
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] types = Items(Property(code, "Types"), "Entries").ToArray();
        object[] choice = Body("choice");
        object[] selector = Operands(choice.Single(operation => Opcode(operation) == SelectValue));
        int[] labels = selector.Skip(4).Where((_, index) => index % 2 == 0).Select(Value).ToArray();
        int[] destinations = choice.Where(operation => Opcode(operation) == TailLocalCall)
            .Select(operation => Value(Operands(operation)[1])).ToArray();
        if (Property(selector[0], "TypeIndex") is not int type
            || Property(types[type], "Minimum") is not 1L || Property(types[type], "Maximum") is not 5L
            || labels.Length != 4 || labels[0] != labels[1] || labels[0] == labels[2] || labels[0] != labels[3]
            || !destinations.SequenceEqual([Entry("alternate"), Entry("shared")]))
        {
            throw new InvalidOperationException(WrongLayout);
        }

        if (new[] { "open", "escaped", "unknown_choice" }.SelectMany(Body)
            .Where(operation => Opcode(operation) == SelectValue)
            .Any(operation => Property(Operands(operation)[0], "TypeIndex") is not null))
        {
            throw new InvalidOperationException(WrongControl);
        }

        var module = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        await receiver.InvokeAsync(async context =>
        {
            Term payload = Term.A("payload");
            Term first = Term.Tuple(Term.A("shared"), Term.I(1), payload);
            Term second = Term.Tuple(Term.A("shared"), Term.I(2), payload);
            Term alternate = Term.Tuple(Term.A("alternate"), Term.I(17), payload);
            if (!first.Equals(await module.Invoke(
                context,
                "start",
                Term.A("one"),
                payload
            ))
                || !second.Equals(await module.Invoke(
                    context,
                    "start",
                    Term.A("two"),
                    payload
                ))
                || !alternate.Equals(await module.Invoke(
                    context,
                    "start",
                    Term.A("three"),
                    payload
                )))
            {
                throw new InvalidOperationException(WrongValue);
            }

            try
            {
                _ = await module.Invoke(
                    context,
                    "start",
                    Term.A("other"),
                    payload
                );
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
                && error.Reason.Equals(Term.A(ErlangErrorReasons.FunctionClause)))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(WrongValue);
        });

        int Info(string name) => Array.FindIndex(
            instructions,
            instruction => Opcode(instruction) == FunctionInfo
            && Operands(instruction) is [_, var atom, _] && atoms[Value(atom)] == name
        );

        int Entry(string name) => Value(Operands(instructions[Info(name) + 1])[0]);

        object[] Body(string name) =>
            instructions.Skip(Info(name) + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
    }

    private static object[] Operands(object instruction) => Items(instruction, "Operands").ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static IEnumerable<object> Items(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>();
}
