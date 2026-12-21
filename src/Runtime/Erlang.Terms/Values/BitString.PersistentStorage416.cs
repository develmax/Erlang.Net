namespace Erlang;

public sealed partial class BitString
{
    internal PersistentBinarySlice CapturePersistentSlice416()
    {
        ResourceBitsRead read = CaptureResourceBits577();
        // Revoke the actual append writer before retaining its offheap storage.
        backing.Pin();

        return new(backing.IsReference ? new PersistentBinaryBacking(backing) : null,
            backing.IsReference ? read.BitOffset : 0, read.BitLength);
    }

    internal static BitString FromPersistentBacking416(BinaryBacking storage, long offset, int count)
    {
        if (offset < 0 || count < 0 || offset > (long)storage.Length524 * BitStringLayout.BitsPerByte - count)
            throw new InvalidDataException(PersistentBinaryStorageNames.InvalidRange);

        return new(storage, offset, count);
    }
}
