using Erlang;
using static MapFoldNames;

internal sealed record MapFoldObservation(MapFoldCase Test, Term Actual)
{
    internal bool Match => Test.Expected.Equals(Actual);
    internal bool IsException => Test.Expected is TupleTerm { Items: [Atom { Name: Error }, _, _, _] };
    internal bool Trace => IsException && Actual is TupleTerm { Items: [Atom { Name: Error }, _, _, var trace] }
        && trace.Equals(((TupleTerm)Test.Expected).Items[3]);
    internal bool Result => IsException
        ? Actual is TupleTerm { Items: [Atom { Name: Error }, _, _, _] } observed
            && observed.Items.Take(3).SequenceEqual(((TupleTerm)Test.Expected).Items.Take(3))
        : Match;

    private static async Task<Term> Call(ProcessContext context, Term[] arguments, string operation)
    {
        try
        {
            Term value = await context.Runtime.Modules.Call(
                context,
                Maps,
                operation,
                arguments
            );

            return Term.Tuple(Term.A(Value), value);
        }
        catch (ErlangException error)
        {
            return Term.Tuple(
                Term.A(Error),
                Term.A(error.ExceptionClass),
                error.Reason,
                error.StackTraceTerm
            );
        }
    }

    internal static async Task<MapFoldObservation[]> Run(ProcessRuntime runtime, MapFoldCase[] tests, string operation)
    {
        var done = new TaskCompletionSource<MapFoldObservation[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = runtime.Spawn(async context =>
        {
            try
            {
                var results = new List<MapFoldObservation>();
                foreach (var test in tests)
                    results.Add(new(test, await Call(context, test.Arguments, operation)));
                done.TrySetResult(results.ToArray());
            }
            catch (Exception error)
            {
                done.TrySetException(error);
            }

            return Nil.Value;
        });
        var first = await Task.WhenAny(done.Task, worker.Completion).WaitAsync(MapFoldNames.Timeout);
        if (!done.Task.IsCompleted)
        {
            await first;
            throw new InvalidDataException(Invalid);
        }
        var observations = await done.Task;
        await worker.Completion.WaitAsync(MapFoldNames.Timeout);

        return observations;
    }
}
