using Erlang;

await using var runtime = new ProcessRuntime();
var registry = runtime.Modules;
var bytes = File.ReadAllBytes("consumer.beam");
try
{
    using var restricted = registry.PrepareBeam(bytes);
    throw new InvalidOperationException("An unselected import passed strict preparation");
}
catch (NotSupportedException error) when (error.Message.Contains("external import", StringComparison.Ordinal))
{
    Console.WriteLine("strict preparation rejected undeclared dependency");
}

void Publish(byte[] image)
{
    using var prepared = registry.PrepareBeamWithRegistryImports(image);
    if (registry.PublishPreparedBeam(prepared).Status != BeamPublicationStatus.Published)
        throw new InvalidOperationException("Publication failed");
}

Publish(bytes);
async Task Observe(string expected)
{
    var process = runtime.Spawn(async context =>
    {
        var actual = await registry.Call(context, "consumer", "value");
        if (!actual.Equals(Term.A(expected))) throw new InvalidOperationException(actual.ToString());

        return Term.A("ok");
    });
    var reason = await process.Completion.WaitAsync(TimeSpan.FromSeconds(10));
    if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());
    Console.WriteLine(expected);
}

await Observe("missing");
Publish(File.ReadAllBytes("provider.beam"));
await Observe("present");
