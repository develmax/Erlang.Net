using Erlang;
using static DirectCheckNames;

internal sealed record DirectObservation(DirectProbe Probe, Term Actual)
{
    internal bool Match => Probe.Expected.Equals(Actual);

    internal bool SameResult => Probe.Exception
        ? Actual is TupleTerm { Items.Count: 4 } next && next.Items.Take(3).SequenceEqual(((TupleTerm)Probe.Expected).Items.Take(3))
        : Match;

    internal bool SameTrace => Probe.Exception && Actual is TupleTerm { Items.Count: 4 } next
        && next.Items[3].Equals(((TupleTerm)Probe.Expected).Items[3]);

    internal static async Task<DirectObservation[]> Observe(ProcessRuntime runtime, DirectProbe[] batch, bool connected)
    {
        var done = new TaskCompletionSource<DirectObservation[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle worker = runtime.Spawn(async context =>
        {
            try
            {
                var results = new List<DirectObservation>();
                foreach (DirectProbe test in batch)
                {
                    Term actual;
                    try
                    {
                        Term result = connected
                            ? await runtime.Modules.Call(
                                context,
                                Consumer,
                                Invoke,
                                [Term.A(test.Module), Term.A(test.Function), Cons.From(test.Arguments)]
                            )
                            : await runtime.Modules.Call(
                                context,
                                test.Module,
                                test.Function,
                                test.Arguments
                            );
                        actual = Term.Tuple(Term.A(Value), result);
                    }
                    catch (ErlangException error)
                    {
                        actual = Term.Tuple(
                            Term.A(ExceptionTag),
                            Term.A(error.ExceptionClass),
                            error.Reason,
                            error.StackTraceTerm
                        );
                    }
                    results.Add(new(test, actual));
                }
                done.TrySetResult(results.ToArray());
            }
            catch (Exception error)
            {
                done.TrySetException(error);
            }

            return Nil.Value;
        });
        var observations = await done.Task.WaitAsync(DirectCheckNames.Timeout);
        await worker.Completion.WaitAsync(DirectCheckNames.Timeout);

        return observations;
    }
}
