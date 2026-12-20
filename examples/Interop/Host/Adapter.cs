using Erlang;

internal static class Adapter
{
    public static async ValueTask<Term> Call(Term term, TaskCompletionSource entered, CancellationToken token)
    {
        if (term is not Integer number || number.Value < int.MinValue || number.Value > int.MaxValue)
            return Term.A(Protocol.Badarg);

        try
        {
            return Term.I(await DoubleAsync((int)number.Value, entered, token));
        }
        catch (OverflowException)
        {
            return Term.A(Protocol.Overflow);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Term.A(Protocol.Cancelled);
        }
    }

    private static async Task<int> DoubleAsync(int value, TaskCompletionSource entered, CancellationToken token)
    {
        if (value == 0)
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
        }

        return checked(value * 2);
    }
}
