using System.Numerics;
using static Erlang.Tests.BeamCollectionFloatControlNames;

namespace Erlang.Tests;

internal static class BeamFloatConversionChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Rounding, NearestEven);
        test(Overflow, Limits);
        test(Ratio, SchedulerRatio);
    }

    private static async Task Execute(byte[] image, Func<BeamModule, ProcessContext, Task> verification)
    {
        var module = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await verification(module, context);

            return true;
        }).WaitAsync(Deadline);
    }

    private static async Task Check(
        BeamModule module,
        ProcessContext context,
        double expected,
        params Term[] inputs
    )
    {
        Term value = await module.Invoke(context, BeamOpcodeEdgeNames.Run, inputs);
        if (value is not FloatTerm number || BitConverter.DoubleToInt64Bits(number.Value) != BitConverter.DoubleToInt64Bits(expected))
            throw new InvalidOperationException($"{Failure} {value} != {expected:R}");
    }

    private static async Task Reject(BeamModule module, ProcessContext context, Term argument)
    {
        try
        {
            await module.Invoke(context, BeamOpcodeEdgeNames.Run, argument);
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
            && error.Reason is Atom { Name: ErlangErrorReasons.BadArithmetic })
        {
        }
    }

    private static Task NearestEven() => Execute(
        BeamCollectionFloatControlBytes.ConvertArgument(),
        async (module, context) =>
    {
        await Check(
            module,
            context,
            -0.0,
            new FloatTerm(-0.0)
        );
        await Check(
            module,
            context,
            0.0,
            Term.I(0)
        );
        foreach (int exponent in new[] { PrecisionBits, 59, 64, SchedulerExponent, 128, 512, OverflowExponent - 1 })
        {
            BigInteger power = BigInteger.One << exponent;
            BigInteger half = BigInteger.One << (exponent - PrecisionBits);
            foreach (int sign in new[] { -1, 1 })
            {
                double even = Math.ScaleB(1.0, exponent);
                double odd = Math.BitIncrement(even);
                double nextEven = Math.BitIncrement(odd);
                await Check(
                    module,
                    context,
                    sign * even,
                    new Integer(sign * (power + half))
                );
                await Check(
                    module,
                    context,
                    sign * odd,
                    new Integer(sign * (power + half + 1))
                );
                await Check(
                    module,
                    context,
                    sign * odd,
                    new Integer(sign * (power + 3 * half - 1))
                );
                await Check(
                    module,
                    context,
                    sign * nextEven,
                    new Integer(sign * (power + 3 * half))
                );
            }
        }
    }
    );

    private static Task Limits() => Execute(
        BeamCollectionFloatControlBytes.ConvertArgument(),
        async (module, context) =>
    {
        BigInteger edge = BigInteger.One << OverflowExponent;
        BigInteger step = BigInteger.One << (OverflowExponent - PrecisionBits);
        BigInteger half = edge - step / 2;
        foreach (int sign in new[] { -1, 1 })
        {
            await Check(
                module,
                context,
                sign * double.MaxValue,
                new Integer(sign * (edge - step))
            );
            await Check(
                module,
                context,
                sign * double.MaxValue,
                new Integer(sign * (half - 1))
            );
            await Reject(module, context, new Integer(sign * half));
            await Reject(module, context, new Integer(sign * (half + 1)));
            await Reject(module, context, new Integer(sign * edge));
        }
        await Reject(module, context, Nil.Value);
    }
    );

    private static Task SchedulerRatio() => Execute(
        BeamCollectionFloatControlBytes.DivideArguments(),
        async (module, context) =>
    {
        BigInteger power = BigInteger.One << SchedulerExponent;
        foreach (int x in new[] { -1, 1 })
            foreach (int y in new[] { -1, 1 })
                await Check(
                    module,
                    context,
                    x * y,
                    new Integer(x * (power + SchedulerNumeratorOffset)),
                    new Integer(y * (power - SchedulerDenominatorOffset))
                );
    }
    );
}
