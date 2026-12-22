using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using Erlang.Compiler;

namespace Erlang.Tests;

/// <summary>
/// Whole-file assertions for inline source tests. The only stored oracle
/// data is a pair of SHA-256 digests per input. Compilation happens first
/// and is never given the table or the reference image.
/// </summary>
internal static class BeamCompilerOracle
{
    private const string Manifest = "Erlang.Tests.Compiler.PinnedOtp2921";
    private const string Missing = "No independent OTP 29.2.1 compile:file result for ";
    private static readonly Lazy<FrozenDictionary<string, string>> Digests = new(ReadManifest);

    internal static byte[] CompileAndCompare(string source, string sourcePath)
    {
        byte[] image = CodeGeneration.CompileBeamModule(source, sourcePath);
        string identity = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sourcePath + "\0" + source)));
        if (!Digests.Value.TryGetValue(identity, out string? reference))
        {
            throw new InvalidOperationException(Missing + sourcePath + " (" + identity + ")");
        }

        BeamOtpImageChecks.Require(image, reference);

        return image;
    }

    private static FrozenDictionary<string, string> ReadManifest()
    {
        using var input = typeof(BeamCompilerOracle).Assembly.GetManifestResourceStream(Manifest)
            ?? throw new InvalidDataException(Manifest);
        using var reader = new StreamReader(input);
        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Split('\t') is not [var key, var hash, var name]
                || key.Length != SHA256.HashSizeInBytes * 2 || hash.Length != SHA256.HashSizeInBytes * 2
                || string.IsNullOrEmpty(name) || !expected.TryAdd(key, hash))
            {
                throw new InvalidDataException(Manifest);
            }
        }

        return expected.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
