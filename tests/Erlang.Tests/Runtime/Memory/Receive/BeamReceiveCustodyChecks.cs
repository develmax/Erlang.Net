using System.Runtime.CompilerServices;
using static Erlang.Tests.BeamReceiveCustodyAccess;
using static Erlang.Tests.BeamReceiveCustodyNames;

namespace Erlang.Tests;

internal static class BeamReceiveCustodyChecks
{
    internal static async Task CloseOrder()
    {
        foreach (bool native in new[] { false, true })
            foreach (bool y in new[] { false, true })
                foreach (bool sourceFirst in new[] { false, true })
                    await WithState(
                        native,
                        (
                            context,
                            source,
                            words,
                            registry,
                            heap
                        ) =>
                    {
                        BitString binary = Seed(
                            source,
                            y,
                            0,
                            17
                        );
                        Term original = Read(source, y, 0);
                        object child = Clone(context, source);
                        try
                        {
                            if (sourceFirst)
                            {
                                ((IDisposable)source).Dispose();
                                Collect(heap);
                                BeamReceiveCustodyAccess.Check(ReferenceEquals(Read(child, y, 0), original));
                            }
                            else
                            {
                                ((IDisposable)child).Dispose();
                                Collect(heap);
                                BeamReceiveCustodyAccess.Check(ReferenceEquals(Read(source, y, 0), original));
                            }
                            Bytes(binary, 17);
                        }
                        finally
                        {
                            ((IDisposable)child).Dispose();
                            ((IDisposable)source).Dispose();
                        }
                        Collect(heap);
                        Retired(binary);
                        GC.KeepAlive(original);

                        return Task.CompletedTask;
                    }
                    );
    }

    internal static async Task GenerationsAndAba()
    {
        foreach (bool native in new[] { false, true })
            foreach (bool y in new[] { false, true })
                await WithState(
                    native,
                    (
                        context,
                        source,
                        words,
                        registry,
                        heap
                    ) =>
                {
                    BitString originalBinary = Seed(
                        source,
                        y,
                        0,
                        21
                    );
                    Term original = Read(source, y, 0);
                    object first = Clone(context, source), sibling = Clone(context, source);
                    object? last = null;
                    try
                    {
                        _ = Seed(
                            source,
                            y,
                            0,
                            22
                        );
                        _ = Seed(
                            source,
                            y,
                            0,
                            23
                        );
                        _ = Seed(
                            source,
                            y,
                            0,
                            24
                        );
                        Collect(heap);
                        BeamReceiveCustodyAccess.Check(ReferenceEquals(Read(first, y, 0), original));
                        Bytes(originalBinary, 21);
                        Bytes(Binary(Read(source, y, 0)), 24);
                        ((IDisposable)source).Dispose();
                        last = Clone(context, first);
                        ((IDisposable)first).Dispose();
                        ((IDisposable)sibling).Dispose();
                        Collect(heap);
                        BeamReceiveCustodyAccess.Check(ReferenceEquals(Read(last, y, 0), original));
                        Bytes(originalBinary, 21);
                    }
                    finally
                    {
                        ((IDisposable)source).Dispose();
                        ((IDisposable)first).Dispose();
                        ((IDisposable)sibling).Dispose();
                        if (last is not null) ((IDisposable)last).Dispose();
                    }
                    Collect(heap);
                    Retired(originalBinary);
                    GC.KeepAlive(original);

                    return Task.CompletedTask;
                }
                );
    }

