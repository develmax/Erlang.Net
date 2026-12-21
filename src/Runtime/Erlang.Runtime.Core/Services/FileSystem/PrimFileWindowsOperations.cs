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

    internal static Term ReadFile(Term path, CancellationToken cancellation)
        => PrimFileWindowsRead.Run(path, cancellation);

    internal static Term ReadInfo(Term path, Term follow, CancellationToken cancellation)
        => PrimFileWindowsInfo.Run(path, follow, cancellation);

    internal static Term ListDir(Term path, CancellationToken cancellation)
        => PrimFileWindowsDirectory.Run(path, cancellation);
}
