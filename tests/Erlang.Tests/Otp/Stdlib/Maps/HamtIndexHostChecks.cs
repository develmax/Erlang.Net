namespace Erlang.Tests;

internal static class HamtIndexHostChecks
{
    private static void Require(bool value) => HamtIndexHostAccess.Require(value);

    internal static async Task Graph()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        MapTerm map = HamtIndexHostAccess.Map(false);
        using IDisposable first = HamtIndexHostAccess.Acquire(runtime, map);
        using IDisposable second = HamtIndexHostAccess.Acquire(runtime, map);
        object index = HamtIndexHostAccess.Property(first, HamtIndexHostNames.Index);
        Require(ReferenceEquals(index, HamtIndexHostAccess.Property(second, HamtIndexHostNames.Index)));
        Term[] children = Cons.Items(HamtIndexHostAccess.Protocol(runtime, HamtIndexHostNames.Children, map)).ToArray();
        Term[] again = Cons.Items(HamtIndexHostAccess.Protocol(runtime, HamtIndexHostNames.Children, map)).ToArray();
        Require(children.Length == again.Length && children.Zip(again).All(pair => ReferenceEquals(pair.First, pair.Second)));
        var stack = new Stack<Term>(children);
        int leafs = 0, nodes = 0;
        while (stack.TryPop(out var node))
        {
            if (node is Cons pair)
            {
                Require(map.TryGet(pair.Head, out var stored) && ReferenceEquals(stored, pair.Tail));
                leafs++;
            }
            else if (node is TupleTerm collision)
            {
                foreach (Term item in collision.Items) stack.Push(item);
            }
            else
            {
                Require(node.GetType().Name == HamtIndexHostNames.Node);
                foreach (Term child in Cons.Items(HamtIndexHostAccess.Protocol(runtime, HamtIndexHostNames.Children, node))) stack.Push(child);
                nodes++;
                Require(node.Equals(node) && node.GetHashCode() == node.GetHashCode());
            }
        }
        Require(leafs == map.Entries.Count && nodes > 0);
        Term info = HamtIndexHostAccess.Protocol(runtime, HamtIndexHostNames.Info, map);
        var leafInfo = (TupleTerm)Cons.Items(info).Single(value => value is TupleTerm tuple && tuple.Items[0].Equals(Term.A("leafs")));
        Require(leafInfo.Items[1].Equals(Term.I(leafs)));
        IReadOnlyList<KeyValuePair<Term, Term>> actual = MapIteration.Entries(map, runtime);
        Require(actual.Count == map.Entries.Count && actual.All(pair => map.Get(pair.Key).Equals(pair.Value)));
        Term ordered = MapIteration.Iterator(map, HamtIndexHostNames.Ordered);
        Require(MapIteration.Entries(ordered, runtime).Count == map.Entries.Count);
        using IDisposable after = HamtIndexHostAccess.Acquire(runtime, map);
        Require(ReferenceEquals(index, HamtIndexHostAccess.Property(after, HamtIndexHostNames.Index)));
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(_ => { });
        bool rejected = false;
        try
        {
            foreign.ReserveExternalTerm(children.First(value => value.GetType().Name == HamtIndexHostNames.Node));
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Require(rejected);
    }

    internal static async Task Lifetime()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        var holder = HamtIndexHostAccess.CreateHolder(runtime);
        HamtIndexHostAccess.CheckHeld(runtime, holder);
        holder[0] = default;
        HamtIndexHostAccess.Collect();
        Require(HamtIndexHostAccess.Rows(runtime) == 0 && HamtIndexHostAccess.ActiveEpochScopes(runtime) == 0);
    }

    internal static async Task Close()
    {
        var runtime = new ProcessRuntime();
        try
        {
            await runtime.InitializeModulesAsync(_ => { });
            MapTerm map = HamtIndexHostAccess.Map(true);
            IDisposable[] reads = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => HamtIndexHostAccess.Acquire(runtime, map))));
            try
            {
                object winner = HamtIndexHostAccess.Property(reads[0], HamtIndexHostNames.Index);
                Require(reads.All(read => ReferenceEquals(winner, HamtIndexHostAccess.Property(read, HamtIndexHostNames.Index))));
                Require(HamtIndexHostAccess.Rows(runtime) == 1 && HamtIndexHostAccess.ActiveEpochScopes(runtime) == 1);
                Task shutdown = runtime.DisposeAsync().AsTask();
                await Task.Delay(30);
                Require(!shutdown.IsCompleted && (bool)HamtIndexHostAccess.Property(HamtIndexHostAccess.Owner(runtime), HamtIndexHostNames.Closing));
                bool rejected = false;
                try
                {
                    using IDisposable invalid = HamtIndexHostAccess.Acquire(runtime, map);
                }
                catch (ObjectDisposedException)
                {
                    rejected = true;
                }
                Require(rejected);
                foreach (var read in reads) read.Dispose();
                await shutdown.WaitAsync(TimeSpan.FromSeconds(10));
                Require(HamtIndexHostAccess.Rows(runtime) == 0 && HamtIndexHostAccess.ActiveEpochScopes(runtime) == 0);
            }
            finally
            {
                foreach (var read in reads) read.Dispose();
            }
        }
        finally
        {
            await runtime.DisposeAsync();
        }
    }
}
