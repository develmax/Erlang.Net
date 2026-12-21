using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang;

internal static class ReAdmission
{
    internal static string Validate(string admissionPath)
    {
        using var admission = JsonDocument.Parse(File.ReadAllBytes(admissionPath));
        var root = admission.RootElement;
        if (root.GetProperty(ReProtocolNames.SourceCommit).GetString() != ReProtocolNames.PinnedCommit || root.GetProperty(ReProtocolNames.ReleaseTag).GetString() != ReProtocolNames.OTP2911)
            throw new InvalidOperationException(ReDiagnosticNames.ForeignOriginalProvider);
        var folder = Path.GetFullPath(root.GetProperty(ReProtocolNames.InstalledOtpRoot).GetString()!);
        var manifestPath = root.GetProperty(ReProtocolNames.ExecutionManifestPath).GetString()!;
        if (Hash(manifestPath) != root.GetProperty(ReProtocolNames.ExecutionManifestSha256).GetString()) throw new InvalidOperationException(ReDiagnosticNames.OriginalManifestChanged);
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
        if (manifest.RootElement.GetArrayLength() != ReProtocolNames.ExecutionFileCount) throw new InvalidOperationException(ReDiagnosticNames.OriginalClosureCountChanged);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in manifest.RootElement.EnumerateArray())
        {
            string relative = row.GetProperty(ReProtocolNames.Path).GetString()!;
            string file = Path.GetFullPath(Path.Combine(folder, relative));
            if (!file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !seen.Add(file) || Hash(file) != row.GetProperty(ReProtocolNames.Sha256).GetString())
                throw new InvalidOperationException(ReDiagnosticNames.OriginalClosureChanged);
        }
        if (!Directory.EnumerateFiles(folder, ReProtocolNames.AllFilesPattern, SearchOption.AllDirectories).All(file => seen.Contains(Path.GetFullPath(file))))
            throw new InvalidOperationException(ReDiagnosticNames.UnexpectedOriginalClosureFile);

        return Path.Combine(
            folder,
            ReProtocolNames.Erts171,
            ReProtocolNames.Bin,
            ReProtocolNames.BeamSmpDll
        );
    }

    private static string Hash(string file)
    {
        using var stream = File.OpenRead(file);

        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
