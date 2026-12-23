using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Erlang.Compiler;

if (args is ["release", var releaseRequest])
    return OtpRelease.Run(releaseRequest);

if (args is ["publish-report", var request])
    return PublishReport.Run(request);

if (args is ["variants", var variantAssets, var variantFramework, var variantInput])
    return VariantResolver.Run(variantAssets, variantFramework, variantInput);

string plan = Path.GetFullPath(args.Single());
string output = Path.GetDirectoryName(plan)!;
string[][] rows = File.ReadAllLines(plan).Select(line => line.Split('|')).ToArray();
string[] settings = rows.Single(row => row[0] == "Output");
bool executable = settings[1] == "Exe";
bool publishOtp = settings[4] is "Otp" or "Both";
var tests = TestCatalog.Create(rows);
var debug = rows.Any(r => r[0] == "Debug") ? new ErlangDebugMap() : null;
var otp = publishOtp || tests?.Compare == true ? new OtpExport(output) : null;
string entry = settings[2];
var candidates = new SortedSet<string>(StringComparer.Ordinal);
bool discover = tests == null && executable && entry.Length == 0
    && !(settings[4] == "Otp" && string.Equals(settings[7], "true", StringComparison.OrdinalIgnoreCase));
var modules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
var inventory = new List<string>();
var code = new StringBuilder();
code.AppendLine("""
    #nullable enable
    using System;
    using System.Collections.Generic;
    using Erlang;

    namespace Erlang.Generated;

    internal static class SdkModuleCatalog
    {
        public static IEnumerable<(string, Action<ModuleRegistry>?, bool, bool)> Modules()
        {
    """);
