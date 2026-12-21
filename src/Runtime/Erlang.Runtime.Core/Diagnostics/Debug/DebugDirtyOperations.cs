using System.Buffers.Binary;
using System.Numerics;

namespace Erlang;

internal static class DebugDirtyOperations
{
    internal static Term Execute(ProcessRuntime runtime, ProcessContext context, DebugDirtyStep step)
    {
        string? operation = (step.Operation as Atom)?.Name;
        switch (operation)
        {
            case DebugDirtyNames.Scheduler:
                if (step.Argument is not Atom { Name: DebugDirtyNames.Type }) throw BadArgument();

                return Term.A(DirtyNativeThread.Read(context) switch
                {
                    DirtyNativeKind.Cpu => DebugDirtyNames.Cpu,
                    DirtyNativeKind.Io => DebugDirtyNames.Io,
                    _ => RuntimeActorExecutionTurn.IsOwnedBy(context) ? DebugDirtyNames.Normal : DebugDirtyNames.Error
                });
            case DebugDirtyNames.Error:
                throw new ErlangException(step.Argument is Atom reason && reason.Name is
                    DebugDirtyNames.NotSupported or ErlangErrorReasons.UndefinedFunction or ErlangErrorReasons.BadArithmetic
                    or ErlangErrorReasons.NoProcess or ErlangErrorReasons.SystemLimit ? reason.Name : ErlangErrorReasons.BadArgument);
            case DebugDirtyNames.Copy:
                return Copy(runtime, step.Argument);
            case DebugDirtyNames.Send:
                runtime.DebugDirtySend424(context, step.Argument, DebugDirtyNames.Ok);

                return Term.A(DebugDirtyNames.Ok);
            case DebugDirtyNames.Wait:
                DebugDirtyWait.Wait(Signed(step.Argument), step.Kind == DirtyNativeKind.Cpu);

                return Term.A(DebugDirtyNames.Ok);
            case DebugDirtyNames.Reschedule:
                long count = Signed(step.Argument);
                if (count < 0) throw BadArgument();
                if (count == 0) return Term.A(DebugDirtyNames.Ok);
                DirtyNativeKind next = count % 4 == 0 ? step.Kind switch
                {
                    DirtyNativeKind.Cpu => DirtyNativeKind.Io,
                    DirtyNativeKind.Io => DirtyNativeKind.Normal,
                    _ => DirtyNativeKind.Cpu
                } : step.Kind;
                // The pin casts n-2 to Uint before make_integer. In particular,
                // odd n=1 schedules UINT64_MAX, then term_to_Sint rejects it.
                step.Next = new(next, step.Operation, new Integer(new BigInteger(unchecked((ulong)(count - 2)))));

                return Nil.Value;
            case DebugDirtyNames.ReadyWaitDone:
                runtime.DebugDirtySend424(context, step.Argument, DebugDirtyNames.Ready);
                DebugDirtyWait.Wait(DebugDirtyNames.ReadyMilliseconds, false);
                runtime.DebugDirtySend424(context, step.Argument, DebugDirtyNames.Done);

                return Term.A(DebugDirtyNames.Ok);
            case DebugDirtyNames.AliveWait:
            case DebugDirtyNames.AliveWaitOnly:
                if (runtime.DebugDirtyExiting424(context)) throw BadArgument();
                runtime.DebugDirtySend424(context, step.Argument, DebugDirtyNames.Alive);
                while (!runtime.DebugDirtyExiting424(context))
                {
                    if (step.Kind == DirtyNativeKind.Io) DebugDirtyWait.Wait(DebugDirtyNames.ExitPollMilliseconds, false);
                    else Thread.Yield();
                }
                if (operation == DebugDirtyNames.AliveWaitOnly) return Term.A(DebugDirtyNames.Ok);
                DebugDirtyWait.Wait(DebugDirtyNames.PostExitMilliseconds, false);
                // Allocation is deliberately after process death, while its
                // admitted physical dirty invocation still owns the shadow.
                byte[] digits = new byte[DebugDirtyNames.PostExitWords * sizeof(ulong)];
                for (int index = 0; index < DebugDirtyNames.PostExitWords; index++)
                    BinaryPrimitives.WriteUInt64LittleEndian(digits.AsSpan(index * sizeof(ulong)), DebugDirtyNames.PostExitDigit);

                return Term.Tuple(Term.A(DebugDirtyNames.Ok), new Integer(new BigInteger(digits, isUnsigned: true, isBigEndian: false)));
            default:
                throw BadArgument();
        }
    }

    private static long Signed(Term argument)
        => argument is Integer integer && integer.Value >= long.MinValue && integer.Value <= long.MaxValue
            ? (long)integer.Value : throw BadArgument();

    private static ErlangException BadArgument() => new(ErlangErrorReasons.BadArgument);

    private static Term Copy(ProcessRuntime runtime, Term argument)
    {
        return AtomicsHostAggregate.Publish(transaction =>
        {
            Term result = Nil.Value;
            for (int index = 0; index < DebugDirtyNames.Copies; index++)
                result = new Cons(DebugDirtyTermCopy.CopySelected595(runtime, argument, transaction), result);

            return result;
        });
    }

}
