using Erlang;

// One stock owner serializes reservations. A declined request never changes stock.
int[] requests = args.Length == 0 ? [3, 8, 4, 3] : args.Select(int.Parse).ToArray();
if (requests.Any(quantity => quantity <= 0))
    throw new ArgumentException("Reservation quantities must be positive.");

await using var runtime = new ProcessRuntime(4);
var stop = Term.A("stop");
var warehouse = runtime.Spawn(async context =>
{
    int available = 10;
    while (true)
    {
        var request = await context.ReceiveAsync<Term>(message => message);
        if (stop.Equals(request))
            break;
        int quantity = (int)((Integer)request!).Value;
        bool accepted = quantity <= available;
        if (accepted)
            available -= quantity;
        Console.WriteLine($"Reserve {quantity}: {(accepted ? "accepted" : "declined")}, stock {available}");
    }

    int expected = requests.Aggregate(10, (stock, units) => units <= stock ? stock - units : stock);
    if (available != expected)
        throw new InvalidOperationException("Stock mismatch.");
    Console.WriteLine($"{runtime.Scheduler} | remaining {available}");

    return Nil.Value;
});

foreach (int quantity in requests)
    runtime.Send(warehouse.Pid, Term.I(quantity));
runtime.Send(warehouse.Pid, stop);
var exit = await warehouse.Completion.WaitAsync(TimeSpan.FromSeconds(15));
if (!Term.A("normal").Equals(exit))
    throw new InvalidOperationException($"Stock owner exited with {exit}.");
