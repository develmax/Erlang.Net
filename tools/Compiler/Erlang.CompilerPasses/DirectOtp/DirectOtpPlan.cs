using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using static DirectOtpNames;
using D = DirectOtpDiagnostics;

// These are build inputs. The runtime includes only the resulting C# methods.
internal sealed record DirectOtpPlan(string Otp, string Commit, DirectOtpPlan.Input[] Modules)
{
    internal sealed record Header(
        string Request,
        string Source,
        string Origin,
        string Sha256,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? IncludedFrom = null
    );

    internal sealed record Callback(
        string Name,
        int Arity,
        int Index,
        int Free,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        int? At = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? ExpandedFrom = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? ClauseName = null
    );

    internal sealed record Input(
        string Application,
        string Module,
        string Source,
        string Origin,
        string Sha256,
        Header[] Headers,
        string Image,
        string ImageSha256,
        string[] Exports,
        string[] Imports,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? StackFile = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? CallbackFingerprint = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        Callback[]? Callbacks = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string[]? Folded = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? ExpandedLookup = null
    );

    internal static string InputFile(DirectOtpProfile profile) => profile switch
    {
        DirectOtpProfile.Standalone => Inputs,
        DirectOtpProfile.Linked => LinkedInputs,
        DirectOtpProfile.Traversal => TraversalInputs,
        DirectOtpProfile.Control => ControlInputs,
        DirectOtpProfile.Service => ServiceInputs,
        DirectOtpProfile.Server => ServerInputs,
        DirectOtpProfile.Manager => ManagerInputs,
        DirectOtpProfile.Library => LibraryInputs,
        DirectOtpProfile.Compiler => CompilerInputs,
        DirectOtpProfile.Data => DataInputs,
        _ => throw new InvalidDataException(D.Pin)
    };

    internal static DirectOtpPlan Load(string root, DirectOtpProfile profile)
    {
        string plan = InputFile(profile);
        var data = JsonSerializer.Deserialize<DirectOtpPlan>(File.ReadAllBytes(Path.Combine(root, plan)));

        return Validate(data, profile);
    }

    internal static DirectOtpPlan Validate(DirectOtpPlan? data, DirectOtpProfile profile)
    {
        if (data is not { Otp: DirectOtpNames.Version, Commit: Revision, Modules.Length: > 0 })
            throw new InvalidDataException(D.Pin);
        foreach (var input in data.Modules)
        {
            if (input.ExpandedLookup is not null && profile != DirectOtpProfile.Compiler)
                throw new InvalidDataException(D.Pin);
            if (input.CallbackFingerprint is { } digest && (profile is not (DirectOtpProfile.Traversal or DirectOtpProfile.Manager or DirectOtpProfile.Library or DirectOtpProfile.Compiler or DirectOtpProfile.Data) || digest.Length != 32 || !digest.All(char.IsAsciiHexDigitUpper)))
                throw new InvalidDataException(D.Digest + input.Module);
            if (profile is DirectOtpProfile.Library or DirectOtpProfile.Compiler or DirectOtpProfile.Data && (input.CallbackFingerprint is not null) != (input.Callbacks is not null))
                throw new InvalidDataException(D.Pin);
            if (input.Callbacks is { } callbacks && (profile is not (DirectOtpProfile.Library or DirectOtpProfile.Compiler or DirectOtpProfile.Data) || callbacks.Length == 0
                || callbacks.Where((site, index) => site.Index != index || site.Free < 0 || site.Arity - site.Free is not (1 or 2) && (profile is not (DirectOtpProfile.Compiler or DirectOtpProfile.Data) || site.Arity - site.Free != 3)
                    && !(profile == DirectOtpProfile.Compiler && input.Module == DirectOtpUtilityNames.NameServer
                        && site is { Name: DirectOtpUtilityNames.SpawnBody, Arity: 1, Free: 1 })
                    || (site.At is null) != (site.ExpandedFrom is null) || site.At is <= 0).Any()
                || callbacks.Select(site => site.Name).Distinct(StringComparer.Ordinal).Count() != callbacks.Length))
                throw new InvalidDataException(D.Pin);
            if ((profile != DirectOtpProfile.Standalone) != (input.StackFile is not null)
                || input.StackFile is { } file && (!input.Origin.EndsWith('/' + file, StringComparison.Ordinal)
                    || file.Split('/').Any(part => part is "" or "." or "..")
                    || !file.EndsWith(input.Module + ErlangExtension, StringComparison.Ordinal)))
                throw new InvalidDataException(D.Source + input.Module);
        }
        string[] names = data.Modules.Select(input => input.Module).ToArray();
        if (!names.SequenceEqual(names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            || names.Any(name => name.Length == 0 || name.Any(ch => ch != '_' && !char.IsAsciiLetterOrDigit(ch))))
            throw new InvalidDataException(D.Pin);

        return data;
    }

    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static string Read(string root, string relative, string expected)
    {
        if (!relative.StartsWith(DirectOtpNames.Directory, StringComparison.Ordinal)
            || relative.Contains('\\') || relative.Split('/').Any(segment => segment is "" or "." or "..")
            || Path.IsPathRooted(relative))
            throw new InvalidDataException(D.Source + relative);
        byte[] bytes = File.ReadAllBytes(Path.Combine(root, relative));
        if (Hash(bytes) != expected)
            throw new InvalidDataException(D.Digest + relative);

        return relative.EndsWith(ImageExtension, StringComparison.Ordinal)
            ? string.Empty
            : new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
    }
}
