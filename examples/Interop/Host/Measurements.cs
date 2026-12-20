using Erlang;
using System.Diagnostics;

internal static class Measurements
{
    public static async Task Run(Func<Term, Task<Term>> runtime, int seed)
    {
        var random = new Random(seed);
        var input = Enumerable.Range(0, 1024).Select(_ => random.Next(-1000, 1001)).ToList();
        var expected = Loop();
        Console.WriteLine($"seed={seed} n={input.Count} output={expected.Count} sum={expected.Sum()}");
        await Measure("loop", () => new(Loop()), 1000);
        await Measure("LINQ", () => new(input.Where(x => x > 0).Select(x => checked(x * 2)).ToList()), 1000);
        await Measure("pure", () => new(Query.Run(input)), 1000);
        await Measure("runtime", Runtime, 10);

        List<int> Loop()
        {
            var result = new List<int>();
            foreach (var x in input)
                if (x > 0)
                    result.Add(checked(x * 2));

            return result;
        }

        async ValueTask<List<int>> Runtime()
        {
            var list = await runtime(Cons.From(input.Select(x => Term.I(x))));
            var result = new List<int>();
            while (list is Cons cell)
            {
                result.Add((int)((Integer)cell.Head).Value);
                list = cell.Tail;
            }
            if (list is not Nil)
                throw new InvalidOperationException();

            return result;
        }

        async Task Measure(string name, Func<ValueTask<List<int>>> operation, int count)
        {
            for (int i = 0; i < 5; i++)
                if (!(await operation()).SequenceEqual(expected))
                    throw new InvalidOperationException(name);

            var bytes = GC.GetTotalAllocatedBytes(true);
            var start = Stopwatch.GetTimestamp();
            List<int> last = [];
            for (int i = 0; i < count; i++)
                last = await operation();
            var elapsed = Stopwatch.GetElapsedTime(start);
            bytes = GC.GetTotalAllocatedBytes(true) - bytes;
            if (!last.SequenceEqual(expected))
                throw new InvalidOperationException(name);
            Console.WriteLine($"{name} {count} calls {elapsed.TotalMicroseconds / count:F2} us/op {bytes / count} B/op");
        }
    }
}
