using Erlang;

namespace Erlang.Tests;

internal static class BeamCompiledFoldingChecks
{
    internal const string TestName = "compiler/beam/folds-pure-calls-with-runtime-error-boundaries";
    private const string WrongResult = "A constant operation changed value or lost its runtime failure.";
    private const string Operators = """
        -module(operator_pipeline).
        -export([shift/0,maths/0,formats/0,improper/0,valid/0,negative/0]).
        shift() -> {5 bsr (1 bsl 80),-2 bsl -(1 bsl 80),0 bsl (1 bsl 80),1 bsl -2}.
        maths() -> {math:erf(0.0),math:erfc(0.0),math:log2(32.0),math:pow(3,3)}.
        formats() -> {float_to_binary(0.125),float_to_list(-2.5),list_to_float("1.25e2")}.
        improper() -> [1|bad] ++ [].
        valid() -> {[a,b] ++ [], [b] ++ improper_tail, [1,2] -- [1.0], binary_part(<<1,2>>, {2,-1})}.
        negative() -> list_to_float(".5").
        """;

    private const string Conversions = """
        -module(tiny_folds).
        -export([bin/0,atom/0,eq/0,numbers/0,badlist/0,badfloat/0,join/0]).
        bin() -> {binary_to_list(<<"abc">>,2,3),list_to_binary([<<"ok">>,[0,42]]),binary_to_integer(<<"-11">>)}.
        atom() -> {atom_to_binary('ñ',latin1),binary_to_atom(<<195,177>>,utf8)}.
        eq() -> {1 == 1.0, 0.0 =:= -0.0, 9007199254740993 > 9007199254740992.0, #{1 => a,1.0 => b}}.
        numbers() -> {abs(-0.0),bit_size(<<1:1>>),list_to_integer("Af",16),round(-0.5)}.
        badlist() -> list_to_binary(<<"oops">>).
        badfloat() -> binary_to_float(<<"3.">>).
        join() -> lists:append([a|tail], []).
        """;

    internal static async Task Run()
    {
        var operators = BeamCompiledPassChecks.Compile(
            "operator_pipeline",
            Operators,
            [],
            "81D9F487E7217D4692DE5B3B203C7E529C248DAB5AA9EF40E6E9292BBDBECFE6",
            "02B50E8F0691DFD1EADFFD0CC9F54E09BF95A3108DDC6BDAA17776255236BEA5"
        );
        var conversions = BeamCompiledPassChecks.Compile(
            "tiny_folds",
            Conversions,
            [],
            "24CB3DE3FE80C7F46E1C265F448304052C9A2BF1604107E174C86E4873C45F06",
            "945E0F3F5FA694DA11458161D50280C402B5372EE6251E912FF9F7ECC3453243",
            // The invalid append stays a call to the selected lists library.
            "lists"
        );

        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term zero = Term.I(0);
            Term shifts = Term.Tuple(
                zero,
                Term.I(-1),
                zero,
                zero
            );
            Term math = Term.Tuple(
                new FloatTerm(0.0),
                new FloatTerm(1.0),
                new FloatTerm(5.0),
                new FloatTerm(27.0)
            );
            if (!shifts.Equals(await operators.Invoke(context, "shift"))
                || !math.Equals(await operators.Invoke(context, "maths")))
            {
                throw new InvalidOperationException(WrongResult);
            }

            foreach (var (target, function) in new[]
            {
                (operators, "improper"),
                (operators, "negative"),
                (conversions, "badlist"),
                (conversions, "badfloat"),
                (conversions, "join")
            })
            {
                try
                {
                    await target.Invoke(context, function);
                }
                catch (ErlangException exception) when (exception.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
                {
                    continue;
                }

                throw new InvalidOperationException(WrongResult);
            }

            return Nil.Value;
        });
    }
}
