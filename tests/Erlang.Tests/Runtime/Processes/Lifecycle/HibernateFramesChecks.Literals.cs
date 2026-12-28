using System.Collections;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Erlang.Term;
using static Erlang.Tests.HibernateFramesNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Instruction = Erlang.Tests.InPlaceHibernateNames;
using Literal = Erlang.Tests.HibernateLiteralNames;
using Purger = Erlang.Tests.CodePurgerHostNames;

namespace Erlang.Tests;

internal static partial class HibernateFramesChecks
{
    private static PreparedBeamImage PrepareLiteralImage(ProcessRuntime runtime)
    {
        var dependencies = new BeamDependencySelection([Guard.ErlangModule, Guard.ListsModule, Collector.Module, Module]);

        return runtime.Modules.PrepareBeam(Resource(Image, ImageDigest), dependencies);
    }

    private static (object Domain, FunctionTerm Function, object Entry) InspectLiteralImage(PreparedBeamImage image)
    {
        var domain = Property(image, Literal.Domain);
        var functions = (IDictionary)Field(domain, Literal.Table)!;
        var function = functions.Values.Cast<FunctionTerm>().Single();
        Equal(A(Literal.Resumed), function.LocalIdentity!.Name!);
        Require(function.Arity == 1 && function.Environment.Count == 0);
        var storage = Property(function, Literal.Storage);
        Require((int)Property(storage, Literal.Header) == 1);
        Require((int)Property(storage, Literal.Payload) == 1);
        Require((int)Property(storage, Literal.Words) == 2);
        var heap = Field(domain, Literal.Heap)!;
        var entries = (IDictionary)Field(heap, Literal.Entry)!;
        var entry = entries[Property(storage, Literal.Identity)]!;
        Require((bool)Property(entry, Literal.Published));
        Require(ReferenceEquals(function, Call(entry, Literal.Resolve)));
        Require(((GCHandle)Field(entry, Literal.Handle)!).IsAllocated);
        Require((nint)Field(entry, Literal.Address)! != 0);

        return (domain, function, entry);
    }

