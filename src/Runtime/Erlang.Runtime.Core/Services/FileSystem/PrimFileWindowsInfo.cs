using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Erlang;

internal static class PrimFileWindowsInfo
{
    internal static Term Run(Term term, Term follow, CancellationToken cancellation)
    {
        PrimFileWindowsOperations.Require(cancellation);
        if (follow is not Integer number || number.Value < int.MinValue || number.Value > int.MaxValue)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (!PrimFileWindowsPaths.Marshal(term, out string path, out string error))
            return PrimFileWindowsErrors.Tuple(error);

        return Read(path, number.Value != 0, cancellation);
    }

    internal static ulong SizeFromHandle(SafeFileHandle handle, CancellationToken cancellation)
    {
        uint required = PrimFileWindowsNative.FinalPath(
            handle,
            null,
            0,
            0
        );
        if (required == 0) return 0;
        var resolved = new char[checked((int)required)];
        uint actual = PrimFileWindowsNative.FinalPath(
            handle,
            resolved,
            required,
            0
        );
        if (actual == 0 || actual >= required) return 0;
        if (PrimFileWindowsNative.Information(handle, out var info)) return info.Size;
        string path = new string(resolved, 0, (int)actual);
        if (PrimFileWindowsPaths.Root(path)
            && Read(path, false, cancellation) is TupleTerm { Items.Count: PrimFileWindowsNames.FileInfoArity } tuple
            && tuple.Items[1] is Integer size && size.Value >= 0 && size.Value <= ulong.MaxValue)
            return (ulong)size.Value;

        return 0;
    }

    private static bool NameSurrogate(string path)
    {
        using var handle = PrimFileWindowsNative.Open(
            path,
            PrimFileWindowsNames.GenericRead,
            PrimFileWindowsNames.ShareAll,
            IntPtr.Zero,
            PrimFileWindowsNames.OpenExisting,
            PrimFileWindowsNames.OpenReparse | PrimFileWindowsNames.BackupSemantics,
            IntPtr.Zero
        );
        if (handle.IsInvalid) return false;
        var data = new byte[PrimFileWindowsNames.ReparseTagProbeBytes];
        bool success = PrimFileWindowsNative.DeviceControl(
            handle,
            PrimFileWindowsNames.GetReparsePoint,
            IntPtr.Zero,
            0,
            data,
            (uint)data.Length,
            out _,
            IntPtr.Zero
        );
        int error = Marshal.GetLastPInvokeError();

        return (success || error == PrimFileWindowsNames.MoreData)
            && (BinaryPrimitives.ReadUInt32LittleEndian(data) & PrimFileWindowsNames.NameSurrogate) != 0;
    }

    private static Term Read(string path, bool follow, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        uint attributes = PrimFileWindowsNative.Attributes(path);
        int error = Marshal.GetLastPInvokeError();
        PrimFileInformation info = default;
        bool link = false;
        long access = 0, write = 0, creation = 0;
        bool root = PrimFileWindowsPaths.Root(path);
        if (attributes == PrimFileWindowsNames.InvalidAttributes)
        {
            if (!root || error != PrimFileWindowsNames.BadNetPath) return PrimFileWindowsErrors.Last(error);
            info.Attributes = PrimFileWindowsNames.DirectoryAttribute;
        }
        else if (root)
            info.Attributes = attributes;
        else
        {
            if ((attributes & PrimFileWindowsNames.ReparseAttribute) != 0) link = NameSurrogate(path);
            uint flags = PrimFileWindowsNames.BackupSemantics;
            if (!follow && link) flags |= PrimFileWindowsNames.OpenReparse;
            using var handle = PrimFileWindowsNative.Open(
                path,
                PrimFileWindowsNames.GenericRead,
                PrimFileWindowsNames.ShareAll,
                IntPtr.Zero,
                PrimFileWindowsNames.OpenExisting,
                flags,
                IntPtr.Zero
            );
            error = Marshal.GetLastPInvokeError();
            if (handle.IsInvalid) return PrimFileWindowsErrors.Last(error);
            if (follow && link)
            {
                uint required = PrimFileWindowsNative.FinalPath(
                    handle,
                    null,
                    0,
                    0
                );
                error = Marshal.GetLastPInvokeError();
                if (required == 0) return PrimFileWindowsErrors.Last(error);
                var resolved = new char[checked((int)required)];
                uint actual = PrimFileWindowsNative.FinalPath(
                    handle,
                    resolved,
                    required,
                    0
                );
                error = Marshal.GetLastPInvokeError();
                if (actual == 0 || actual >= required) return PrimFileWindowsErrors.Last(error);
                // Match actual followed handle path, then query that target without
                // following another link. The source does the same recursion.
                handle.Dispose();

                return Read(new string(resolved, 0, (int)actual), false, cancellation);
            }
            _ = PrimFileWindowsNative.Information(handle, out info);
            write = Epoch(info.Write);
            access = Epoch(info.Access);
            creation = Epoch(info.Creation);
            if (write == -PrimFileWindowsNames.EpochDifference) write = 0;
            if (access == -PrimFileWindowsNames.EpochDifference) access = write;
            if (creation == -PrimFileWindowsNames.EpochDifference) creation = write;
        }

        return Build(
            info,
            path,
            link,
            access,
            write,
            creation
        );
    }

