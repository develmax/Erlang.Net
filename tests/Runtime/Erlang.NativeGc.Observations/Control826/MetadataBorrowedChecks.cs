using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Erlang.Compiler;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

// These public metadata containers borrow exact caller Terms. This control
// deliberately keeps genuine source custody until all live reads are complete.
internal static class MetadataBorrowedChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task Run()
    {
        foreach (bool owned in new[] { false, true })
            await One(owned);
    }

    private static async Task One(bool owned)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var provider = Provider(runtime);
        int destroyed = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref destroyed);
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        bool released = false;
        IDisposable? atomicsHost = null;
        Task? atomicsRetired = null, image = null;
        ModuleCodeDescriptor? descriptor = null;
        NativeRecordDefinition? definition = null;
        Term? borrowedGraph = null, magic = null;
        BitString? native = null, ordinary = null, writer = null, slice = null;
        MapTerm? map = null;
        BitString? smallSlice = null;
        byte[]? smallSliceBytes = null;
        object? sourceHeap = null, mapRoot = null;
        var failures = new List<Exception>();
        try
        {
            await actor.InvokeAsync(async context =>
            {
                _ = await Execution.EvaluateAsync(new Expr.Literal(Nil.Value), context);
                for (int index = 0; index < PayloadBytes; index++)
                    Marshal.WriteByte((nint)Property(payload, MetadataBorrowedNames.Pointer), index, MetadataBorrowedNames.PayloadValue);
                object binding = Activator.CreateInstance(
                    typeof(ProcessRuntime).Assembly.GetType(MetadataBorrowedNames.AtomicsProducer, true)!,
                    Members,
                    null,
                    [runtime, runtime.Modules],
                    null
                )!;
                Term hostMagic = await ((ErlangFunction)Property(binding, MetadataBorrowedNames.Body))(context, [Term.I(1), Term.I(0)]);
                atomicsHost = (IDisposable)Property(hostMagic, MetadataBorrowedNames.AtomicsHost);
                object atomicsRoot = DirectAtomics(hostMagic, runtime);
                atomicsRetired = (Task)Property(Property(atomicsRoot, MetadataBorrowedNames.Array), MetadataBorrowedNames.AtomicsRetired);
                using var hostScope = new NativeTermHostScope524(runtime);
                object heap = Property(context, MetadataBorrowedNames.Heap);
                sourceHeap = heap;
                using (var frame = (IDisposable)Call(heap, MetadataBorrowedNames.Enter)!)
                {
                    MethodInfo initialize = RequiredBitStringMethod(MetadataBorrowedNames.InitializeWritable, [typeof(int)]);
                    MethodInfo append = RequiredBitStringMethod(MetadataBorrowedNames.Append, [typeof(BitString), typeof(BitString)]);
                    var empty = (BitString)initialize.Invoke(null, [MetadataBorrowedNames.WritableCapacity])!;
                    byte[] writerBytes = Enumerable.Repeat(MetadataBorrowedNames.PayloadValue, MetadataBorrowedNames.WritableBytes).ToArray();
                    var writable = (BitString)append.Invoke(null, [empty, new BitString(writerBytes)])!;
                    writable = (BitString)Call(
                        frame,
                        MetadataBorrowedNames.Adopt,
                        (int)Call(frame, MetadataBorrowedNames.Reserve)!,
                        writable
                    )!;
                    Term input = Term.Tuple(
                        Binary(runtime, payload),
                        new BitString(new byte[MetadataBorrowedNames.OrdinaryBytes]),
                        writable,
                        hostMagic,
                        new MapTerm([new KeyValuePair<Term, Term>(Term.A(MetadataBorrowedNames.FieldName), Term.Tuple(hostMagic, Term.I(1)))])
                    );
                    int slot = (int)Call(frame, MetadataBorrowedNames.Reserve)!;
                    Call(
                        frame,
                        MetadataBorrowedNames.Adopt,
                        slot,
                        input
                    );
                    var actual = (TupleTerm)Call(frame, MetadataBorrowedNames.Read, slot)!;
                    borrowedGraph = actual;
                    native = (BitString)actual.Items[MetadataBorrowedNames.TupleNative];
                    ordinary = (BitString)actual.Items[MetadataBorrowedNames.TupleOrdinary];
                    writer = (BitString)actual.Items[MetadataBorrowedNames.TupleWriter];
                    magic = actual.Items[MetadataBorrowedNames.TupleMagic];
                    map = (MapTerm)actual.Items[MetadataBorrowedNames.TupleMap];
                    // Small slices are intentionally detached values. Keep that
                    // positive control; the stale control below must be real.
                    smallSlice = ordinary.SliceBits(MetadataBorrowedNames.SliceOffset, MetadataBorrowedNames.SmallSliceBits);
                    smallSliceBytes = smallSlice.ToArray();
                    Require(Property(smallSlice, MetadataBorrowedNames.OwnedBinaryStorage) is null
                        && Property(smallSlice, MetadataBorrowedNames.SliceOrigin) is null);
                    BitString unalignedInput = ordinary.SliceBits(MetadataBorrowedNames.SliceOffset, MetadataBorrowedNames.SliceBits);
                    byte[] unalignedBytes = unalignedInput.ToArray();
                    slice = (BitString)Call(
                        frame,
                        MetadataBorrowedNames.Adopt,
                        (int)Call(frame, MetadataBorrowedNames.Reserve)!,
                        unalignedInput
                    )!;
                    object sliceStorage = Property(slice, MetadataBorrowedNames.OwnedBinaryStorage);
                    Require(sliceStorage is not null && ReferenceEquals(Property(sliceStorage, MetadataBorrowedNames.StorageOwner), heap)
                        && slice.BitLength == MetadataBorrowedNames.SliceBits && !slice.IsBinary
                        && slice.ToArray().SequenceEqual(unalignedBytes));
                    object mapPayload = Property(map, MetadataBorrowedNames.MapPayload);
                    Require(mapPayload is not null);
                    mapRoot = Property(mapPayload!, MetadataBorrowedNames.MapRoot);
                    Require(ReferenceEquals(Property(mapRoot, MetadataBorrowedNames.StorageOwner), heap));
                    _ = Call(heap, MetadataBorrowedNames.ReadMapHeader, mapRoot);
                    Require(map.Entries[0].Key.Equals(Term.A(MetadataBorrowedNames.FieldName)));
                    var baseline = Counts(payload);
                    definition = new NativeRecordDefinition(
                        MetadataBorrowedNames.RecordName,
                        false,
                        [new KeyValuePair<Atom, Term?>(Term.A(MetadataBorrowedNames.FieldName), actual)],
                        [new NativeRecordFieldType(Term.A(MetadataBorrowedNames.FieldName), actual, 0)]
                    );
                    descriptor = new ModuleCodeDescriptor(
                        [],
                        [],
                        new BitString(new byte[16]),
                        actual,
                        actual,
                        nativeRecords: [definition],
                        attributePolicy: ModuleAttributePolicy.PreserveDecoded
                    );
                    runtime.Modules.PublishModuleCode(MetadataBorrowedNames.MetadataModule, descriptor);
                    Require(Counts(payload) == baseline
                        && (bool)Property(
                            Property(Property(writer, MetadataBorrowedNames.Backing), MetadataBorrowedNames.Native),
                            MetadataBorrowedNames.IsWritable
                        ));
                    RequireExact(descriptor, definition, actual);
                    Require(ReferenceEquals(runtime.Modules.ModuleInformation(MetadataBorrowedNames.MetadataModule, MetadataBorrowedNames.CompileInfo), actual)
                        && ReferenceEquals(runtime.Modules.ModuleInformation(MetadataBorrowedNames.MetadataModule, MetadataBorrowedNames.Attributes), actual));
                    Require(native.ToArray().All(value => value == MetadataBorrowedNames.PayloadValue)
                        && ordinary.ToArray().Length == MetadataBorrowedNames.OrdinaryBytes
                        && writer.ToArray().SequenceEqual(writerBytes)
                        && slice.BitLength == MetadataBorrowedNames.SliceBits
                        && ReferenceEquals(DirectAtomics(magic, runtime), atomicsRoot)
                        && ReferenceEquals(DirectAtomics(((TupleTerm)map.Entries.Single().Value).Items[0], runtime), atomicsRoot));
                    object nativeBacking = Property(Property(native, MetadataBorrowedNames.Backing), MetadataBorrowedNames.Native);
                    Require(nativeBacking is not null);
                    Call(payload, MetadataBorrowedNames.ReleaseNative);
                    released = true;
                    atomicsHost.Dispose();
                    atomicsHost = null;
                    image = (Task)Call(provider.Bindings, MetadataBorrowedNames.RetireImage)!;
                    Require(destroyed == 0 && !image.IsCompleted && !atomicsRetired.IsCompleted);
                    Require(native.ToArray().Length == PayloadBytes && ReferenceEquals(DirectAtomics(magic, runtime), atomicsRoot));
                }
                // The metadata objects and registered module deliberately remain
                // alive; they must not become an implicit physical/native root.
                Call(heap, MetadataBorrowedNames.Collect);

                return Nil.Value;
            });
            await Task.WhenAll((Task)Property(payload, MetadataBorrowedNames.Retired), atomicsRetired!, image!).WaitAsync(Deadline);
            Require(destroyed == 1 && provider.Owner.Disposed);
            RequireExact(descriptor!, definition!, borrowedGraph!);
            RequireDisposed(() => _ = native!.ToArray());
            RequireDisposed(() => _ = ordinary!.ToArray());
            RequireDisposed(() => _ = writer!.ToArray());
            RequireDisposed(() => _ = slice!.ToArray());
            Require(smallSlice!.BitLength == MetadataBorrowedNames.SmallSliceBits
                && smallSlice.ToArray().SequenceEqual(smallSliceBytes!));
            RequireDisposed(() => _ = DirectAtomics(magic!, runtime));
            RequireDisposed(() => _ = Call(sourceHeap!, MetadataBorrowedNames.ReadMapHeader, mapRoot));
            RequireDisposed(() => _ = map!.Entries[0]);
            RequireDisposed(() => _ = map!.Entries.Count);
            await runtime.DisposeAsync();
            RequireDisposed(() => _ = native!.ToArray());
            RequireDisposed(() => _ = DirectAtomics(magic!, runtime));
            // Pure managed metadata remains ordinary immutable value data.
            var managed = Term.Tuple(Term.A(MetadataBorrowedNames.FieldName), new BitString(new byte[MetadataBorrowedNames.OrdinaryBytes]));
            var portable = new ModuleCodeDescriptor(
                [],
                [],
                new BitString(new byte[16]),
                managed,
                managed
            );
            Require(ReferenceEquals(portable.Compilation, managed) && ReferenceEquals(portable.Attributes, managed)
                && ((BitString)((TupleTerm)portable.Compilation).Items[1]).ToArray().Length == MetadataBorrowedNames.OrdinaryBytes);
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            try
            {
                atomicsHost?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                if (!released) Call(payload, MetadataBorrowedNames.ReleaseNative);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                await runtime.DisposeAsync();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                image ??= (Task)Call(provider.Bindings, MetadataBorrowedNames.RetireImage)!;
                await Task.WhenAll((Task)Property(payload, MetadataBorrowedNames.Retired), image).WaitAsync(Deadline);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                if (atomicsRetired is not null) await atomicsRetired.WaitAsync(Deadline);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            GC.KeepAlive(destructor);
            GC.KeepAlive(descriptor);
            GC.KeepAlive(definition);
        }
        if (failures.Count != 0) throw new AggregateException(failures);
    }

    private static void RequireExact(ModuleCodeDescriptor descriptor, NativeRecordDefinition definition, Term value)
        => Require(ReferenceEquals(descriptor.Compilation, value) && ReferenceEquals(descriptor.Attributes, value)
            && ReferenceEquals(descriptor.NativeRecords.Single(), definition)
            && ReferenceEquals(definition.Fields.Single().Value, value)
            && ReferenceEquals(definition.FieldTypes.Single().Syntax, value));

    private static object DirectAtomics(Term value, ProcessRuntime runtime)
    {
        try
        {
            return typeof(ProcessRuntime).Assembly.GetType(MetadataBorrowedNames.AtomicsRoots, true)!
                .GetMethod(MetadataBorrowedNames.AtomicsDirect, BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [value, runtime])!;
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static (long Native, long Roots) Counts(object payload)
    {
        object Field(string name) => payload.GetType().GetField(name, Members)!.GetValue(payload)!;
        lock (Field(MetadataBorrowedNames.PayloadGate))
            return ((long)Field(MetadataBorrowedNames.NativeCount), (long)Field(MetadataBorrowedNames.RootCount));
    }

    private static MethodInfo RequiredBitStringMethod(string name, Type[] parameters)
        => typeof(BitString).GetMethod(
            name,
            BindingFlags.Static | BindingFlags.NonPublic,
            null,
            parameters,
            null
        )
            ?? throw new MissingMethodException(MetadataBorrowedNames.MissingBitStringMethod + name);

    private static void RequireDisposed(Action read)
    {
        try
        {
            read();
        }
        catch (ObjectDisposedException)
        {
            return;
        }
        throw new InvalidOperationException(MetadataBorrowedNames.Failure);
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(MetadataBorrowedNames.Failure);
    }
}
