// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 win_prim_file.c and unix_prim_file.c efile_read_link.
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Erlang;

internal static class PrimFileReadLink
{
    private const string UnixEntry = "readlink";

    [DllImport(PrimFileDeleteNames.UnixLibrary, EntryPoint = UnixEntry, SetLastError = true)]
    private static extern nint ReadUnix(byte[] path, [Out] byte[] buffer, nuint size);

    internal static Term Read(Term name, CancellationToken cancellation)
    {
        if (OperatingSystem.IsWindows())
            return ReadWindows(name, cancellation);
        var path = PrimFileUnixPaths.Marshal(name);
        if (path is null)
            return Error(PrimFileDeleteNames.Invalid);
        // POSIX readlink returns raw bytes and omits a trailing NUL.
        var buffer = new byte[PrimFilePosixNames.InitialBufferBytes];
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            var size = ReadUnix(path, buffer, (nuint)buffer.Length);
            if (size < 0)
                return Error(PrimFileUnixErrno.Error(Marshal.GetLastPInvokeError(), OperatingSystem.IsMacOS()));
            if (size < buffer.Length)
                return Term.Tuple(Term.A(CommonAtomNames.Ok), new BitString(buffer.AsSpan(0, (int)size)));
            buffer = new byte[checked(buffer.Length * 2)];
        }
    }

    private static Term Error(string name) => Term.Tuple(Term.A(CommonAtomNames.Error), Term.A(name));

    private static Term ReadWindows(Term term, CancellationToken cancellation)
    {
        PrimFileWindowsOperations.Require(cancellation);
        if (!PrimFileWindowsPaths.Marshal(term, out var path, out var error))
            return PrimFileWindowsErrors.Tuple(error);
        uint flags = PrimFileWindowsNative.Attributes(path);
        if (flags == PrimFileWindowsNames.InvalidAttributes)
            return PrimFileWindowsErrors.Last(Marshal.GetLastPInvokeError());
        if ((flags & PrimFileWindowsNames.ReparseAttribute) == 0 || !PrimFileWindowsInfo.NameSurrogate(path))
            return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Invalid);

        using var handle = PrimFileWindowsNative.Open(
            path,
            PrimFileWindowsNames.GenericRead,
            PrimFileWindowsNames.ShareAll,
            IntPtr.Zero,
            PrimFileWindowsNames.OpenExisting,
            PrimFileWindowsNames.BackupSemantics,
            IntPtr.Zero
        );
        if (handle.IsInvalid)
            return PrimFileWindowsErrors.Last(Marshal.GetLastPInvokeError());
        if (!Resolve(handle, out var resolved, out int code))
            return PrimFileWindowsErrors.Last(code);

        return PrimFileWindowsErrors.Ok(new BitString(PrimFileWindowsPaths.Bytes(PrimFileWindowsPaths.NormalizeResult(resolved))));
    }

    internal static bool Resolve(SafeFileHandle handle, out string path, out int code)
    {
        path = string.Empty;
        uint required = PrimFileWindowsNative.FinalPath(
            handle,
            null,
            0,
            0
        );
        code = Marshal.GetLastPInvokeError();
        if (required == 0)
            return false;
        var resolved = new char[checked((int)required)];
        uint actual = PrimFileWindowsNative.FinalPath(
            handle,
            resolved,
            required,
            0
        );
        code = Marshal.GetLastPInvokeError();
        if (actual == 0 || actual >= required)
            return false;
        path = new string(resolved, 0, (int)actual);

        return true;
    }
}