    internal static Term ReadHandle(SafeFileHandle handle, string path, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!PrimFileWindowsNative.Information(handle, out var info))
        {
            return PrimFileWindowsErrors.Last(Marshal.GetLastPInvokeError());
        }
        long write = Epoch(info.Write);
        long access = Epoch(info.Access);
        long creation = Epoch(info.Creation);
        if (write == -PrimFileWindowsNames.EpochDifference)
        {
            write = 0;
        }
        if (access == -PrimFileWindowsNames.EpochDifference)
        {
            access = write;
        }
        if (creation == -PrimFileWindowsNames.EpochDifference)
        {
            creation = write;
        }

        return Build(
            info,
            path,
            false,
            access,
            write,
            creation
        );
    }

    private static Term Build(
        PrimFileInformation info,
        string path,
        bool link,
        long access,
        long write,
        long creation
    )
    {
        string type;
        uint mode;
        if (link)
        {
            type = PrimFileWindowsNames.Symlink;
            mode = PrimFileWindowsNames.RegularMode;
        }
        else if ((info.Attributes & PrimFileWindowsNames.DirectoryAttribute) != 0)
        {
            type = PrimFileWindowsNames.Directory;
            mode = PrimFileWindowsNames.DirectoryMode | PrimFileWindowsNames.OwnerExecute;
        }
        else
        {
            type = PrimFileWindowsNames.Regular;
            mode = PrimFileWindowsNames.RegularMode;
            if (Executable(path)) mode |= PrimFileWindowsNames.OwnerExecute;
        }
        bool writable = (info.Attributes & PrimFileWindowsNames.ReadOnlyAttribute) == 0;
        mode |= writable ? PrimFileWindowsNames.OwnerRead | PrimFileWindowsNames.OwnerWrite : PrimFileWindowsNames.OwnerRead;
        mode |= (mode & PrimFileWindowsNames.OwnerMask) >> PrimFileWindowsNames.PermissionGroupBits;
        mode |= (mode & PrimFileWindowsNames.OwnerMask) >> (2 * PrimFileWindowsNames.PermissionGroupBits);

        return Term.Tuple(
            Term.A(PrimFileWindowsNames.FileInfo),
            new Integer(info.Size),
            Term.A(type),
            Term.A(writable ? PrimFileWindowsNames.ReadWrite : PrimFileWindowsNames.ReadOnly),
            Term.I(Clamp(access)),
            Term.I(Clamp(write)),
            Term.I(Clamp(creation)),
            Term.I(mode),
            Term.I(Math.Max(1u, info.Links)),
            Term.I(PrimFileWindowsPaths.Drive(path)),
            Term.I(0),
            Term.I(0),
            Term.I(0),
            Term.I(0)
        );
    }

    private static long Epoch(PrimFileTime time)
    {
        ulong bits = time.Bits == ulong.MaxValue ? 0 : time.Bits;

        return (long)(bits / PrimFileWindowsNames.TicksPerSecond) - PrimFileWindowsNames.EpochDifference;
    }

    private static long Clamp(long value)
        => Math.Clamp(value, PrimFileWindowsNames.MinimumTime, PrimFileWindowsNames.MaximumTime);

    private static bool Executable(string path)
        => path.EndsWith(PrimFileWindowsNames.Executable, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(PrimFileWindowsNames.Command, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(PrimFileWindowsNames.Batch, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(PrimFileWindowsNames.Com, StringComparison.OrdinalIgnoreCase);
}