    internal static async Task CandidateAndRollback()
    {
        foreach (bool native in new[] { false, true })
            await WithState(
                native,
                (
                    context,
                    state,
                    words,
                    registry,
                    heap
                ) =>
            {
                object destination = CreateXOperand();
                Call(
                    state,
                    BeamOwnedRootsNames.CreateTuple,
                    destination,
                    Array.Empty<Term>()
                );
                Term empty = Read(state, false, 0);
                using var loan = (IDisposable)Clone(context, state);
                Call(
                    state,
                    BeamOwnedRootsNames.CreateTuple,
                    destination,
                    Array.Empty<Term>()
                );
                Call(
                    state,
                    BeamOwnedRootsNames.CreateTuple,
                    destination,
                    Array.Empty<Term>()
                );
                BeamReceiveCustodyAccess.Check(ReferenceEquals(empty, Read(state, false, 0)));
                object roots = Field(state, BeamConstructedCommitTestNames.RootField);
                _ = Call(roots, BeamConstructedCommitTestNames.CandidateMethod, 0);
                BeamReceiveCustodyAccess.Throws<KeyNotFoundException>(() => Call(
                    state,
                    BeamConstructedCommitTestNames.CommitX,
                    0,
                    empty
                ));
                Term pending = (Term)Call(
                    roots,
                    TuplePreparation,
                    0,
                    Array.Empty<Term>()
                )!;
                BeamReceiveCustodyAccess.Check(ReferenceEquals(pending, empty));
                BeamReceiveCustodyAccess.Throws<InvalidOperationException>(() => Call(
                    roots,
                    BeamConstructedCommitTestNames.ConsMethod,
                    1,
                    Term.I(7),
                    Nil.Value
                ));
                Call(
                    state,
                    BeamConstructedCommitTestNames.CommitX,
                    0,
                    pending
                );
                BeamReceiveCustodyAccess.Throws<KeyNotFoundException>(() => Call(
                    state,
                    BeamConstructedCommitTestNames.CommitX,
                    0,
                    pending
                ));
                BeamReceiveCustodyAccess.Check(ReferenceEquals(empty, Read(state, false, 0)));
                Collect(heap);

                return Task.CompletedTask;
            }
            );
        await WithState(
            true,
            async (
                context,
                state,
                words,
                registry,
                heap
            ) =>
        {
            BitString binary = Seed(
                state,
                true,
                0,
                31
            );
            Term original = Read(state, true, 0);
            object child = Clone(context, state);
            try
            {
                object local = ((System.Collections.IEnumerable)Field(state, BeamConstructedCommitTestNames.FramesField)).Cast<object>().First();
                object roots = Field(local, BeamConstructedCommitTestNames.RootField);
                object frame = Field(roots, BeamConstructedCommitTestNames.FrameField);
                Collect(heap);
                long before = Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References);
                Term candidate = (Term)Call(
                    roots,
                    BeamConstructedCommitTestNames.ConsMethod,
                    0,
                    new BitString(new byte[BackingBytes]),
                    Nil.Value
                )!;
                await ((IAsyncDisposable)words!).DisposeAsync();
                BeamReceiveCustodyAccess.Throws<ObjectDisposedException>(() => Call(
                    local,
                    BeamConstructedCommitTestNames.CommitY,
                    0,
                    candidate
                ));
                BeamReceiveCustodyAccess.Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References) == before);
                int current = (int)Call(roots, BeamConstructedCommitTestNames.CurrentMethod, 0)!;
                BeamReceiveCustodyAccess.Check(ReferenceEquals(Call(frame, LinearConstructionNames.Read, current), original));
                ((IDisposable)state).Dispose();
                Collect(heap);
                Bytes(binary, 31);
            }
            finally
            {
                ((IDisposable)child).Dispose();
                ((IDisposable)state).Dispose();
            }
            Collect(heap);
            Retired(binary);
            GC.KeepAlive(original);
        }
        );
    }

    internal static async Task RetentionAndBaseline()
    {
        foreach (bool native in new[] { false, true })
            await WithState(
                native,
                (
                    context,
                    state,
                    words,
                    registry,
                    heap
                ) =>
            {
                BitString binary = Seed(
                    state,
                    false,
                    0,
                    41
                );
                Term original = Read(state, false, 0);
                long before = Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.Retains);
                using (var legacy = (IDisposable)Call(state, BeamOwnedRootsNames.Clone)!)
                {
                    BeamReceiveCustodyAccess.Check(ReferenceEquals(Read(legacy, false, 0), original));
                    BeamReceiveCustodyAccess.Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.Retains) > before);
                }
                before = Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.Retains);
                using (var child = (IDisposable)Clone(context, state))
                {
                    BeamReceiveCustodyAccess.Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.Retains) == before);
                    Collect(heap);
                    BeamReceiveCustodyAccess.Check(ReferenceEquals(Read(child, false, 0), original));
                    Bytes(binary, 41);
                }
                var detached = DetachedSource(context, words);
                try
                {
                    Collect(heap);
                    BeamStoredFunctionAccess.RequireCollected(detached.State);
                    BeamStoredFunctionAccess.RequireCollected(detached.Unrelated);
                    Bytes(Binary(Read(detached.Child, false, 0)), 51);
                }
                finally
                {
                    ((IDisposable)detached.Child).Dispose();
                }

                return Task.CompletedTask;
            }
            );
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (object Child, WeakReference<object> State, WeakReference<object> Unrelated) DetachedSource(ProcessContext context, object? words)
    {
        object source = NewState(context, words);
        object? child = null;
        try
        {
            try
            {
                _ = Seed(
                    source,
                    false,
                    0,
                    51
                );
                Write(
                    source,
                    false,
                    1,
                    Term.Tuple(Term.I(557))
                );
                object unrelated = Read(source, false, 1);
                child = Clone(context, source);
                ClearX(child, 0);

                return (child, new(source), new(unrelated));
            }
            finally
            {
                // Successful handoff occurs only after source disposal returns.
                ((IDisposable)source).Dispose();
            }
        }
        catch (Exception primary)
        {
            // A clone is still our responsibility if ClearX, weak-probe
            // construction or source disposal prevents the return handoff.
            try
            {
                ((IDisposable?)child)?.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(primary, cleanup);
            }
            throw;
        }
    }

    private static object CreateXOperand()
        => Activator.CreateInstance(
            typeof(ProcessRuntime).Assembly.GetType(BeamOwnedRootsNames.OperandType, true)!,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
            null,
            new object?[] { BeamOwnedRootsNames.X, System.Numerics.BigInteger.Zero, null },
            null
        )!;
}
