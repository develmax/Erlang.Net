using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedIntegerOrderChecks
{
    internal const string TestName = "compiler/beam/canonicalizes-proven-integer-order-comparisons";
    internal const string Fixture = "beam_checked_integer_order_probe.erl";
    private const string IncorrectBound = "A proven integer comparison did not use the adjacent inclusive bound.";
    private const string ChangedGeneralOrder = "An unproven integer comparison lost strict Erlang term ordering.";

    internal const string Source = """
        -module(beam_checked_integer_order_probe).
        -export([positive/1, negative/1, limit/1, opaque/1, numeric/1]).

        positive(Value) when is_integer(Value), Value > 0 -> yes;
        positive(_) -> no.
        negative(Value) when is_integer(Value), Value < 0 -> yes;
        negative(_) -> no.
        limit(Value) when is_integer(Value), Value < 134217728 -> yes;
        limit(_) -> no.
        opaque(Value) when Value > 0 -> yes;
        opaque(_) -> no.
        numeric(Value) when is_number(Value), Value > 0 -> yes;
        numeric(_) -> no.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckChangedOperand();
        await CheckIntegerBounds();
    }

    private static async Task CheckChangedOperand()
    {
        const string source = """
            -module(beam_checked_integer_order).
            -export([probe/0, bound/1, changed/2, mixed/1]).

            bound(X) when is_integer(X), 6 < X, X < 20 -> X;
            bound(_) -> out.
            changed(X, Y) when is_integer(X), X >= 7, 6 < Y -> Y;
            changed(_, _) -> out.
            mixed(X) when is_number(X), 6 < X, X < 20 -> X;
            mixed(_) -> out.

            probe() ->
                7 = bound(7), 19 = bound(19), out = bound(6), out = bound(20), out = bound(7.0),
                6.5 = changed(7,6.5), out = changed(6,7), out = changed(7,6),
                6.5 = mixed(6.5), out = mixed(20.0), out = mixed(no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_integer_order",
            source,
            "2192a237dacc28aca25a4f53bb1b06ee5deab636e0255e77072f039300fb0afa"
        );
    }

    private static async Task CheckIntegerBounds()
    {
        const string source = """
            -module(beam_checked_integer_order).
            -export([probe/0, closed/1, open/1, numeric/1, upper/1, split/1]).

            closed([H|_]) when is_integer(H), H > 90, H /= 215 -> yes;
            closed(_) -> no.
            open(H) when H > 90, H /= 215 -> yes;
            open(_) -> no.
            numeric(H) when is_number(H), H > 90, H /= 215 -> yes;
            numeric(_) -> no.
            upper(H) when is_integer(H), H < -90 -> yes;
            upper(_) -> no.
            split({A,B}) when is_integer(B), is_integer(A), B > 0, A < 0 -> {A,B};
            split(_) -> no.

            probe() ->
                no = closed([90]), yes = closed([91]), no = closed([90.5]),
                no = closed([215]), no = open(215.0), yes = open(90.5),
                yes = numeric(90.5), no = numeric(215.0),
                no = upper(-90), yes = upper(-91), no = upper(-90.5),
                {-1,1} = split({-1,1}), no = split({-1,0.5}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_integer_order",
            source,
            "45d93d14445997ff728b6a2091711c3bd142c68f18f55e48a24327267884e8a3"
        );
    }

    private static Task CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, Fixture));
        object[] instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        byte[] ops = instructions.Select(instruction => (byte)Property(Property(instruction, "Definition"), "Opcode")).ToArray();
        int[] entries = Enumerable.Range(0, ops.Length).Where(index => ops[index] == FunctionInfo).ToArray();
        BigInteger[] bounds = [BigInteger.One, BigInteger.MinusOne, new BigInteger(134217727)];
        for (int function = 0; function < bounds.Length; function++)
        {
            int start = entries[function];
            int end = entries[function + 1];
            int compare = Array.IndexOf(
                ops,
                IsGreaterOrEqual,
                start,
                end - start
            );
            if (compare < 0)
            {
                throw new InvalidOperationException(IncorrectBound);
            }

            object[] operands = ((IEnumerable)Property(instructions[compare], "Operands")).Cast<object>().ToArray();
            int bound = function == 0 ? 2 : 1;
            int register = 3 - bound;
            if ((BigInteger)Property(operands[bound], "Value") != bounds[function]
                || Property(operands[register], "TypeIndex") is not int)
            {
                throw new InvalidOperationException(IncorrectBound);
            }
        }

        for (int function = bounds.Length; function < 5; function++)
        {
            int start = entries[function];
            if (Array.IndexOf(
                ops,
                IsLess,
                start,
                entries[function + 1] - start
            ) < 0)
            {
                throw new InvalidOperationException(ChangedGeneralOrder);
            }
        }

        VerifyMatchColumns();

        return Task.CompletedTask;

    }

    private static void VerifyMatchColumns()
    {
        const string fixture = "beam_match_columns.erl";
        const string source = """
            -module(beam_match_columns).
            -export([measure/1, interval/1, nested/1, separate/1, repeat/1, open/1]).
            measure({adjust,A}) when is_integer(A), A > 13 -> {yes,A + 37};
            measure({adjust,Other}) -> {no,Other};
            measure(_) -> other.
            interval({box,_,A}) when is_integer(A), A >= -8, A < 126 -> A + 2;
            interval({box,_,B}) -> B;
            interval(_) -> other.
            nested({outer,{inner,A}}) when is_float(A) -> A;
            nested({outer,{inner,B}}) -> {rest,B};
            nested(_) -> other.
            separate({one,A}) when is_integer(A) -> {yes,A};
            separate({two,B}) -> {no,B};
            separate(_) -> other.
            repeat({item,X,X}) when is_integer(X) -> X;
            repeat({item,_,Y}) -> {other,Y};
            repeat(_) -> other.
            open({item,X}) when X > 13 -> X + 1;
            open({item,Y}) -> Y;
            open(_) -> other.
            """;
        const string wrongMatch = "Share constructor fields only on matching paths and keep the distinct guard and pattern continuations.";
        object code = Code(CodeGeneration.CompileBeamModule(source, fixture));
        object[] body = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        int[] entries = Enumerable.Range(0, body.Length).Where(index => Op(body[index]) == FunctionInfo).ToArray();
        var measure = Function(0);
        var interval = Function(1);
        var nested = Function(2);
        var separate = Function(3);
        var repeat = Function(4);
        var open = Function(5);
        if (Count(measure, IsTaggedTuple) != 1 || Count(measure, GetTupleElement) != 1
            || Value(measure, IsTaggedTuple, 0) == Value(measure, IsInteger, 0)
            || Value(measure, IsInteger, 0) != Value(measure, IsGreaterOrEqual, 0)
            || Value(measure, GetTupleElement, 2) != 0 || Value(measure, GcBifTwo, 1) != 1
            || Property(Operand(measure, GcBifTwo, 3), "TypeIndex") is not int
            || Count(interval, IsGreaterOrEqual) != 2 || Count(interval, IsLess) != 0
            || Count(nested, IsTaggedTuple) != 2 || Count(nested, GetTupleElement) != 2
            || Count(separate, SelectValue) == 0 && Count(separate, IsTaggedTuple) + Count(separate, ExactEqualTest) < 2
            || Count(repeat, ExactEqualTest) != 1 || Count(open, IsLess) != 1)
        {
            throw new InvalidOperationException(wrongMatch);
        }

        object[] Function(int index) => body[entries[index]..entries[index + 1]];

        static byte Op(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

        static int Count(object[] function, byte opcode) => function.Count(item => Op(item) == opcode);

        static BigInteger Value(object[] function, byte opcode, int position) =>
            (BigInteger)Property(Operand(function, opcode, position), "Value");

        static object Operand(object[] function, byte opcode, int position) =>
            ((IEnumerable)Property(function.Single(item => Op(item) == opcode), "Operands")).Cast<object>().ElementAt(position);
    }

}
