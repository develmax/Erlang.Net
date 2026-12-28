namespace Erlang;

internal static class EtsSelectRows
{
    internal static TupleTerm[] Materialize(RuntimeEtsReadLease?[] leases, CancellationToken cancellation)
    {
        var result = new TupleTerm[leases.Length];
        for (int index = 0; index < leases.Length; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            result[index] = (TupleTerm)leases[index]!.Materialize(cancellation);
        }

        return result;
    }

    internal static void Release(RuntimeEtsReadLease?[] leases, Exception? original)
    {
        List<Exception>? failures = null;
        foreach (var lease in leases)
        {
            try
            {
                lease?.Dispose();
            }
            catch (Exception cleanup)
            {
                failures ??= original is null ? [] : [original];
                failures.Add(cleanup);
            }
        }
        if (failures is not null) throw new AggregateException(failures);
    }
}