    private static void RequireLiteralRetired(object domain, FunctionTerm function, object entry)
    {
        Require(((Task)Property(domain, Literal.Retirement)).IsCompletedSuccessfully);
        Require(Field(domain, Literal.Table) is null && Field(domain, Literal.Image) is null);
        Require(!((GCHandle)Field(entry, Literal.Handle)!).IsAllocated);
        Require((nint)Field(entry, Literal.Address)! == 0);
        Require(((IDictionary)Field(Field(domain, Literal.Heap)!, Literal.Entry)!).Count == 0);
        try
        {
            _ = function.Arity;
            throw new InvalidOperationException(Literal.Lifetime);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // A rejected duplicate preparation registers no code holder. Even a raw
    // CLR observer of its fun cannot preserve the dispatch handle or arena.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Image, WeakReference Function) RejectedLiteralImage(ProcessRuntime runtime)
    {
        using var other = PrepareLiteralImage(runtime);
        var image = PrepareLiteralImage(runtime);
        var (domain, function, entry) = InspectLiteralImage(image);
        try
        {
            Require(runtime.Modules.PublishPreparedBeam(other, image).Status == BeamPublicationStatus.Duplicated);
            Require(!image.IsConsumed && !other.IsConsumed);
        }
        finally
        {
            image.DisposeAsync().AsTask().WaitAsync(Deadline).GetAwaiter().GetResult();
        }
        RequireLiteralRetired(domain, function, entry);

        return (new WeakReference(image), new WeakReference(function));
    }

    internal static async Task LiteralPreparation()
    {
        await using var runtime = await Create();
        var (image, function) = RejectedLiteralImage(runtime);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (!image.IsAlive && !function.IsAlive) return;
            await Task.Delay(10);
        }
        Require(!image.IsAlive && !function.IsAlive);
    }

    private static void RejectBareReference(ProcessContext parent, FunctionTerm function)
    {
        var heap = Property(parent, Collector.Heap);
        using var frame = (IDisposable)Call(heap, Literal.Enter)!;
        try
        {
            using var unauthorized = (IDisposable)Call(
                heap,
                Budget.Borrow,
                frame,
                function
            )!;
            throw new InvalidOperationException(Literal.Lifetime);
        }
        catch (InvalidOperationException denied) when (denied.Message == Literal.Foreign)
        {
        }
    }

    private static void RequireSleepingLiteral(ProcessContext child, FunctionTerm function)
    {
        var heap = Property(child, Collector.Heap);
        lock (Property(heap, Collector.HeapGate))
        {
            Require((int)Property(Buffer(heap), Budget.Length) == 11);
            var roots = LiveFrames(heap).SelectMany(frame =>
                ((IEnumerable)Property(frame, CollectionRoots)).OfType<Cons>());
            Require(roots.Any(list => ReferenceEquals(list.Head, function)));
        }
    }

    internal static async Task LiteralPurge()
    {
        await using var fixture = await CodePurgerFixture.Create(true);
        var runtime = fixture.Runtime;
        await using var image = PrepareLiteralImage(runtime);
        var (domain, function, entry) = InspectLiteralImage(image);
        Require(runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
        await using var replacement = PrepareLiteralImage(runtime);
        var next = InspectLiteralImage(replacement);
        Require(!ReferenceEquals(next.Function, function));
        Require(next.Function.Equals(function));
        await fixture.Actor.InvokeAsync(async parent =>
        {
            var handle = (TupleTerm)await runtime.Modules.Call(
                parent,
                Module,
                ResumeApplyNames.Start,
                I(15000)
            );
            var pid = (Pid)handle.Items[0];
            Equal(A(Arena.Ready), await Receive(parent));
            var child = Child(runtime, pid);
            await Until(() => (bool)Field(child, ResumeApplyNames.Transfer)! && (bool)Field(child, Instruction.Waiting)!);
            RequireSleepingLiteral(child, function);
            Require(runtime.Modules.PublishPreparedBeam(replacement).Status == BeamPublicationStatus.Published);
            Require(runtime.Modules.HasOldCode(Module));
            Require(!runtime.Modules.IsExecutingOldCode(child, Module));
            Equal(A(Purger.True), await runtime.Modules.Call(
                parent,
                Purger.Module,
                Purger.SoftPurge,
                A(Module)
            ));
            Require(!runtime.Modules.HasOldCode(Module));
            var retirement = (Task)Property(domain, Literal.Retirement);
            Require(!retirement.IsCompleted && !(bool)Field(domain, Literal.CodeOwner)!);
            RejectBareReference(parent, function);
            RequireSleepingLiteral(child, function);

            // The real child owns the passive fun. Keep one concurrent
            // immutable read across its last release and the DOWN signal.
            var block = Property(function, Literal.Storage);
            using ((IDisposable)Call(domain, Literal.Read, block)!)
            {
                runtime.Send(pid, A(Arena.Wake));
                Equal(Tuple(A(Arena.HeapSize), I(17731)), await Receive(parent));
                Equal(Tuple(
                    A(Purger.Down),
                    handle.Items[1],
                    A(Guard.Process),
                    pid,
                    A(Guard.Normal)
                ), await Receive(parent));
                await Until(() =>
                {
                    lock (Field(domain, Literal.Gate)!) return (bool)Field(domain, Literal.Retiring)!;
                });
                Require(!retirement.IsCompleted);
                Require(ReferenceEquals(Call(entry, Literal.Resolve), function));
                try
                {
                    using var late = (IDisposable)Call(domain, Literal.Read, block)!;
                    throw new InvalidOperationException(Literal.Lifetime);
                }
                catch (ObjectDisposedException)
                {
                }
            }
            await retirement.WaitAsync(Deadline);
            RequireLiteralRetired(domain, function, entry);
            Require(ReferenceEquals(next.Function, Call(next.Entry, Literal.Resolve)));

            return true;
        });
    }
}
