using System.Reflection;
using System.Text;
using Erlang.Compiler;
using Erlang.Differential;
using static Erlang.Tests.QueueCustodyNames;

namespace Erlang.Tests;

internal static class QueueCustodyChecks
{
    private static byte[] Read(string name)
    {
        using var source = typeof(QueueCustodyChecks).Assembly.GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        source.CopyTo(bytes);

        return bytes.ToArray();
    }

    internal static async Task Sharing()
    {
        string source = Encoding.UTF8.GetString(Read(Source));
        using var generated = GeneratedModuleCompiler.Compile(source);
        await RunCaller(registry => new Parser(source).ParseModule().Register(registry));
        await RunCaller(registry => generated.Definition.Register(registry));
        await RunCaller(registry =>
        {
            var prepared = registry.PrepareBeam(Read(Image), new BeamDependencySelection([QueueCustodyNames.Erlang, Queue, Debug]));
            Require(registry.PublishPreparedBeam([prepared]).Status == BeamPublicationStatus.Published);
        });
    }

    private static async Task RunCaller(Action<ModuleRegistry> load)
    {
        await using var runtime = new ProcessRuntime();
        await DebugSameHostAccess.Initialize(runtime);
        load(runtime.Modules);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var outcome = await actor.InvokeAsync(async context => await runtime.Modules.Call(context, QueueCustodyNames.Module, Function));
        Term expected = Term.Tuple(Enumerable.Repeat<Term>(Term.A(ErlangBooleanAtoms.True), 6).ToArray());
        Require(outcome.Equals(expected));
        KnownHostGraphChecks.RequireDetached(outcome);
    }

    internal static async Task Discovery()
    {
        await using var vm = OwnedGuestRuntimeFactory.Create();
        await using var foreign = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await actor.Invoke(context =>
        {
            var heap = Get(context, Heap);
            var local = Get(vm, KnownNodes);
            var other = Get(foreign, KnownNodes);
            Term list;
            Term tuple;

            bool CanSkipGraph(Term term, object nodes)
                => (bool)Call(
                    heap,
                    CanSkip,
                    term,
                    Get(term, Storage),
                    nodes
                )!;

            using (var frame = (IDisposable)Call(heap, Enter)!)
            {
                object Slot() => Call(frame, Reserve)!;

                Term Cell(Term head, Term tail) => (Term)Call(
                    frame,
                    CreateCons,
                    Slot(),
                    head,
                    tail
                )!;
                list = Cell(Term.I(1), Nil.Value);
                tuple = (Term)Call(
                    frame,
                    CreateTuple,
                    Slot(),
                    new Term[] { list, list }
                )!;
                Require(CanSkipGraph(list, local) && CanSkipGraph(tuple, local));
                Require(!CanSkipGraph(list, other) && !CanSkipGraph(tuple, other));
                Require(!CanSkipGraph(Cell(Term.A(AtomName), tuple), local));
                Require(!CanSkipGraph(Cell(context.Self, list), local));
                Require(!CanSkipGraph(Cell(list, Cell(Term.A(AtomName), Nil.Value)), local));
                Call(heap, Collect);
                Require(CanSkipGraph(tuple, local));
            }
            Call(heap, Collect);
            foreach (Term stale in new[] { list, tuple })
            {
                try
                {
                    Call(vm, Observe, stale);
                    throw new InvalidOperationException(Failure);
                }
                catch (TargetInvocationException error) when (error.InnerException is ObjectDisposedException)
                {
                    // The local graph must still pass identity and liveness checks.
                }
            }

            return true;
        });
    }

    private static object Get(object owner, string name)
        => owner.GetType().GetProperty(name, Members)!.GetValue(owner)!;

    private static object? Call(object owner, string name, params object[] arguments)
        => owner.GetType().GetMethod(name, Members)!.Invoke(owner, arguments);

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidOperationException(Failure);
    }
}
