namespace Erlang;

internal sealed unsafe partial class NativeResourcePayload
{
    internal NativeBinaryInfoRow ReadBinaryInfo822(nint expectedBinary)
    {
        lock (gate)
        {
            RequireLive524();
            if (allocation == 0 || allocation != expectedBinary)
                throw new InvalidOperationException(NativeBinaryInfoNames.Invalid);
            var header = (NativeResourceMagicHeader*)allocation;
            if (header->Flags != NativeResourceMagic.Magic || header->RefCount <= 0)
                throw new InvalidOperationException(NativeBinaryInfoNames.Invalid);

            return new(
                checked((ulong)(nuint)allocation),
                checked((ulong)header->OriginalSize),
                header->RefCount
            );
        }
    }
}
