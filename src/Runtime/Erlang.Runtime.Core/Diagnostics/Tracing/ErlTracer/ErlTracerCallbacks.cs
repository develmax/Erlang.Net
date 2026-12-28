// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson 2015-2021. All Rights Reserved.
// Copyright Ericsson AB 2016-2025. All Rights Reserved.
// Modified from OTP-29.2.1 erts/emulator/nifs/common/erl_tracer_nif.c.
using System.Diagnostics;
using static Erlang.Term;
using Api = Erlang.ErlTracerNames;

namespace Erlang;

internal static class ErlTracerCallbacks
{
    internal static Term Enabled(
        ProcessRuntime runtime,
        Term tag,
        Term state,
        Term tracee
    )
    {
        if (!runtime.IsLiveTracer(state))
            return A(tag is Atom { Name: Api.TraceStatus } ? Api.Remove : Api.Discard);

        return A(state.Equals(tracee) ? Api.Discard : Api.Record);
    }

    internal static async ValueTask<Term> Trace(ProcessContext context, IReadOnlyList<Term> args)
    {
        Term target = args[1];
        ProcessRuntime runtime = context.Runtime;
        if (!runtime.IsLocalTracer(target))
            return A(Api.Success);
        Term? message = BuildMessage(
            runtime,
            args[0],
            args[2],
            args[3],
            args[4] as MapTerm
        );
        if (message is not null)
        {
            if (target is Pid pid)
                await runtime.SendTracerMessage(pid, message);
            else
                await runtime.Ports.SendTracerMessage(context, (PortTerm)target, message);
        }

        return A(Api.Success);
    }

    private static Term? BuildMessage(
        ProcessRuntime runtime,
        Term tag,
        Term tracee,
        Term message,
        MapTerm? options
    )
    {
        var fields = new List<Term>();
        if (options is not null && options.TryGet(A(Api.Extra), out var extra))
            fields.AddRange([A(ProcessTraceNames.Message), tracee, tag, message, extra!]);
        else if (tag is Atom { Name: SequenceTraceNames.Message })
            fields.AddRange([tag, tracee, message]);
        else
            fields.AddRange([A(ProcessTraceNames.Message), tracee, tag, message]);
        if (options is null) return new TupleTerm(fields);
        if (options.TryGet(A(Api.MatchResult), out var result))
            fields.Add(result!);
        if (options.TryGet(A(Api.Scheduler), out var scheduler))
            fields.Add(scheduler!);
        if (options.TryGet(A(Api.Timestamp), out var mode))
        {
            Term? stamp = mode switch
            {
                Atom { Name: Api.Monotonic } => new Integer(ErlangClockState.MonotonicNanoseconds),
                Atom { Name: Api.StrictMonotonic } => Tuple(
                    new Integer(ErlangClockState.MonotonicNanoseconds),
                    runtime.UniqueMonotonic436.Next(false)
                ),
                Atom { Name: Api.Timestamp } => runtime.Clock.Timestamp(true),
                Atom { Name: Api.CpuTimestamp } => CpuTimestamp(),
                _ => null
            };
            if (stamp is null) return null;
            if (fields[0] is Atom { Name: ProcessTraceNames.Message })
                fields[0] = A(ProcessTraceNames.TimestampedMessage);
            fields.Add(stamp);
        }

        return new TupleTerm(fields);
    }

    private static Term CpuTimestamp()
    {
        // OTP's CLOCK_THREAD_CPUTIME_ID profile measures this thread, including kernel time.
        // erl_nif.c signals badarg on a build without HAVE_ERTS_NOW_CPU.
        if (!OperatingSystem.IsLinux()) throw new ErlangException(ErlangErrorReasons.BadArgument);
        int current = RuntimeOsThreadIdentity.Current();
        using var process = Process.GetCurrentProcess();
        ProcessThreadCollection threads = process.Threads;
        try
        {
            foreach (ProcessThread thread in threads)
            {
                if (thread.Id != current) continue;
                long micros = thread.TotalProcessorTime.Ticks / TimeSpan.TicksPerMicrosecond;
                long seconds = micros / ErlangClockParameters.MicrosecondsPerSecond;
                long mega = seconds / ErlangClockParameters.SecondsPerMegaSecond;

                return Tuple(
                    I(mega % ErlangClockParameters.SecondsPerMegaSecond),
                    I(seconds % ErlangClockParameters.SecondsPerMegaSecond),
                    I(micros % ErlangClockParameters.MicrosecondsPerSecond)
                );
            }
        }
        finally
        {
            foreach (ProcessThread thread in threads)
                thread.Dispose();
        }

        throw new ErlangException(ErlangErrorReasons.BadArgument);
    }
}
