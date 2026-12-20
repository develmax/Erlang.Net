using System.Diagnostics;

internal static class OrderChecks
{
    private const int Minimum = 3;
    private const long Seed = 17;
    private const int BatchElements = 2_000_000;

    public static void Verify()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var input = Generate(seed, seed * 19);
            if (input.Count > 0)
                input.Add(input[0]);
            var original = input.ToArray();
            var minimum = seed % 8;
            var selected = input.Where(x => x.Paid && x.Quantity >= minimum && x.Price > 0);
            var expected = selected.Select(x => checked(x.Quantity * x.Price)).ToList();
            Check(Orders.Amounts(input, minimum).SequenceEqual(expected));
            Check(Orders.Revenue(input, minimum, Seed) == expected.Aggregate(Seed, (a, x) => checked(a + x)));
            Check(Orders.Paid(input).SequenceEqual(input.Where(x => x.Paid)));
            Check(Orders.Prices(input).SequenceEqual(input.Select(x =>
                x.Price <= 0 ? 0 : x.Region == "EU" ? x.Price : x.Price + 1)));
            Check(Orders.Rank(input).SequenceEqual(input.Select(x => !x.Paid ? 0 : x.Quantity > 5 ? 2 : 1)));
            Check(Orders.Identity(input).SequenceEqual(original));
            Check(input.SequenceEqual(original));
        }
        Check(Orders.Without<string>(["a", "b", "a", "c"], "a").SequenceEqual(["b", "c"]));
        Check(Orders.Without<int>([1, 0, 2, 0], 0).SequenceEqual([1, 2]));
        Check(Orders.Pairs([(2, 4), (1, 2), (-2, 0), (4, 3)]).SequenceEqual([(2, 4), (-2, 0)]));
        Check(Orders.Diagonal([(1, 2), (3, 3), (4, 4)]).SequenceEqual([3, 4]));
        Check(Orders.Balance([3, 0, 9, 2], 10) == -11);
        Check(Orders.Balance([], 10) == 10);
        Check(Orders.Right([1, 4], 10) == 7);
        Check(Orders.Safe([10, 0, 100, 2]).SequenceEqual([10, 2]));
        Check(Orders.Paid([null!]).Count == 0);
        try
        {
            Orders.Revenue([new Order { Paid = true, Region = "EU", Quantity = 5, Price = long.MaxValue }], Minimum, Seed);
            throw new InvalidOperationException();
        }
        catch (OverflowException)
        {
            Console.WriteLine("PASS 40 data sets, generic lists, tuple and property patterns, guards, fold and overflow");
        }
    }

    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition)
            throw new InvalidOperationException(expression);
    }

    internal static List<Order> Generate(int seed, int count)
    {
        var random = new Random(seed);

        return Enumerable.Range(0, count).Select(_ => new Order
        {
            Region = random.Next(2) == 0 ? "EU" : "US",
            Paid = random.Next(2) == 0,
            Quantity = random.Next(-1, 10),
            Price = random.NextInt64(-100, 1000)
        }).ToList();
    }

    public static void Compare(int seed, int count)
    {
        var input = Generate(seed, count);
        var repeats = Math.Max(1, BatchElements / count);

        List<long> Project() => input.Where(x => x.Paid && x.Quantity >= Minimum && x.Price > 0)
            .Select(x => checked(x.Quantity * x.Price)).ToList();

        long Sum() => input.Where(x => x.Paid && x.Quantity >= Minimum && x.Price > 0)
            .Select(x => checked(x.Quantity * x.Price)).Aggregate(Seed, (a, x) => checked(a + x));

        var expected = Project();
        var sum = Sum();
        Check(Orders.Amounts(input, Minimum).SequenceEqual(expected));
        Check(Orders.Revenue(input, Minimum, Seed) == sum);
        Console.WriteLine($"seed={seed} n={count} repeats={repeats} selected={expected.Count} revenue={sum}");
        Measure("Pure amounts", () => Orders.Amounts(input, Minimum), repeats);
        Measure("LINQ amounts", Project, repeats);
        Measure("LINQ revenue", Sum, repeats);
        Measure("Pure revenue", () => Orders.Revenue(input, Minimum, Seed), repeats);
    }

    internal static void Measure<T>(string label, Func<T> action, int repeats)
    {
        for (var i = 0; i < 20; i++)
            GC.KeepAlive(action());
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        T last = default!;
        for (var i = 0; i < repeats; i++)
            last = action();
        var elapsed = Stopwatch.GetElapsedTime(start);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(last);
        Console.WriteLine($"{label} {elapsed.TotalMicroseconds / repeats:F2} us/op {bytes / repeats} B/op");
    }
}
