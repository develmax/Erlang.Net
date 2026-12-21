namespace Erlang;

internal sealed class ErlDriverQueueServices
{
    private readonly Func<nint, ErlDriverPortReadLease?> acquire;
    private readonly ErlDriverServiceFault fault;

    internal ErlDriverQueueServices(Func<nint, ErlDriverPortReadLease?> acquire, ErlDriverServiceFault fault)
    {
        this.acquire = acquire;
        this.fault = fault;
        Callbacks = new Dictionary<string, Delegate>(StringComparer.Ordinal)
        {
            [nameof(ErlDriverCallbackTypes.driver_enq)] = new ErlDriverCallbackTypes.driver_enq(Enqueue),
            [nameof(ErlDriverCallbackTypes.driver_pushq)] = new ErlDriverCallbackTypes.driver_pushq(Push),
            [nameof(ErlDriverCallbackTypes.driver_deq)] = new ErlDriverCallbackTypes.driver_deq(Dequeue),
            [nameof(ErlDriverCallbackTypes.driver_sizeq)] = new ErlDriverCallbackTypes.driver_sizeq(Size),
            [nameof(ErlDriverCallbackTypes.driver_enq_bin)] = new ErlDriverCallbackTypes.driver_enq_bin(EnqueueBinary),
            [nameof(ErlDriverCallbackTypes.driver_pushq_bin)] = new ErlDriverCallbackTypes.driver_pushq_bin(PushBinary),
            [nameof(ErlDriverCallbackTypes.driver_peekqv)] = new ErlDriverCallbackTypes.driver_peekqv(PeekVector),
            [nameof(ErlDriverCallbackTypes.driver_peekq)] = new ErlDriverCallbackTypes.driver_peekq(Peek),
            [nameof(ErlDriverCallbackTypes.driver_enqv)] = new ErlDriverCallbackTypes.driver_enqv(EnqueueVector),
            [nameof(ErlDriverCallbackTypes.driver_pushqv)] = new ErlDriverCallbackTypes.driver_pushqv(PushVector)
        };
    }

    internal IReadOnlyDictionary<string, Delegate> Callbacks { get; }

    private T Use<T>(nint port, Func<ErlDriverQueue, T> body, T invalid)
    {
        try
        {
            using var lease = acquire(port);
            if (lease is null) return invalid;

            return body(lease.Port.Queue);
        }
        catch (OutOfMemoryException)
        {
            return invalid;
        }
        catch (InvalidDataException)
        {
            return invalid;
        }
        catch (ObjectDisposedException)
        {
            return invalid;
        }
        catch (Exception error)
        {
            fault.Record(error);

            return invalid;
        }
    }

    private int Enqueue(nint port, nint bytes, nuint size)
        => Use(port, queue =>
 {
     queue.EnqueueBytes(bytes, size, false);

     return 0;
 }, -1);

    private int Push(nint port, nint bytes, nuint size)
        => Use(port, queue =>
 {
     queue.EnqueueBytes(bytes, size, true);

     return 0;
 }, -1);

    private int EnqueueBinary(
        nint port,
        nint binary,
        nuint offset,
        nuint size
    )
        => Use(port, queue =>
 {
     queue.EnqueueBinary(
         binary,
         offset,
         size,
         false
     );

     return 0;
 }, -1);

    private int PushBinary(
        nint port,
        nint binary,
        nuint offset,
        nuint size
    )
        => Use(port, queue =>
 {
     queue.EnqueueBinary(
         binary,
         offset,
         size,
         true
     );

     return 0;
 }, -1);

    private int EnqueueVector(nint port, nint vector, nuint skip)
        => Use(port, queue =>
 {
     queue.EnqueueVector(vector, skip, false);

     return 0;
 }, -1);

    private int PushVector(nint port, nint vector, nuint skip)
        => Use(port, queue =>
 {
     queue.EnqueueVector(vector, skip, true);

     return 0;
 }, -1);

    private nuint Dequeue(nint port, nuint size) => Use(port, queue => queue.Dequeue(size), nuint.MaxValue);

    private nuint Size(nint port) => Use(port, queue => queue.Size, nuint.MaxValue);

    private nuint PeekVector(nint port, nint vector) => Use(port, queue => queue.PeekVector(vector), nuint.MaxValue);

    private nint Peek(nint port, nint count) => Use(port, queue => queue.Peek(count), nint.Zero);
}
