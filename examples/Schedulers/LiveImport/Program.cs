using Erlang;

// A persistent ledger keeps its opening balance while workers deliver invoices.
await using var runtime = new ProcessRuntime(4);
int[] invoices = [120, 75, 300, 45];
var close = Term.A("close");
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var ledger = runtime.Spawn(async context =>
{
    var original = context.Self;
    int balance = 1000;
    opened.SetResult();
    while (true)
    {
        var message = await context.ReceiveAsync<Term>(term => term);
        if (close.Equals(message))
            break;
        balance += (int)((Integer)message!).Value;
    }
    if (!context.Self.Equals(original) || balance != 1540)
        throw new InvalidOperationException("Unexpected ledger identity or balance.");
    Console.WriteLine($"Same ledger | closing balance {balance}");

    return Nil.Value;
});
await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));

async Task Change(SchedulerStrategy mode)
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    await runtime.SwitchSchedulerAsync(mode, cancellationToken: deadline.Token);
    Console.WriteLine($"{runtime.Scheduler} | online {runtime.OnlineSchedulerCount}");
}

var previous = runtime.Scheduler;
await Change(SchedulerStrategy.OptimizedScheduler);
try
{
    var workers = invoices.Select(amount => runtime.Spawn(context =>
    {
        runtime.Send(ledger.Pid, Term.I(amount));

        return ValueTask.FromResult<Term>(Nil.Value);
    })).ToArray();
    var exits = await Task.WhenAll(workers.Select(actor => actor.Completion)).WaitAsync(TimeSpan.FromSeconds(10));
    if (exits.Any(exit => !Term.A("normal").Equals(exit)))
        throw new InvalidOperationException("Invoice delivery failed.");
}
finally
{
    await Change(previous);
}

// Only close after all producers have completed their local sends.
runtime.Send(ledger.Pid, close);
var result = await ledger.Completion.WaitAsync(TimeSpan.FromSeconds(10));
if (!Term.A("normal").Equals(result))
    throw new InvalidOperationException($"Ledger exited with {result}.");
