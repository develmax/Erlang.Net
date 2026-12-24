namespace Erlang.Tests;

internal static class StringBackendNames
{
    internal const string ManagedUnicodeTest = "runtime/string/managed-unicode-and-utility-closure";
    internal static readonly TimeSpan ManagedUnicodeDeadline = TimeSpan.FromMinutes(2);
    internal const string ManagedTest = "runtime/string/managed-selection-and-original-contracts";
    internal const string BeamTest = "runtime/string/original-selection-and-original-contracts";
    internal const string ManagedJaroTest = "runtime/string/managed-jaro-indexed-resource-contract";
    internal const string BeamJaroTest = "runtime/string/original-jaro-indexed-resource-contract";
    internal const string JaroWorker = "worker";
    internal const string BeamJaroFailure = "Original Jaro worker failed to reply within its resource test deadline";
    internal static readonly TimeSpan BeamJaroResultDeadline = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan BeamJaroDeadline = BeamJaroResultDeadline + RuntimeNodeFoundationHostActorParameters.Deadline + TimeSpan.FromSeconds(5);
    internal const string JaroFixture = "jaro-regression.etf";
    internal const int CasesPerActorCommand = 16;
    internal const string RefusalTest = "runtime/string/explicit-dependencies-and-no-fallback";
    internal const string Failure = "String backend contract differs from pinned OTP";
    internal const string Prefix = "Erlang.Tests.StringBackend.";
    internal const string Observer = "string_port_cases";
    internal static readonly string[] Dependencies = ["erlang", "lists", "unicode", "unicode_util"];
    internal static readonly IReadOnlyDictionary<string, string> Digests = new Dictionary<string, string>
    {
        ["string"] = "63E9CD6C4C8C0C56E79EAA95944A6AD4FB57D907836CB9670BD404E5CC9FC4D2",
        ["unicode"] = "2495812294976A34AE904E7709B75348F3DDDF3B950413199867A78E093A4379",
        ["unicode_util"] = "76DE12FF7457847D5236C954254359B0F421469FC88AF1BF2817E4B2FAD76F13"
    };
}
