using System.Diagnostics;
using Rows = System.Collections.Generic.List<(string Region, int Tier, int Value)>;

internal static class PriceChecks
{
    public static void Verify()
    {
#if !PURE_SCAN && !PURE_INDEX
        if (Prices.__UseIndex(12, 5, 1) || !Prices.__UseIndex(12, 6, 1) ||
            Prices.__UseIndex(18, 13, 2) || !Prices.__UseIndex(18, 14, 2) ||
            Prices.__UseIndex(0, 0, 2) || !Prices.__UseIndex(int.MaxValue, int.MaxValue, 2))
            throw new InvalidOperationException();
#endif
        Rows left = [(null!, 1, 2), ("EU", 1, 3), (null!, 1, 2)];
        Rows right = [(null!, 1, 1), ("EU", 2, 9), ("EU", 1, 3), (null!, 1, 2)];
        Check(left, right);
        if (Prices.Reverse(left, right) != 21321)
            throw new InvalidOperationException();
        left.AddRange(Enumerable.Repeat(("xx", 0, 7), 128));
        right.AddRange(Enumerable.Repeat(("yy", 0, 7), 128));
        if (Prices.Reverse(left, right) != 21321)
            throw new InvalidOperationException();
        Check([], right);
        Check(left, []);
        for (int seed = 0; seed < 40; seed++)
        {
            var rng = new Random(seed);

            Rows Sample(int size) => Enumerable.Range(0, size)
                .Select(_ => (rng.Next(5) == 0 ? null! : rng.Next(3).ToString(), rng.Next(6), rng.Next(-1, 4))).ToList();
            Check(Sample(seed * 5), Sample(seed * 3));
        }
        Console.WriteLine("PASS composite equality, partial matches, nulls, repeated rows and residual filters");
    }

    private static void Check(Rows left, Rows right)
    {
        var expected = left.Join(
            right,
            a => (a.Region, a.Tier),
            b => (b.Region, b.Tier),
            (a, b) => (a.Value, b.Value)
        ).ToList();
        var triple = left.Join(
            right,
            a => a,
            b => b,
            (a, b) => a.Value
        );
        if (!Prices.Triple(left, right).SequenceEqual(triple) ||
            !Prices.Composite(left, right).SequenceEqual(expected) ||
            !Prices.Separate(left, right).SequenceEqual(expected) ||
            !Prices.Conjunction(left, right).SequenceEqual(expected) ||
            !Prices.Residual(left, right).SequenceEqual(expected.Where(pair => pair.Item2 > 0)))
            throw new InvalidOperationException();
    }

    public static void Compare(bool validation)
    {
        int[] sizes = validation ? [3, 12, 24, 48, 96, 1024, 32768] : [1, 4, 8, 16, 32, 64, 256, 2048];
        int[] widths = validation ? [5, 12, 24, 48, 128] : [2, 4, 8, 16, 32, 64, 128, 512];
        foreach (var n in sizes)
            foreach (var m in widths)
            {
                var rng = new Random((validation ? 155 : 154) + n * 1000 + m);

                Rows Sample(int count) => Enumerable.Range(0, count)
                    .Select(i => ("region" + rng.Next(Math.Max(4, m / 2)), rng.Next(3), i)).ToList();
                var left = Sample(n);
                var right = Sample(m);
                foreach (var composite in new[] { false, true })
                {
                    List<(int, int)> Pure() => composite ? Prices.Composite(left, right) : Prices.Single(left, right);

                    List<(int, int)> Linq() => composite
                        ? left.Join(
                            right,
                            a => (a.Region, a.Tier),
                            b => (b.Region, b.Tier),
                            (a, b) => (a.Value, b.Value)
                        ).ToList()
                        : left.Join(
                            right,
                            a => a.Region,
                            b => b.Region,
                            (a, b) => (a.Value, b.Value)
                        ).ToList();
                    var expected = Linq();
                    if (!Pure().SequenceEqual(expected))
                        throw new InvalidOperationException();
                    var width = composite ? 2 : 1;
                    var selected = Prices.__UseIndex(n, m, width) ? "index" : "scan";
                    var prefix = $"cost,{width},{n},{m},{expected.Count},{selected}";
                    Measure(
                        prefix,
                        "pure",
                        Pure,
                        validation
                    );
                    if (validation)
                        Measure(
                            prefix,
                            "linq",
                            Linq,
                            true
                        );
                }
            }
    }

    private static void Measure(
        string prefix,
        string method,
        Func<List<(int, int)>> query,
        bool validation
    )
    {
        var repeats = 1;
        while (repeats < 65536)
        {
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < repeats; i++)
                query();
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 1)
                break;
            repeats *= 2;
        }
        if (validation)
            repeats = Math.Max(8, repeats);
        double[] samples = new double[5];
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var batch = 0; batch < samples.Length; batch++)
        {
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < repeats; i++)
                query();
            samples[batch] = Stopwatch.GetElapsedTime(start).TotalNanoseconds / repeats;
        }
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (samples.Length * repeats);
        Array.Sort(samples);
        Console.WriteLine(FormattableString.Invariant($"{prefix},{method},{samples[2]:F1},{bytes},{repeats}"));
    }
}
