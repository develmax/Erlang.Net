using Erlang;

// Each contender sends its id to the same booking owner. The first request wins.
uint seed = args.Length == 0 ? 1u : uint.Parse(args[0]);
var first = await Book(seed);
var replay = await Book(seed);
if (first != replay)
    throw new InvalidOperationException($"Replay differed: {first} vs {replay}");
Console.WriteLine($"Seed {seed} | {first} | replay matched");

static async Task<string> Book(uint seed)
{
    await using var runtime = new ProcessRuntime(4, new ProcessRuntimeOptions
    {
        Scheduler = SchedulerStrategy.DeterministicScheduler,
        SchedulerSeed = seed
    });
    var arrivals = new List<int>();
    var owner = runtime.Spawn(async context =>
    {
        // Queue the full cohort before the parent yields its single normal lane.
        var contenders = Enumerable.Range(1, 8).Select(id => runtime.Spawn(child =>
        {
            runtime.Send(context.Self, Term.I(id));

            return ValueTask.FromResult<Term>(Nil.Value);
        })).ToArray();
        var exits = await Task.WhenAll(contenders.Select(actor => actor.Completion));
        if (exits.Any(exit => !Term.A("normal").Equals(exit)))
            throw new InvalidOperationException("A booking request failed.");

        foreach (var contender in contenders)
        {
            var id = await context.ReceiveAsync<Integer>(message => message as Integer);
            arrivals.Add((int)id!.Value);
        }

        return Nil.Value;
    });
    var result = await owner.Completion.WaitAsync(TimeSpan.FromSeconds(15));
    if (!Term.A("normal").Equals(result) || !arrivals.Order().SequenceEqual(Enumerable.Range(1, 8)))
        throw new InvalidOperationException("Missing or duplicate booking request.");

    return $"winner {arrivals[0]}, waitlist {string.Join(",", arrivals.Skip(1))}";
}
