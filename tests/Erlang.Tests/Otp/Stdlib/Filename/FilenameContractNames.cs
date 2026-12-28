namespace Erlang.Tests;

internal static class FilenameContractNames
{
    internal const string Module = "filename";
    internal const string Beam = "Erlang.Tests.Filename.filename.beam";
    internal const string Inputs = "filename_contract.etf";
    internal const string BeamDigest = "EDD8E22E5E719B30B797A3BBEB3F675DDE0BFAAA690955065AC9F39D1F89F13F";
    internal const string InputsDigest = "6633F1674E990D8B0B798140CCD7E115FA658627545599E80EFC40F4F72E271F";
    internal const string Binary = "binary";
    internal const string Runtime = "erlang";
    internal const string FileApi = "file";
    internal const string Gen = "gen";
    internal const string GenServer = "gen_server";
    internal const string OS = "os";
    internal const string Application = "application";
    internal const string Persistent = "persistent_term";
    internal const string Init = "init";
    internal const string ListsApi = "lists";
    internal const string Text = "string";
    internal const string Unicode = "unicode";
    internal const string UnicodeUtil = "unicode_util";
    internal const string Metadata = "module_info";
    internal const string Ok = "ok";
    internal const string Normal = "normal";
    internal const string Put = "putenv";
    internal const string Unset = "unsetenv";
    internal const string False = "false";
    internal const string Portable = "portable";
    internal const string Cwd = "get_cwd";
    internal const string Absname = "absname";
    internal const string Component = "real-directory-case";
    internal const string Refusal = "otp/filename-explicit-dependency-and-selection-refusals";
    internal const string ManagedCase = "otp/filename-managed-only-direct-contract";
    internal const string OriginalCase = "otp/filename-original-beam-direct-contract";
    internal const string Failure = "OTP filename contract failed";
    internal const int Successes = 2067;
    internal const int Exceptions = 92;
    internal const int PortableCount = 551;
    internal const int SignatureCount = 19;
    internal const int DeadlineSeconds = 240;
    internal static readonly string[] OsDependencies = [Application, Binary, Runtime, FileApi, Module, ListsApi, Persistent, Text, Unicode];
    internal static readonly string[] Dependencies = [Binary, Runtime, FileApi, Init, ListsApi, OS, Text, Unicode];
}
