using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Erlang;

// One dedicated reader and serialized writers; diagnostics use separate child
// stdout/stderr, never this actual pipe. Session owner must join its reader and
// fail every pending invocation on transport failure before releasing images.
internal sealed class ErlDriverHostPipe : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private readonly Stream stream;
    private readonly string session;
    private readonly int maximumFrameBytes;
    private readonly SemaphoreSlim writer = new(1, 1);
    private int closed;

    internal ErlDriverHostPipe(Stream stream, string session, int maximumFrameBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrEmpty(session);
        if (!stream.CanRead || !stream.CanWrite || maximumFrameBytes < ErlDriverHostNames.MinimumFrameBytes)
            throw new ArgumentException(ErlDriverHostNames.InvalidFrame);
        this.stream = stream;
        this.session = session;
        this.maximumFrameBytes = maximumFrameBytes;
    }

    internal async ValueTask WriteAsync(ErlDriverHostFrame value, CancellationToken cancellation)
    {
        Validate(value);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        if (bytes.Length > maximumFrameBytes)
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        byte[] length = new byte[ErlDriverHostNames.LengthBytes];
        BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
        await writer.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closed) != 0, ErlDriverHostNames.Closed);
            try
            {
                await stream.WriteAsync(length, cancellation).ConfigureAwait(false);
                await stream.WriteAsync(bytes, cancellation).ConfigureAwait(false);
                await stream.FlushAsync(cancellation).ConfigureAwait(false);
            }
            catch (Exception primary)
            {
                // A canceled partial write cannot be reused as a different frame.
                try
                {
                    Close();
                }
                catch (Exception cleanup)
                {
                    throw new AggregateException(primary, cleanup);
                }
                throw;
            }
        }
        finally
        {
            writer.Release();
        }
    }

    internal async ValueTask<ErlDriverHostFrame> ReadAsync(CancellationToken cancellation)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref closed) != 0, ErlDriverHostNames.Closed);
        try
        {
            byte[] length = new byte[ErlDriverHostNames.LengthBytes];
            await stream.ReadExactlyAsync(length, cancellation).ConfigureAwait(false);
            int count = BinaryPrimitives.ReadInt32LittleEndian(length);
            if (count <= 0 || count > maximumFrameBytes)
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            byte[] bytes = new byte[count];
            await stream.ReadExactlyAsync(bytes, cancellation).ConfigureAwait(false);
            ErlDriverHostFrame value = JsonSerializer.Deserialize<ErlDriverHostFrame>(bytes, Json)
                ?? throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            Validate(value);

            return value;
        }
        catch (Exception primary)
        {
            try
            {
                Close();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(primary, cleanup);
            }
            throw;
        }
    }

    private void Validate(ErlDriverHostFrame value)
    {
        if (value.Version != ErlDriverHostNames.Version || value.Session != session
            || !Enum.IsDefined(value.Kind) || !Enum.IsDefined(value.Operation))
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
    }

    private void Close()
    {
        if (Interlocked.Exchange(ref closed, 1) == 0) stream.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        Close();

        return ValueTask.CompletedTask;
    }
}
