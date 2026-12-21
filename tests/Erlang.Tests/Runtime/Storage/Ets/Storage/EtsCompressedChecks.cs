using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Erlang;

namespace Erlang.Tests;

internal static partial class EtsCompressedChecks
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static void Require([DoesNotReturnIf(false)] bool condition)
    {
        if (!condition) throw new InvalidOperationException(EtsCompressedTestNames.Failure);
    }

    private static object Property(object target, string name) => target.GetType().GetProperty(name, Members)!.GetValue(target)!;

    private static object? Field(object target, string name) => target.GetType().GetField(name, Members)!.GetValue(target);

    private static void Install(ProcessRuntime runtime)
    {
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsDeletion.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsMutations414.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsInfo420.Register(runtime, runtime.Modules);
    }

    private static ValueTask<Term> Call(
        ProcessRuntime runtime,
        ProcessContext context,
        string name,
        params Term[] args
    )
        => runtime.Modules.Call(
            context,
            EtsCompressedTestNames.Module,
            name,
            args
        );

    private static Task<Term> Create(ProcessRuntime runtime, RuntimeNodeFoundationHostActor actor, string kind)
        => actor.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsCompressedTestNames.New,
            Term.A(EtsCompressedTestNames.Name),
            Term.List(
                Term.A(kind),
                Term.A(EtsCompressedTestNames.Public),
                Term.A(EtsCompressedTestNames.Compressed),
                Term.Tuple(Term.A(EtsCompressedTestNames.KeyPosition), Term.I(EtsCompressedTestNames.KeyField))
            )
        ));

    private static object Slot(object storage, Term table)
        => ((IEnumerable)Property(EtsFoundationAccess.Invoke(storage, EtsCompressedTestNames.Resolve, table)!, EtsCompressedTestNames.Rows)).Cast<object>().Single();

    internal static async Task Storage()
    {
        await using var runtime = new ProcessRuntime(1);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        foreach (string kind in EtsCompressedTestNames.Kinds)
        {
            Term table = await Create(runtime, actor, kind);
            var bytes = new byte[EtsCompressedTestNames.RepetitiveBytes];
            TupleTerm row = Term.Tuple(new BitString(bytes), Term.I(EtsCompressedTestNames.KeyField));
            await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Insert,
                table,
                row
            ));
            ulong ownedBytes = await actor.Invoke(context =>
            {
                object payload = Field(Property(Slot(storage, table), EtsCompressedTestNames.PayloadProperty), EtsCompressedTestNames.PayloadField)!;
                object compressed = Field(payload, EtsCompressedTestNames.CompressedField)!;
                Require(compressed is not null && Field(payload, EtsCompressedTestNames.NodesField) is null);
                Require(((byte[])Property(compressed, EtsCompressedTestNames.Encoded)).Length < bytes.Length);

                return Census(
                    runtime,
                    storage,
                    table,
                    compressed
                );
            });
            var reportedWords = (Integer)await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Info,
                table,
                Term.A(EtsCompressedTestNames.Memory)
            ));
            Require(reportedWords.Value * IntPtr.Size >= ownedBytes
                && reportedWords.Value * IntPtr.Size - ownedBytes < IntPtr.Size);
            Require((await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Lookup,
                table,
                Term.I(EtsCompressedTestNames.KeyField)
            ))).Equals(Term.List(row)));
            Require((await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Member,
                table,
                Term.I(EtsCompressedTestNames.KeyField)
            ))).Equals(Term.A(ErlangBooleanAtoms.True)));
            Require((await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Info,
                table,
                Term.A(EtsCompressedTestNames.Compressed)
            ))).Equals(Term.A(ErlangBooleanAtoms.True)));
            if (kind == EtsCompressedTestNames.Kinds[0])
            {
                Term replacement = Term.I(EtsCompressedTestNames.RepetitiveBytes);
                await actor.InvokeAsync(async context => await Call(
                    runtime,
                    context,
                    EtsCompressedTestNames.Update,
                    table,
                    Term.I(EtsCompressedTestNames.KeyField),
                    Term.Tuple(Term.I(EtsCompressedTestNames.ValueField), replacement)
                ));
                Require((await actor.InvokeAsync(async context => await Call(
                    runtime,
                    context,
                    EtsCompressedTestNames.Lookup,
                    table,
                    Term.I(EtsCompressedTestNames.KeyField)
                ))).Equals(Term.List(Term.Tuple(replacement, Term.I(EtsCompressedTestNames.KeyField)))));
            }
            await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Delete,
                table
            ));
            EtsFoundationAccess.Empty(storage);
        }
    }

    private static ulong Census(
        ProcessRuntime runtime,
        object storage,
        Term id,
        object? compressed,
        int expectedBeamRecipes = 0
    )
    {
        var observed = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var measure = typeof(ProcessRuntime).Assembly.GetType(EtsCompressedTestNames.ExtentType, true)!
            .GetMethod(EtsCompressedTestNames.Measure, Members)!.CreateDelegate<Func<object, nuint>>();
        Func<object, nuint> actualExtent = value =>
 {
     Require(observed.Add(value));

     return measure(value);
 };
        lock (Field(runtime, EtsCompressedTestNames.RuntimeGate)!)
        {
            object table = EtsFoundationAccess.Invoke(storage, EtsCompressedTestNames.Resolve, id)!;
            object options = Field(storage, EtsCompressedTestNames.Options)!;
            object?[] arguments = [table, null];
            Require((bool)options.GetType().GetMethod(EtsCompressedTestNames.TryGet)!.Invoke(options, arguments)!);
            object census = storage.GetType().GetMethod(EtsCompressedTestNames.Census, Members)!
                .Invoke(null, [table, arguments[1], actualExtent, CancellationToken.None])!;
            if (compressed is not null)
                Require(observed.Contains(compressed) && observed.Contains(Property(compressed, EtsCompressedTestNames.Encoded)));
            Require(observed.Count(value => value.GetType().FullName == EtsCompressedTestNames.BeamRecipe) == expectedBeamRecipes);
            Require(!observed.Any(value => EtsCompressedTestNames.BorrowedFunctionOwners.Contains(value.GetType().FullName)));
            Require(!observed.Any(value => value is Term or ProcessRuntime or ProcessContext or ModuleRegistry or string));

            return (ulong)Property(census, EtsCompressedTestNames.Bytes);
        }
    }

    internal static async Task LeaseAndCancellation()
    {
        await using var runtime = new ProcessRuntime(1);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        Term table = await Create(runtime, actor, EtsCompressedTestNames.Kinds[0]);
        Term key = Term.I(EtsCompressedTestNames.KeyField);
        await actor.InvokeAsync(async context =>
        {
            var resource = runtime.ReferenceResources.CreateBinary(new byte[] { 4, 4, 1 });

            return await Call(
                runtime,
                context,
                EtsCompressedTestNames.Insert,
                table,
                Term.Tuple(resource, key)
            );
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
            await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Delete,
                table
            ));
            Require((long)EtsFoundationAccess.Snapshot(storage)[3]! == 1);
            var copied = (TupleTerm)EtsFoundationAccess.Invoke(lease, EtsCompressedTestNames.Materialize, CancellationToken.None)!;
            Require(copied.Items[EtsCompressedTestNames.KeyField - 1].Equals(key));
            using var binary = runtime.ReferenceResources.AcquireBinary((ReferenceTerm)copied.Items[EtsCompressedTestNames.ValueField - 1]);
            Require(binary!.Value.ToArray().SequenceEqual(new byte[] { 4, 4, 1 }));
        }
        finally
        {
            ((IDisposable)lease).Dispose();
        }
        EtsFoundationAccess.Empty(storage);
        object accounting = Field(storage, EtsCompressedTestNames.Accounting)!;
        MethodInfo capture = typeof(ProcessRuntime).Assembly.GetType(EtsCompressedTestNames.StoredType, true)!
            .GetMethod(EtsCompressedTestNames.Capture, Members)!;
        bool canceled = false;
        try
        {
            _ = capture.Invoke(
                null,
                [accounting, runtime, Term.Tuple(Term.I(1), key), new CancellationToken(true), true, (long)EtsCompressedTestNames.KeyField]
            );
        }
        catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException)
        {
            canceled = true;
        }
        Require(canceled);
        EtsFoundationAccess.Empty(storage);
    }
}
