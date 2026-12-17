using Erlang.Compiler.Passes;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Tests;

internal static class BeamEvaluationPassChecks
{
    internal const string TestName = "compiler/beam/otp-exprs-carries-bindings-and-preserves-errors";
    private const string Mismatch = "The pinned erl_eval:exprs/2 result, binding set or exception differs for ";

    internal static Task Run()
    {
        Session? previous = Current;
        Current = new Session();
        try
        {
            Check(
                "X = 1, Y = X + 2, {X,Y}.",
                Empty,
                Pair(1L, 3L),
                From([Pair("X", 1L), Pair("Y", 3L)])
            );
            Check(
                "Y = X + 9, X = 4, {Y,X}.",
                From([Pair("X", 4L)]),
                Pair(13L, 4L),
                From([Pair("X", 4L), Pair("Y", 13L)])
            );
            Check(
                "Y = X + 1, X = 5, Y.",
                MapOf("X", 5L),
                6L,
                MapOf(
                    "X",
                    5L,
                    "Y",
                    6L
                )
            );
            Check(
                "X = 1, X = 1, _ = 8, X.",
                Empty,
                1L,
                From([Pair("X", 1L)])
            );
            Reject("X = 1, X = 2.", Pair("badmatch", 2L));
            Reject("X = 1, X = 1.0.", Pair("badmatch", 1.0));
            Reject("X = 2, Y = Z + X.", Pair("unbound_var", "Z"));
            Check(
                "X = false, X andalso (1 div 0).",
                Empty,
                "false",
                From([Pair("X", "false")])
            );
            const string closure = "N = 3, F = fun(Y) -> N+Y end, F(4).";
            if (EvaluateSource(closure, Empty) is not object[] { Length: 3 } result || result[0] is not "value"
                || result[1] is not 7L || Each(result[2]).ToArray() is not [object[] { Length: 2 } first, object[] second]
                || first[0] is not "F" || first[1] is not Closure { Arity: 1 } fn || !Same(second, Pair("N", 3L))
                || Apply(fn, [5L]) is not 8L)
            {
                throw new InvalidOperationException(Mismatch + closure);
            }

            Reject("X = 3, X div 0.", "badarith");
            Check(
                "X = <<1,2>>, <<A,B>> = X, A+B.",
                Empty,
                3L,
                From([Pair("A", 1L), Pair("B", 2L), Pair("X", new BitString([1, 2]))])
            );
            Check(
                "[A,B] = [1,2], C = #{a => A,b => B}, C#{b := A}.",
                Empty,
                MapOf(
                    "a",
                    1L,
                    "b",
                    1L
                ),
                From([Pair("A", 1L), Pair("B", 2L), Pair("C", MapOf(
                    "a",
                    1L,
                    "b",
                    2L
                ))])
            );

            return Task.CompletedTask;
        }
        finally
        {
            Current = previous;
        }
    }

    private static object[] Pair(object key, object value) => [key, value];

    private static object EvaluateSource(string text, object bindings)
    {
        if (Pass_erl_scan.Run_string_1(Text(text)) is not object[] { Length: 3 } scan || scan[0] is not "ok"
            || Pass_erl_parse.Run_parse_exprs_1(scan[1]) is not object[] { Length: 2 } parsed || parsed[0] is not "ok")
        {
            throw new InvalidOperationException(Mismatch + text);
        }

        return Pass_erl_eval.Run_exprs_2(parsed[1], bindings);
    }

    private static void Check(
        string text,
        object initial,
        object expected,
        object bindings
    )
    {
        object actual = EvaluateSource(text, initial);
        if (!Same(actual, new object[] { "value", expected, bindings }))
        {
            throw new InvalidOperationException(Mismatch + text + " " + Show(actual));
        }
    }

    private static void Reject(string text, object reason)
    {
        try
        {
            _ = EvaluateSource(text, Empty);
        }
        catch (Fault error) when (error.Kind == "error" && Same(error.Reason, reason))
        {
            return;
        }

        throw new InvalidOperationException(Mismatch + text);
    }
}
