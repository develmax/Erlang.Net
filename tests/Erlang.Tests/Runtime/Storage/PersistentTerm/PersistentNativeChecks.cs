namespace Erlang.Tests;

internal static class PersistentNativeChecks
{
    internal static Task HaltHeld() => PersistentLifecycleChecks.Scenario(true, false, true);

    internal static Task InitializerHeld() => PersistentLifecycleChecks.Scenario(false, true, true);

    private static long Field(MapTerm info, string key)
        => (long)((Integer)info.Entries.Single(pair => pair.Key.Equals(Term.A(key))).Value).Value;

    internal static async Task OriginalImage()
    {
        await using var runtime = new ProcessRuntime(1);
        PersistentTermHostAccess.Require(!runtime.Modules.HasExport(PersistentNativeNames.Module, PersistentNativeNames.Info, 0));
        PreparedBeamImage image = runtime.Modules.PrepareBeam(
            NativeProviderAccess.Resource(PersistentNativeNames.Image),
            new BeamDependencySelection([NativeProviderNames.RuntimeModule])
        );
        PersistentTermHostAccess.Require(image.NativePrimitiveExports.Count == PersistentNativeNames.NativeCount
            && PersistentNativeNames.Signatures.All(signature => image.NativePrimitiveExports.Contains(signature))
            && !runtime.Modules.HasExport(PersistentNativeNames.Module, PersistentNativeNames.Info, 0));
        PersistentTermHostAccess.Require(runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published
            && ReferenceEquals(runtime.Modules.SourceOwner(PersistentNativeNames.Module, PersistentNativeNames.Info, 0), image));
        foreach (var signature in PersistentNativeNames.Signatures)
            PersistentTermHostAccess.Require(ReferenceEquals(runtime.Modules.SourceOwner(PersistentNativeNames.Module,
                signature.Name, signature.Arity), image));
        object store = PersistentTermHostAccess.Store(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async ValueTask<Term> Call(string name, params Term[] args)
                => await runtime.Modules.Call(
                    context,
                    PersistentNativeNames.Module,
                    name,
                    args
                );
            var before = (MapTerm)await Call(PersistentNativeNames.Info);
            Term key = Term.A(PersistentTermHostNames.Key);
            Term value = Term.Tuple(Term.I(417), new BitString(new byte[] { 4, 1, 7 }));
            await Call(PersistentNativeNames.Put, key, value);
            var after = (MapTerm)await Call(PersistentNativeNames.Info);
            object report = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!;
            PersistentTermHostAccess.Require(after.Entries.Count == 2 && Field(after, PersistentNativeNames.Count) == 1
                && Field(before, PersistentNativeNames.Count) == 0
                && Field(after, PersistentNativeNames.Memory) == PersistentArenaHostAccess.Number(report, PersistentNativeNames.ActiveTable)
                    + PersistentArenaHostAccess.Number(report, PersistentNativeNames.ActivePair)
                && Field(after, PersistentNativeNames.Memory) > Field(before, PersistentNativeNames.Memory));
            PersistentTermHostAccess.Require((await Call(PersistentNativeNames.Get, key)).Equals(value));
            Term fallback = Term.Tuple(Term.I(0));
            PersistentTermHostAccess.Require(ReferenceEquals(await Call(PersistentNativeNames.Get, Term.I(-1), fallback), fallback));
            await Call(PersistentNativeNames.PutNew, key, value);
            PersistentTermHostAccess.Require((await Call(PersistentNativeNames.Info)).Equals(after)
                && Cons.Items(await Call(PersistentNativeNames.Get)).OfType<TupleTerm>().Single().Items[1].Equals(value));
            await Call(PersistentNativeNames.Erase, key);
            var empty = (MapTerm)await Call(PersistentNativeNames.Info);
            PersistentTermHostAccess.Require(Field(empty, PersistentNativeNames.Count) == 0
                && Field(empty, PersistentNativeNames.Memory) == Field(before, PersistentNativeNames.Memory));
            bool rejected = false;
            try
            {
                _ = await Call(PersistentNativeNames.Get, key);
            }
            catch (ErlangException error)
            {
                rejected = NativeProviderAccess.NativeError(error, PersistentNativeNames.Get)
                    && error.StackTraceTerm is Cons { Head: TupleTerm frame } && frame.Items[2].Equals(Term.List(key));
            }
            PersistentTermHostAccess.Require(rejected);

            return true;
        });
    }

    internal static async Task Owner()
    {
        var runtime = new ProcessRuntime(1);
        await using var foreign = new ProcessRuntime(1);
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            object?[] args = [runtime, PersistentNativeNames.Module, PersistentNativeNames.Info, 0, null];
            bool found = (bool)typeof(ProcessRuntime).Assembly.GetType(PersistentNativeNames.Type, true)!
                .GetMethod(PersistentNativeNames.Capture, PersistentNativeNames.Static)!.Invoke(null, args)!;
            PersistentTermHostAccess.Require(found);
            var body = (ErlangFunction)args[4]!;
            await using (var other = new RuntimeNodeFoundationHostActor(foreign))
                await other.InvokeAsync(async context =>
                {
                    bool refused = false;
                    try
                    {
                        _ = await body(context, []);
                    }
                    catch (InvalidOperationException)
                    {
                        refused = true;
                    }
                    PersistentTermHostAccess.Require(refused);

                    return true;
                });
            actor = new(runtime);
            ProcessContext saved = await actor.Ready;
            await actor.InvokeAsync(async context =>
            {
                _ = await body(context, []);
                object store = PersistentTermHostAccess.Store(runtime);
                object before = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!;
                ((CancellationTokenSource)typeof(ProcessContext).GetProperty(PersistentArenaHostNames.Stop,
                    PersistentArenaHostNames.Members)!.GetValue(context)!).Cancel();
                bool refused = false;
                try
                {
                    _ = await body(context, []);
                }
                catch (OperationCanceledException)
                {
                    refused = true;
                }
                PersistentTermHostAccess.Require(refused && before.Equals(PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!));

                return true;
            });
            await runtime.DisposeAsync();
            bool closed = false;
            try
            {
                _ = await body(saved, []);
            }
            catch (ObjectDisposedException)
            {
                closed = true;
            }
            PersistentTermHostAccess.Require(closed);
        }
        finally
        {
            try
            {
                if (actor is not null) await actor.DisposeAsync();
            }
            finally
            {
                await runtime.DisposeAsync();
            }
        }
    }

    internal static async Task WaitRetained(object store, long count)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            object report = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!;
            if ((bool)report.GetType().GetProperty(PersistentLifecycleNames.Closed)!.GetValue(report)!
                && (long)report.GetType().GetProperty(PersistentTermHostNames.Payloads)!.GetValue(report)! == count) return;
            if (System.Diagnostics.Stopwatch.GetElapsedTime(start) > PersistentLifecycleNames.Deadline)
                throw new TimeoutException(PersistentTermHostNames.Failure);
            await Task.Delay(PersistentNativeNames.PollMilliseconds);
        }
    }
}
