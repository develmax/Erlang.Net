using System.Runtime.InteropServices;

namespace Erlang;

internal static class PrimFileWindowsRead
{
    internal static unsafe Term Run(Term term, CancellationToken cancellation)
    {
        PrimFileWindowsOperations.Require(cancellation);
        if (!PrimFileWindowsPaths.Marshal(term, out string path, out string error))
            return PrimFileWindowsErrors.Tuple(error);
        using var handle = PrimFileWindowsNative.Open(
            path,
            PrimFileWindowsNames.GenericRead,
            PrimFileWindowsNames.ShareAll,
            IntPtr.Zero,
            PrimFileWindowsNames.OpenExisting,
            PrimFileWindowsNames.Normal,
            IntPtr.Zero
        );
        int last = Marshal.GetLastPInvokeError();
        if (handle.IsInvalid)
        {
            uint attributes = PrimFileWindowsNative.Attributes(path);
            if (attributes != PrimFileWindowsNames.InvalidAttributes
                && (attributes & PrimFileWindowsNames.DirectoryAttribute) != 0)
                return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.IsDirectory);

            return PrimFileWindowsErrors.Last(last);
        }
        ulong known = PrimFileWindowsInfo.SizeFromHandle(handle, cancellation);
        if (known > (ulong)(int.MaxValue / 8)) throw new NotSupportedException(PrimFileWindowsLimits.BinaryCapacity);
        int size = (int)known;
        var bytes = new byte[size == 0 ? PrimFileWindowsNames.UnknownReadBuffer : size];
        int used = 0;
        for (; ; )
        {
            cancellation.ThrowIfCancellationRequested();
            int block = 0;
            int requested = bytes.Length - used;
            fixed (byte* start = bytes)
            {
                while (block < requested)
                {
                    cancellation.ThrowIfCancellationRequested();
                    bool success = PrimFileWindowsNative.Read(
                        handle,
                        start + used + block,
                        (uint)(requested - block),
                        out uint read,
                        IntPtr.Zero
                    );
                    last = Marshal.GetLastPInvokeError();
                    if (!success && last == PrimFileWindowsLimits.BrokenPipe) break;
                    if (!success && last != PrimFileWindowsLimits.HandleEof)
                        return PrimFileWindowsErrors.Last(last);
                    if (read == 0) break;
                    block += checked((int)read);
                }
            }
            used += block;
            if (block < bytes.Length - used || used == size) break;
            long next = (long)used * 2;
            if (next > int.MaxValue / 8) throw new NotSupportedException(PrimFileWindowsLimits.BinaryCapacity);
            Array.Resize(ref bytes, (int)next);
        }
        if (used != bytes.Length) Array.Resize(ref bytes, used);

        return PrimFileWindowsErrors.Ok(new BitString(bytes));
    }
}
