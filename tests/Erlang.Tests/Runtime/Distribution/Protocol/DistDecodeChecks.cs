using System.Collections;
using System.Reflection;
namespace Erlang.Tests;

internal static class DistDecodeChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(DistDecodeTestNames.Failure);
    }

    private static Task<Term> Decode(RuntimeNodeFoundationHostActor actor, TupleTerm cache, byte[] bytes)
        => actor.InvokeAsync(context => context.Runtime.Modules.Call(
            context,
            DistDecodeTestNames.Module,
            DistDecodeTestNames.Function,
            cache,
            new BitString(bytes)
        ).AsTask());

    private static async Task Bad(Func<Task> action)
    {
        bool caught = false;
        try
        {
            await action();
        }
        catch (ErlangException error)
        {
            caught = error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
        }
        Require(caught);
    }

    internal static async Task Cache()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDistDecode423.Register(runtime, registry));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(runtime);
        TupleTerm first = Term.Tuple(Term.A(DistDecodeTestNames.First)), second = Term.Tuple(Term.A(DistDecodeTestNames.Second));
        Require((await Decode(actor, first, DistDecodeBytes.CacheZero)).Equals(first.Items[0]));
        Require((await Decode(actor, second, DistDecodeBytes.CacheZero)).Equals(second.Items[0]));
        for (int index = 0; index < 16; index++)
        {
            Term[] pair = await Task.WhenAll(Decode(actor, first, DistDecodeBytes.CacheZero), Decode(other, second, DistDecodeBytes.CacheZero));
            Require(pair[0].Equals(first.Items[0]) && pair[1].Equals(second.Items[0]));
        }
        TupleTerm boundary = Term.Tuple(Enumerable.Repeat<Term>(Term.A(DistDecodeTestNames.Last), 255).ToArray());
        Require((await Decode(actor, boundary, DistDecodeBytes.CacheLast)).Equals(Term.A(DistDecodeTestNames.Last)));
        await Bad(async () =>
 {
     await Decode(actor, boundary, DistDecodeBytes.CacheTooFar);
 });
        await Bad(() =>
 {
     ExternalTermFormat.Decode(DistDecodeBytes.CacheZero);

     return Task.CompletedTask;
 });
        await Bad(() =>
 {
     runtime.ImportExternalTerm(DistDecodeBytes.CacheZero);

     return Task.CompletedTask;
 });
        await Bad(async () =>
 {
     await actor.InvokeAsync(context => runtime.Modules.Call(
         context,
         DistDecodeTestNames.Runtime,
         DistDecodeTestNames.Decode,
         new BitString(DistDecodeBytes.CacheZero)
     ).AsTask());
 });
    }

    internal static async Task Epoch()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDistDecode423.Register(runtime, registry));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        TupleTerm cache = Term.Tuple(Term.A(DistDecodeTestNames.Remote));
        int before = IdentifierLifetimeHostAccess.IdentityCount(runtime);
        await Bad(async () =>
 {
     await Decode(actor, cache, DistDecodeBytes.InvalidNode);
 });
        Require(IdentifierLifetimeHostAccess.IdentityCount(runtime) == before);
        Term pid = await Decode(actor, cache, DistDecodeBytes.Pid);
        Term port = await Decode(actor, cache, DistDecodeBytes.Port);
        Term reference = await Decode(actor, cache, DistDecodeBytes.Reference);
        object? identity = IdentifierLifetimeHostAccess.Observed(runtime, pid);
        Require(IdentifierLifetimeHostAccess.IsIdentity(identity)
            && ReferenceEquals(identity, IdentifierLifetimeHostAccess.Observed(runtime, port))
            && ReferenceEquals(identity, IdentifierLifetimeHostAccess.Observed(runtime, reference)));
        object known = IdentifierLifetimeHostAccess.Known(runtime);
        Require((bool)known.GetType().GetMethod(DistDecodeTestNames.KnownEpoch, IdentifierLifetimeHostNames.InstanceFlags)!.Invoke(known, [DistDecodeTestNames.Remote, (uint)7])!);
        IdentifierLifetimeHostAccess.Collect();
        Require(ReferenceEquals(identity, IdentifierLifetimeHostAccess.Observed(runtime, pid)));
        GC.KeepAlive(port);
        GC.KeepAlive(reference);
        GC.KeepAlive(pid);
    }

    internal static async Task Local()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDistDecode423.Register(runtime, registry));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Require(await Decode(actor, Term.Tuple(), DistDecodeBytes.StaticNormalFun) is FunctionTerm { Arity: 1 });
        await Bad(async () =>
 {
     await Decode(actor, Term.Tuple(), DistDecodeBytes.StaticLocalFun);
 });
        await actor.InvokeAsync(async context =>
        {
            Term reference = await runtime.Modules.Call(context, DistDecodeTestNames.Runtime, DistDecodeTestNames.MakeReference);
            Term original = Term.Tuple(context.Self, reference);
            BitString binary = (BitString)await runtime.Modules.Call(
                context,
                DistDecodeTestNames.Runtime,
                DistDecodeTestNames.Encode,
                original,
                Term.List(Term.A(DistDecodeTestNames.Local))
            );
            Term decoded = await runtime.Modules.Call(
                context,
                DistDecodeTestNames.Module,
                DistDecodeTestNames.Function,
                Term.Tuple(),
                binary
            );
            Require(decoded.Equals(original));
            Term repeated = await runtime.Modules.Call(
                context,
                DistDecodeTestNames.Module,
                DistDecodeTestNames.Function,
                Term.Tuple(),
                new BitString(binary.ToArray().Concat(DistDecodeBytes.Trailing).ToArray())
            );
            Require(repeated.Equals(original));

            return true;
        });
    }

    internal static async Task RawAtom()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDistDecode423.Register(runtime, registry));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        using var atomScope = runtime.EnterAtomScope();
        int anchor = AtomNameRegistry.IndexOf(DistDecodeTestNames.RawAtomAnchor);
        Require(anchor <= ushort.MaxValue);
        foreach (bool wide in new[] { false, true })
        {
            byte[] wire = DistDecodeBytes.InternalAtom(anchor, wide);
            Require((await Decode(actor, Term.Tuple(), wire)).Equals(Term.A(DistDecodeTestNames.RawAtomAnchor)));
            await Bad(() =>
 {
     ExternalTermFormat.Decode(wire);

     return Task.CompletedTask;
 });
            await Bad(() =>
 {
     runtime.ImportExternalTerm(wire);

     return Task.CompletedTask;
 });
        }
        await Bad(async () =>
 {
     await Decode(actor, Term.Tuple(), DistDecodeBytes.InternalAtom(DistDecodeBytes.UnknownInternalAtomIndex, true));
 });
        await Task.WhenAll(Enumerable.Range(0, 32).Select(index => Task.Run(async () =>
        {
            string name = DistDecodeTestNames.RawAtomPrefix + index;
            Term atom = Term.A(name);
            int assigned = AtomNameRegistry.IndexOf(name);
            Require((await Decode(actor, Term.Tuple(), DistDecodeBytes.InternalAtom(assigned, true))).Equals(atom));
        })));
    }

    internal static async Task Owner()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry =>
 {
     RuntimeBootstrapDistDecode423.Register(runtime, registry);
     RuntimeBootstrapDistDecode423.Register(runtime, registry);
 });
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        ProcessContext context = await actor.Ready, alien = await other.Ready;
        var functions = (IDictionary)typeof(ModuleRegistry).GetField(DistDecodeTestNames.Functions, IdentifierLifetimeHostNames.InstanceFlags)!.GetValue(runtime.Modules)!;
        var body = (ErlangFunction)functions[(DistDecodeTestNames.Module, DistDecodeTestNames.Function, 2)]!;
        var nativeEntry = typeof(ModuleRegistry).GetMethod(
            DistDecodeTestNames.NativeEntry,
            BindingFlags.NonPublic | BindingFlags.Instance,
            [typeof(string), typeof(string), typeof(int)]
        )!.CreateDelegate<Func<string, string, int, bool>>(runtime.Modules);
        Require(nativeEntry(DistDecodeTestNames.Module, DistDecodeTestNames.Function, 2));
        bool refused = false;
        try
        {
            await body(alien, [Term.Tuple(), new BitString(DistDecodeBytes.CacheZero)]);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Require(refused);
        Require(await actor.InvokeAsync(async current =>
        {
            DirtyNativeAccess.Cancel(current);
            try
            {
                await body(current, [Term.Tuple(), new BitString(DistDecodeBytes.CacheZero)]);
            }
            catch (OperationCanceledException)
            {
                return true;
            }

            return false;
        }));
        await actor.DisposeAsync();
        await runtime.DisposeAsync();
        bool closed = false;
        try
        {
            await body(context, [Term.Tuple(), new BitString(DistDecodeBytes.CacheZero)]);
        }
        catch (ObjectDisposedException)
        {
            closed = true;
        }
        Require(closed);
    }
}
