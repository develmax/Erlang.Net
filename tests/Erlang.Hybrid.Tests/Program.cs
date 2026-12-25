using System.Diagnostics;
using System.Reflection.Metadata;

static int Sum(IEnumerable<int> values)
{
    return erl { lists:sum([X * X || X <- @values, X rem 2 =:= 0]) };
}

static int Loop(IEnumerable<int> values)
{
    int sum = 0;
    foreach (var item in values)
        if (item % 2 == 0)
            sum = checked(sum + item * item);

    return sum;
}

static int Query(IEnumerable<int> values) => values.Where(n => n % 2 == 0).Sum(n => checked(n * n));

static void Check(bool valid, string name)
{
    if (!valid)
        throw new InvalidOperationException(name);
}

var random = new Random(171);
for (int i = 0; i < 100; i++)
{
    var data = Enumerable.Range(0, i).Select(_ => random.Next(-100, 101)).ToArray();
    Check(Loop(data) == Sum(data), "array");
    Check(Loop(data) == Sum(data.ToList()), "list");
    Check(Loop(data) == Sum(data.Where(_ => true)), "iterator");
}
try
{
    Sum([50000]);
    throw new InvalidOperationException("unchecked arithmetic");
}
catch (OverflowException)
{
    Console.WriteLine("PASS checked overflow");
}

string sample = """erl { @noSuchCapture }""";
// erl { @noSuchCapture }
Check(sample.StartsWith("erl", StringComparison.Ordinal), "raw string");
var status = 404;
var result = erl {
    % ignore } @ignored
    case @status of
        N when N >= 400 -> "error}";
        _ -> "ok"
    end
};
Check(result == "error}", "case guard");
var add = erl { @status + 1 };
var pair = erl { {@status, @add} };
var selected = erl { case @pair of {404, V} -> V; _ -> 0 end };
Check(selected == 405, "tuple pattern");
var digits = new[] { 1, 2, 3 };
var products = erl { [X * Y || X <- @digits, Y <- @digits, X < Y] };
Check(products.SequenceEqual([2, 3, 6]), "two generators");
var points2 = new[] { (2, 2), (1, 3), (4, 4) };
var diagonal = erl { [X || {X, X} <- @points2] };
Check(diagonal.SequenceEqual([2, 4]), "tuple generator equality");
var zero = 0;
var guarded = erl { case @zero of X when 10 div X > 1 -> 1; _ -> 0 end };
Check(guarded == 0, "guard arithmetic failure");
Check(!Directory.EnumerateFiles(AppContext.BaseDirectory, "Erlang.Runtime*.dll").Any(), "runtime dependency");

using var input = File.OpenRead(Path.ChangeExtension(typeof(Program).Assembly.Location, ".pdb"));
using var provider = MetadataReaderProvider.FromPortablePdbStream(input);
var reader = provider.GetMetadataReader();
var points = reader.MethodDebugInformation.SelectMany(handle =>
{
    var method = reader.GetMethodDebugInformation(handle);

    return method.GetSequencePoints().Where(point => !point.IsHidden).Select(point =>
    {
        var doc = reader.GetDocument(point.Document.IsNil ? method.Document : point.Document);

        return (Path: reader.GetString(doc.Name), Line: point.StartLine);
    });
});
Check(points.Any(p => Path.GetFileName(p.Path) == "Program.cs" &&
    File.Exists(p.Path) && File.ReadLines(p.Path).ElementAt(p.Line - 1).Contains("return erl {")), "PDB source mapping");
Console.WriteLine("PASS 300 comparisons, lexical boundaries, captures, patterns and PDB");
if (args is ["bench"])
{
    int[] values = Enumerable.Range(0, 10000).Select(x => x % 100).ToArray();
    foreach (var run in new Func<IEnumerable<int>, int>[] { Loop, Query, Sum })
    {
        for (int i = 0; i < 100; i++)
            Check(run(values) == Loop(values), "warmup");
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        long checksum = 0;
        for (int i = 0; i < 1000; i++)
            checksum += run(values);
        var elapsed = Stopwatch.GetElapsedTime(start);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(checksum == 1000L * Loop(values), "checksum");
        Console.WriteLine($"{run.Method.Name} {elapsed.TotalMilliseconds:F2} ms, {bytes / 1000} bytes/call");
    }
}
