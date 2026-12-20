using System.Text.Json;
using System.Diagnostics;
using Erlang.Compiler;

if (args is ["--load-managed", var runDirectory])
    return await ManagedLoading.CheckAsync(Path.GetFullPath(runDirectory));

if (args is ["--generate-asn1", var schemaPath, var outputDirectory, .. var asnOptions])
{
    try
    {
        OtpAsn1Source.GenerateFiles(schemaPath, outputDirectory, asnOptions);

        return 0;
    }
    catch (Exception error) when (error is ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException)
    {
        Console.Error.WriteLine(error.Message);

        return 2;
    }
}

if (args is ["--generate-pass-sources", var manifest, var passOutput, var otpLibrary, var compilerVersion, .. var passIncludes])
{
    try
    {
        BeamCorpusPassSources.Write(
            manifest,
            passOutput,
            otpLibrary,
            compilerVersion,
            passIncludes
        );

        return 0;
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or CompileException or NotSupportedException)
    {
        Console.Error.WriteLine(error.Message);

        return 2;
    }
}

if (BeamCorpusOptions.Parse(args) is not { } options)
{
    Console.Error.WriteLine(BeamCorpusDiagnostics.Usage);
    Console.Error.WriteLine(BeamCorpusDiagnostics.GenerateAsn1Usage);
    Console.Error.WriteLine(BeamCorpusDiagnostics.GeneratePassSourcesUsage);

    return 2;
}

bool managed = Environment.GetEnvironmentVariable("ERLANG_CORPUS_CSHARP") == "1";
bool measure = Environment.GetEnvironmentVariable("ERLANG_BEAM_CORPUS_TIMINGS") == "1";
bool recordProgress = Environment.GetEnvironmentVariable("ERLANG_BEAM_CORPUS_PROGRESS") == "1";
long setupStart = measure ? Stopwatch.GetTimestamp() : 0;
args = options.Paths;

const string otpVersion = "29.1.1";
string root = Path.GetFullPath(args[0]);
string versionPath = Path.Combine(
    root,
    "releases",
    "29",
    "OTP_VERSION"
);
if (!File.Exists(versionPath) || File.ReadAllText(versionPath).Trim() != otpVersion)
{
    Console.Error.WriteLine("The reference installation must be OTP 29.1.1.");

    return 2;
}

