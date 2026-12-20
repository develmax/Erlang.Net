public static partial class KeyCases
{
    public static partial List<(int, int)> Pairs(List<(int, int)> left, List<(int, int)> right);

    public static partial int Right(List<int> left, List<(int, int)> right);

    public static partial List<int> Names(List<string> keys, List<Order> orders);

    public static partial List<int> Dependent(List<(int, List<int>)> groups, List<int> rates);

    public static partial List<int> Prior(List<int> left, List<int> right);

    public static partial List<int> Mixed(List<int> left, List<long> right);

    public static void Verify()
    {
        List<(int, int)> left = [(2, 10), (1, 11), (2, 10), (2, 12), (9, 13)];
        List<(int, int)> right = [(2, 7), (1, 8), (2, -1), (2, 9), (2, 7)];
        Check(left, right);
        Check([], right);
        Check(left, []);
        right[0] = (2, 100);
        Check(left, right);
        for (int seed = 0; seed < 40; seed++)
        {
            var rng = new Random(seed);

            List<(int, int)> Rows() => Enumerable.Range(0, seed * 3)
                .Select(i => (rng.Next(-5, 6), rng.Next(-1, 6))).ToList();
            Check(Rows(), Rows());
        }

        static Order Row(string key, int n) => new() { Region = key, Quantity = n, Paid = n >= 0, Price = 1 };
        List<Order> orders = [Row(null!, 1), Row("EU", 2), null!, Row("EU", -1), Row(null!, 3)];
        if (!Names([null!, "EU", "eu", null!], orders).SequenceEqual([1, 3, 2, 1, 3]) ||
            Right([2, 1, 2], [(2, 1), (1, 3), (2, 2)]) != 21321 ||
            !Dependent([(2, [2, 3, 2]), (5, [5])], [0]).SequenceEqual([2, 2, 5]) ||
            !Prior([0, 1], [0, 1]).SequenceEqual([1]) ||
            !Mixed([1, 2], [2L, 2L]).SequenceEqual([2, 2]))
            throw new InvalidOperationException();
        Console.WriteLine("PASS key joins, duplicates, order, nulls, reverse and scan cases");
    }

    private static void Check(List<(int, int)> left, List<(int, int)> right)
    {
        var expected = from a in left
                       from b in right
                       where a.Item1 == b.Item1 && b.Item2 >= 0
                       select (a.Item2, b.Item2);
        if (!Pairs(left, right).SequenceEqual(expected))
            throw new InvalidOperationException();
    }
}
