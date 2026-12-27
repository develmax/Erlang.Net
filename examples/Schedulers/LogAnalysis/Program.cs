using Erlang;

// Read the files on the host. Each actor counts HTTP 5xx responses in one shard.
var files = args.Length == 0
    ? Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Logs"), "*.log")
    : args;
if (files.Length == 0)
    throw new InvalidOperationException("No log shards found.");

var shards = files.Order().Select(File.ReadAllLines).ToArray();
var totals = new int[shards.Length];
await using var runtime = new ProcessRuntime(4, new ProcessRuntimeOptions
{
    Scheduler = SchedulerStrategy.OptimizedScheduler
});
var actors = shards.Select((lines, index) => runtime.Spawn(async context =>
{
    int failures = 0;
    foreach (string line in lines)
    {
        int status = int.Parse(line.Split(' ')[0]);
        if (status is >= 500 and < 600)
            failures++;
        await context.ReduceAsync();
    }
    totals[index] = failures;

    return Nil.Value;
})).ToArray();

var exits = await Task.WhenAll(actors.Select(actor => actor.Completion)).WaitAsync(TimeSpan.FromSeconds(30));
if (exits.Any(exit => !Term.A("normal").Equals(exit)))
    throw new InvalidOperationException("A log worker failed. Check the HTTP status column.");
int errors = totals.Sum();
if (args.Length == 0 && errors != 5)
    throw new InvalidOperationException("Unexpected fixture count.");
Console.WriteLine($"{runtime.Scheduler} | shards {files.Length}, requests {shards.Sum(s => s.Length)}, 5xx {errors}");
