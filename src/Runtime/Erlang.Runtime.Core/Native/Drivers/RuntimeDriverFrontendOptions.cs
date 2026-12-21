namespace Erlang;

public sealed class RuntimeDriverFrontendOptions
{
    public RuntimeDriverFrontendOptions(
        string packageManifest,
        string packageSha256,
        int asyncThreads = RuntimeDriverFrontendOptionNames.DefaultAsyncThreads,
        TimeSpan? startupTimeout = null,
        TimeSpan? shutdownTimeout = null,
        int maximumFrameBytes = RuntimeDriverFrontendOptionNames.DefaultFrameBytes
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageManifest);
        ArgumentNullException.ThrowIfNull(packageSha256);
        if (packageSha256.Length != RuntimeDriverFrontendOptionNames.PackageDigestHexLength || !packageSha256.All(value => value is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
            throw new ArgumentException(RuntimeDriverFrontendOptionNames.InvalidHash, nameof(packageSha256));
        if (asyncThreads < 0 || asyncThreads > RuntimeDriverFrontendOptionNames.MaximumAsyncThreads)
            throw new ArgumentOutOfRangeException(nameof(asyncThreads));
        TimeSpan startup = startupTimeout ?? RuntimeDriverFrontendOptionNames.DefaultStartupTimeout;
        TimeSpan shutdown = shutdownTimeout ?? RuntimeDriverFrontendOptionNames.DefaultShutdownTimeout;
        if (startup <= TimeSpan.Zero || startup.TotalMilliseconds > uint.MaxValue - 1) throw new ArgumentOutOfRangeException(nameof(startupTimeout));
        if (shutdown <= TimeSpan.Zero || shutdown.TotalMilliseconds > uint.MaxValue - 1) throw new ArgumentOutOfRangeException(nameof(shutdownTimeout));
        if (maximumFrameBytes < ErlDriverHostNames.MinimumFrameBytes) throw new ArgumentOutOfRangeException(nameof(maximumFrameBytes));
        PackageManifest = Path.GetFullPath(packageManifest);
        PackageSha256 = packageSha256.ToUpperInvariant();
        AsyncThreads = asyncThreads;
        StartupTimeout = startup;
        ShutdownTimeout = shutdown;
        MaximumFrameBytes = maximumFrameBytes;
    }

    public string PackageManifest { get; }
    public string PackageSha256 { get; }
    public int AsyncThreads { get; }
    public TimeSpan StartupTimeout { get; }
    public TimeSpan ShutdownTimeout { get; }
    public int MaximumFrameBytes { get; }

    internal DriverFrontendConfiguration Bind(ProcessRuntime runtime, CancellationToken cancellation)
        => RuntimeDriverPackageAdmission.Bind(this, runtime, cancellation);
}