string report = Path.GetFullPath(args[1]);
string reportRelativeToOtp = Path.GetRelativePath(root, report);
if (!Path.IsPathRooted(reportRelativeToOtp) && !reportRelativeToOtp.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
{
    Console.Error.WriteLine("Write the corpus report outside the reference installation.");

    return 2;
}
string? progressPath = recordProgress ? report + ".progress.jsonl" : null;
if (progressPath is not null && File.Exists(progressPath))
{
    Console.Error.WriteLine(BeamCorpusDiagnostics.ProgressPathAlreadyExists);

    return 2;
}

string? publicKeyHeaders = args.Length >= 3 ? Path.GetFullPath(args[2]) : null;
if (publicKeyHeaders is not null && !Directory.Exists(publicKeyHeaders))
{
    Console.Error.WriteLine("The public_key ASN.1 header directory does not exist.");

    return 2;
}

string? sourceHeaders = args.Length == 4 ? Path.GetFullPath(args[3]) : null;
if (sourceHeaders is not null && !Directory.Exists(sourceHeaders))
{
    Console.Error.WriteLine("The OTP source header directory does not exist.");

    return 2;
}

bool saveAllOutputs = Environment.GetEnvironmentVariable("ERLANG_BEAM_CORPUS_SAVE_ALL") == "1";
string? generatedDirectory = saveAllOutputs || Environment.GetEnvironmentVariable("ERLANG_BEAM_CORPUS_SAVE_DIFFERENCES") == "1"
    ? report + ".generated"
    : null;
string[] beams = Directory.EnumerateFiles(root, "*.beam", SearchOption.AllDirectories)
    .Order(StringComparer.Ordinal).ToArray();
int[]? comparisonOrder = null;
if (options.ModulesFile is { } moduleFile)
{
    string[]? selection = ReadModuleSelection(moduleFile);
    if (selection is null)
    {
        return 2;
    }

    var unassigned = selection.ToHashSet(StringComparer.Ordinal);
    beams = beams.Where(beam => unassigned.Remove(Path.GetRelativePath(root, beam))).ToArray();
    if (unassigned.Count != 0)
    {
        Console.Error.WriteLine(BeamCorpusDiagnostics.UnknownModules(unassigned));

        return 2;
    }

    var reportIndices = beams
        .Select((beam, index) => (Path: Path.GetRelativePath(root, beam), Index: index))
        .ToDictionary(entry => entry.Path, entry => entry.Index, StringComparer.Ordinal);
    comparisonOrder = selection.Select(path => reportIndices[path]).ToArray();
}

if (generatedDirectory is not null)
{
    if (Directory.Exists(generatedDirectory))
    {
        Console.Error.WriteLine("Use a new corpus report path when saving generated differences.");

        return 2;
    }

    Directory.CreateDirectory(generatedDirectory);
}

using var publicKeyIncludePaths = publicKeyHeaders is not null
    && beams.Any(beam => Application(beam) == OtpWindowsPublicKeyIncludePaths.Application)
    ? OtpWindowsPublicKeyIncludePaths.Create(Path.Combine(root, "lib"), publicKeyHeaders)
    : null;

var sources = Directory.EnumerateFiles(root, "*.erl", SearchOption.AllDirectories)
    .ToLookup(path => (Application(path), Path.GetFileNameWithoutExtension(path)));
if (progressPath is not null)
{
    Directory.CreateDirectory(Path.GetDirectoryName(progressPath)!);
}
using StreamWriter? progress = progressPath is null
    ? null : new StreamWriter(new FileStream(
        progressPath,
        FileMode.CreateNew,
        FileAccess.Write,
        FileShare.Read
    ))
    { AutoFlush = true };
var results = new BeamCorpusResult[beams.Length];
double[]? elapsedByModule = measure ? new double[beams.Length] : null;
long comparisonStart = measure ? Stopwatch.GetTimestamp() : 0;
var parallel = new ParallelOptions { MaxDegreeOfParallelism = options.Jobs };
await Parallel.ForAsync(
    0,
    beams.Length,
    parallel,
    CompareAt
);
long comparisonEnd = measure ? Stopwatch.GetTimestamp() : 0;

var counts = results.GroupBy(result => result.Status).OrderBy(group => group.Key, StringComparer.Ordinal)
    .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
Directory.CreateDirectory(Path.GetDirectoryName(report)!);
File.WriteAllText(
    report,
    JsonSerializer.Serialize(
        new
        {
            OtpVersion = otpVersion,
            Total = results.Length,
            Counts = counts,
            Modules = results
        },
        new JsonSerializerOptions { WriteIndented = true }
    )
);
if (elapsedByModule is not null)
{
    File.WriteAllText(
        report + ".timings.json",
        JsonSerializer.Serialize(
            new
            {
                Jobs = options.Jobs,
                SetupMilliseconds = Stopwatch.GetElapsedTime(setupStart, comparisonStart).TotalMilliseconds,
                ComparisonMilliseconds = Stopwatch.GetElapsedTime(comparisonStart, comparisonEnd).TotalMilliseconds,
                Modules = results.Select((result, index) => new { result.Beam, Milliseconds = elapsedByModule[index] })
            },
            new JsonSerializerOptions { WriteIndented = true }
        )
    );
}
Console.WriteLine(JsonSerializer.Serialize(counts));

return results.Length != 0 && results.All(result => result.Status == (managed ? "Built" : "Equal")) ? 0 : 1;

static string[]? ReadModuleSelection(string path)
{
    try
    {
        string[] modules = File.ReadLines(path)
            .Select(line => line.Trim().Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar))
            .Where(line => line.Length != 0)
            .ToArray();
        if (modules.Length != 0 && modules.Distinct(StringComparer.Ordinal).Count() == modules.Length)
        {
            return modules;
        }

        Console.Error.WriteLine(BeamCorpusDiagnostics.InvalidModuleSelection);
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
    {
        Console.Error.WriteLine(BeamCorpusDiagnostics.ModuleSelectionReadFailed(error.Message));
    }

    return null;
}

ValueTask CompareAt(int queueIndex, CancellationToken cancellation)
{
    cancellation.ThrowIfCancellationRequested();
    int index = comparisonOrder?[queueIndex] ?? queueIndex;
    long started = measure || progress is not null ? Stopwatch.GetTimestamp() : 0;
    BeamCorpusResult result = Compare(beams[index]);
    results[index] = result;
    double milliseconds = started == 0 ? 0 : Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    if (elapsedByModule is not null)
    {
        elapsedByModule[index] = milliseconds;
    }

    if (progress is not null)
    {
        string line = JsonSerializer.Serialize(new { Result = result, Milliseconds = milliseconds });
        lock (progress)
        {
            progress.WriteLine(line);
        }
    }

    return ValueTask.CompletedTask;
}

BeamCorpusResult Compare(string beam)
{
    string relative = Path.GetRelativePath(root, beam);
    string module = Path.GetFileNameWithoutExtension(beam);
    string application = Application(beam);
    string library = Path.Combine(root, "lib");
    string sameDirectory = Path.ChangeExtension(beam, ".erl");
    var candidates = File.Exists(sameDirectory)
        ? [sameDirectory]
        : sources[(application, module)].ToArray();
    BeamReleaseBuildProfile? generatedProfile = null;
    if (candidates.Length == 0)
    {
        try
        {
            if (OtpAsn1Source.Generate(
                application,
                Path.Combine(library, application),
                module,
                report
            ) is { } input)
            {
                candidates = [input.Source];
                generatedProfile = input.Profile;
            }
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException
            or FormatException or NotSupportedException)
        {
            return new(relative, "SourceGenerationFailed", Detail: error.Message);
        }
    }

    if (candidates.Length != 1)
    {
        return new(
            relative,
            candidates.Length == 0 ? "MissingSource" : "AmbiguousSource",
            Detail:
            string.Join(", ", candidates.Order(StringComparer.Ordinal).Select(path => Path.GetRelativePath(root, path)))
        );
    }

    string source = candidates[0];
    string relativeSource = Path.GetRelativePath(root, source);
    byte[] generated;
    BeamAssemblySourceIdentity? assemblyInput = null;
    try
    {
        var profile = generatedProfile ?? OtpWindowsReleaseProfiles.FindForSource(application, relativeSource, source);
        if (profile is not null)
        {
            profile = OtpWindowsReleaseProfiles.BindIncludes(
                library,
                application,
                source,
                profile,
                sourceHeaders,
                publicKeyIncludePaths
            );
        }

        if (managed)
        {
            return ManagedCorpus.Build(
                relative,
                relativeSource,
                source,
                library,
                profile,
                report
            );
        }

        if (profile is not null && Path.GetExtension(profile.SourcePath).Equals(".S", StringComparison.OrdinalIgnoreCase))
        {
            string assembly = Path.ChangeExtension(source, ".S");
            assemblyInput = new(
                Path.GetRelativePath(root, assembly),
                DigestSource(assembly),
                relativeSource,
                DigestSource(source)
            );
            generated = CodeGeneration.CompileBeamAssemblyFile(
                assembly,
                profile,
                source,
                library
            );
        }
        else
        {
            generated = CodeGeneration.CompileBeamFile(
                source,
                library,
                buildProfile: profile
            );
        }
    }
    catch (CompileException error)
    {
        return new(
            relative,
            "SourceRejected",
            relativeSource,
            $"{error.Code} at {error.Offset}: {error.Message}",
            AssemblyInput: assemblyInput
        );
    }
    catch (NotSupportedException error)
    {
        return new(
            relative,
            "Unsupported",
            relativeSource,
            error.Message,
            EmissionSite: EmissionSite(error),
            AssemblyInput: assemblyInput
        );
    }
    catch (Exception error)
    {
        return new(
            relative,
            "CompilerError",
            relativeSource,
            $"{error.GetType().Name}: {error.Message}",
            AssemblyInput: assemblyInput
        );
    }

    byte[] original = File.ReadAllBytes(beam);
    bool equal = original.AsSpan().SequenceEqual(generated);
    if (generatedDirectory is not null && (!equal || saveAllOutputs))
    {
        string imagePath = Path.Combine(generatedDirectory, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
        File.WriteAllBytes(imagePath, generated);
    }

    if (equal)
    {
        return new(
            relative,
            "Equal",
            relativeSource,
            AssemblyInput: assemblyInput
        );
    }

    int offset = 0;
    int sharedLength = Math.Min(original.Length, generated.Length);
    while (offset < sharedLength && original[offset] == generated[offset])
    {
        offset++;
    }

    return new(
        relative,
        "Different",
        relativeSource,
        $"Original length {original.Length}, generated length {generated.Length}. "
            + BeamCorpusChunkComparison.Describe(original, generated),
        offset,
        AssemblyInput: assemblyInput
    );
}

static string DigestSource(string path) =>
    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

string Application(string path)
{
    string[] parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);

    return parts.Length > 2 && parts[0] == "lib" ? parts[1] : parts[0];
}

static string? EmissionSite(NotSupportedException error)
{
    Exception cause = error.GetBaseException();
    var frame = new StackTrace(cause, fNeedFileInfo: true).GetFrame(0);
    var method = frame?.GetMethod();
    if (method is null)
    {
        return null;
    }

    string? file = frame!.GetFileName();

    return file is null
        ? $"{method.DeclaringType?.Name}.{method.Name}"
        : $"{Path.GetFileName(file)}:{frame.GetFileLineNumber()} ({method.Name})";
}
