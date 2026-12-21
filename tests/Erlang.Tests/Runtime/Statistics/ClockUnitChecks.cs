using System.Numerics;
using Erlang;

namespace Erlang.Tests;

internal static class ClockUnitChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(ClockUnitNames.Failure);
    }

    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(2);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async ValueTask<Term> Call(string function, params Term[] arguments)
                => await runtime.Modules.Call(
                    context,
                    ClockUnitNames.ModuleName,
                    function,
                    arguments
                );
            BigInteger native = ((Integer)await Call(
                ClockUnitNames.Convert,
                Term.I(1),
                Term.A(ClockUnitNames.Second),
                Term.A(ClockUnitNames.Native)
            )).Value;
            BigInteger performance = ((Integer)await Call(
                ClockUnitNames.Convert,
                Term.I(1),
                Term.A(ClockUnitNames.Second),
                Term.A(ClockUnitNames.Performance)
            )).Value;
            Require(native > 0 && performance > 0);
            if (OperatingSystem.IsWindows()) Require(performance == ClockUnitNames.NanosecondsPerSecond);
            foreach (string clock in new[] { ClockUnitNames.Monotonic, ClockUnitNames.System, ClockUnitNames.Offset })
            {
                BigInteger before = ((Integer)await Call(clock, Term.A(ClockUnitNames.Native))).Value;
                BigInteger value = ((Integer)await Call(clock)).Value;
                BigInteger after = ((Integer)await Call(clock, Term.A(ClockUnitNames.Native))).Value;
                if (before <= after) Require(before <= value && value <= after);
            }
            BigInteger converted = ((Integer)await Call(
                ClockUnitNames.Convert,
                Term.I(-1),
                Term.A(ClockUnitNames.Nanosecond),
                Term.A(ClockUnitNames.Native)
            )).Value;
            BigInteger expected = -((native + ClockUnitNames.NanosecondsPerSecond - 1) / ClockUnitNames.NanosecondsPerSecond);
            Require(converted == expected);
            BigInteger nativeMonotonic = ((Integer)await Call(ClockUnitNames.Monotonic)).Value;
            BigInteger nativeToMillis = ((Integer)await Call(
                ClockUnitNames.Convert,
                new Integer(nativeMonotonic),
                Term.A(ClockUnitNames.Native),
                Term.A(ClockUnitNames.Millisecond)
            )).Value;
            BigInteger millis = ((Integer)await Call(ClockUnitNames.Monotonic, Term.A(ClockUnitNames.Millisecond))).Value;
            Require(nativeToMillis <= millis);

            return Nil.Value;
        });
    }
}
