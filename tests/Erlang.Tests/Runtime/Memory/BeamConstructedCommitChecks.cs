using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using static Erlang.Tests.BeamConstructedCommitTestNames;

namespace Erlang.Tests;

internal static class BeamConstructedCommitChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    internal static async Task PublicationMatrix()
    {
        var failures = new List<string>();
        foreach (bool native in new[] { false, true })
            foreach (bool y in new[] { false, true })
                foreach (bool tuple in new[] { false, true })
                {
                    await using var runtime = OwnedGuestRuntimeFactory.Create();
                    await using var actor = new RuntimeNodeFoundationHostActor(runtime);
                    await actor.InvokeAsync(async context =>
                    {
                        object? words = native ? Construct(BeamOwnedRootsNames.WordType, Property(context, BeamOwnedRootsNames.NativeArena)) : null;
                        object state = Construct(BeamOwnedRootsNames.StateType, words, context);
                        try
                        {
                            object heap = Property(context, LinearConstructionNames.Heap), registry = Property(runtime, LinearConstructionNames.Registry);
                            var binary = new BitString(new byte[BackingBytes]);
                            Call(
                                state,
                                BeamOwnedRootsNames.Write,
                                0,
                                Term.Tuple(binary)
                            );
                            Term child = (Term)Call(state, BeamOwnedRootsNames.Read, 0)!;
                            if (y) Call(state, BeamOwnedRootsNames.Allocate, 1);
                            object destination = Construct(
                                BeamOwnedRootsNames.OperandType,
                                y ? Y : BeamOwnedRootsNames.X,
                                new BigInteger(y ? 0 : 1),
                                null
                            );
                            object before = Property(registry, LinearConstructionNames.Traversal);
                            if (tuple) Call(
                                state,
                                BeamOwnedRootsNames.CreateTuple,
                                destination,
                                new Term[] { child, child }
                            );
                            else Call(
                                state,
                                BeamOwnedRootsNames.CreateCons,
                                destination,
                                child,
                                Nil.Value
                            );
                            object after = Property(registry, LinearConstructionNames.Traversal);
                            long retains = Number(after, LinearConstructionNames.Retains) - Number(before, LinearConstructionNames.Retains);
                            long visits = Number(after, LinearConstructionNames.Visits) - Number(before, LinearConstructionNames.Visits);
                            string diagnostic = string.Format(
                                CultureInfo.InvariantCulture,
                                Observation,
                                native,
                                y,
                                tuple,
                                retains,
                                visits
                            );
                            Console.WriteLine(diagnostic);
                            if (retains != ExpectedRetains) failures.Add(diagnostic);
                            Term constructed = (Term)Call(state, y ? BeamOwnedRootsNames.ReadY : BeamOwnedRootsNames.Read, y ? 0 : 1)!;
                            if (tuple)
                            {
                                var value = (TupleTerm)constructed;
                                Check(ReferenceEquals(value.Items[0], child) && ReferenceEquals(value.Items[1], child));
                            }
                            else Check(ReferenceEquals(((Cons)constructed).Head, child));
                            Call(state, BeamOwnedRootsNames.Clear, y ? Array.Empty<int>() : new[] { 1 });
                            Call(heap, LinearConstructionNames.Collect);
                            Check(((BitString)((TupleTerm)child).Items[0]).ToArray().Length == BackingBytes);
                            Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References) == 1);
                            if (y) Call(state, BeamOwnedRootsNames.Deallocate, 1);
                            Call(state, BeamOwnedRootsNames.Clear, Array.Empty<int>());
                            Call(heap, LinearConstructionNames.Collect);
                            Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References) == 0);
                        }
                        finally
                        {
                            ((IDisposable)state).Dispose();
                            if (words is not null) await ((IAsyncDisposable)words).DisposeAsync();
                        }

                        return true;
                    });
                }
        if (failures.Count != 0) throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
    }

    internal static async Task ClosedPhysicalStoreRollsBack()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            object words = Construct(BeamOwnedRootsNames.WordType, Property(context, BeamOwnedRootsNames.NativeArena));
            object state = Construct(BeamOwnedRootsNames.StateType, words, context);
            try
            {
                Call(state, BeamOwnedRootsNames.Allocate, 1);
                Call(
                    state,
                    BeamOwnedRootsNames.WriteY,
                    0,
                    Term.Tuple(new BitString(new byte[BackingBytes]))
                );
                Term old = (Term)Call(state, BeamOwnedRootsNames.ReadY, 0)!;
                object local = ((System.Collections.IEnumerable)Field(state, FramesField)).Cast<object>().First();
                object roots = Field(local, RootField), frame = Field(roots, FrameField);
                object registry = Property(runtime, LinearConstructionNames.Registry), heap = Property(context, LinearConstructionNames.Heap);
                Call(heap, LinearConstructionNames.Collect);
                long beforeWords = Number(Property(heap, BeamOwnedRootsNames.Snapshot), BeamOwnedRootsNames.Words);
                long beforeReferences = Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References);
                Term candidate = (Term)Call(
                    roots,
                    ConsMethod,
                    0,
                    new BitString(new byte[BackingBytes]),
                    Nil.Value
                )!;
                Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References) == beforeReferences + 1);
                // Exact finite failure boundary: actual candidate already exists;
                // close the real504 store before its private commit step.
                await ((IAsyncDisposable)words).DisposeAsync();
                bool rejected = false;
                try
                {
                    Call(
                        local,
                        CommitY,
                        0,
                        candidate
                    );
                }
                catch (ObjectDisposedException)
                {
                    rejected = true;
                }
                Check(rejected);
                Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References) == beforeReferences);
                int current = (int)Call(roots, CurrentMethod, 0)!;
                Check(ReferenceEquals(Call(frame, LinearConstructionNames.Read, current), old));
                int pending = (int)Call(roots, CandidateMethod, 0)!;
                bool cleared = false;
                try
                {
                    _ = Call(frame, LinearConstructionNames.Read, pending);
                }
                catch (KeyNotFoundException)
                {
                    cleared = true;
                }
                Check(cleared);
                Call(heap, LinearConstructionNames.Collect);
                Check(Number(Property(heap, BeamOwnedRootsNames.Snapshot), BeamOwnedRootsNames.Words) == beforeWords);
                Call(state, BeamOwnedRootsNames.Deallocate, 1);
                Call(heap, LinearConstructionNames.Collect);
                Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References) == 0);
            }
            finally
            {
                ((IDisposable)state).Dispose();
                await ((IAsyncDisposable)words).DisposeAsync();
            }

            return true;
        });
    }

    internal static async Task StaleCandidateRejected()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.Invoke(context =>
        {
            using var state = (IDisposable)Construct(BeamOwnedRootsNames.StateType, null, context);
            object destination = Construct(
                BeamOwnedRootsNames.OperandType,
                BeamOwnedRootsNames.X,
                new BigInteger(0),
                null
            );
            Call(
                state,
                BeamOwnedRootsNames.CreateCons,
                destination,
                Term.I(7),
                Nil.Value
            );
            Term current = (Term)Call(state, BeamOwnedRootsNames.Read, 0)!;
            bool rejected = false;
            try
            {
                Call(
                    state,
                    CommitX,
                    0,
                    current
                );
            }
            catch (KeyNotFoundException)
            {
                rejected = true;
            }
            Check(rejected && ReferenceEquals(Call(state, BeamOwnedRootsNames.Read, 0), current));
            object roots = Field(state, RootField);
            _ = Call(
                roots,
                ConsMethod,
                0,
                Term.I(8),
                Nil.Value
            );
            rejected = false;
            try
            {
                Call(
                    state,
                    CommitX,
                    0,
                    Term.List(Term.I(8))
                );
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }
            Check(rejected && ReferenceEquals(Call(state, BeamOwnedRootsNames.Read, 0), current));
            Call(Property(context, LinearConstructionNames.Heap), LinearConstructionNames.Collect);
            Check(((Integer)((Cons)current).Head).Value == 7);
            Call(state, BeamOwnedRootsNames.Clear, Array.Empty<int>());
            Call(Property(context, LinearConstructionNames.Heap), LinearConstructionNames.Collect);

            return true;
        });
    }

    private static object Construct(string name, params object?[] arguments)
        => Activator.CreateInstance(
            typeof(ProcessRuntime).Assembly.GetType(name, true)!,
            Members,
            null,
            arguments,
            null
        )!;

    private static object? Call(object owner, string name, params object?[] arguments)
    {
        MethodInfo method = owner.GetType().GetMethods(Members).Single(candidate => candidate.Name == name
            && candidate.GetParameters().Length == arguments.Length
            && candidate.GetParameters().Select((parameter, index) => arguments[index] is null || parameter.ParameterType.IsInstanceOfType(arguments[index])).All(match => match));
        try
        {
            return method.Invoke(owner, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
    }

    private static object Property(object owner, string name) => owner.GetType().GetProperty(name, Members)!.GetValue(owner)!;

    private static object Field(object owner, string name) => owner.GetType().GetField(name, Members)!.GetValue(owner)!;

    private static long Number(object owner, string name) => (long)Property(owner, name);

    private static void Check(bool condition)
    {
        if (!condition) throw new InvalidOperationException(Failure);
    }
}
