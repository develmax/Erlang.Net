using System.Diagnostics;
using System.Numerics;

namespace Erlang;

internal sealed class ErlangClockState
{
    private static readonly long started = Stopwatch.GetTimestamp();
    private static readonly object counterGate = new();
    private static BigInteger unique = -1;
    private readonly object nowGate = new();
    private BigInteger previousNow;
    private RuntimeTimeOffset offset;
    internal string Mode { get; }
    internal string Status => Volatile.Read(ref offset).Status;

    internal ErlangClockState(RuntimeTimeWarpMode mode)
    {
        var (name, status) = mode switch
        {
            RuntimeTimeWarpMode.MultiTimeWarp => (ErlangClockNames.MultiTimeWarp, ErlangClockNames.VolatileOffset),
            RuntimeTimeWarpMode.SingleTimeWarp => (ErlangClockNames.SingleTimeWarp, ErlangClockNames.Preliminary),
            RuntimeTimeWarpMode.NoTimeWarp => (ErlangClockNames.NoTimeWarp, ErlangClockNames.Final),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        Mode = name;
        offset = new(MeasureOffset(), status);
    }

    public static BigInteger MonotonicNanoseconds => ErlangClockParameters.InitialMonotonicNanoseconds + new BigInteger(Stopwatch.GetTimestamp() - started) * ErlangClockParameters.NanosecondsPerSecond / Stopwatch.Frequency;

    public BigInteger OffsetNanoseconds => Volatile.Read(ref offset).Nanoseconds;

    public BigInteger SystemNanoseconds => MonotonicNanoseconds + OffsetNanoseconds;

    internal static BigInteger MeasureOffset()
    {
        // Choose the narrowest wall-clock sample to avoid turning a host preemption into a warp.
        BigInteger width = -1;
        BigInteger measured = 0;
        for (int sample = 0; sample < ErlangClockParameters.OffsetSampleCount; sample++)
        {
            BigInteger before = MonotonicNanoseconds;
            BigInteger utc = (new BigInteger(DateTimeOffset.UtcNow.Ticks) - DateTimeOffset.UnixEpoch.Ticks) * ErlangClockParameters.NanosecondsPerTick;
            BigInteger elapsed = MonotonicNanoseconds - before;
            if (width.Sign >= 0 && elapsed >= width)
                continue;
            width = elapsed;
            measured = utc - before - elapsed / 2;
        }

        return Floor(measured, ErlangClockParameters.NanosecondsPerMicrosecond) * ErlangClockParameters.NanosecondsPerMicrosecond;
    }

    // Writers hold the runtime gate. Publish the value and its one-way status together.
    internal void FinalizeSingleOffset() => Volatile.Write(ref offset, new(MeasureOffset(), ErlangClockNames.Final));

    internal bool CorrectMultiOffset(BigInteger measured)
    {
        // erl_time_sup.c changes the offset when the difference exceeds twice small_diff.
        long threshold = Math.Max(
            ErlangClockParameters.MinimumCorrectionMicroseconds * ErlangClockParameters.NanosecondsPerMicrosecond,
            ErlangClockParameters.NanosecondsPerSecond * ErlangClockParameters.ResolutionMultiplier / Stopwatch.Frequency
        ) / ErlangClockParameters.OffsetThresholdDivisor;
        if (Mode != ErlangClockNames.MultiTimeWarp || BigInteger.Abs(measured - OffsetNanoseconds) <= threshold)
            return false;
        Volatile.Write(ref offset, new(measured, ErlangClockNames.VolatileOffset));

        return true;
    }

    public static BigInteger Unit(Term value) => value switch
    {
        Integer integer when integer.Value > 0 => integer.Value,
        Atom { Name: ErlangClockNames.Native } => ErlangClockUnits.NativeFrequency,
        Atom { Name: ErlangClockNames.Nanosecond or ErlangClockNames.NanoSeconds } => ErlangClockParameters.NanosecondsPerSecond,
        Atom { Name: ErlangClockNames.Microsecond or ErlangClockNames.MicroSeconds } => ErlangClockParameters.MicrosecondsPerSecond,
        Atom { Name: ErlangClockNames.Millisecond or ErlangClockNames.MilliSeconds } => ErlangClockParameters.MillisecondsPerSecond,
        Atom { Name: ErlangClockNames.Second or ErlangClockNames.Seconds } => BigInteger.One,
        Atom { Name: ErlangClockNames.PerfCounter } => ErlangClockUnits.PerformanceFrequency,
        _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
    };

    public static BigInteger Floor(BigInteger numerator, BigInteger denominator)
    {
        BigInteger quotient = BigInteger.DivRem(numerator, denominator, out var remainder);

        return remainder.Sign < 0 ? quotient - 1 : quotient;
    }

    public static Term Convert(IReadOnlyList<Term> arguments)
    {
        if (arguments[0] is not Integer time)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        BigInteger from = Unit(arguments[1]);
        BigInteger to = Unit(arguments[2]);

        return new Integer(Floor(time.Value * to, from));
    }

    public Term Clock(string name, IReadOnlyList<Term> arguments)
    {
        BigInteger unit = arguments.Count == 0 ? ErlangClockUnits.NativeFrequency : Unit(arguments[0]);
        BigInteger time = name switch
        {
            ErlangClockNames.MonotonicTime => MonotonicNanoseconds,
            ErlangClockNames.SystemTime => SystemNanoseconds,
            ErlangClockNames.TimeOffset => OffsetNanoseconds,
            _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
        };

        return new Integer(Floor(time * unit, ErlangClockParameters.NanosecondsPerSecond));
    }

    public Term Timestamp(bool strictlyIncreasing)
    {
        BigInteger time = Floor(SystemNanoseconds, ErlangClockParameters.NanosecondsPerSecond / ErlangClockParameters.MicrosecondsPerSecond);
        if (strictlyIncreasing)
        {
            lock (nowGate)
            {
                if (time <= previousNow)
                    time = previousNow + 1;
                previousNow = time;
            }
        }
        BigInteger seconds = BigInteger.DivRem(time, ErlangClockParameters.MicrosecondsPerSecond, out var microseconds);
        BigInteger megaSeconds = BigInteger.DivRem(seconds, ErlangClockParameters.SecondsPerMegaSecond, out var remainder);

        return Term.Tuple(new Integer(megaSeconds), new Integer(remainder), new Integer(microseconds));
    }

    public static Term Unique(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        bool monotonic = false;
        bool positive = false;
        if (arguments.Count != 0)
        {
            foreach (Term modifier in Cons.Items(arguments[0]))
            {
                if (modifier is Atom { Name: ErlangClockNames.Positive })
                    positive = true;
                else if (modifier is Atom { Name: ErlangClockNames.Monotonic })
                    monotonic = true;
                else
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
        }
        if (monotonic)
            return context.Runtime.UniqueMonotonic436.Next(positive);

        lock (counterGate)
        {
            BigInteger raw = ++unique;

            return new Integer(raw + (positive ? 1 : ErlangClockParameters.SmallIntegerMinimum));
        }
    }
}
