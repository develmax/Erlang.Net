internal static class InvoiceChecks
{
    private const int StressSize = 200_000;
    private const int BatchElements = 1_000_000;

    private static readonly List<(string Region, int Multiplier)> Rates =
        [("EU", 2), ("US", 3), ("EU", 4), ("US", 0), ("other", 7)];

    private static List<InvoiceLine> Project(List<Order> orders, List<(string Region, int Multiplier)> rates) =>
        orders.Where(o => o.Paid && o.Quantity > 0 && o.Price > 0)
            .SelectMany(
                o => rates.Where(r => r.Region == o.Region && r.Multiplier > 0),
                (o, r) => new InvoiceLine
                {
                    Region = o.Region,
                    Amount = checked(o.Quantity * o.Price * r.Multiplier)
                }
            ).ToList();

    private static List<InvoiceLine> Join(List<Order> orders, List<(string Region, int Multiplier)> rates) =>
        orders.Where(o => o.Paid && o.Quantity > 0 && o.Price > 0)
            .Join(
                rates.Where(r => r.Multiplier > 0),
                o => o.Region,
                r => r.Region,
                (o, r) => new InvoiceLine
                {
                    Region = o.Region,
                    Amount = checked(o.Quantity * o.Price * r.Multiplier)
                }
            ).ToList();

    private static void VerifyRows(List<Order> orders, List<(string Region, int Multiplier)> rates)
    {
        var expected = Project(orders, rates);
        var actual = Invoices.Lines(orders, rates);
        if (!Join(orders, rates).Select(x => (x.Region, x.Amount)).SequenceEqual(expected.Select(x => (x.Region, x.Amount))) ||
            !actual.Select(x => (x.Region, x.Amount)).SequenceEqual(expected.Select(x => (x.Region, x.Amount))) ||
            actual.Distinct(ReferenceEqualityComparer.Instance).Count() != actual.Count ||
            Invoices.Total(actual) != expected.Sum(x => x.Amount))
            throw new InvalidOperationException();
    }

    public static void Verify()
    {
        for (int seed = 0; seed < 40; seed++)
            VerifyRows(OrderChecks.Generate(seed, seed * 17), Rates);
        if (Invoices.Swap(100001, 3, 4) != (4, 3) || Invoices.Even(7) || !Invoices.Even(8))
            throw new InvalidOperationException();
        var numbers = Enumerable.Range(0, StressSize).ToList();
        if (!Invoices.DoubleAll(numbers).SequenceEqual(numbers.Select(x => 2 * x)) ||
            !Invoices.Doubled(numbers).SequenceEqual(numbers.Select(x => 2 * x)))
            throw new InvalidOperationException();
        var line = new InvoiceLine { Region = "EU", Amount = 3 };
        var rows = Enumerable.Repeat(line, StressSize).ToList();
        if (Invoices.Total(rows) != 3L * StressSize || Invoices.Factorial(0) != 1 ||
            Invoices.Factorial(10) != 3628800 ||
            !Invoices.Flatten([[1, 2], [], [3, 3]]).SequenceEqual([1, 2, 3, 3]))
            throw new InvalidOperationException();

        List<int> xs = [1, 3, 1];
        List<int> ys = [4, 2];
        List<int> zs = [5, 3];
        var expected = from x in xs from y in ys where x < y from z in zs where z > y select (x, y, z);
        if (!Invoices.Cartesian(xs, ys, zs).SequenceEqual(expected) || Invoices.Cartesian(xs, [], zs).Count != 0)
            throw new InvalidOperationException();
        try
        {
            Invoices.Factorial(21);
            throw new InvalidOperationException();
        }
        catch (OverflowException)
        {
        }
        try
        {
            Invoices.Factorial(-1);
            throw new InvalidOperationException();
        }
        catch (InvalidOperationException ex) when (ex.Message == "function_clause")
        {
            Console.WriteLine($"PASS invoices, nested generators, factorial, {StressSize} tail calls");
        }
    }

    public static void Compare(
        int seed,
        int count,
        int extraRates = 0,
        bool extended = false
    )
    {
        var input = OrderChecks.Generate(seed, count);
        var rates = Rates.Concat(Enumerable.Range(0, extraRates).Select(i => ($"region{i}", 1))).ToList();
        VerifyRows(input, rates);
        var rows = Invoices.Lines(input, rates);
        var repeats = extended ? Math.Max(160, 4 * BatchElements / count) : BatchElements / count / (extraRates == 0 ? 1 : 5);
        if (extended)
        {
            // Let both plans reach optimized code before timing the same inputs.
            for (var i = 0; i < Math.Max(100, BatchElements / count); i++)
            {
                GC.KeepAlive(Invoices.Lines(input, rates));
                GC.KeepAlive(Join(input, rates));
            }
        }
        Console.WriteLine($"orders={count} rates={rates.Count} repeats={repeats} lines={rows.Count} sum={Invoices.Total(rows)}");
        OrderChecks.Measure("Pure lines", () => Invoices.Lines(input, rates), repeats);
        if (!extended)
            OrderChecks.Measure("LINQ lines", () => Project(input, rates), repeats);
        OrderChecks.Measure("LINQ Join", () => Join(input, rates), repeats);
        if (extended)
            return;
        OrderChecks.Measure("LINQ sum", () => rows.Sum(x => x.Amount), repeats);
        OrderChecks.Measure("Pure sum", () => Invoices.Total(rows), repeats);
    }
}
