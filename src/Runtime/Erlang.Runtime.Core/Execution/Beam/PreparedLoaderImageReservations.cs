namespace Erlang;

internal sealed class PreparedLoaderImageReservations(int capacity) : IDisposable
{
    private PreparedLoaderReservation?[]? held = new PreparedLoaderReservation[capacity];
    private readonly List<Exception> failures = new(capacity);

    internal void Set807(int index, PreparedLoaderReservation reservation)
        => held![index] = reservation;

    public void Dispose()
    {
        PreparedLoaderReservation?[]? selected = Interlocked.Exchange(ref held, null);
        if (selected is null) return;
        foreach (PreparedLoaderReservation? reservation in selected)
            try
            {
                reservation?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
        if (failures.Count != 0) throw new AggregateException(failures);
    }
}
