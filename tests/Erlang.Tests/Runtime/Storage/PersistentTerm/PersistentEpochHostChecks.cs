using System.Runtime.CompilerServices;

namespace Erlang.Tests;

internal static class PersistentEpochHostChecks
{
    internal static Task PidKey() => Check(PersistentEpochHostNames.Pid);

    internal static Task PortKey() => Check(PersistentEpochHostNames.Port);

    internal static Task ReferenceKey() => Check(PersistentEpochHostNames.Reference);

    private static async Task Check(string kind)
    {
        await using var runtime = new ProcessRuntime(1);
        object store = PersistentArenaHostAccess.Create(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        string node = Node(kind);
        object? held = null;
        try
        {
            var staged = await Stage(actor, store, kind);
            _ = await actor.Invoke(_ => true);
            GuestStoredFunctionAccess.Collected(staged.Wrapper);
            RequireEpoch(runtime, node, true);
            WeakReference<object> fresh = await CheckFresh(
                actor,
                store,
                kind,
                staged.Hash
            );
            _ = await actor.Invoke(_ => true);
            GuestStoredFunctionAccess.Collected(fresh);
            held = PersistentArenaHostAccess.Snapshot(store);
            PersistentArenaHostAccess.Require(await Erase(actor, store, kind));
            _ = await actor.Invoke(_ => true);
            IdentifierLifetimeHostAccess.Collect();
            RequireEpoch(runtime, node, true);
            PersistentArenaHostAccess.Dispose(held);
            held = null;
            IdentifierLifetimeHostAccess.Collect();
            RequireEpoch(runtime, node, false);
        }
        finally
        {
            try
            {
                if (held is not null) PersistentArenaHostAccess.Dispose(held);
            }
            finally
            {
                await PersistentArenaHostAccess.Reclaim(store);
            }
        }
        PersistentArenaHostAccess.Empty(store);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<(WeakReference<object> Wrapper, ulong Hash)> Stage(RuntimeNodeFoundationHostActor actor, object store, string kind)
        => actor.InvokeAsync(async context =>
        {
            Term key = Key(kind);
            await PersistentArenaHostAccess.Put(
                store,
                context,
                key,
                Term.I(PersistentEpochHostNames.Value)
            );
            ulong hash = (ulong)PersistentArenaHostAccess.Call(store, PersistentArenaHostNames.Hash, key)!;

            return (new WeakReference<object>(key), hash);
        });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<WeakReference<object>> CheckFresh(
        RuntimeNodeFoundationHostActor actor,
        object store,
        string kind,
        ulong hash
    )
        => actor.Invoke(context =>
        {
            Term key = Key(kind);
            // A map-hash scope sweeps unretained epochs before looking this up.
            PersistentArenaHostAccess.Require((ulong)PersistentArenaHostAccess.Call(store, PersistentArenaHostNames.Hash, key)! == hash);
            PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Get(store, context, key).Equals(Term.I(PersistentEpochHostNames.Value)));

            return new WeakReference<object>(key);
        });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<bool> Erase(RuntimeNodeFoundationHostActor actor, object store, string kind)
        => actor.InvokeAsync(context => PersistentArenaHostAccess.Erase(store, context, Key(kind)));

    private static Term Key(string kind) => kind switch
    {
        PersistentEpochHostNames.Pid => new Pid(Node(kind), 29, PersistentEpochHostNames.Creation),
        PersistentEpochHostNames.Port => new PortTerm(Node(kind), 31, PersistentEpochHostNames.Creation),
        _ => new ReferenceTerm(Node(kind), new uint[] { 1, 4, 16 }, PersistentEpochHostNames.Creation)
    };

    private static string Node(string kind) => kind switch
    {
        PersistentEpochHostNames.Pid => PersistentEpochHostNames.PidNode,
        PersistentEpochHostNames.Port => PersistentEpochHostNames.PortNode,
        _ => PersistentEpochHostNames.ReferenceNode
    };

    private static void RequireEpoch(ProcessRuntime runtime, string node, bool expected)
    {
        object known = IdentifierLifetimeHostAccess.Known(runtime);
        bool retained = (bool)PersistentArenaHostAccess.Call(
            known,
            PersistentEpochHostNames.HasEpoch,
            node,
            PersistentEpochHostNames.Creation
        )!;
        string[] snapshot = ((IReadOnlyList<string>)PersistentArenaHostAccess.Call(known, PersistentEpochHostNames.Snapshot)!).ToArray();
        PersistentArenaHostAccess.Require(retained == expected && snapshot.Contains(node, StringComparer.Ordinal) == expected);
    }

    internal static async Task CreationReuse()
    {
        await using var fixture = await IdentifierLifetimeHostFixture.Create();
        object store = PersistentArenaHostAccess.Create(fixture.Runtime);
        try
        {
            WeakReference<object> original = await StageCreation(fixture, store);
            _ = await fixture.Reader.Invoke(_ => true);
            GuestStoredFunctionAccess.Collected(original);
            await fixture.StopKernel();
            // Actual controller adoption and stop select the retained noname DistEntry.
            PersistentArenaHostAccess.Require((await fixture.ReadCreation()).Equals(new Integer(IdentifierLifetimeHostNames.RemoteCreation)));
        }
        finally
        {
            await PersistentArenaHostAccess.Reclaim(store);
        }
        PersistentArenaHostAccess.Empty(store);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference<object>> StageCreation(IdentifierLifetimeHostFixture fixture, object store)
    {
        Term value = await fixture.AdoptAndImport(IdentifierLifetimeHostNames.Pid);
        await fixture.Reader.InvokeAsync(async context =>
        {
            await PersistentArenaHostAccess.Put(
                store,
                context,
                Term.A(PersistentArenaHostNames.Key),
                value
            );

            return true;
        });

        return new(value);
    }
}