try
{
    if (settings[1] is not ("Exe" or "Library") || settings[3] is not ("Clr" or "Beam"))
        throw new InvalidDataException(SdkDiagnostics.Settings);
    if (executable && entry.Length != 0 && !Regex.IsMatch(entry, "^[a-z][a-zA-Z0-9_]*:[a-z][a-zA-Z0-9_]*/[01]$"))
        throw new InvalidDataException(SdkDiagnostics.Entry);
    var applications = new Applications(rows, output, executable);
    string? librariesPath = tests == null ? applications.LibraryPath : tests.IncludePath(applications.LibraryPath);
    foreach (string[] row in rows.Where(row => row[0] == "Source"))
    {
        string path = row[1];
        string name = Path.GetFileNameWithoutExtension(path);
        string mode = row[2];
        string preferred = row[3].Length == 0 ? settings[3] : row[3];
        if (!Regex.IsMatch(name, "^[a-z][a-zA-Z0-9_]*$") || !modules.Add(name))
            throw new InvalidDataException(SdkDiagnostics.Module + path);
        if (mode is not ("Clr" or "Beam" or "Both") || preferred is not ("Clr" or "Beam"))
            throw new InvalidDataException(SdkDiagnostics.Backend + path);
        if (publishOtp && mode == "Clr")
            throw new InvalidDataException(SdkDiagnostics.MissingBeam + name);
        inventory.Add($"{name}:{mode}:{preferred}");
        string register = "null";
        string[] includes = [Path.GetFullPath("include")];
        if (debug != null && name == "erl_net_debug")
            throw new InvalidDataException("The debugger reserves module erl_net_debug.");
        var instrumented = debug == null ? default : CodeGeneration.CompileDebugFile(
            path,
            debug,
            mode != "Beam",
            mode != "Clr",
            librariesPath,
            includes
        );
        if (mode != "Beam")
        {
            IReadOnlyList<(string Name, int Arity)> exports = instrumented.Exports ?? [];
            string source = instrumented.Clr ?? CodeGeneration.CompileModuleFile(
                path,
                out exports,
                otpLibraryDirectory: librariesPath,
                includeDirectories: includes
            );
            tests?.Add(path, "Clr", exports);
            if (discover)
                CollectMain(name, exports);
            File.WriteAllText(Path.Combine(output, name + ".erl.g.cs"), source);
            register = $"ErlangModule_{name}.Register";
        }
        if (mode != "Clr")
        {
            byte[] image = instrumented.Beam ?? CodeGeneration.CompileBeamFile(path, otpLibraryDirectory: librariesPath, includeDirectories: includes);
            if (discover || tests != null)
            {
                var exports = Erlang.BeamFile.Read(image).Exports.Select(e => (e.Name, e.Arity));
                tests?.Add(path, "Beam", exports);
                if (discover)
                    CollectMain(name, exports);
            }
            string file = Path.Combine(output, name + ".beam");
            File.WriteAllBytes(file, image);
            otp?.Add(name, file);
        }
        string beam = mode == "Clr" ? "false" : "true";
        string useBeam = preferred == "Beam" ? "true" : "false";
        code.AppendLine($"        yield return (\"{name}\", {register}, {beam}, {useBeam});");
    }
    code.AppendLine("    }");
    if (discover)
    {
        var preferred = candidates.Where(c => c.EndsWith("/1", StringComparison.Ordinal)).ToArray();
        if (preferred.Length == 0)
            preferred = candidates.ToArray();
        entry = preferred.Length switch
        {
            0 when applications.AutoStart != "" => "",
            0 => throw new InvalidDataException(SdkDiagnostics.NoMain),
            1 => preferred[0],
            _ => throw new InvalidDataException(SdkDiagnostics.AmbiguousMain + string.Join(", ", preferred))
        };
    }
    if (debug != null)
        code.AppendLine($"    public const string DebugMap = {JsonSerializer.Serialize(debug.Manifest)};");
    var overrides = new HashSet<string>(StringComparer.Ordinal);
    code.AppendLine("    internal static readonly Dictionary<string, bool> Overrides = new(StringComparer.Ordinal) {");
    foreach (var row in rows.Where(r => r[0] == "Override"))
    {
        if (!executable || row.Length != 3 || !Regex.IsMatch(row[1], "^[a-z][a-zA-Z0-9_]*$")
            || !overrides.Add(row[1]) || row[2] is not ("Clr" or "Beam"))
            throw new InvalidDataException(SdkDiagnostics.Override + string.Join("|", row));
        code.AppendLine($"        [\"{row[1]}\"] = {(row[2] == "Beam" ? "true" : "false")},");
    }
    code.AppendLine("    };");
    if (executable || publishOtp)
    {
        var libraries = rows.Where(row => row[0] == "Reference")
            .Select(row => row[1])
            .Where(path => Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(path => CatalogAssembly(path, otp))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        code.AppendLine($"    internal static readonly string ApplicationData = {JsonSerializer.Serialize(applications.StartupData)};");
        code.AppendLine($"    internal static readonly string AutoStart = {JsonSerializer.Serialize(applications.AutoStart)};");
        code.AppendLine($"    internal const string Entry = {JsonSerializer.Serialize(entry)};");
        code.AppendLine($"    internal static readonly string[] Libraries = {JsonSerializer.Serialize(libraries)};");
    }
    code.AppendLine($"    internal const string InventoryV1 = {JsonSerializer.Serialize(string.Join(",", inventory))};");
    string family = settings[5] == "" ? "" : settings[5] + "/" + settings[6];
    code.AppendLine($"    public const string Family = {JsonSerializer.Serialize(family)};");
    code.AppendLine("}");
    File.WriteAllText(Path.Combine(output, "Project.g.cs"), code.ToString());

    tests?.Save(output, rows, otp);
    applications.Save(publishOtp ? otp!.Images() : null);

    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(SdkDiagnostics.Build + error.Message);

    return 1;
}

void CollectMain(string module, IEnumerable<(string Name, int Arity)> exports)
{
    foreach (var export in exports)
        if (export.Name == "main" && export.Arity is 0 or 1)
            candidates.Add($"{module}:main/{export.Arity}");
}

static string? CatalogAssembly(string path, OtpExport? otp)
{
    using var stream = File.OpenRead(path);
    using var pe = new PEReader(stream);
    if (!pe.HasMetadata)
        return null;
    MetadataReader reader = pe.GetMetadataReader();
    foreach (var handle in reader.TypeDefinitions)
    {
        var type = reader.GetTypeDefinition(handle);
        if (reader.StringComparer.Equals(type.Name, "SdkModuleCatalog")
            && reader.StringComparer.Equals(type.Namespace, "Erlang.Generated"))
        {
            otp?.Collect(pe, reader, type);

            return reader.GetString(reader.GetAssemblyDefinition().Name);
        }
    }

    return null;
}
