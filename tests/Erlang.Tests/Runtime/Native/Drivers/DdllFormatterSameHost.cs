using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class DdllFormatterSameHost
{

    internal static string ProfileIdentity()
        => Environment.GetEnvironmentVariable(DdllFormatterSameHostNames.ProfileVariable) ?? DdllFormatterSameHostNames.HistoricalProfile;

    internal static byte[] Expected(string file)
    {
        string? profile = Environment.GetEnvironmentVariable(DdllFormatterSameHostNames.ProfileVariable);
        string? hash = Environment.GetEnvironmentVariable(DdllFormatterSameHostNames.HashVariable);
        if (profile is null)
        {
            // Historical local cohort remains immutable; clean CI must opt into its
            // actual same-host native oracle rather than silently compare another OS.
            Require(hash is null && Environment.GetEnvironmentVariable(DdllFormatterSameHostNames.GitHubActionsVariable) != DdllFormatterSameHostNames.CiEnabledValue);

            return DdllErrorOriginalAccess.Resource(file);
        }
        Require(hash is not null && Path.IsPathFullyQualified(profile));
        byte[] proof = File.ReadAllBytes(profile);
        Require(Convert.ToHexString(SHA256.HashData(proof)) == hash);
        using JsonDocument document = JsonDocument.Parse(proof);
        JsonElement root = document.RootElement;
        Require(root.GetProperty(DdllFormatterSameHostNames.FieldPassed).GetBoolean()
            && root.GetProperty(DdllFormatterSameHostNames.FieldSettled).GetBoolean()
            && root.GetProperty(DdllFormatterSameHostNames.FieldPin).GetString() == DdllFormatterSameHostNames.Pin
            && root.GetProperty(DdllFormatterSameHostNames.FieldWholeRows).GetInt32() == DdllErrorOriginalNames.WholeRows
            && root.GetProperty(DdllFormatterSameHostNames.FieldProviderFiles).GetInt32() == DdllFormatterSameHostNames.ProviderFileCount
            && root.GetProperty(DdllFormatterSameHostNames.FieldProviderBeforeEqual).GetBoolean()
            && root.GetProperty(DdllFormatterSameHostNames.FieldProviderAfterEqual).GetBoolean()
            && !root.GetProperty(DdllFormatterSameHostNames.FieldCompilerUsed).GetBoolean()
            && !root.GetProperty(DdllFormatterSameHostNames.FieldProjection).GetBoolean()
            && !root.GetProperty(DdllFormatterSameHostNames.FieldHistoricalGoldenRewritten).GetBoolean()
            && root.GetProperty(DdllFormatterSameHostNames.FieldErrors).GetArrayLength() == 0
            && root.GetProperty(DdllFormatterSameHostNames.FieldHost).GetString() == Environment.GetEnvironmentVariable(DdllFormatterSameHostNames.ComputerNameVariable)
            && root.GetProperty(DdllFormatterSameHostNames.FieldGitHubRunId).GetString() == Environment.GetEnvironmentVariable(DdllFormatterSameHostNames.GitHubRunVariable));
        Require(root.GetProperty(DdllFormatterSameHostNames.FieldWorkerSha256).GetString()
            == Convert.ToHexString(SHA256.HashData(DdllErrorOriginalAccess.Resource(DdllFormatterSameHostNames.Worker))));
        string directory = Path.GetDirectoryName(Path.GetFullPath(profile))!;
        JsonElement files = root.GetProperty(DdllFormatterSameHostNames.FieldFiles);
        // Authenticate every captured artifact, including real process settlement
        // and native stock-module authority, before consuming either full outcome.
        foreach (JsonProperty entry in files.EnumerateObject())
        {
            string full = Path.GetFullPath(Path.Combine(directory, entry.Name));
            Require(full.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(full))) == entry.Value.GetString());
        }
        foreach (string required in new[] { DdllErrorOriginalNames.Values, DdllErrorOriginalNames.StackValues, DdllFormatterSameHostNames.AuthorityFile, DdllFormatterSameHostNames.SettlementFile, DdllFormatterSameHostNames.CapturedWorker })
            Require(files.TryGetProperty(required, out _));
        using JsonDocument settlement = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, DdllFormatterSameHostNames.SettlementFile)));
        JsonElement exit = settlement.RootElement;
        Require(exit.GetProperty(DdllFormatterSameHostNames.FieldSettled).GetBoolean() && !exit.GetProperty(DdllFormatterSameHostNames.FieldTimedOut).GetBoolean()
            && exit.GetProperty(DdllFormatterSameHostNames.FieldExitCode).GetInt32() == 0 && exit.GetProperty(DdllFormatterSameHostNames.FieldFailures).GetArrayLength() == 0);
        Require(file == DdllErrorOriginalNames.Values || file == DdllErrorOriginalNames.StackValues);

        return File.ReadAllBytes(Path.Combine(directory, file));
    }

    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException(DdllFormatterSameHostNames.Failure);
    }
}
