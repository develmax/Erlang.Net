using System.Collections.Frozen;

/// <summary>
/// OTP release source archives contain prebuilt BEAMs. Per-application
/// prebuild.skip files list targets left for the platform build.
/// </summary>
internal static class OtpWindowsPrebuild
{
    private const string ResourcePrefix = "OtpReleaseInputs.prebuild.";
    private const string ResourceSuffix = ".skip";
    private static readonly Lazy<FrozenDictionary<string, FrozenSet<string>>> Exclusions = new(ReadExclusions);

    internal static bool RequiresBuild(string application, string target) =>
        Exclusions.Value.TryGetValue(application, out var entries) && Matches(entries, target);

    internal static bool Matches(IReadOnlySet<string> entries, string target)
    {
        if (entries.Contains(".") || entries.Contains(target))
        {
            return true;
        }

        for (int index = target.IndexOf('/'); index >= 0; index = target.IndexOf('/', index + 1))
        {
            if (entries.Contains(target[..index]))
            {
                return true;
            }
        }

        return false;
    }

    private static FrozenDictionary<string, FrozenSet<string>> ReadExclusions()
    {
        var assembly = typeof(OtpWindowsPrebuild).Assembly;
        var exclusions = new Dictionary<string, FrozenSet<string>>(StringComparer.Ordinal);
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(ResourcePrefix, StringComparison.Ordinal)
                || !resource.EndsWith(ResourceSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            string application = resource[ResourcePrefix.Length..^ResourceSuffix.Length];
            using var stream = assembly.GetManifestResourceStream(resource) ?? throw new InvalidDataException(resource);
            using var reader = new StreamReader(stream);
            var paths = new HashSet<string>(StringComparer.Ordinal);
            while (reader.ReadLine() is { } entry)
            {
                if (entry.Trim() is { Length: > 0 } path && !path.StartsWith('#'))
                {
                    paths.Add(path);
                }
            }

            exclusions.Add(application, paths.ToFrozenSet(StringComparer.Ordinal));
        }

        return exclusions.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
