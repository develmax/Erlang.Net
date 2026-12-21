namespace Erlang;

// Native callbacks are synchronous. The dedicated control reader remains free
// while this physical driver thread waits for the real parent state operation.
internal sealed class ErlDriverPrimitiveProxy : IErlDriverPrimitiveHost
{
    private readonly ErlDriverHostPeer peer;
    public ErlDriverSystemInfo SystemInfo { get; }

    internal ErlDriverPrimitiveProxy(ErlDriverHostPeer peer, ErlDriverSystemInfo systemInfo)
    {
        this.peer = peer;
        SystemInfo = systemInfo;
    }

    private ErlDriverHostFrame Request(ErlDriverPrimitiveCommand command, byte[]? name = null, byte[]? data = null)
        => peer.RequestAsync(
            ErlDriverHostOperation.PrimitiveHost,
            0,
            0,
            0,
            (uint)command,
            name,
            data,
            CancellationToken.None
        ).AsTask().GetAwaiter().GetResult();

    public long GetNowMicroseconds()
    {
        var result = Request(ErlDriverPrimitiveCommand.GetNow);
        if (result.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);

        return ErlDriverPrimitiveWire.Decode<long>(result.Data);
    }

    public long Clock(bool offset, int unit)
    {
        var result = Request(ErlDriverPrimitiveCommand.Clock,
            data: ErlDriverPrimitiveWire.Encode(new ErlDriverClockRequest(offset, unit)));
        if (result.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);

        return ErlDriverPrimitiveWire.Decode<long>(result.Data);
    }

    public string? ReadEnvironment(byte[] nativeKey)
    {
        var result = Request(ErlDriverPrimitiveCommand.ReadEnvironment, nativeKey);
        if (result.NativeResult == -1 && result.Data is null) return null;
        if (result.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);

        return ErlDriverPrimitiveWire.Decode<string>(result.Data);
    }

    public int WriteEnvironment(byte[] nativeKey, byte[] nativeValue)
    {
        var result = Request(ErlDriverPrimitiveCommand.WriteEnvironment, nativeKey, nativeValue);
        if (result.NativeResult is < -1 or > 1 || result.Data is not null)
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);

        return result.NativeResult;
    }
}
