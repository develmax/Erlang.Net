using Erlang;

await using var runtime = new ProcessRuntime();
var registry = runtime.Modules;
var bytes = File.ReadAllBytes("consumer.beam");
try
{
    using var restricted = registry.PrepareBeam(bytes);
    throw new InvalidOperationException(ImportDiagnostics.UnexpectedAcceptance);
}
catch (NotSupportedException error) when (error.Message == ImportDiagnostics.UnknownImport)
{
    Console.WriteLine("strict preparation rejected undeclared dependency");
}

void Publish(byte[] image)
{
    using var prepared = registry.PrepareBeamWithRegistryImports(image);
    if (registry.PublishPreparedBeam(prepared).Status != BeamPublicationStatus.Published)
        throw new InvalidOperationException(ImportDiagnostics.PublicationFailed);
}

Publish(bytes);
async Task Observe(string expected)
{
    var process = runtime.Spawn(async context =>
    {
        var actual = await registry.Call(context, ImportAtoms.Consumer, ImportAtoms.Value);
        if (!actual.Equals(Term.A(expected))) throw new InvalidOperationException(actual.ToString());

        return Term.A(ImportAtoms.Ok);
    });
    var reason = await process.Completion.WaitAsync(TimeSpan.FromSeconds(10));
    if (!reason.Equals(Term.A(ImportAtoms.Normal))) throw new InvalidOperationException(reason.ToString());
    Console.WriteLine(expected);
}

await Observe(ImportAtoms.Missing);
Publish(File.ReadAllBytes("provider.beam"));
await Observe(ImportAtoms.Present);
