using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using static Erlang.Tests.BeamListCurrentRootNames;

namespace Erlang.Tests;

internal static class BeamListCurrentRootChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    internal static async Task Matrix()
    {
        var failures = new List<string>();
        foreach (bool native in new[] { false, true })
            foreach (bool sourceY in new[] { false, true })
                foreach (int alias in new[] { 0, 1, 2 })
                    await WithState(
                        native,
                        async (
                            context,
                            state,
                            registry,
                            heap
                        ) =>
                    {
                        object source = Operand(sourceY, 0);
                        object first = alias == 1 ? source : Operand(true, 1);
                        object second = alias == 2 ? source : Operand(true, 2);
                        Seed(state, sourceY);
                        var cell = (Cons)Read(state, sourceY, 0);
                        Term head = cell.Head, tail = cell.Tail;
                        object before = Property(registry, LinearConstructionNames.Traversal);
                        Call(
                            state,
                            Pair,
                            Opcode,
                            source,
                            first,
                            second,
                            cell
                        );
                        object after = Property(registry, LinearConstructionNames.Traversal);
                        long retains = Number(after, LinearConstructionNames.Retains) - Number(before, LinearConstructionNames.Retains);
                        long visits = Number(after, LinearConstructionNames.Visits) - Number(before, LinearConstructionNames.Visits);
                        string line = string.Format(
                            CultureInfo.InvariantCulture,
                            Observation,
                            native,
                            sourceY,
                            alias,
                            retains,
                            visits
                        );
                        Console.WriteLine(line);
                        if (retains != (alias == 1 ? FallbackRetains : OrdinaryRetains) || visits <= 0)
                            failures.Add(line);
                        Check(ReferenceEquals(ReadOperand(state, first), head));
                        Check(ReferenceEquals(ReadOperand(state, second), tail));
                        Call(heap, LinearConstructionNames.Collect);
                        Check(((BitString)((TupleTerm)head).Items[0]).ToArray().Length == BackingBytes);
                        Check(((BitString)((TupleTerm)((Cons)tail).Head).Items[0]).ToArray().Length == BackingBytes);
                        await Task.CompletedTask;
                    }
                    );
        if (failures.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
    }

    internal static async Task Custody()
    {
        await PutListCustody537();
        foreach (bool sourceY in new[] { false, true })
            await WithState(
                false,
                async (
                    context,
                    state,
                    registry,
                    heap
                ) =>
            {
                Seed(state, sourceY);
                object source = Operand(sourceY, 0), first = Operand(true, 1), second = Operand(true, 2);
                var cell = (Cons)Read(state, sourceY, 0);
                Term head = cell.Head, tail = cell.Tail;
                Check((bool)Call(
                    state,
                    Proof,
                    source,
                    first,
                    cell
                )!);
                // Exact current register remains published throughout this
                // source-preserving interleaving; force real heap collection.
                Call(
                    state,
                    BeamOwnedRootsNames.Write,
                    first,
                    head
                );
                Call(heap, LinearConstructionNames.Collect);
                Check(ReferenceEquals(cell.Tail, tail));
                Call(
                    state,
                    BeamOwnedRootsNames.Write,
                    second,
                    tail
                );
                Call(heap, LinearConstructionNames.Collect);
                Check(((BitString)((TupleTerm)head).Items[0]).ToArray().Length == BackingBytes);
                Check(!(bool)Call(
                    state,
                    Proof,
                    source,
                    source,
                    cell
                )!);
                Check(!(bool)Call(
                    state,
                    Proof,
                    source,
                    first,
                    new Cons(cell.Head, cell.Tail)
                )!);
                object typedSame = Construct(
                    BeamOwnedRootsNames.OperandType,
                    sourceY ? Y : BeamOwnedRootsNames.X,
                    BigInteger.Zero,
                    1
                );
                Check(!(bool)Call(
                    state,
                    Proof,
                    source,
                    typedSame,
                    cell
                )!);
                using (var plain = (IDisposable)Construct(BeamOwnedRootsNames.StateType, null, null))
                    Check(!(bool)Call(
                        plain,
                        Proof,
                        Operand(false, 0),
                        first,
                        cell
                    )!);
                // Head alias keeps the old fallback, including its actual
                // temporary root across first-write/collection/second-write.
                using (var held = (IDisposable)Call(state, Protect, (object)new Term[] { cell })!)
                {
                    Call(
                        state,
                        BeamOwnedRootsNames.Write,
                        source,
                        head
                    );
                    Call(heap, LinearConstructionNames.Collect);
                    Check(ReferenceEquals(cell.Tail, tail));
                    Call(
                        state,
                        BeamOwnedRootsNames.Write,
                        second,
                        tail
                    );
                }
                await Task.CompletedTask;
            }
            );
    }

    internal static async Task ClosedYStore()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            object words = Construct(BeamOwnedRootsNames.WordType, Property(context, BeamOwnedRootsNames.NativeArena));
            object state = Construct(BeamOwnedRootsNames.StateType, words, context);
            try
            {
                Call(state, BeamOwnedRootsNames.Allocate, 3);
                Seed(state, false);
                var cell = (Cons)Read(state, false, 0);
                object source = Operand(false, 0);
                object heap = Property(context, LinearConstructionNames.Heap);
                await ((IAsyncDisposable)words).DisposeAsync();
                bool refused = false;
                try
                {
                    // Head(X1) can publish; tail(Y2) hits the genuinely closed
                    // physical store. Source(X0) must remain rooted on failure.
                    Call(
                        state,
                        Pair,
                        Opcode,
                        source,
                        Operand(false, 1),
                        Operand(true, 2),
                        cell
                    );
                }
                catch (ObjectDisposedException)
                {
                    refused = true;
                }
                Check(refused);
                Call(heap, LinearConstructionNames.Collect);
                Check(ReferenceEquals(Read(state, false, 0), cell));
                Check(((BitString)((TupleTerm)cell.Head).Items[0]).ToArray().Length == BackingBytes);
            }
            finally
            {
                ((IDisposable)state).Dispose();
                await ((IAsyncDisposable)words).DisposeAsync();
            }

            return true;
        });
    }

    private static async Task PutListCustody537()
    {
        foreach (bool native in new[] { false, true })
            foreach (bool headY in new[] { false, true })
                foreach (bool tailY in new[] { false, true })
                    foreach (int alias in new[] { 0, 1, 2 })
                        await WithState(
                            native,
                            async (
                                context,
                                state,
                                registry,
                                heap
                            ) =>
                        {
                            object headSource = Operand(headY, 0), tailSource = Operand(tailY, 1);
                            Call(
                                state,
                                headY ? BeamOwnedRootsNames.WriteY : BeamOwnedRootsNames.Write,
                                0,
                                Term.Tuple(new BitString(new byte[BackingBytes]))
                            );
                            Call(
                                state,
                                tailY ? BeamOwnedRootsNames.WriteY : BeamOwnedRootsNames.Write,
                                1,
                                Term.List(Term.Tuple(new BitString(new byte[BackingBytes])))
                            );
                            Term head = ReadOperand(state, headSource), tail = ReadOperand(state, tailSource);
                            Check((bool)Call(
                                state,
                                HoldsPublishedInput,
                                headSource,
                                head
                            )!);
                            Check((bool)Call(
                                state,
                                HoldsPublishedInput,
                                tailSource,
                                tail
                            )!);
                            Check(!(bool)Call(
                                state,
                                HoldsPublishedInput,
                                headSource,
                                tail
                            )!);
                            Check(!(bool)Call(
                                state,
                                HoldsPublishedInput,
                                Operand(false, 2),
                                Nil.Value
                            )!);
                            object destination = alias == 1 ? headSource : alias == 2 ? tailSource : Operand(false, 2);
                            object before = Property(registry, LinearConstructionNames.Traversal);
                            Call(
                                state,
                                WriteConsFromOperands,
                                destination,
                                headSource,
                                tailSource,
                                head,
                                tail
                            );
                            object after = Property(registry, LinearConstructionNames.Traversal);
                            Check(Number(after, LinearConstructionNames.Retains)
                                - Number(before, LinearConstructionNames.Retains) == 1);
                            var result = (Cons)ReadOperand(state, destination);
                            Check(ReferenceEquals(result.Head, head) && ReferenceEquals(result.Tail, tail));
                            Call(heap, LinearConstructionNames.Collect);
                            Check(((BitString)((TupleTerm)result.Head).Items[0]).ToArray().Length == BackingBytes);
                            Check(((BitString)((TupleTerm)((Cons)result.Tail).Head).Items[0]).ToArray().Length == BackingBytes);
                            await Task.CompletedTask;
                        }
                        );
    }

    private static async Task WithState(bool native, Func<ProcessContext, object, object, object, Task> body)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            object? words = native ? Construct(BeamOwnedRootsNames.WordType, Property(context, BeamOwnedRootsNames.NativeArena)) : null;
            object state = Construct(BeamOwnedRootsNames.StateType, words, context);
            object registry = Property(runtime, LinearConstructionNames.Registry), heap = Property(context, LinearConstructionNames.Heap);
            try
            {
                Call(state, BeamOwnedRootsNames.Allocate, 3);
                await body(
                    context,
                    state,
                    registry,
                    heap
                );
            }
            finally
            {
                ((IDisposable)state).Dispose();
                if (words is not null)
                    await ((IAsyncDisposable)words).DisposeAsync();
            }
            Call(heap, LinearConstructionNames.Collect);
            Check(Number(Property(registry, LinearConstructionNames.Traversal), LinearConstructionNames.References) == 0);

            return true;
        });
    }

    private static void Seed(object state, bool y)
    {
        var binary = new BitString(new byte[BackingBytes]);
        Term cell = Term.List(Term.Tuple(binary), Term.Tuple(binary));
        Call(
            state,
            y ? BeamOwnedRootsNames.WriteY : BeamOwnedRootsNames.Write,
            0,
            cell
        );
    }

    private static object Operand(bool y, int index)
        => Construct(
            BeamOwnedRootsNames.OperandType,
            y ? Y : BeamOwnedRootsNames.X,
            new BigInteger(index),
            null
        );

    private static Term Read(object state, bool y, int index)
        => (Term)Call(state, y ? BeamOwnedRootsNames.ReadY : BeamOwnedRootsNames.Read, index)!;

    private static Term ReadOperand(object state, object operand)
        => Read(state, (string)Property(operand, Kind) == Y, (int)(BigInteger)Property(operand, Value));

    private static object Construct(string name, params object?[] arguments)
        => Activator.CreateInstance(
            Erlang.Tests.BeamTestTypes.Resolve(name),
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

    private static long Number(object owner, string name) => (long)Property(owner, name);

    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }
}
