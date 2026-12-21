using System.Reflection;
using System.Runtime.CompilerServices;
using Erlang;

namespace Erlang.Tests;

internal static partial class EtsCompressedChecks
{
    internal static async Task MidEncodeCancellation442()
    {
        await using var runtime = new ProcessRuntime(1);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        Term table = await Create(runtime, actor, EtsCompressedTestNames.Kinds[0]);
        TupleTerm original = Term.Tuple(Term.I(1), Term.I(EtsCompressedTestNames.KeyField));
        await actor.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsCompressedTestNames.Insert,
            table,
            original
        ));
        object?[] before = Enumerable.Range(0, EtsFoundationAccess.Snapshot(storage).Length)
            .Select(index => EtsFoundationAccess.Snapshot(storage)[index]).ToArray();
        WeakReference<object> resource = await actor.Invoke(context => CancelCapture442(runtime, storage));
        BeamStoredFunctionAccess.RequireCollected(resource);
        var after = EtsFoundationAccess.Snapshot(storage);
        Require(before.SequenceEqual(Enumerable.Range(0, after.Length).Select(index => after[index])));
        Require((await actor.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsCompressedTestNames.Lookup,
            table,
            original.Items[EtsCompressedTestNames.KeyField - 1]
        ))).Equals(Term.List(original)));
        await actor.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsCompressedTestNames.Delete,
            table
        ));
        EtsFoundationAccess.Empty(storage);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<object> CancelCapture442(ProcessRuntime runtime, object storage)
    {
        ResourceReferenceTerm resource = runtime.ReferenceResources.CreateBinary(BeamStoredFunctionNames.Bytes);
        TupleTerm row = Term.Tuple(
            Term.Tuple(resource, new BitString(new byte[EtsCodecCancellationNames.PayloadBytes])),
            Term.I(EtsCompressedTestNames.KeyField)
        );
        using var cancellation = new CancellationTokenSource();
        using var listener = new EtsCodecCancellationListener(cancellation, EtsCodecCancellationNames.Encode);
        MethodInfo capture = typeof(ProcessRuntime).Assembly.GetType(EtsCompressedTestNames.StoredType, true)!
            .GetMethod(EtsCompressedTestNames.Capture, Members)!;
        bool canceled = false;
        try
        {
            object? captured = capture.Invoke(
                null,
                [Field(storage, EtsCompressedTestNames.Accounting), runtime,
                row, cancellation.Token, true, (long)EtsCompressedTestNames.KeyField]
            );
            if (captured is not null) EtsFoundationAccess.Invoke(captured, EtsCodecCancellationNames.Release);
        }
        catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException)
        {
            canceled = true;
        }
        Require(canceled && listener.Cancellations == 1 && listener.Completed > 0 && listener.Completed < listener.Total);

        return new(resource);
    }

    internal static async Task MidDecodeCancellation442()
    {
        await using var runtime = new ProcessRuntime(1);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        Term table = await Create(runtime, actor, EtsCompressedTestNames.Kinds[0]);
        TupleTerm row = Term.Tuple(new BitString(new byte[EtsCodecCancellationNames.PayloadBytes]),
            Term.I(EtsCompressedTestNames.KeyField));
        await actor.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsCompressedTestNames.Insert,
            table,
            row
        ));
        await actor.InvokeAsync(async context =>
        {
            using var cancellation = new CancellationTokenSource();
            using var listener = new EtsCodecCancellationListener(cancellation, EtsCodecCancellationNames.Decode);
            Term member = await Call(
                runtime,
                context,
                EtsCompressedTestNames.Member,
                table,
                row.Items[EtsCompressedTestNames.KeyField - 1]
            );
            Require(member.Equals(Term.A(ErlangBooleanAtoms.True)) && listener.Cancellations == 0);

            return true;
        });
        object lease = await actor.Invoke(context => EtsFoundationAccess.Invoke(
            storage,
            EtsCompressedTestNames.Acquire,
            context,
            table,
            (long)Property(Slot(storage, table), EtsCompressedTestNames.Id)
        )!);
        try
        {
            await actor.Invoke(context =>
            {
                using var cancellation = new CancellationTokenSource();
                using var listener = new EtsCodecCancellationListener(cancellation, EtsCodecCancellationNames.Decode);
                bool canceled = false;
                try
                {
                    EtsFoundationAccess.Invoke(lease, EtsCompressedTestNames.Materialize, cancellation.Token);
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
                Require(canceled && listener.Cancellations == 1 && listener.Completed > 0 && listener.Completed < listener.Total);
                Require(row.Equals(EtsFoundationAccess.Invoke(lease, EtsCompressedTestNames.Materialize, CancellationToken.None)));

                return true;
            });
            Require((await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Lookup,
                table,
                row.Items[EtsCompressedTestNames.KeyField - 1]
            ))).Equals(Term.List(row)));
            await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Delete,
                table
            ));
            Require((long)EtsFoundationAccess.Snapshot(storage)[3]! == 1);
            Require(row.Equals(EtsFoundationAccess.Invoke(lease, EtsCompressedTestNames.Materialize, CancellationToken.None)));
        }
        finally
        {
            ((IDisposable)lease).Dispose();
        }
        EtsFoundationAccess.Empty(storage);
    }
}
