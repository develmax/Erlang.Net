using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamCounteredTupleConsAccumulatorChecks
{
    internal const string TestName = "compiler/beam/retains-a-checked-cons-head-through-field-conversion";
    private const string Module = "beam_countered_tuple_cons";
    private const string WrongPlan = "Expected early checked counting and one retained tuple across the field conversion.";
    private const string WrongDeferredPlan = "Expected one tuple home across both conversions and a trim before the second call.";
    private const string Source = """
        -module(beam_countered_tuple_cons).
        -export([collect/2, open/4, expand/2, open_expand/4]).
        collect(Tag, Input) -> collect(Tag, Input, 2, []).
        collect(_, [], _, Acc) -> Acc;
        collect(Tag, [{Key, _Prefix, Value, _} | Tail], Count, Acc) ->
            collect(Tag, Tail, Count+2, [{list_to_atom(Key), Value} | Acc]).
        open(_, [], _, Acc) -> Acc;
        open(Tag, [{Key, _Prefix, Value, _} | Tail], Count, Acc) ->
            open(Tag, Tail, Count+2, [{list_to_atom(Key), Value} | Acc]).
        expand(Tag, Input) -> expand(Input, Tag, 2, []).
        expand([], _, _, Acc) -> Acc;
        expand([{Uri, Prefix, Local, Value} | Tail], Tag, Count, Acc) ->
            Name = label({Prefix, Local}),
            Extra = case Prefix of [] -> []; P -> {P, Local} end,
            Expanded = qualified(Uri, Local),
            expand(Tail, Tag, Count+2, [{Name, Extra, Expanded, Value, Tag, Count} | Acc]).
        open_expand([], _, _, Acc) -> Acc;
        open_expand([{Uri, Prefix, Local, Value} | Tail], Tag, Count, Acc) ->
            Name = label({Prefix, Local}),
            Extra = case Prefix of [] -> []; P -> {P, Local} end,
            Expanded = qualified(Uri, Local),
            open_expand(Tail, Tag, Count+2, [{Name, Extra, Expanded, Value, Tag, Count} | Acc]).
        label({_, Local}) -> Local.
        qualified(Uri, Local) -> {Uri, Local}.
        """;

    internal static async Task Run()
    {
        byte[] image = BeamCompilerOracle.CompileAndCompare(Source, Module + ".erl");
        object code = Code(image);
        if (!HasRetainedHead(code, "collect") || !HasRetainedHead(code, "open"))
        {
            throw new InvalidOperationException(WrongPlan);
        }

        if (!HasDeferredHead(code, "expand") || !HasDeferredHead(code, "open_expand"))
        {
            throw new InvalidOperationException(WrongDeferredPlan);
        }

        BeamModule module = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term ignored = Term.A("ignored");
            Term one = Term.I(1);
            Term two = Term.I(2);
            Term a = Term.A("a");
            Term b = Term.A("b");
            Term first = Term.Tuple(
                Term.List(Term.I('a')),
                ignored,
                one,
                ignored
            );
            Term second = Term.Tuple(
                Term.List(Term.I('b')),
                ignored,
                two,
                ignored
            );
            Term expected = Term.List(Term.Tuple(b, two), Term.Tuple(a, one));
            if (!expected.Equals(await module.Invoke(
                context,
                "collect",
                ignored,
                Term.List(first, second)
            ))
                || !Nil.Value.Equals(await module.Invoke(
                    context,
                    "collect",
                    ignored,
                    Nil.Value
                )))
            {
                throw new InvalidOperationException(WrongPlan);
            }

            await RequireFailure(Term.List(Term.Tuple(a, one)), "function_clause");
            await RequireFailure(new Cons(first, b), "function_clause");
            await RequireFailure(Term.List(Term.Tuple(
                a,
                ignored,
                one,
                ignored
            )), "badarg");

            Term prefixed = Term.A("prefix");
            Term uri = Term.A("uri");
            Term input = Term.List(
                Term.Tuple(
                    uri,
                    Nil.Value,
                    a,
                    one
                ),
                Term.Tuple(
                    uri,
                    prefixed,
                    b,
                    two
                )
            );
            Term expanded = Term.List(
                Term.Tuple(
                    b,
                    Term.Tuple(prefixed, b),
                    Term.Tuple(uri, b),
                    two,
                    ignored,
                    Term.I(4)
                ),
                Term.Tuple(
                    a,
                    Nil.Value,
                    Term.Tuple(uri, a),
                    one,
                    ignored,
                    Term.I(2)
                )
            );
            if (!expanded.Equals(await module.Invoke(
                context,
                "expand",
                ignored,
                input
            )))
            {
                throw new InvalidOperationException(WrongDeferredPlan);
            }

            return Nil.Value;

            async Task RequireFailure(Term input, string reason)
            {
                try
                {
                    await module.Invoke(
                        context,
                        "collect",
                        ignored,
                        input
                    );
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.A(reason)))
                {
                    return;
                }

                throw new InvalidOperationException(WrongPlan);
            }
        });
    }

    private static bool HasDeferredHead(object code, string name)
    {
        object function = Items(code, "Functions").Single(item =>
            (string)Property(item, "Name") == name && (int)Property(item, "Arity") == 4);
        int start = (int)Property(function, "FirstInstructionIndex");
        int end = (int)Property(function, "EndInstructionIndex");
        object[] body = Items(code, "Instructions").Skip(start).Take(end - start).ToArray();
        int allocation = Array.FindIndex(body, instruction => Opcode(instruction) == AllocateHeap);
        int trim = Array.FindIndex(body, instruction => Opcode(instruction) == TrimFrame);
        int arithmetic = Array.FindIndex(body, instruction => Opcode(instruction) == GcBifTwo);
        int first = Array.FindIndex(body, instruction => Opcode(instruction) == LocalCall);
        int second = Array.FindLastIndex(body, instruction => Opcode(instruction) == LocalCall);

        return allocation >= 0 && first > allocation && trim > first && second > trim && arithmetic > second
            && Items(body[allocation], "Operands").Select(Value).ToArray() is [8, 3, 6]
            && Items(body[trim], "Operands").Select(Value).ToArray() is [1, 7]
            && Opcode(body[arithmetic + 1]) == TestHeap && Opcode(body[arithmetic + 2]) == GetTupleElement
            && Items(body[arithmetic + 2], "Operands").ToArray() is [var tuple, var field, _]
            && (string)Property(tuple, "Kind") == "y" && Value(tuple) == 2 && Value(field) == 3;
    }

    private static bool HasRetainedHead(object code, string name)
    {
        object function = Items(code, "Functions").Single(item =>
            (string)Property(item, "Name") == name && (int)Property(item, "Arity") == 4);
        int start = (int)Property(function, "FirstInstructionIndex");
        int end = (int)Property(function, "EndInstructionIndex");
        object[] body = Items(code, "Instructions").Skip(start).Take(end - start).ToArray();
        int sum = Array.FindIndex(body, instruction => Opcode(instruction) == GcBifTwo);
        int allocation = Array.FindIndex(body, instruction => Opcode(instruction) == Allocate);
        int call = Array.FindIndex(body, instruction => Opcode(instruction) == ExternalCall);
        int heap = Array.FindIndex(body, instruction => Opcode(instruction) == TestHeap);

        return sum >= 0 && allocation > sum && call > allocation && heap == call + 1
            && Items(body[allocation], "Operands").Select(Value).ToArray() is [5, 6]
            && Items(body[heap], "Operands").Select(Value).ToArray() is [5, 1]
            && Opcode(body[heap + 1]) == GetTupleElement
            && Items(body[heap + 1], "Operands").ToArray() is [var tuple, var field, _]
            && (string)Property(tuple, "Kind") == "y" && Value(tuple) == 0 && Value(field) == 2;
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static IEnumerable<object> Items(object owner, string property) => ((IEnumerable)Property(owner, property)).Cast<object>();
}
