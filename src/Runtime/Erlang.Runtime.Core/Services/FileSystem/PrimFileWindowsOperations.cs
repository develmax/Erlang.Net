namespace Erlang;

internal static class PrimFileWindowsOperations
{
    internal static void Require(CancellationToken cancellation)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException(PrimFileWindowsNames.UnsupportedPlatform);
        cancellation.ThrowIfCancellationRequested();
    }

    internal static Term GetCwd(CancellationToken cancellation)
    {
        Require(cancellation);
        var path = new char[PrimFileWindowsNames.MaxPath];
        if (PrimFileWindowsNative.WorkingDirectory(0, path, path.Length) == IntPtr.Zero)
            return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);
        int length = Array.IndexOf(path, '\0');
        if (length < 0) throw new InvalidOperationException();

        return PrimFileWindowsErrors.Ok(new BitString(PrimFileWindowsPaths.Bytes(
            PrimFileWindowsPaths.NormalizeResult(new string(path, 0, length)))));
    }

    internal static Term GetDeviceCwd(char drive, CancellationToken cancellation)
    {
        Require(cancellation);
        // See OTP win_prim_file.c is_valid_drive and efile_get_device_cwd.
        // The CRT aborts on invalid or just-unmounted drives. Resolve the
        // drive-relative name with the Windows full-path API instead.
        try
        {
            string prefix = drive + ":";
            if (new DriveInfo(prefix).DriveType is DriveType.Unknown or DriveType.NoRootDirectory)
                return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);

            string path = Path.GetFullPath(prefix + ".");
            if (path.Length >= PrimFileWindowsNames.MaxPath)
                return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);

            return PrimFileWindowsErrors.Ok(new BitString(PrimFileWindowsPaths.Bytes(
                PrimFileWindowsPaths.NormalizeResult(path))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);
        }
    }

    internal static Term ReadFile(Term path, CancellationToken cancellation)
        => PrimFileWindowsRead.Run(path, cancellation);

    internal static Term ReadInfo(Term path, Term follow, CancellationToken cancellation)
        => PrimFileWindowsInfo.Run(path, follow, cancellation);

    internal static Term ListDir(Term path, CancellationToken cancellation)
        => PrimFileWindowsDirectory.Run(path, cancellation);
}
