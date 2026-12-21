namespace Erlang.Tests;

internal static class ManagedCaptureEvidence
{
    internal static async Task RequireReturnedAsync(Func<Task> writeWitness, bool returned)
    {
        try
        {
            await writeWitness();
        }
        catch (Exception diagnostic)
        {
            if (!returned)
                throw new AggregateException(
                    new InvalidOperationException(ManagedContractBatchNames.WorkerUnexpectedFailure),
                    diagnostic
                );

            throw;
        }
        if (!returned)
            throw new InvalidOperationException(ManagedContractBatchNames.WorkerUnexpectedFailure);
    }
}
