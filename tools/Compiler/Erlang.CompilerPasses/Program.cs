using Erlang.Compiler;

bool asn1 = args is [_, _, "--asn1"];
if (args.Length != 2 && !asn1)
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
var inputs = PassSources.Read(Path.GetFullPath(args[0]), asn1);
var closure = new PassClosure(inputs.Select(i => i.Module).ToArray());
// ASN.1 selects codec modules dynamically and calls behaviour callbacks by name.
var reachable = asn1
    ? closure.Trace(inputs.SelectMany(input => input.Module.DeclaredExports
        .Select(export => (input.Module.Name, export.Name, export.Arity))).ToArray())
    : closure.Collect();
var tails = new PassTailCalls(inputs.Select(i => i.Module), reachable, closure.Resolve);
var generator = new PassWriter(
    reachable,
    output,
    closure.Resolve,
    tails,
    asn1
);

foreach (var input in inputs)
{
    generator.Write(input.Module, input.Path, input.Notices);
}

generator.WriteExports(inputs.Select(i => i.Module));
Console.WriteLine($"Generated {reachable.Count} functions from {reachable.Select(id => id.Module).Distinct().Count()} pinned source modules.");

return 0;
