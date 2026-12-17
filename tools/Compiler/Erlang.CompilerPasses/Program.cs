using Erlang.Compiler;

if (args.Length != 2)
{
    Console.Error.WriteLine(PassGenerationDiagnostics.Usage);

    return 2;
}

string output = Path.GetFullPath(args[1]);
if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
{
    throw new IOException(PassGenerationDiagnostics.NonEmpty);
}

Directory.CreateDirectory(output);
var inputs = PassSources.Read(Path.GetFullPath(args[0]));
var closure = new PassClosure(inputs.Select(i => i.Module).ToArray());
var reachable = closure.Collect();
var tails = new PassTailCalls(inputs.Select(i => i.Module), reachable, closure.Resolve);
var generator = new PassWriter(
    reachable,
    output,
    closure.Resolve,
    tails
);

foreach (var input in inputs)
{
    generator.Write(input.Module, input.Path, input.Notices);
}

generator.WriteExports(inputs.Select(i => i.Module));
Console.WriteLine($"Generated {reachable.Count} functions from {reachable.Select(id => id.Module).Distinct().Count()} pinned source modules.");

return 0;
