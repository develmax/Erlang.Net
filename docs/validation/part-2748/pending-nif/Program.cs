using Erlang;
using System.Runtime.ExceptionServices;

const string Probe = "pending_name_probe";
const string Target = "pending_name_target";

if (args.Length != 1 || args[0] is not ("true" or "false"))
    throw new ArgumentException("Expected the publication choice");

string image = Path.GetFullPath("first.beam");
byte[] initial = File.ReadAllBytes(image);
if (!File.Exists(image) || Directory.Exists(image) || File.GetAttributes(image).HasFlag(FileAttributes.ReparsePoint))
    throw new InvalidDataException("Expected an ordinary BEAM file");
string path = image.Replace('\\', '/') + "/absent";
await using var runtime = new ProcessRuntime();
var modules = runtime.Modules;
var caller = modules.PrepareBeam(File.ReadAllBytes("probe.beam"), new BeamDependencySelection(["erlang", Probe, Target]));
await runtime.InitializeModulesAsync(registry =>
{
    if (registry.PublishPreparedBeam(caller).Status != BeamPublicationStatus.Published)
        throw new InvalidOperationException("Probe publication failed");
});
Exception? failure = null;
var worker = runtime.Spawn(async context =>
{
    try
    {
        Term outcome = await modules.Call(
            context,
            Probe,
            "run",
            new BitString(initial),
            new BitString(File.ReadAllBytes("next.beam")),
            Term.String(path),
            Term.A(args[0])
        );
        byte[] result = ExternalTermFormat.Encode(outcome);
        using var output = File.Open("actual.etf", FileMode.CreateNew, FileAccess.Write);
        output.Write(result);
    }
    catch (Exception error)
    {
        failure = error;
    }

    return Term.A("ok");
});
var exit = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(20));
if (failure is not null)
    ExceptionDispatchInfo.Capture(failure).Throw();
if (exit is not Atom { Name: "normal" })
    throw new InvalidOperationException("Abnormal exit");
